# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Ask the signing job to sign one allowed application or installer file.
.DESCRIPTION
The packaging process receives only a local pipe address. The server checks the
target against its own copy of the inventory and rejects repeat requests.
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string]$FilePath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if($env:UNDA_PIPE -cnotmatch '^unda22-[a-f0-9]{32}$') { throw 'Missing signature broker.' }
$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', $env:UNDA_PIPE, 'InOut', 'CurrentUserOnly')
try
{
   $pipe.Connect(30000)
   $writer = [IO.BinaryWriter]::new($pipe)
   $writer.Write([IO.Path]::GetFullPath($FilePath))
   $writer.Flush()
   if(![IO.BinaryReader]::new($pipe).ReadBoolean()) { throw 'Signature request rejected.' }
}
finally
{
   $pipe.Dispose()
}
