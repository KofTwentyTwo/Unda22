# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Check a signed Windows build and the actual bytes distributed through Velopack.
.DESCRIPTION
Supply the expected publisher from trusted configuration. The staging manifest
must have been created before signing. This check cannot sign or publish.
.EXAMPLE
./tools/Test-SignedPackage.ps1 -Run $run -Tag $tag -ExpectedSubject $publisher
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Run,
   [Parameter(Mandatory)] [string]$Tag,
   [Parameter(Mandatory)] [ValidateNotNullOrEmpty()] [string]$ExpectedSubject,
   [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Force
$SigningModule = Get-UndaSigningModule $SigningModule
$verifier = Import-Module $SigningModule -Scope Local -Force -PassThru

$release = Get-UndaRelease $Tag
$root = (Get-Item -LiteralPath $Run).FullName
$manifest = Join-Path $root 'preserved.json'
$artifacts = Join-Path $root 'artifacts'
Assert-UndaVersion "$root/app" $release.Version
Assert-UndaCatalog $root
Assert-UndaPayloadSignature -Directory "$root/app" -SignTool (Get-WindowsSignTool)
# The module owns its own native-command preferences. Let its explicit SignTool
# exit check identify the rejected file even when a strict parent invokes this script.
& $verifier {
   param($Path, $Subject)
   $PSNativeCommandUseErrorActionPreference = $false
   Assert-WindowsSigningManifest -ManifestPath $Path -ExpectedSubject $Subject
} $manifest $ExpectedSubject

$setup, $portable, $full, $feed, $msi = Get-UndaPayload -Release $release -Directory $artifacts
Assert-WindowsSignature -Files @($setup.FullName, $msi.FullName) -ExpectedSubject $ExpectedSubject
& "$PSScriptRoot/Test-MsiPackage.ps1" -Msi $msi -Portable $portable -Release $release
Assert-VelopackInstallerPayload -Installer $setup.FullName -FullPackage $full.FullName
& "$PSScriptRoot/Assert-PackageBytes.ps1" -PublishDirectory "$root/app" -PortableArchive $portable.FullName `
   -FullPackage $full.FullName -PackageId $release.Id -Version $release.Version
Assert-UndaHelperDigest -Run $root -Release $release -Installer $setup.FullName -Portable $portable.FullName -Full $full.FullName -Msi $msi.FullName
Assert-WindowsDistribution -Directory $artifacts -ManifestPath $manifest -ExpectedSubject $ExpectedSubject

# The development launcher has a branded name distinct from the main executable.
$archive = [IO.Compression.ZipFile]::OpenRead($portable.FullName)
try
{
   $entry = $archive.GetEntry("$($release.Title).exe")
   $copy = Join-Path ([IO.Path]::GetTempPath()) "unda22-launcher-$([guid]::NewGuid().ToString('N')).exe"
   [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $copy, $false)
   try
   {
      Assert-WindowsSignature -Files @($copy) -ExpectedSubject $ExpectedSubject
      Assert-UndaShellIcon -File $setup.FullName, $copy, "$root/app/Unda22.exe"
   }
   finally { Remove-Item -LiteralPath $copy -Force }
}
finally { $archive.Dispose() }
Write-Output "Verified the publisher, timestamps and package bytes for $Tag and $($feed.Name)."
