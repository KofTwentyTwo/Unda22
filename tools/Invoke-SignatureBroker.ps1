# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Isolate the Azure environment credential from the packager and its hooks.
.DESCRIPTION
Runs inside a private runspace of the protected signing job. Accept only the
original owned bytes and one each of the four known Velopack helper targets.
Each SignTool process alone receives the credential in its private environment.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Name,
   [Parameter(Mandatory)] [string]$Run,
   [Parameter(Mandatory)] [psobject]$Product,
   [Parameter(Mandatory)] [securestring]$SigningKey,
   [Parameter(Mandatory)] [string]$SignTool,
   [Parameter(Mandatory)] [string]$Client,
   [Parameter(Mandatory)] [string]$Metadata,
   [Parameter(Mandatory)] [Threading.CancellationToken]$Cancellation
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/WindowsPackage.psm1"
$owned = @{}
foreach($entry in (Get-Content -LiteralPath "$Run/preserved.json" -Raw | ConvertFrom-Json) | Where-Object owned)
{
   $owned.Add($entry.path, $entry.sha256)
}
$used = [Collections.Generic.HashSet[string]]::new()
while(!$Cancellation.IsCancellationRequested)
{
   $server = [IO.Pipes.NamedPipeServerStream]::new($Name, 'InOut', 1, 'Byte', 'Asynchronous,CurrentUserOnly')
   try
   {
      try { $server.WaitForConnectionAsync($Cancellation).GetAwaiter().GetResult() | Out-Null }
      catch [OperationCanceledException] { break }
      $file = [IO.BinaryReader]::new($server).ReadString()
      if($owned.ContainsKey($file))
      {
         if((Get-FileHash -LiteralPath $file).Hash -cne $owned[$file] -or (Get-Item -LiteralPath $file).LinkType)
         {
            throw 'Application bytes changed.'
         }
         $null = $owned.Remove($file)
      }
      elseif($owned.Count -or !$used.Add((Get-UndaHelper -File $file -Run $Run -Release $Product)))
      {
         throw 'Unexpected helper signing request.'
      }
      if((Get-AuthenticodeSignature -LiteralPath $file).Status -ne 'NotSigned') { throw 'Expected an unsigned file.' }
      $start = [Diagnostics.ProcessStartInfo]::new($SignTool)
      $start.UseShellExecute = $false
      $start.Environment['AZURE_CLIENT_SECRET'] = [Net.NetworkCredential]::new('', $SigningKey).Password
      foreach($arg in 'sign', '/fd', 'SHA256', '/tr', 'http://timestamp.acs.microsoft.com', '/td', 'SHA256',
         '/dlib', $Client, '/dmdf', $Metadata, $file)
      {
         $start.ArgumentList.Add($arg)
      }
      $process = [Diagnostics.Process]::Start($start)
      try
      {
         $start.Environment.Clear()
         if(!$process.WaitForExit(180000))
         {
            $process.Kill($true)
            throw 'Artifact signing timed out.'
         }
         if($process.ExitCode) { throw "SignTool failed with exit code $($process.ExitCode)." }
      }
      finally { $process.Dispose() }
      $server.WriteByte(1)
      $server.Flush()
      $server.WaitForPipeDrain()
   }
   finally { $server.Dispose() }
}
