# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Run the Windows acceptance suite locally or on an explicitly dispatched trusted runner.
.DESCRIPTION
With no switches this needs neither a screen nor an endpoint. Hardware uses the default
output at zero gain. The desktop tests temporarily open a real window. The candidate
switch adds the reference performance. Combining Hardware and Candidate requires active
44.1 and 48 kHz outputs at both source rates. Use windows-mix for all three outputs.
Packaging produces an unsigned local dev build.
Combining Package and Candidate also checks two independent publishes.
.EXAMPLE
./tools/Test-Windows.ps1 -Desktop -Hardware -Package -Candidate
#>
[CmdletBinding()]
param(
   [switch]$Desktop,
   [switch]$Hardware,
   [switch]$Package,
   [switch]$Pointer,
   [switch]$Candidate,
   [string]$Player
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force

if($Player -and !$Desktop) { throw 'A staged player requires -Desktop.' }
if($Pointer -and !($Desktop -and $Hardware)) { throw 'Pointer tests require -Desktop and -Hardware.' }
$previousTelemetry = $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   pwsh -NoProfile -NonInteractive -File ./tools/Test-Script.ps1

   cmake --workflow --preset windows-x64
   ctest --preset windows-study
   cmake --build --preset windows-x64 --config Debug
   $instance = (Select-String '^CMAKE_GENERATOR_INSTANCE:INTERNAL=' out/windows-x64/CMakeCache.txt).Line.Split('=', 2)[1]
   $coverage = Join-Path $instance 'Common7/IDE/Extensions/Microsoft/CodeCoverage.Console/Microsoft.CodeCoverage.Console.exe'
   $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = '1'
   $evidence = (New-Item -ItemType Directory -Path "out/acceptance/$([guid]::NewGuid().ToString('N'))").FullName
   $report = Join-Path $evidence 'coverage.xml'
   & $coverage collect -f cobertura -o $report ctest --preset windows-x64 -C Debug -R '^(cli|engine|playback)'
   Assert-UndaNativeCoverage -Report $report
   if($Hardware)
   {
      ctest --preset windows-audio --output-junit "$evidence/endpoint.xml"
      if($Candidate)
      {
         ctest --preset windows-mix -R '^mix\.(44100|48000)\.' --output-junit "$evidence/mix.xml"
         Assert-UndaMix -Report "$evidence/mix.xml" -MixHz 44100, 48000
      }
      ctest --preset windows-continuity --output-junit "$evidence/continuity.xml"
      $options = @{}
      if($env:UNDA22_TEST_MIX_RATE) { $options.MixHz = [int]$env:UNDA22_TEST_MIX_RATE }
      & "$PSScriptRoot/Test-Continuity.ps1" -Report "$evidence/continuity.xml" -Duration 65 @options
   }
   & "$PSScriptRoot/Test-Desktop.ps1" -Format -Desktop:$Desktop -Hardware:$Hardware -Pointer:$Pointer -Player $Player
   if($Candidate)
   {
      ctest --preset windows-candidate --output-junit "$evidence/reference.xml"
   }
   if($Package)
   {
      & "$PSScriptRoot/Test-Package.ps1" -Desktop:$Desktop -Hardware:($Desktop -and $Hardware) -Pointer:$Pointer -Reproducible:$Candidate
   }
}
finally
{
   $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = $previousTelemetry
   Pop-Location
}
