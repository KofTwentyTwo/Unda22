# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Validate local release inventories against the pinned CycloneDX 1.6 JSON schema.
.DESCRIPTION
Fetch only the public schema files on a cold packaging cache. Resolve references
locally with PowerShell's JSON Schema library. No release data leaves the machine.
.EXAMPLE
./tools/Assert-InventorySchema.ps1 -Path (Get-ChildItem "$run/evidence/*.cdx.json").FullName
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string[]]$Path)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$revision = '0bd48c88d1b1877c7a3536252e06893850763190'
$directory = Join-Path $PSScriptRoot "../out/tools/cyclonedx/$revision"
$null = New-Item -ItemType Directory -Path $directory -Force
$hashes = @{
   'bom-1.6.schema.json'  = '18F57F7482593BAD9F21B4FEED09084640CBEFF419D62AD5090C5CECCCA5B37D'
   'jsf-0.82.schema.json' = '8BAE002C25E723DB7EE1F26AFDE680AE1A2B1A8F6B4B4B0FD65DC3BECB090AAE'
   'spdx.schema.json'     = 'B4DAA44A5AEC1E44E92769AF0192A2FEA8E664A680DF85443CC2266C1F70D348'
}
$options = [Json.Schema.EvaluationOptions]::new()
foreach($name in $hashes.Keys)
{
   $file = Join-Path $directory $name
   if(!(Test-Path -LiteralPath $file))
   {
      $url = "https://raw.githubusercontent.com/CycloneDX/specification/$revision/schema/$name"
      Invoke-WebRequest -Uri $url -OutFile $file -TimeoutSec 60
   }
   $bytes = [IO.File]::ReadAllBytes($file)
   if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne $hashes[$name])
   {
      throw "CycloneDX schema checksum mismatch for $name."
   }
   $definition = [Json.Schema.JsonSchema]::FromText([Text.Encoding]::UTF8.GetString($bytes))
   if($name -ceq 'bom-1.6.schema.json') { $schema = $definition }
   else { $options.SchemaRegistry.Register($definition) }
}

foreach($inventory in $Path)
{
   $json = [Text.Json.Nodes.JsonNode]::Parse((Get-Content -LiteralPath $inventory -Raw))
   if(!$schema.Evaluate($json, $options).IsValid)
   {
      throw "Invalid CycloneDX 1.6 inventory in $(Split-Path -Leaf $inventory)."
   }
}
