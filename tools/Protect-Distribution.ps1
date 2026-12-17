# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Bind provenance and inventories to the verified files of a single hosted build.
.DESCRIPTION
An ephemeral signing key never leaves this job. Publish the public fingerprint
through the job output separately from the runner's untrusted transfer folder.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Run,
   [Parameter(Mandatory)] [string]$Destination,
   [Parameter(Mandatory)] [hashtable]$Origin,
   [Parameter(Mandatory)] [string]$Builder,
   [Parameter(Mandatory)] [psobject]$Product
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/ReleaseAttestation.psm1"

if(!$Origin.workflowRun -or $env:COSIGN_PASSWORD) { throw 'Expected a fresh hosted signing job.' }
$assets = @(Get-UndaPayload $Product "$Run/artifacts") + @(Get-UndaEvidence $Product "$Run/evidence" $Origin.revision)
$inputs = @{ Assets = $assets; Release = $Product; Revision = $Origin.revision; WorkflowRun = $Origin.workflowRun; Builder = $Builder }
$plan = @(Get-UndaAttestationPlan @inputs)
$directory = (New-Item -ItemType Directory -Path "$Destination/attestations").FullName
$tool = Get-UndaCosign
$temp = [IO.Directory]::CreateTempSubdirectory('unda22-seal-').FullName
try
{
   $env:COSIGN_PASSWORD = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
   $config = Join-Path $temp 'private.json'
   $trust = Join-Path $temp 'trust.json'
   $statement = Join-Path $temp 'statement.json'
   $key = Join-Path $temp 'release'
   $null = & $tool signing-config create --out $config
   $null = & $tool trusted-root create --out $trust
   $null = & $tool generate-key-pair --output-key-prefix $key 2>&1
   foreach($proof in $plan)
   {
      $proof.Content | Set-Content -LiteralPath $statement -NoNewline -Encoding utf8NoBOM
      $path = Join-Path $directory $proof.Name
      $null = & $tool attest-blob --key "$key.key" --signing-config $config --trusted-root $trust --statement $statement --bundle $path 2>&1
   }
   $env:COSIGN_PASSWORD = $null
   $public = Join-Path $Destination 'key.pub'
   $fingerprint = (Get-FileHash -LiteralPath "$key.pub").Hash
   Copy-Item -LiteralPath "$key.pub" -Destination $public
   $null = Get-UndaVerifiedAttestation -Inputs $inputs -Directory $directory -PublicKey $public -KeyHash $fingerprint
   Write-Output $fingerprint
}
finally
{
   $env:COSIGN_PASSWORD = $null
   $directory = Get-Item -LiteralPath $temp
   if(!$directory.LinkType -and $directory.Name -like 'unda22-seal-*' -and
      $directory.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()))
   {
      Remove-Item -LiteralPath $directory.FullName -Force -Recurse
   }
}
