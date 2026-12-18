# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'



<#
.SYNOPSIS
Read the operator's setting from the Windows image, never from a job input or a process variable.
#>
function Get-ExchangeShare
{
   [CmdletBinding()]
   [OutputType([string])]
   param()

   return [Environment]::GetEnvironmentVariable('UNDA22_TRANSFER_SHARE', [EnvironmentVariableTarget]::Machine)
}



<#
.SYNOPSIS
Read the Hardened UNC Paths rule for the exact share without opening a connection.
#>
function Get-ExchangePolicy
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Share)

   $key = 'HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\NetworkProvider\HardenedPaths'
   return [Microsoft.Win32.Registry]::GetValue($key, $Share, $null)
}



<#
.SYNOPSIS
Check the exact UNC policy locally, before Windows contacts the file server.
#>
function Assert-ExchangeShare
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Share)

   # One direct share, no mapped drives, device paths, WebDAV, credentials or subpaths.
   $label = '[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?'
   if($Share -notmatch ('\A\\\\(?:' + $label + '\.)+[a-z]{2,63}\\[a-z0-9_-]{1,79}\$?\z') -or
      $Share -match '\\(?:[a-z]|admin|ipc|print)\$\z')
   {
      throw 'Expected a dedicated UNC share for the release exchange.'
   }
   $policy = Get-ExchangePolicy -Share $Share
   if($policy -isnot [string]) { throw 'Missing Windows policy for the release exchange.' }
   $rules = @($policy -split ',' | ForEach-Object { $_.Trim() })
   if($rules.Count -ne 3 -or 'RequireMutualAuthentication=1' -notin $rules -or
      'RequireIntegrity=1' -notin $rules -or 'RequirePrivacy=1' -notin $rules)
   {
      throw 'Require mutual authentication, integrity and privacy on the exact release share before use.'
   }
}



<#
.SYNOPSIS
Keep the single-runner path only for machines without a configured share.
#>
function Get-ExchangeRoot
{
   [CmdletBinding()]
   [OutputType([string])]
   param([switch]$Create, [switch]$RequireShare)

   $share = Get-ExchangeShare
   if($null -ne $share)
   {
      Assert-ExchangeShare -Share $share
      Write-Verbose 'Using the private Windows release share.'
      return $share
   }
   if($RequireShare) { throw 'Stable releases need private transfer storage for isolated Windows jobs.' }
   Write-Verbose 'Using the single-runner Windows profile.'
   $localData = [Environment]::GetFolderPath('LocalApplicationData')
   if(!$localData) { throw 'Missing Windows profile for the release exchange.' }
   $root = [IO.Path]::Combine($localData, 'KofTwentyTwo', 'Unda22-transfers')
   if($Create) { $null = [IO.Directory]::CreateDirectory($root) }
   return $root
}



<#
.SYNOPSIS
Give each protected workflow attempt one directory. Only the build may create it.
#>
function Get-UndaExchangeDirectory
{
   [CmdletBinding()]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowRun,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowAttempt,
      [switch]$Create,
      [switch]$RequireShare
   )

   $root = Get-ExchangeRoot -Create:$Create -RequireShare:$RequireShare
   $directory = [IO.Path]::Combine($root, "$WorkflowRun-$WorkflowAttempt")
   foreach($path in $root, $directory)
   {
      if($Create -and $path -eq $directory) { $null = New-Item -ItemType Directory -Path $directory }
      $folder = [IO.DirectoryInfo]::new($path)
      if(!$folder.Exists -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint))
      {
         throw 'Expected an ordinary release exchange directory.'
      }
   }
   return $directory
}



<#
.SYNOPSIS
Copy a private ZIP through a new file. Expose its final name only after verifying the independent digest.
#>
function Copy-UndaExchangeArchive
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Source,
      [Parameter(Mandatory)] [string]$Destination,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$Digest
   )

   $file = Get-Item -LiteralPath $Source -Force
   if($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint))
   {
      throw 'Expected an ordinary release archive.'
   }
   $temporary = "$Destination.$([guid]::NewGuid().ToString('N')).partial"
   $reader = [IO.File]::OpenRead($file.FullName)
   try
   {
      # The ZIP reader permits at most 2 GiB of content. Allow space for its catalog and ZIP headers.
      if($reader.Length -lt 1 -or $reader.Length -gt (2GB + 16MB)) { throw 'Invalid release archive length.' }
      $writer = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
      try
      {
         try
         {
            $reader.CopyTo($writer)
            $writer.Position = 0
            if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($writer)) -ne $Digest)
            {
               throw 'Release exchange digest mismatch.'
            }
         }
         finally { $writer.Dispose() }
         [IO.File]::Move($temporary, $Destination)
      }
      catch
      {
         [IO.File]::Delete($temporary)
         throw
      }
   }
   finally { $reader.Dispose() }
}

Export-ModuleMember -Function Get-UndaExchangeDirectory, Copy-UndaExchangeArchive
