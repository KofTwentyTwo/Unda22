# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Build and test the local Windows player against the locked .NET dependencies.
.DESCRIPTION
Build the native Release targets first. Run the Core suite and reject uncovered
handwritten lines or missing results. Use -Desktop on an interactive workstation
to launch the application with isolated settings. Use -Offscreen for the private
WinUI and GPU fixtures without audio. Use -Format for a full audit.
.EXAMPLE
./tools/Test-Desktop.ps1 -Format -Desktop
#>
[CmdletBinding()]
param(
   [switch]$Pointer,
   [switch]$Desktop,
   [switch]$Offscreen,
   [switch]$Hardware,
   [switch]$Format,
   [string]$Player
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force
$required = Get-UndaSuiteMinimum
$originalHost = $env:UNDA22_PROMPT_HOST
$originalPlayer = $env:K22_UITEST_EXE
$originalConfiguration = $env:Configuration
$originalCapture = $env:UNDA22_CAPTURE_DIR
$originalSeconds = $env:UNDA22_WORKDAY_SECONDS
$originalSource = $env:UNDA22_WORKDAY_SOURCE_HZ
if($Offscreen -and ($Desktop -or $Hardware)) { throw 'Use -Offscreen alone for the private UI fixtures.' }
if($Player -and !$Desktop) { throw 'A staged player requires -Desktop.' }
if($Pointer -and !($Desktop -and $Hardware)) { throw 'Pointer tests require -Desktop and -Hardware.' }
$originalPointer = $env:UNDA22_POINTER_TEST
$originalLive = $env:UNDA22_LIVE_TEST
$originalPlatform = $env:Platform
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   $env:UNDA22_LIVE_TEST = '0'
   $run = Join-Path 'out/desktop-tests' ([guid]::NewGuid().ToString('N'))
   $null = New-Item -ItemType Directory -Path $run
   dotnet restore Unda22.slnx --locked-mode -p:Platform=x64
   dotnet build Unda22.slnx --no-restore -c Release -p:Platform=x64
   dotnet test tests/Unda22.Core.Tests -c Release --no-build --settings coverage.runsettings --collect 'XPlat Code Coverage' --logger 'trx;LogFileName=core.trx' --results-directory $run
   Assert-UndaTestRun -Path "$run/core.trx" -Minimum $required.Core
   $files = @(Get-ChildItem -LiteralPath $run -Recurse -Filter 'coverage.cobertura.xml')
   # TRX copies the collector attachment into its own result tree. Accept identical bytes only.
   $digests = @($files | Get-FileHash -Algorithm SHA256 | Select-Object -ExpandProperty Hash -Unique)
   if($digests.Count -ne 1)
   {
      throw 'Expected one distinct coverage report.'
   }
   [xml]$report = Get-Content -LiteralPath $files[0].FullName -Raw
   $lines = $report.SelectNodes('//package[@name="Unda22.Core"]/classes/class/lines/line')
   if(!$lines.Count -or $lines.Where({ [int]$_.hits -eq 0 }).Count)
   {
      throw 'Core must cover every handwritten line.'
   }
   $graphicsFilter = Get-UndaTestFilter
   Write-Output "Graphics test filter $graphicsFilter"
   dotnet test tests/Unda22.Graphics.Tests -c Release --no-build --filter $graphicsFilter --logger 'trx;LogFileName=warp.trx' --results-directory $run
   Assert-UndaTestRun -Path "$run/warp.trx" -Minimum $required.Warp
   if($Hardware)
   {
      $env:UNDA22_CAPTURE_DIR = (Resolve-Path $run).Path
      $env:UNDA22_WORKDAY_SECONDS = '60'
      $env:UNDA22_WORKDAY_SOURCE_HZ = '96000'
      dotnet test tests/Unda22.Graphics.Tests -c Release --no-build --filter 'Category=Hardware' --logger 'trx;LogFileName=gpu.trx' --results-directory $run
      Assert-UndaTestRun -Path "$run/gpu.trx" -Minimum $required.Hardware
      & "$PSScriptRoot/Test-Workday.ps1" -Report "$run/gpu.trx" -Seconds 60 -SourceHz 96000 -RequireBufferSamples -Binaries 'tests/Unda22.Graphics.Tests/bin/Release/net10.0-windows'
      $env:UNDA22_LIVE_TEST = '1'
   }
   if($Format)
   {
      $env:Configuration = 'Release'
      # Respect the solution mappings. Only the WinUI hosts use x64 output directories.
      $env:Platform = $null
      $log = Join-Path $run 'format.log'
      try
      {
         dotnet format Unda22.slnx --no-restore --verify-no-changes --verbosity diagnostic *> $log
      }
      catch
      {
         Get-Content -LiteralPath $log -Tail 30
         throw
      }
      if(Select-String -LiteralPath $log -SimpleMatch 'MSBuild failed when processing the file' -Quiet)
      {
         throw "Incomplete format check. Inspect project loading in $log."
      }
      $env:Platform = $originalPlatform
   }
   if($Desktop -or $Offscreen)
   {
      $env:UNDA22_PROMPT_HOST = (Get-Item 'tests/Unda22.PromptHost/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.PromptHost.exe').FullName
   }
   if($Offscreen)
   {
      $env:UNDA22_CAPTURE_DIR = (Resolve-Path $run).Path
      dotnet test tests/Unda22.UiTests -c Release --no-build --filter 'Category=Prompt|Category=Composition' --logger 'trx;LogFileName=offscreen.trx' --results-directory $run
      Assert-UndaTestRun -Path "$run/offscreen.trx" -Minimum $required.Offscreen -Layout -Composition -UpdateDialogs
   }
   if($Desktop)
   {
      if(Get-Process -Name Unda22 -ErrorAction SilentlyContinue)
      {
         throw 'An existing player would intercept the test launch.'
      }
      $env:UNDA22_POINTER_TEST = $Pointer ? '1' : '0'
      if(!$Player) { $Player = 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.exe' }
      $env:K22_UITEST_EXE = (Get-Item -LiteralPath $Player).FullName
      $filter = $Hardware ? 'Category!=Portable&Category!=Installed' : 'Category!=Portable&Category!=Installed&Category!=Composition'
      $minimum = $Hardware ? $required.DesktopHardware : $required.Desktop
      dotnet test tests/Unda22.UiTests -c Release --no-build --filter $filter --logger 'trx;LogFileName=desktop.trx' --results-directory $run
      Assert-UndaTestRun -Path "$run/desktop.trx" -Minimum $minimum -Composition:$Hardware -Player $env:K22_UITEST_EXE -Layout -UpdateDialogs -Live:$Hardware -Pointer:$Pointer
   }
}
finally
{
   $env:UNDA22_PROMPT_HOST = $originalHost
   $env:K22_UITEST_EXE = $originalPlayer
   $env:UNDA22_CAPTURE_DIR = $originalCapture
   $env:UNDA22_WORKDAY_SOURCE_HZ = $originalSource
   $env:UNDA22_WORKDAY_SECONDS = $originalSeconds
   $env:UNDA22_LIVE_TEST = $originalLive
   $env:UNDA22_POINTER_TEST = $originalPointer
   $env:Configuration = $originalConfiguration
   $env:Platform = $originalPlatform
   Pop-Location
}
