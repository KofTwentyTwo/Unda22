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
Import-Module "$PSScriptRoot/WindowsExchange.psm1"
Import-Module "$PSScriptRoot/GiteaRelease.psm1"
Import-Module "$PSScriptRoot/ReleaseAttestation.psm1"
$product = Get-UndaRelease $tag
$null = Get-UndaMsiVersion $product
$origin = Get-UndaPackageOrigin -Gitea -Tag $tag
$runId = $origin.workflowRun
$api = 'https://git.kof22.com/api/v1/repos/KofTwentyTwo/Unda22'
$active = Invoke-RestMethod -Uri "$api/actions/runs/$runId" -Authentication Bearer -Token $token -MaximumRedirection 0
$identity = Get-UndaTransferIdentity -Tag $tag -Origin $origin -Active $active -JobAttempt $env:UNDA22_WORKFLOW_ATTEMPT
$attempt = $identity.WorkflowAttempt
$null = Get-UndaReleasePolicy -Revision $origin.revision -Token $token -Tag $tag
$pin = '4c573dbaceb9c699e9367fd18c866f759cfdd1b5'
$builder = "https://git.kof22.com/KofTwentyTwo/ci-workflows/src/commit/$pin/.gitea/workflows/release-windows.yaml"
$transfer = Get-UndaExchangeDirectory -WorkflowRun $runId -WorkflowAttempt $attempt -Create:($Phase -eq 'Build') `
   -RequireShare:($product.Channel -ceq 'stable') -Verbose
$sharedApplication = Join-Path $transfer 'application.zip'
$sharedDistribution = Join-Path $transfer 'distribution.zip'
$work = (New-Item -ItemType Directory -Path "$PSScriptRoot/../out/release" -Force).FullName
$application = Join-Path $work "$runId-$attempt-application.zip"
$distribution = Join-Path $work "$runId-$attempt-distribution.zip"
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
         $built = & ./tools/New-PackageStage.ps1 @identity -SigningModule $verifier
         $digest = Export-UndaTransfer @identity -Run $built.Run -StageHash $built.StageHash -Archive $application
         Copy-UndaExchangeArchive -Source $application -Destination $sharedApplication -Digest $digest
         Remove-Item -LiteralPath $application
         Write-Output "Staged application SHA-256 $digest."
         Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "application=$digest"
      }
   }
   'Verify'
   {
      Copy-UndaExchangeArchive -Source $sharedApplication -Destination $application -Digest $env:UNDA_APPLICATION
      & "$PSScriptRoot/Invoke-Alpha.ps1" -Action {
         $digest = Test-UndaTransfer @identity -Archive $application -Digest $env:UNDA_APPLICATION -Destination "$work/test"
         Remove-Item -LiteralPath $application
         Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "verified=$digest"
      }
   }
   'Prepare'
   {
      Assert-UndaSigningRun -Token $token -Tag $tag -Revision $origin.revision -WorkflowRun $runId -WorkflowAttempt $attempt
      Copy-UndaExchangeArchive -Source $sharedApplication -Destination $application -Digest $env:UNDA_VERIFIED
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
      $stage = Import-UndaTransfer @identity -Archive $application -Digest $env:UNDA_VERIFIED -Destination "$work/sign"
      Remove-Item -LiteralPath $application
      & "$PSScriptRoot/Invoke-Alpha.ps1" -SdkOnly -Action {
         & ./tools/Invoke-HostedPackage.ps1 -Stage $stage -Tag $tag -SigningModule $verifier `
            -SigningKey $credential -Token $token -Attempt $attempt
      }
      $credential.Dispose()
      $key = & "$PSScriptRoot/Protect-Distribution.ps1" -Run $stage.Run -Origin $origin -Product $product -Builder $builder -Destination $stage.Run
      $digest = Export-UndaTransfer @identity -Run $stage.Run -Distribution -Archive $distribution
      Copy-UndaExchangeArchive -Source $distribution -Destination $sharedDistribution -Digest $digest
      Remove-Item -LiteralPath $distribution
      Remove-Item -LiteralPath $sharedApplication
      Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value @("distribution=$digest", "fingerprint=$key")
   }
   'Publish'
   {
      Copy-UndaExchangeArchive -Source $sharedDistribution -Destination $distribution -Digest $env:UNDA_DISTRIBUTION
      $stage = Import-UndaTransfer @identity -Archive $distribution -Digest $env:UNDA_DISTRIBUTION -Distribution -Destination "$work/publish"
      Remove-Item -LiteralPath $distribution
      $trust = @{ Builder = $builder; PublicKey = "$($stage.Run)/key.pub"; KeyHash = $env:UNDA_FINGERPRINT }
      Publish-UndaRelease -Run $stage.Run -Ref $env:GITHUB_REF -Revision $origin.revision -WorkflowRun $runId `
         -WorkflowAttempt $attempt -Token $token -Trust $trust -SigningModule $verifier -ExpectedSubject $env:ARTIFACT_SIGNING_SUBJECT
      Remove-Item -LiteralPath $sharedDistribution
   }
}
