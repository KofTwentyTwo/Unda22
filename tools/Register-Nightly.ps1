# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Register the Unda22 protected nightly tag trigger on the maintainer's Windows host.
.DESCRIPTION
Runs at 03:22 local time or after a missed start. Uses the signed-in user at
limited privilege. Copy only the reviewed scripts and public key into a
versioned folder. Save no password, token or private key in the task.
.EXAMPLE
pwsh -NoProfile -File tools/Register-Nightly.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$name = 'Unda22 nightly release'
$homeDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KofTwentyTwo/ReleaseTools/Unda22'
$files = @('Invoke-Nightly.ps1', 'Delivery.psm1', 'GiteaRelease.psm1', 'ReleaseAttestation.psm1', 'forge-signers')
$hashes = foreach($file in $files) { (Get-FileHash -LiteralPath "$PSScriptRoot/$file").Hash }
$identifier = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes(($hashes -join ''))))
$directory = Join-Path $homeDir $identifier
$player = Join-Path $directory 'Invoke-Nightly.ps1'
$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$existing = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction SilentlyContinue
if($existing)
{
   if($existing.Description -cne 'Create signed Unda22 nightly tags for Gitea Actions.' -or $existing.Actions.Count -ne 1)
   {
      throw 'An unrelated task already uses this name.'
   }
   # A player update may already have removed the legacy directory. Match the registration without resolving it.
   $legacy = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Unda22/Nightly'
   $old = $existing.Actions[0]
   $roots = @($homeDir, $legacy) | ForEach-Object { [regex]::Escape($_) }
   if($old.WorkingDirectory -notmatch "^($($roots -join '|'))\\[0-9A-F]{64}$" -or
      $old.Arguments -cne "-WindowStyle Hidden -NoProfile -NonInteractive -File `"$($old.WorkingDirectory)\Invoke-Nightly.ps1`"")
   {
      throw 'An unrelated task already uses this name.'
   }
}
if(!$PSCmdlet.ShouldProcess("$name for $account", 'Register the daily release trigger')) { return }
if(!(Test-Path -LiteralPath $directory))
{
   $null = New-Item -ItemType Directory -Path $directory
   foreach($file in $files) { Copy-Item -LiteralPath "$PSScriptRoot/$file" -Destination $directory }
}
foreach($file in $files)
{
   if((Get-FileHash -LiteralPath "$directory/$file").Hash -cne (Get-FileHash -LiteralPath "$PSScriptRoot/$file").Hash)
   {
      throw "The installed $file has changed."
   }
}
$action = New-ScheduledTaskAction -Execute "$PSHOME/pwsh.exe" -WorkingDirectory $directory `
   -Argument "-WindowStyle Hidden -NoProfile -NonInteractive -File `"$player`""
$trigger = New-ScheduledTaskTrigger -Daily -At '03:22'
$principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 10) `
   -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 30) -RunOnlyIfNetworkAvailable
Register-ScheduledTask -TaskName $name -TaskPath '\' -Description 'Create signed Unda22 nightly tags for Gitea Actions.' `
   -Action $action -Principal $principal -Trigger $trigger -Settings $settings -Force
