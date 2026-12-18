# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Check a fresh signed Setup installation or its first AppKit update before relaunch.
.DESCRIPTION
Supply independently verified release directories containing SHA256SUMS and files.
This check reads the per-user registration, shortcuts, player and package cache.
It never starts the player, installs a package or writes to the registry.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [IO.DirectoryInfo]$InstalledDirectory,
   [Parameter(Mandatory)] [IO.DirectoryInfo]$ReleaseRoot,
   [IO.DirectoryInfo]$UpdatedReleaseRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1" -Scope Local
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Scope Local

$installed = Get-UndaInstalledRelease -Root $ReleaseRoot.FullName -Installer Setup
if($UpdatedReleaseRoot)
{
   $options = @{
      Root                = $UpdatedReleaseRoot.FullName
      Installer           = 'Setup'
      InstalledVersion    = $installed.Record.release.Version
      HelperHash          = $installed.Entries['Update.exe']
      PreviousPackageHash = $installed.PackageHash
   }
   $installed = Get-UndaInstalledRelease @options
}

$record = $installed.Record
$release = Get-UndaRelease "v$($record.release.Version)"
$root = $InstalledDirectory.FullName
$current = Join-Path $root 'current'
$player = Join-Path $current 'Unda22.exe'
$remove = '"{0}" --uninstall' -f (Join-Path $root 'Update.exe')
$base = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
if(Test-Path -LiteralPath "$base\MSI:$($release.Id)") { throw 'Duplicate MSI registration for the Setup channel.' }
$entry = Get-ItemProperty -LiteralPath "$base\$($release.Id)"
if($entry.DisplayName -cne $release.Title -or $entry.DisplayVersion -cne $installed.DisplayVersion -or
   $entry.Publisher -cne 'KofTwentyTwo' -or $entry.InstallLocation -ine $root -or $entry.DisplayIcon -ine $player -or
   $entry.UninstallString -ine $remove -or $entry.QuietUninstallString -ine "$remove --silent")
{
   throw 'Incorrect installed Setup registration.'
}

Assert-UndaShortcutTarget -Title $release.Title -Target $player
Assert-UndaInstalledPayload -Directory $InstalledDirectory -Entries $installed.Entries -AllowLock
$stamp = Assert-UndaVersion -PublishDirectory $current -Version $release.Version -Revision $record.revision -PublishDate $record.publishDate -PassThru
Write-Output "Verified $($release.Title) $($stamp.Identity) published $($stamp.PublishDate), both shortcuts and $($installed.Entries.Count) files."
