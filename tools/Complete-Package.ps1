# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Pack one verified Windows stage. The default mode traces the hooks without signing.
.DESCRIPTION
A trusted shared signing job must supply the digest verified by the preceding job,
the pinned per-file signer, publisher and a read token. Never pass a credential to
the packager. A failure invalidates the stage. Always restart with fresh inputs.
#>
[CmdletBinding(DefaultParameterSetName = 'Rehearsal', SupportsShouldProcess)]
param(
   [Parameter(Mandatory)] [string]$Run,
   [Parameter(Mandatory)] [string]$Tag,
   [string]$BuildDirectory = "$Run.build",
   [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-fA-F]{64}\z')] [string]$StageHash,
   [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1'),
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [switch]$Gitea,
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [securestring]$Token,
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowAttempt,
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [string]$ExpectedSubject,
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [string]$Signer,
   [Parameter(Mandatory, ParameterSetName = 'Signing')] [ValidatePattern('\A[0-9a-fA-F]{64}\z')] [string]$SignerHash
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Delivery.psm1" -Force
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Force
$release = Get-UndaRelease $Tag
$msiVersion = Get-UndaMsiVersion $release
if(!$Gitea -and $release.Channel -cne 'dev') { throw 'Local packaging requires a prerelease tag.' }
if($env:AZURE_CLIENT_SECRET) { throw 'Keep signing credentials out of the packaging process.' }
$root = (Get-Item -LiteralPath $Run).FullName
if((Get-UndaStageDigest $root) -ne $StageHash) { throw 'The verified application stage changed.' }
$origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
$stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
if($stage.tag -cne $Tag -or $stage.origin.revision -cne $origin.revision -or $stage.origin.dirty -ne $origin.dirty -or
   $stage.origin.build -cne $origin.build -or $stage.origin.workflowRun -ne $origin.workflowRun -or
   ($Gitea -and ($stage.workflowAttempt -isnot [long] -or $stage.workflowAttempt -ne $WorkflowAttempt)))
{
   throw 'The package stage does not match this checkout and workflow.'
}
$publish = Join-Path $root 'app'
$artifacts = Join-Path $root 'artifacts'
$tools = Join-Path $PSScriptRoot '../out/tools'
if(!(dotnet tool list --tool-path $tools | Select-String '^vpk\s+1\.2\.161\s+')) { throw 'Expected Velopack CLI 1.2.161.' }
$SigningModule = Get-UndaSigningModule $SigningModule
$verifier = Import-Module $SigningModule -Scope Local -PassThru
Assert-UndaVersion $publish $release.Version -Revision $origin.revision
Assert-UndaCatalog -Run $root -BeforeSigning
if($Gitea)
{
   Import-Module "$PSScriptRoot/GiteaRelease.psm1"
   Assert-UndaSigningRun -Token $Token -Revision $origin.revision -Tag $Tag -WorkflowRun $origin.workflowRun -WorkflowAttempt $WorkflowAttempt
   $Signer = (Get-Item -LiteralPath $Signer).FullName
}
if(!$PSCmdlet.ShouldProcess($root, ($Gitea ? 'Sign and package' : 'Rehearse packaging'))) { return }
foreach($name in 'hooks', 'packing', 'evidence', 'artifacts')
{
   if(Test-Path -LiteralPath "$root/$name") { throw 'Use a fresh package stage.' }
}
$null = New-Item -ItemType Directory -Path "$root/hooks"
if($Gitea)
{
   # Use the verified manifest, never a list of paths supplied by an arbitrary caller.
   $manifest = Join-Path $root 'preserved.json'
   foreach($entry in (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json) | Where-Object owned)
   {
      if((Get-FileHash -LiteralPath $entry.path).Hash -cne $entry.sha256) { throw 'Owned bytes changed before signing.' }
      Invoke-UndaSigner -File $entry.path -Signer $Signer -SignerHash $SignerHash
   }
   & $verifier {
      param($Path, $Subject)
      $PSNativeCommandUseErrorActionPreference = $false
      Assert-WindowsSigningManifest -ManifestPath $Path -ExpectedSubject $Subject
   } $manifest $ExpectedSubject
}

& "$PSScriptRoot/New-PackageEvidence.ps1" -Run $root -Tag $Tag -BuildDirectory $BuildDirectory -Gitea:$Gitea
Copy-Item -LiteralPath "$root/evidence/THIRD-PARTY-NOTICES.txt" -Destination $publish
$originalTemp = $env:VELOPACK_TEMP
$originalPlan = $env:UNDA22_PACK_PLAN
try
{
   $env:VELOPACK_TEMP = (New-Item -ItemType Directory -Path "$root/packing").FullName
   $plan = @{ root = $root; tag = $Tag; sign = [bool]$Gitea; signer = $Signer; digest = $SignerHash }
   $env:UNDA22_PACK_PLAN = $plan | ConvertTo-Json -Compress
   # The pinned packager quotes {{file}}. Adding quotes splits the dev stub at its first space.
   $template = 'pwsh -NoProfile -NonInteractive -File "' + $PSScriptRoot + '\Invoke-PackageHook.ps1" -FilePath {{file}}'
   $exclude = '(?i)[\\/](?!(?:Squirrel\.exe|.*_ExecutionStub\.exe)$)[^\\/]+$'
   Copy-Item -LiteralPath "$PSScriptRoot/../LICENSE" -Destination "$root/packing/License.md"
   & "$tools/vpk.exe" pack --packId $release.Id --packTitle $release.Title --packAuthors KofTwentyTwo `
      --packVersion $release.Version --channel $release.Channel --runtime win-x64 --packDir $publish --mainExe Unda22.exe `
      --icon "$publish/Assets/Brand/app.ico" --outputDir $artifacts --delta None `
      --msi --msiVersion $msiVersion --instLocation PerUser --instLicense "$root/packing/License.md" --signTemplate $template --signExclude $exclude
}
finally
{
   $env:VELOPACK_TEMP = $originalTemp
   $env:UNDA22_PACK_PLAN = $originalPlan
}

Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local
$payload = @(Get-UndaPayload -Release $release -Directory $artifacts)
New-UndaInventory -Run $root -Release $release -Payload $payload
$evidence = @(Get-UndaEvidence -Release $release -Directory "$root/evidence" -Revision $origin.revision)
& "$PSScriptRoot/Assert-InventorySchema.ps1" -Path $evidence.Where({ $_.Name -clike '*.cdx.json' }).FullName
Write-Output 'Validated all four CycloneDX 1.6 inventories against the pinned schema.'
if($Gitea)
{
   & "$PSScriptRoot/Test-SignedPackage.ps1" -Run $root -Tag $Tag -SigningModule $SigningModule -ExpectedSubject $ExpectedSubject
}
else
{
   $setup, $portable, $full, $feed, $msi = $payload
   Assert-UndaHelperDigest -Run $root -Release $release -Installer $setup.FullName -Portable $portable.FullName -Full $full.FullName -Msi $msi.FullName
   & "$PSScriptRoot/Assert-PackageBytes.ps1" -PublishDirectory $publish -PortableArchive $portable.FullName `
      -FullPackage $full.FullName -PackageId $release.Id -Version $release.Version
   & "$PSScriptRoot/Test-MsiPackage.ps1" -Msi $msi -Portable $portable -Release $release
   Assert-VelopackInstallerPayload -Installer $setup.FullName -FullPackage $full.FullName
   Write-Output "Verified hook receipts for the unsigned $($feed.Name) rehearsal."
}
