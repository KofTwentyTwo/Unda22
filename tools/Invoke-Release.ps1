# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Run a single phase of the shared Windows protected-tag workflow.
.DESCRIPTION
Each job has a fresh checkout on the organization's Windows runner. Only archives
and public evidence cross jobs. Trust digests come from Gitea job outputs.
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [ValidateSet('Build', 'Verify', 'Prepare', 'Sign', 'Publish')] [string]$Phase)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$credential = [Net.NetworkCredential]::new('', $env:AZURE_CLIENT_SECRET).SecurePassword
$token = [Net.NetworkCredential]::new('', $env:UNDA_TOKEN).SecurePassword
$env:AZURE_CLIENT_SECRET = $null
$env:UNDA_TOKEN = $null
if(!$token.Length -or !$env:GITHUB_OUTPUT -or $env:GITHUB_REF -cnotmatch '\Arefs/tags/(v[^/]+)\z')
{
   throw 'A protected Gitea tag run is required.'
}
$tag = $Matches[1]
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/WindowsPackage.psm1"
Import-Module "$PSScriptRoot/WindowsTransfer.psm1"
Import-Module "$PSScriptRoot/GiteaRelease.psm1"
Import-Module "$PSScriptRoot/ReleaseAttestation.psm1"
$product = Get-UndaRelease $tag
$null = Get-UndaMsiVersion $product
$origin = Get-UndaPackageOrigin -Gitea -Tag $tag
$runId = $origin.workflowRun
$api = 'https://git.kof22.com/api/v1/repos/KofTwentyTwo/Unda22'
$active = Invoke-RestMethod -Uri "$api/actions/runs/$runId" -Authentication Bearer -Token $token -MaximumRedirection 0
$attempt = [long]$active.run_attempt
if($active.id -ne $runId -or $attempt -lt 1 -or $active.head_sha -cne $origin.revision -or
   $active.event -cne 'push' -or $active.path -cne "release.yaml@refs/tags/$tag" -or $active.status -cne 'in_progress')
{
   throw 'Unexpected workflow or inactive release.'
}
$null = Get-UndaReleasePolicy -Revision $origin.revision -Token $token -Tag $tag
$pin = '8d04c686234ea7181b64c147df37f8ab84e76136'
$builder = "https://git.kof22.com/KofTwentyTwo/ci-workflows/src/commit/$pin/.gitea/workflows/release-windows.yaml"
$base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KofTwentyTwo/Unda22-transfers'
$transfer = Join-Path $base "$runId-$attempt"
if($Phase -eq 'Build') { $null = New-Item -ItemType Directory -Path $transfer }
foreach($folder in $base, $transfer)
{
   if((Get-Item -LiteralPath $folder -Force).LinkType) { throw 'Unexpected linked release directory.' }
}
$application = Join-Path $transfer 'application.zip'
$distribution = Join-Path $transfer 'distribution.zip'
$work = (New-Item -ItemType Directory -Path "$PSScriptRoot/../out/release" -Force).FullName
$verifier = Join-Path $work 'WindowsSigning.psm1'
if($Phase -ne 'Verify')
{
   if($Phase -ne 'Sign')
   {
      $revision = 'f896215ec96854b18883191759259fd9866ee9be'
      Invoke-WebRequest -Uri "https://git.kof22.com/KofTwentyTwo/standards/raw/commit/$revision/tools/WindowsSigning.psm1" `
         -OutFile $verifier -ProgressAction SilentlyContinue
   }
   $null = Get-UndaSigningModule $verifier
}
Write-Output "$Phase $tag at $($origin.revision) in run $runId attempt $attempt."
switch($Phase)
{
   'Build'
   {
      & "$PSScriptRoot/Invoke-Alpha.ps1" -CompileOnly -Action {
         cmake --preset windows-x64
         cmake --build --preset windows-x64
         $built = & ./tools/New-PackageStage.ps1 -Gitea -Tag $tag -SigningModule $verifier
         $digest = Export-UndaTransfer -Run $built.Run -StageHash $built.StageHash -Tag $tag -Gitea -Archive $application
         Write-Output "Staged application SHA-256 $digest."
         Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "application=$digest"
      }
   }
   'Verify'
   {
      & "$PSScriptRoot/Invoke-Alpha.ps1" -Action {
         $digest = Test-UndaTransfer -Archive $application -Digest $env:UNDA_APPLICATION -Gitea -Tag $tag -Destination "$work/test"
         Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "verified=$digest"
      }
   }
   'Prepare'
   {
      Assert-UndaSigningRun -Token $token -Tag $tag -Revision $origin.revision -WorkflowRun $runId -WorkflowAttempt $attempt
      if((Get-FileHash -LiteralPath $application).Hash -cne $env:UNDA_VERIFIED) { throw 'Verified archive changed.' }
      $null = Get-UndaCosign
      $package = 'microsoft.artifactsigning.client'
      Invoke-WebRequest -Uri "https://api.nuget.org/v3-flatcontainer/$package/1.0.151/$package.1.0.151.nupkg" `
         -OutFile "$work/sign.zip" -ProgressAction SilentlyContinue
      if((Get-FileHash -LiteralPath "$work/sign.zip").Hash -cne '35375A4BC4E1102DA729FC3D8D9925F774C3BAAE6B8B7FF6398D948CA9AB0D8A')
      {
         throw 'Microsoft Artifact Signing client checksum mismatch.'
      }
      [IO.Compression.ZipFile]::ExtractToDirectory("$work/sign.zip", "$work/client")
      & "$PSScriptRoot/Invoke-Alpha.ps1" -SdkOnly -Action {
         dotnet tool install vpk --tool-path out/tools --version 1.2.161 --configfile nuget.config
         dotnet restore Unda22.slnx --locked-mode -p:Platform=x64 "-p:Version=$($product.Version)" --artifacts-path "$work/restore"
      }
   }
   'Sign'
   {
      $stage = Import-UndaTransfer -Archive $application -Digest $env:UNDA_VERIFIED -Tag $tag -Gitea -Destination "$work/sign"
      & "$PSScriptRoot/Invoke-Alpha.ps1" -SdkOnly -Action {
         & ./tools/Invoke-HostedPackage.ps1 -Stage $stage -Tag $tag -SigningModule $verifier `
            -SigningKey $credential -Token $token -Attempt $attempt
      }
      $credential.Dispose()
      $digest = Export-UndaTransfer -Run $stage.Run -Tag $tag -Gitea -Distribution -Archive $distribution
      $key = & "$PSScriptRoot/Protect-Distribution.ps1" -Run $stage.Run -Origin $origin -Product $product -Builder $builder -Destination $transfer
      Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value @("distribution=$digest", "fingerprint=$key")
   }
   'Publish'
   {
      $stage = Import-UndaTransfer -Archive $distribution -Digest $env:UNDA_DISTRIBUTION -Distribution `
         -Tag $tag -Gitea -Destination "$work/publish"
      $trust = @{ Builder = $builder; PublicKey = "$transfer/key.pub"; KeyHash = $env:UNDA_FINGERPRINT }
      $proofs = (New-Item -ItemType Directory -Path "$($stage.Run)/attestations").FullName
      foreach($file in Get-ChildItem -LiteralPath "$transfer/attestations" -Force)
      {
         if($file.LinkType -or $file.PSIsContainer -or $file.Length -gt 10MB) { throw 'Unexpected release proof.' }
         Copy-Item -LiteralPath $file.FullName -Destination $proofs
      }
      Publish-UndaRelease -Run $stage.Run -Ref $env:GITHUB_REF -Revision $origin.revision -WorkflowRun $runId `
         -WorkflowAttempt $attempt -Token $token -Trust $trust -SigningModule $verifier -ExpectedSubject $env:ARTIFACT_SIGNING_SUBJECT
      Remove-Item -LiteralPath $application, $distribution
   }
}
