# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Exercise muted playback and graphics on a private copy of the last hardware test build.
.DESCRIPTION
Run Test-Desktop.ps1 -Hardware first. The default rehearsal runs one minute.
The long run requires an explicit duration. Keep the endpoint and GPU available.
.EXAMPLE
./tools/Invoke-Workday.ps1 -Seconds 28800
#>
[CmdletBinding()]
param(
   [ValidateSet(60, 120, 28800)] [int]$Seconds = 60,
   [ValidateSet(48000, 96000)] [int]$SourceHz = 96000
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'tests/Unda22.Graphics.Tests/bin/Release/net10.0-windows'
$run = (New-Item -ItemType Directory -Path "$root/out/workday/$([guid]::NewGuid().ToString('N'))").FullName
$bin = Join-Path $run 'bin'
Copy-Item -LiteralPath $build -Destination $bin -Recurse
$originalCapture = $env:UNDA22_CAPTURE_DIR
$originalSeconds = $env:UNDA22_WORKDAY_SECONDS
$originalSource = $env:UNDA22_WORKDAY_SOURCE_HZ
try
{
   $env:UNDA22_CAPTURE_DIR = $run
   $env:UNDA22_WORKDAY_SECONDS = [string]$Seconds
   $env:UNDA22_WORKDAY_SOURCE_HZ = [string]$SourceHz
   $details = [ordered]@{
      seconds  = $Seconds
      sourceHz = $SourceHz
      start    = [datetime]::UtcNow.ToString('o')
      seed     = 22
      hashes   = [ordered]@{}
   }
   foreach($file in 'Unda22.Graphics.Tests.dll', 'Unda22.Graphics.dll', 'Unda22.Core.dll', 'unda22_engine.dll', 'unda22_player.dll')
   {
      $details.hashes[$file] = (Get-FileHash -LiteralPath "$bin/$file").Hash
   }
   $details | ConvertTo-Json | Set-Content -LiteralPath "$run/start.json"
   Write-Output "Workday evidence in $run"
   dotnet test "$bin/Unda22.Graphics.Tests.dll" --filter 'FullyQualifiedName~WorkdayTests.PlaysThroughSceneChanges' `
      --logger 'trx;LogFileName=gpu.trx' --results-directory $run
   foreach($file in $details.hashes.Keys)
   {
      if((Get-FileHash -LiteralPath "$bin/$file").Hash -cne $details.hashes[$file]) { throw "Changed $file during playback." }
   }
   $result = & "$PSScriptRoot/Test-Workday.ps1" -Report "$run/gpu.trx" -Seconds $Seconds -SourceHz $SourceHz -Binaries $bin -RequireBufferSamples
   $result | ConvertTo-Json | Set-Content -LiteralPath "$run/verified.json"
   $result
}
finally
{
   $env:UNDA22_WORKDAY_SOURCE_HZ = $originalSource
   $env:UNDA22_WORKDAY_SECONDS = $originalSeconds
   $env:UNDA22_CAPTURE_DIR = $originalCapture
}
