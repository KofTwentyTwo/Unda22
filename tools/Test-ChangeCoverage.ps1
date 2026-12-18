# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Measure changed production C#, C and C++ lines on a prepared interactive Windows workstation.
.DESCRIPTION
Run after Test-Windows, using the same build and checkout. Do not compile concurrently.
The coverage profiler starts a separate test session. All live playback is muted.
.EXAMPLE
./tools/Test-ChangeCoverage.ps1 -Base (git merge-base origin/main HEAD)
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [ValidatePattern('^[a-fA-F0-9]{40}$')] [string]$Base,
   [ValidatePattern('^[a-fA-F0-9]{40}$')] [string]$Revision = (git rev-parse HEAD)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/ChangeCoverage.psm1" -Force
Import-Module "$PSScriptRoot/Delivery.psm1" -Force
$required = Get-UndaSuiteMinimum

<#
.SYNOPSIS
Collect managed coverage with its corresponding verified TRX result.
#>
function Invoke-UndaMeasuredSuite
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Name,
      [Parameter(Mandatory)] [string]$Project,
      [Parameter(Mandatory)] [string]$Filter,
      [Parameter(Mandatory)] [int]$Minimum
   )

   & $collector collect -f cobertura -o "$run/$Name.xml" dotnet test "tests/Unda22.$Project" -c Release --no-build `
      --filter $Filter --logger "trx;LogFileName=$Name.trx" --results-directory $run
   $desktop = $Name -eq 'desktop'
   $player = if($desktop) { $env:K22_UITEST_EXE }
   Assert-UndaTestRun -Path "$run/$Name.trx" -Minimum $Minimum -Player $player -Layout:$desktop -Composition:$desktop -UpdateDialogs:$desktop -Live:$desktop
}



<#
.SYNOPSIS
Prevent a stale or unrelated checkout from supplying the reviewed source paths.
#>
function Assert-UndaRevision
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Tree)

   $oldIndex = $env:GIT_INDEX_FILE
   try
   {
      # An isolated index also supports reviewing an unsigned working tree before commit.
      $env:GIT_INDEX_FILE = Join-Path $run 'review.index'
      git read-tree $Tree
      $different = @(git diff --name-only --no-ext-diff)
      $new = @(git ls-files --others --exclude-standard)
      if($different.Count -or $new.Count) { throw 'The checkout differs from the revision under review.' }
   }
   finally
   {
      $env:GIT_INDEX_FILE = $oldIndex
   }
}



$originalHost = $env:UNDA22_PROMPT_HOST
$originalPlayer = $env:K22_UITEST_EXE
$originalPointer = $env:UNDA22_POINTER_TEST
$originalLive = $env:UNDA22_LIVE_TEST
$originalTelemetry = $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT
$originalPlatform = $env:Platform
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   # Profile the same solution-mapped test outputs as Test-Desktop.
   $env:Platform = $null
   if(Get-Process -Name Unda22 -ErrorAction SilentlyContinue) { throw 'An existing player would intercept these tests.' }
   $root = (Get-Location).Path
   $run = (New-Item -ItemType Directory -Path "out/change-coverage/$([guid]::NewGuid().ToString('N'))").FullName
   $tree = git rev-parse --verify "$Revision^{tree}"
   Assert-UndaRevision -Tree $tree
   $diff = @(git -c core.quotePath=false diff --no-ext-diff --no-renames --no-color '--output-indicator-new=>' -U0 $Base $tree -- src)
   $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = '1'
   $instance = (Select-String '^CMAKE_GENERATOR_INSTANCE:INTERNAL=' out/windows-x64/CMakeCache.txt).Line.Split('=', 2)[1]
   $collector = Join-Path $instance 'Common7/IDE/Extensions/Microsoft/CodeCoverage.Console/Microsoft.CodeCoverage.Console.exe'
   & $collector collect -f cobertura -o "$run/native.xml" ctest --preset windows-x64 -C Debug -R '^(cli|engine|playback)'
   Assert-UndaNativeCoverage -Report "$run/native.xml"
   Invoke-UndaMeasuredSuite -Name core -Project Core.Tests -Filter 'FullyQualifiedName~Unda22.Core.Tests' -Minimum $required.Core
   Invoke-UndaMeasuredSuite -Name graphics -Project Graphics.Tests -Filter 'Category!=Hardware' -Minimum $required.Warp
   $env:K22_UITEST_EXE = (Get-Item 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.exe').FullName
   $env:UNDA22_PROMPT_HOST = (Get-Item 'tests/Unda22.PromptHost/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.PromptHost.exe').FullName
   $env:UNDA22_POINTER_TEST = '0'
   $env:UNDA22_LIVE_TEST = '1'
   Invoke-UndaMeasuredSuite -Name desktop -Project UiTests -Filter (Get-UndaDesktopFilter -Hardware) -Minimum $required.DesktopHardware

   Assert-UndaRevision -Tree $tree
   $result = Measure-UndaChangeCoverage -Root $root -Diff $diff -Reports "$run/native.xml", "$run/core.xml", "$run/graphics.xml", "$run/desktop.xml"
   $evidence = [ordered]@{ base = $Base; tree = $tree; source = 'src C#, C and C++'; coverage = $result }
   $evidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$run/changes.json"
   Write-Output "Measured $($result.Covered)/$($result.Measured) changed executable lines. See $run/changes.json"
   Assert-UndaChangeCoverage -Result $result
}
finally
{
   $env:UNDA22_PROMPT_HOST = $originalHost
   $env:K22_UITEST_EXE = $originalPlayer
   $env:UNDA22_LIVE_TEST = $originalLive
   $env:UNDA22_POINTER_TEST = $originalPointer
   $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = $originalTelemetry
   $env:Platform = $originalPlatform
   Pop-Location
}
