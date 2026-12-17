# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Exercise Cosign on the unsigned dev package with an ephemeral, local-only identity.
.DESCRIPTION
Use a new rehearsal directory. The signer sees only a disposable password in this
process. Public services are disabled and no private key enters the package tree.
.EXAMPLE
./tools/Test-LocalAttestation.ps1 -Run $run -Tag v1.0.0-alpha.0.1
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string]$Run, [Parameter(Mandatory)] [string]$Tag)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Delivery.psm1" -Scope Local
Import-Module "$PSScriptRoot/ReleaseAttestation.psm1" -Scope Local
$release = Get-UndaRelease $Tag
if($release.Channel -cne 'dev' -or $env:GITEA_ACTIONS -or $env:COSIGN_PASSWORD)
{
   throw 'Disposable signing requires a local dev rehearsal without signing credentials.'
}
$root = (Get-Item -LiteralPath $Run).FullName
$revision = git rev-parse HEAD
$assets = @(Get-UndaPayload $release "$root/artifacts") + @(Get-UndaEvidence $release "$root/evidence" $revision)
$inputs = @{ Assets = $assets; Release = $release; Revision = $revision; WorkflowRun = 0; Builder = 'urn:unda22:local-rehearsal' }
$plan = @(Get-UndaAttestationPlan @inputs)
$directory = (New-Item -ItemType Directory -Path "$root/attestations").FullName
$tool = Get-UndaCosign
$temp = [IO.Directory]::CreateTempSubdirectory('unda22-cosign-').FullName
try
{
   $env:COSIGN_PASSWORD = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
   $config = Join-Path $temp 'private.json'
   $trust = Join-Path $temp 'trust.json'
   $statement = Join-Path $temp 'statement.json'
   $key = Join-Path $temp 'local'
   $wrong = Join-Path $temp 'other'
   # Empty local service configurations disable public log uploads, timestamping and remote trust lookup.
   $null = & $tool signing-config create --out $config
   $null = & $tool trusted-root create --out $trust
   $null = & $tool generate-key-pair --output-key-prefix $key 2>&1
   $null = & $tool generate-key-pair --output-key-prefix $wrong 2>&1
   foreach($proof in $plan)
   {
      $proof.Content | Set-Content -LiteralPath $statement -NoNewline -Encoding utf8NoBOM
      $path = Join-Path $directory $proof.Name
      $null = & $tool attest-blob --key "$key.key" --signing-config $config --trusted-root $trust --statement $statement --bundle $path 2>&1
   }
   $env:COSIGN_PASSWORD = $null
   $public = Join-Path $root 'rehearsal.pub'
   Copy-Item -LiteralPath "$key.pub" -Destination $public
   $check = @{ Inputs = $inputs; Directory = $directory; PublicKey = $public; KeyHash = (Get-FileHash $public).Hash }
   $verified = Get-UndaVerifiedAttestation @check
   # Alter a private copy, preserving all deliverable bytes even when a negative control fails.
   $copy = (New-Item -ItemType Directory -Path "$temp/proofs").FullName
   foreach($file in $verified.Files) { Copy-Item -LiteralPath $file.FullName -Destination $copy }
   $provenance = $plan[0].Name
   foreach($control in 'unrelated key', 'hosted replay', 'damaged signature')
   {
      $trial = $check.Clone()
      $trial.Directory = $copy
      $trial.Inputs = $inputs.Clone()
      $expected = "Invalid Cosign signature for $provenance."
      switch($control)
      {
         'unrelated key'
         {
            $trial.PublicKey = "$wrong.pub"
            $trial.KeyHash = (Get-FileHash "$wrong.pub").Hash
         }
         'hosted replay'
         {
            $trial.Inputs.WorkflowRun = 1
            $trial.Inputs.Builder = "https://git.kof22.com/KofTwentyTwo/ci-workflows/src/commit/$('a' * 40)/.gitea/workflows/fixture.yaml"
            $expected = "Unexpected attestation statement for $provenance."
         }
         'damaged signature'
         {
            $file = Join-Path $copy $provenance
            $bundle = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json -AsHashtable
            $signature = $bundle.dsseEnvelope.signatures[0]
            $bytes = [Convert]::FromBase64String($signature.sig)
            $bytes[-1] = $bytes[-1] -bxor 1
            $signature.sig = [Convert]::ToBase64String($bytes)
            $bundle | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $file
         }
      }
      try
      {
         $null = Get-UndaVerifiedAttestation @trial
         throw "Cosign accepted the $control control."
      }
      catch
      {
         if($_.Exception.Message -cne $expected) { throw }
      }
   }
   $verified.Files
}
finally
{
   $env:COSIGN_PASSWORD = $null
   foreach($name in 'local.key', 'other.key', 'local.pub', 'other.pub', 'statement.json', 'private.json', 'trust.json')
   {
      $path = Join-Path $temp $name
      if(Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
   }
   if(Test-Path -LiteralPath "$temp/proofs")
   {
      foreach($proof in $plan)
      {
         $path = Join-Path "$temp/proofs" $proof.Name
         if(Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
      }
      [IO.Directory]::Delete("$temp/proofs")
   }
   [IO.Directory]::Delete($temp)
}
