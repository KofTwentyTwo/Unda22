#Requires -Version 7.4
# Copyright (c) 2026 James Maes
# SPDX-License-Identifier: MIT
<#
.SYNOPSIS
Verifies the published runtime payload is preserved in Velopack portable and full packages.
.DESCRIPTION
Compares every non-PDB publish file except Velopack's documented default exclusions.
Rejects unexpected or duplicate entries. The signing gate verifies generated launchers.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$PublishDirectory,
   [Parameter(Mandatory)] [string]$PortableArchive,
   [Parameter(Mandatory)] [string]$FullPackage,
   [Parameter(Mandatory)] [string]$Version,
   [ValidateSet('Unda22', 'Unda22.dev', 'Unda22.nightly')] [string]$PackageId = 'Unda22'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = (Get-Item -LiteralPath $PublishDirectory).FullName
$license = Join-Path $source 'LICENSE.txt'
if(!(Test-Path -LiteralPath $license -PathType Leaf) -or (Get-Item -LiteralPath $license).LinkType -or
   (Get-FileHash -LiteralPath $license -Algorithm SHA256).Hash -ne
   (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../LICENSE') -Algorithm SHA256).Hash)
{
   throw 'The published folder must contain the exact repository license.'
}
$brand = Join-Path $PSScriptRoot '../src/Unda22/Assets/Brand'
foreach($name in 'app.ico', 'app-icon.svg')
{
   $asset = Join-Path $source "Assets/Brand/$name"
   if(!(Test-Path -LiteralPath $asset -PathType Leaf) -or (Get-Item -LiteralPath $asset).LinkType -or
      (Get-FileHash -LiteralPath $asset).Hash -cne (Get-FileHash -LiteralPath "$brand/$name").Hash)
   {
      throw "Missing or incorrect published brand asset $name."
   }
}
$files = @(Get-ChildItem -LiteralPath $source -File -Recurse | Where-Object {
      $_.Extension -ne '.pdb' -and $_.FullName -notmatch '[\\/]createdump[^\\/]*|\.vshost\.|\.nupkg$'
   })
if($files.Count -eq 0) { throw 'Publish payload is empty.' }
foreach($file in $files | Where-Object Extension -In '.exe', '.dll')
{
   $stream = [IO.File]::OpenRead($file.FullName)
   try
   {
      $reader = [Reflection.PortableExecutable.PEReader]::new($stream)
      try
      {
         if($null -eq $reader.PEHeaders.PEHeader) { throw 'Missing executable header.' }
      }
      finally { $reader.Dispose() }
   }
   catch { throw "Invalid published PE binary: $($file.Name). $($_.Exception.Message)" }
   finally { $stream.Dispose() }
}
# Check the identity once, then require all three copies to match those exact bytes.
$expectedProduct = @{
   id      = $PackageId
   version = $Version
   channel = $PackageId -ceq 'Unda22' ? 'stable' : $PackageId.Substring(7)
   rid     = 'win-x64'
   mainExe = 'Unda22.exe'
}



<#
.SYNOPSIS
Reject a stale identity even when all XML copies are identical.
#>
function Assert-ProductIdentity
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [IO.Compression.ZipArchiveEntry]$Entry)

   if($Entry.Length -gt 65536) { throw 'Oversized product metadata.' }
   $settings = [Xml.XmlReaderSettings]::new()
   $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
   $settings.MaxCharactersInDocument = 65536
   $settings.CloseInput = $true
   $reader = [Xml.XmlReader]::Create($Entry.Open(), $settings)
   $document = [xml]::new()
   try { $document.Load($reader) }
   catch { throw 'Invalid product metadata XML.' }
   finally { $reader.Dispose() }
   $nodes = $document.SelectNodes("/*[local-name()='package']/*[local-name()='metadata']")
   if($nodes.Count -ne 1) { throw 'Expected exactly one product metadata block.' }
   foreach($field in $expectedProduct.Keys)
   {
      $values = $nodes[0].SelectNodes("./*[local-name()='$field']")
      if($values.Count -ne 1 -or $values[0].InnerText -cne $expectedProduct[$field])
      {
         throw "Unexpected product metadata for $field."
      }
   }
}

$metadataHash = $null
foreach($specification in @(@{ path = $PortableArchive; prefix = 'current/' }, @{ path = $FullPackage; prefix = 'lib/app/' }))
{
   $archive = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $specification.path).FullName)
   try
   {
      $title = $PackageId -ceq 'Unda22.nightly' ? 'Unda22 Nightly' : ($PackageId -ceq 'Unda22.dev' ? 'Unda22 Dev' : 'Unda22')
      $extras = if($specification.prefix -ceq 'current/')
      {
         @('.portable', "$title.exe", 'Update.exe', 'current/sq.version')
      }
      else
      {
         @('[Content_Types].xml', 'setup.ico', "$PackageId.nuspec", '_rels/.rels', 'lib/app/sq.version',
            'lib/app/Squirrel.exe', "lib/app/${title}_ExecutionStub.exe")
      }
      $allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
      foreach($entry in $extras) { $null = $allowed.Add($entry) }
      foreach($file in $files)
      {
         $relative = [IO.Path]::GetRelativePath($source, $file.FullName).Replace('\', '/')
         $null = $allowed.Add($specification.prefix + $relative)
      }
      foreach($file in $files)
      {
         $relative = [IO.Path]::GetRelativePath($source, $file.FullName).Replace('\', '/')
         $entry = $archive.GetEntry($specification.prefix + $relative)
         if($null -eq $entry) { throw "Package omits published file: $relative ($($specification.path))" }
         $stream = $entry.Open()
         try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
         finally { $stream.Dispose() }
         $expected = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
         if($actual -ne $expected) { throw "Package changed published bytes: $relative ($($specification.path))" }
      }
      foreach($entry in $archive.Entries)
      {
         $name = $entry.FullName
         if(!$allowed.Remove($name)) { throw "Unexpected package entry $name." }
         if($name -cnotin $extras) { continue }
         if(!$entry.Length -and $name -cne '.portable') { throw "Empty package entry $name." }
         if($name -ceq 'setup.ico')
         {
            $stream = $entry.Open()
            try { $icon = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if($icon -cne (Get-FileHash -LiteralPath "$brand/app.ico").Hash) { throw 'Unexpected brand asset setup.ico.' }
         }
         if($name -cin 'current/sq.version', 'lib/app/sq.version', "$PackageId.nuspec")
         {
            $stream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if(!$metadataHash) { Assert-ProductIdentity -Entry $entry }
            $metadataHash ??= $hash
            if($hash -cne $metadataHash) { throw "Product metadata differs in $name." }
         }
      }
      if($allowed.Count) { throw "Missing package entry $($allowed -join ', ')." }
   }
   finally { $archive.Dispose() }
}
Write-Output "Verified $($files.Count) published files in both Velopack payloads."
