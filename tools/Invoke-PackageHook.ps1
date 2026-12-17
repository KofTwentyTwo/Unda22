# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Handle one Velopack-generated file. Local dev rehearsals record only the unsigned bytes.
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string]$FilePath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/WindowsPackage.psm1"
$plan = $env:UNDA22_PACK_PLAN | ConvertFrom-Json
$release = Get-UndaRelease $plan.tag
$kind = Get-UndaHelper -Run $plan.root -Release $release -File $FilePath
$receipt = Join-Path $plan.root "hooks/$kind.sha256"
$stream = [IO.File]::Open($receipt, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try
{
   if($plan.sign)
   {
      Invoke-UndaSigner -File $FilePath -Signer $plan.signer -SignerHash $plan.digest
   }
   elseif($release.Channel -cne 'dev')
   {
      throw 'Only a development package may rehearse the signing hook.'
   }
   $stream.Write([Text.Encoding]::ASCII.GetBytes((Get-FileHash -LiteralPath $FilePath).Hash))
}
finally { $stream.Dispose() }
