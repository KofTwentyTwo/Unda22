# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Exercise anonymous update discovery and signed handoff without running an installer.
.DESCRIPTION
Use a verified release folder containing SHA256SUMS, files and the extracted portable player.
By default test the checkout. To test a shipped client, supply the independently approved
Core digest and Windows publisher. Supply PreviousReleaseRoot to take the installed
identity, helper and client from an earlier verified release on the same channel.
The test runs in a private copy of the Windows suite.
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PublishedCoreHash $digest -ExpectedSubject $publisher
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $new -PreviousReleaseRoot $old -PublishedCoreHash $oldDigest -ExpectedSubject $publisher
#>
[CmdletBinding(DefaultParameterSetName = 'Source')]
param(
   [Parameter(Mandatory)] [string]$ReleaseRoot,
   [Parameter(ParameterSetName = 'Published')] [ValidateNotNullOrEmpty()] [string]$PreviousReleaseRoot,
   [Parameter(Mandatory, ParameterSetName = 'Published')] [ValidatePattern('^[0-9a-fA-F]{64}$')] [string]$PublishedCoreHash,
   [Parameter(Mandatory, ParameterSetName = 'Published')] [ValidateNotNullOrEmpty()] [string]$ExpectedSubject,
   [Parameter(ParameterSetName = 'Published')] [switch]$ManualOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Delivery.psm1" -Force
$root = (Get-Item -LiteralPath $ReleaseRoot).FullName
$project = (Get-Item -LiteralPath "$PSScriptRoot/../tests/Unda22.UiTests").FullName
$client = $PSCmdlet.ParameterSetName.ToLowerInvariant()
$originalClient = $env:UNDA22_UPDATE_CLIENT
$originalRelease = $env:UNDA22_VERIFIED_RELEASE
$originalPrevious = $env:UNDA22_PREVIOUS_RELEASE

<#
.SYNOPSIS
Identify the release from its single build record before selecting any executable code.
#>
function Get-PublishedTag
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Directory)

   $records = @(Get-ChildItem -LiteralPath "$Directory/files" -File -Filter '*.build.json')
   if($records.Count -ne 1 -or $records[0].LinkType) { throw 'Expected one release build record.' }
   $record = Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json
   $tag = "v$($record.release.Version)"
   $identity = Get-UndaRelease -Tag $tag
   if($record.release.Channel -cne $identity.Channel -or $record.release.Id -cne $identity.Id)
   {
      throw 'Build record does not match the release channel.'
   }
   return $tag
}



try
{
   $env:UNDA22_PREVIOUS_RELEASE = $null
   if($client -ceq 'published')
   {
      $clientRoot = $root
      if($PreviousReleaseRoot)
      {
         $clientRoot = (Get-Item -LiteralPath $PreviousReleaseRoot).FullName
         if(!(Test-UndaUpgrade -Current (Get-PublishedTag $clientRoot) -Candidate (Get-PublishedTag $root)))
         {
            throw 'Expected an earlier release on the same channel.'
         }
         $env:UNDA22_PREVIOUS_RELEASE = $clientRoot
      }
      $core = Join-Path $clientRoot 'player/current/Unda22.Core.dll'
      if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $PublishedCoreHash)
      {
         throw 'Published update client differs from the trusted digest.'
      }
      $signature = Get-AuthenticodeSignature -LiteralPath $core
      if($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or $signature.SignerCertificate.Subject -cne $ExpectedSubject)
      {
         throw 'Published update client requires the expected Windows publisher and timestamp.'
      }
   }

   dotnet build $project -c Release --no-restore
   $run = (New-Item -ItemType Directory -Path "$PSScriptRoot/../out/public-updates/$([guid]::NewGuid().ToString('N'))").FullName
   $bin = Join-Path $run 'tests'
   Copy-Item -LiteralPath "$project/bin/Release/net10.0-windows10.0.19041.0" -Destination $bin -Recurse
   if($client -ceq 'published')
   {
      Copy-Item -LiteralPath $core -Destination "$bin/Unda22.Core.dll" -Force
      if((Get-FileHash -LiteralPath "$bin/Unda22.Core.dll" -Algorithm SHA256).Hash -ne $PublishedCoreHash)
      {
         throw 'Unexpected client in the private test directory.'
      }
   }

   $env:UNDA22_UPDATE_CLIENT = $client
   $env:UNDA22_VERIFIED_RELEASE = $root
   $cases = @('Unda22.UiTests.PublishedUpdateTests.ManualRestart')
   if(!$ManualOnly) { $cases += 'Unda22.UiTests.PublishedUpdateTests.AutomaticQuit' }
   $filter = ($cases | ForEach-Object { "FullyQualifiedName=$_" }) -join '|'
   dotnet test "$bin/Unda22.UiTests.dll" --filter $filter --logger 'trx;LogFileName=published.trx' --results-directory $run
   $report = Assert-UndaTestRun -Path "$run/published.trx" -Minimum $cases.Count -PassThru
   if(Compare-Object $cases @($report.TestRun.Results.UnitTestResult.testName) -CaseSensitive)
   {
      throw 'Unexpected public update test results.'
   }
   $scope = $ManualOnly ? 'manual restart only' : 'manual restart and automatic installation on Quit'
   Write-Output "Verified $client client for $scope. Intercepted all handoffs. See $run/published.trx."
}
finally
{
   $env:UNDA22_UPDATE_CLIENT = $originalClient
   $env:UNDA22_VERIFIED_RELEASE = $originalRelease
   $env:UNDA22_PREVIOUS_RELEASE = $originalPrevious
}
