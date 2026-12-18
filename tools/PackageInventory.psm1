# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'



<#
.SYNOPSIS
Require the locked win-x64 graph restored for the package version, even on a separate packaging host.
#>
function Read-UndaPackageRestore
{
   [CmdletBinding()]
   [OutputType([System.Collections.IDictionary])]
   param([Parameter(Mandatory)] [string]$BuildDirectory, [Parameter(Mandatory)] [string]$Version)

   $path = Join-Path $BuildDirectory 'obj/Unda22/project.assets.json'
   $assets = Get-Content -LiteralPath $path -Raw -ErrorAction Stop | ConvertFrom-Json -AsHashtable
   $restore = $assets.project.restore
   $locked = $restore.restoreLockProperties.restoreLockedMode
   if($restore.projectName -cne 'Unda22' -or $assets.project.version -cne $Version -or
      $locked -isnot [bool] -or !$locked -or !($assets.targets.Keys -clike '*/win-x64'))
   {
      throw 'Expected a locked win-x64 package restore for the requested version of Unda22.'
   }
   foreach($project in 'Unda22.Core', 'Unda22.Graphics')
   {
      $key = "$project/$Version"
      if(!$assets.libraries.Contains($key) -or $assets.libraries[$key].type -cne 'project')
      {
         throw "Missing $key in the package restore."
      }
   }
   return $assets
}



<#
.SYNOPSIS
Match PE components to their resolved package by filename and bytes, including framework files omitted from deps.json.
#>
function Get-UndaNativeOwner
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [string]$PublishDirectory,
      [Parameter(Mandatory)] [object[]]$Components,
      [Parameter(Mandatory)] [Collections.IDictionary]$Assets,
      [Parameter(Mandatory)] [Collections.IDictionary]$Dependencies
   )

   $wanted = @{}
   foreach($item in $Components)
   {
      if($item.type -cne 'application' -or $item.name -cin 'Unda22', 'unda22_engine', 'unda22_player') { continue }
      $locations = @($item.properties.Where({ $_.name -ceq 'syft:location:0:path' }))
      if($locations.Count -ne 1 -or $locations[0].value -notmatch '\A/([^/\\:]+\.(dll|exe))\z')
      {
         throw "Unexpected native inventory location for $($item.name)."
      }
      $leaf = $Matches[1]
      $wanted[$leaf] = (Get-FileHash -LiteralPath (Join-Path $PublishDirectory $leaf)).Hash
   }

   $owners = @{}
   $packages = @{}
   foreach($id in $Assets.libraries.Keys)
   {
      $library = $Assets.libraries[$id]
      if($library.type -eq 'package') { $packages[$id] = $library.files }
   }
   foreach($id in $Dependencies.libraries.Keys)
   {
      if($Dependencies.libraries[$id].type -ne 'runtimepack') { continue }
      $native = $Dependencies.targets[$Dependencies.runtimeTarget.name][$id]['native']
      if(!$native) { continue }
      $packages[$id] = @($native.Keys | ForEach-Object { "runtimes/win-x64/native/$_" })
   }
   foreach($id in $packages.Keys)
   {
      $relative = $id -replace '^runtimepack\.', ''
      foreach($path in $packages[$id])
      {
         if($path -notlike '*/win-x64/*') { continue }
         $leaf = [IO.Path]::GetFileName($path)
         if(!$wanted.ContainsKey($leaf)) { continue }
         foreach($root in $Assets.packageFolders.Keys)
         {
            $file = Join-Path -Path $root -ChildPath $relative -AdditionalChildPath $path
            if(!(Test-Path -LiteralPath $file -PathType Leaf)) { continue }
            if((Get-FileHash -LiteralPath $file).Hash -ceq $wanted[$leaf])
            {
               if($owners.ContainsKey($leaf) -and $owners[$leaf] -cne $id) { throw "Ambiguous native attribution for $leaf." }
               $owners[$leaf] = $id
            }
            break
         }
      }
   }
   foreach($leaf in $wanted.Keys)
   {
      if(!$owners.ContainsKey($leaf)) { throw "No matching locked native binary for $leaf." }
   }
   return $owners
}



<#
.SYNOPSIS
Hash every archive entry, including generated launchers, metadata and zero-byte markers.
#>
function Get-ArchiveDigest
{
   [CmdletBinding()]
   [OutputType([Collections.Generic.Dictionary[string, string]])]
   param([Parameter(Mandatory)] [IO.FileInfo]$File)

   $entries = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
   $archive = [IO.Compression.ZipFile]::OpenRead($File.FullName)
   try
   {
      foreach($entry in $archive.Entries)
      {
         $stream = $entry.Open()
         try { $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
         finally { $stream.Dispose() }
         $entries.Add($entry.FullName, $digest)
      }
   }
   finally { $archive.Dispose() }
   return $entries
}



<#
.SYNOPSIS
Map the portable archive to the application files installed by MSI or Setup.
#>
function Get-UndaInstalledEntry
{
   [CmdletBinding(DefaultParameterSetName = 'Archive')]
   [OutputType([Collections.Generic.Dictionary[string, string]])]
   param(
      [Parameter(Mandatory)] [ValidateSet('Msi', 'Setup')] [string]$Installer,
      [Parameter(Mandatory, ParameterSetName = 'Archive')] [IO.FileInfo]$Archive,
      [Parameter(Mandatory, ParameterSetName = 'Entries')] [Collections.Generic.Dictionary[string, string]]$Entries
   )

   if($Archive) { $Entries = Get-ArchiveDigest $Archive }
   $installed = [Collections.Generic.Dictionary[string, string]]::new($Entries, [StringComparer]::Ordinal)
   if(!$installed.Remove('.portable')) { throw 'Missing portable package marker.' }
   if($Installer -eq 'Msi')
   {
      $installed.Add('.msi-installed', [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]::new(0))))
   }
   return $installed
}



<#
.SYNOPSIS
Describe the four compiled downloads. Setup embeds the exact full archive checked by the installer gate.
#>
function Get-InventorySubject
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param([Parameter(Mandatory)] [IO.FileInfo[]]$Payload)

   $setup, $portable, $full = $Payload[0..2]
   $updateFiles = Get-ArchiveDigest $full
   $embedded = [Collections.Generic.Dictionary[string, string]]::new($updateFiles, [StringComparer]::Ordinal)
   $embedded.Add($full.Name, (Get-FileHash -LiteralPath $full.FullName).Hash)
   @{ kind = 'setup'; file = $setup; prefix = 'lib/app/'; entries = $embedded }
   $entries = Get-ArchiveDigest $portable
   @{ kind = 'portable'; file = $portable; prefix = 'current/'; entries = $entries }
   # The installer verifier checks these entries against the embedded MSI cabinet.
   $installed = Get-UndaInstalledEntry -Installer Msi -Entries $entries
   @{ kind = 'msi'; file = $Payload[4]; prefix = 'current/'; entries = $installed }
   @{ kind = 'full'; file = $full; prefix = 'lib/app/'; entries = $updateFiles }
}



<#
.SYNOPSIS
Preserve Syft references, add missing files and bind each CycloneDX document to its final artifact.
#>
function New-UndaInventory
{
   [CmdletBinding(SupportsShouldProcess)]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [IO.FileInfo[]]$Payload
   )

   if(!$PSCmdlet.ShouldProcess("$Run/evidence", 'Write artifact inventories')) { return }
   $raw = Get-Content -LiteralPath "$Run/runtime.cdx.json" -Raw
   foreach($subject in Get-InventorySubject $Payload)
   {
      $bill = $raw | ConvertFrom-Json -AsHashtable
      $bill.serialNumber = "urn:uuid:$([guid]::NewGuid())"
      $artifact = $bill.metadata.component
      $artifact.type = 'file'
      $artifact.name = $subject.file.Name
      $artifact.hashes = @(@{ alg = 'SHA-256'; content = (Get-FileHash -LiteralPath $subject.file.FullName).Hash })
      $listed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
      foreach($item in $bill.components.Where({ $_.type -ceq 'file' }))
      {
         $item.name = $subject.prefix + $item.name
         # Syft also emits SHA-1. Keep only the digest verified against the delivered bytes.
         $item.hashes = @($item.hashes.Where({ $_.alg -ceq 'SHA-256' }))
         $null = $listed.Add($item.name)
      }
      $missing = foreach($path in $subject.entries.Keys)
      {
         if($listed.Contains($path)) { continue }
         # Two translations may have identical bytes. Use the path as their distinct graph identity.
         [ordered]@{
            type      = 'file'
            'bom-ref' = 'urn:unda22:file:' + [uri]::EscapeDataString($path)
            name      = $path
            hashes    = @(@{ alg = 'SHA-256'; content = $subject.entries[$path] })
         }
      }
      if($missing) { $bill.components += @($missing) }
      $path = Join-Path $Run "evidence/$($Release.Id)-$($Release.Version)-$($subject.kind).cdx.json"
      $bill | ConvertTo-Json -Depth 60 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
   }
}



<#
.SYNOPSIS
Require exactly one digest and verify it against the packaged bytes.
#>
function Assert-InventoryDigest
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [Collections.IDictionary]$Item, [Parameter(Mandatory)] [string]$Expected)

   $digests = $Item.hashes
   if($digests -isnot [array] -or $digests.Count -ne 1 -or $digests[0].alg -cne 'SHA-256' -or
      $digests[0].content -isnot [string] -or
      ![StringComparer]::OrdinalIgnoreCase.Equals($digests[0].content, $Expected))
   {
      throw "Inventory digest mismatch for $($Item.name)."
   }
}



<#
.SYNOPSIS
Cross-check names, identities, package attribution and every file against the actual release.
#>
function Assert-UndaInventory
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [IO.FileInfo[]]$Payload
   )

   $notices = Join-Path $Run 'evidence/THIRD-PARTY-NOTICES.txt'
   $noticeHash = (Get-FileHash -LiteralPath $notices).Hash
   if($noticeHash -cne (Get-FileHash -LiteralPath "$Run/app/THIRD-PARTY-NOTICES.txt").Hash)
   {
      throw 'Release notices differ from the application.'
   }
   $text = Get-Content -LiteralPath $notices -Raw
   $deps = Get-Content -LiteralPath "$Run/app/Unda22.deps.json" -Raw | ConvertFrom-Json -AsHashtable
   $required = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   foreach($name in 'Unda22', 'Unda22.Core', 'Unda22.Graphics', 'unda22_engine', 'unda22_player')
   {
      $null = $required.Add("$name/$($Release.Version)")
   }
   foreach($id in $deps.libraries.Keys)
   {
      $null = $required.Add($id)
      if($deps.libraries[$id].type -in 'package', 'runtimepack' -and !$text.Contains("---- $id ----"))
      {
         throw "Missing release notice for $id."
      }
   }

   $serials = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   foreach($subject in Get-InventorySubject $Payload)
   {
      $path = Join-Path $Run "evidence/$($Release.Id)-$($Release.Version)-$($subject.kind).cdx.json"
      $raw = Get-Content -LiteralPath $path -Raw
      $bill = $raw | ConvertFrom-Json -AsHashtable
      $artifact = $bill.metadata.component
      if($bill.bomFormat -cne 'CycloneDX' -or $bill.specVersion -cne '1.6' -or !$serials.Add($bill.serialNumber) -or
         $artifact.name -cne $subject.file.Name -or $artifact.version -cne $Release.Version -or $artifact.type -cne 'file' -or
         $raw -match '(?i)\b[A-Z]:[\\/]|/Users/|/Git\.Local/')
      {
         throw "Invalid inventory evidence for $($subject.kind)."
      }
      Assert-InventoryDigest $artifact (Get-FileHash -LiteralPath $subject.file.FullName).Hash
      if($subject.entries[$subject.prefix + 'THIRD-PARTY-NOTICES.txt'] -cne $noticeHash)
      {
         throw 'Packaged notices differ from release evidence.'
      }
      $refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
      $null = $refs.Add($artifact['bom-ref'])
      $licensed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
      $expected = [Collections.Generic.HashSet[string]]::new($required, [StringComparer]::Ordinal)
      foreach($component in $bill.components)
      {
         $ref = $component['bom-ref']
         if(!$ref -or !$refs.Add($ref)) { throw 'Missing or repeated inventory reference.' }
         if($component.type -ceq 'file')
         {
            $name = $component.name
            if(!$subject.entries.ContainsKey($name)) { throw "Unexpected or repeated inventory file $name." }
            Assert-InventoryDigest $component $subject.entries[$name]
            $null = $subject.entries.Remove($name)
            continue
         }
         if($component.type -ceq 'application' -and $component.name -cnotin 'Unda22', 'unda22_engine', 'unda22_player')
         {
            $owner = @($component.properties.Where({ $_.name -ceq 'unda22:package' }))
            if($owner.Count -ne 1 -or !$text.Contains("---- $($owner[0].value) ----"))
            {
               throw "Missing native inventory attribution for $($component.name)."
            }
            $null = $expected.Add($owner[0].value)
         }
         $null = $expected.Add("$($component.name)/$($component.version)")
         if($component['licenses'] -is [array])
         {
            foreach($choice in $component.licenses)
            {
               if($choice -isnot [Collections.IDictionary]) { continue }
               $value = $choice['expression']
               if($choice['license'] -is [Collections.IDictionary])
               {
                  $value = $choice.license['id'] ?? $choice.license['name']
               }
               if($value -is [string] -and ![string]::IsNullOrWhiteSpace($value))
               {
                  $null = $licensed.Add("$($component.name)/$($component.version)")
                  break
               }
            }
         }
      }
      if($subject.entries.Count -or !$expected.IsSubsetOf($licensed)) { throw 'Incomplete inventory files or licensed dependencies.' }
      foreach($edge in $bill.dependencies)
      {
         if(!$refs.Contains($edge.ref) -or ($edge['dependsOn'] -and !$refs.IsSupersetOf([string[]]$edge.dependsOn)))
         {
            throw 'Unresolved inventory dependency.'
         }
      }
   }
}

Export-ModuleMember -Function Get-UndaInstalledEntry, Read-UndaPackageRestore, Get-UndaNativeOwner, New-UndaInventory, Assert-UndaInventory
