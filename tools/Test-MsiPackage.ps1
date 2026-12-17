# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Inspect the per-user Windows Installer database without starting an installation.
.DESCRIPTION
Read the MSI tables and its single embedded cabinet. Compare every destination
and every content digest to the independently verified portable distribution.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [IO.FileInfo]$Msi,
   [Parameter(Mandatory)] [IO.FileInfo]$Portable,
   [Parameter(Mandatory)] [psobject]$Release
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local



<#
.SYNOPSIS
Read string fields from a single Windows Installer view and close the query.
#>
function Read-InstallerTable
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Query)

   $view = $database.OpenView($Query)
   try
   {
      $null = $view.Execute()
      while($record = $view.Fetch())
      {
         $values = foreach($index in 1..$record.FieldCount()) { [string]$record.StringData($index) }
         Write-Output -NoEnumerate -InputObject $values
      }
   }
   finally { $null = $view.Close() }
}



<#
.SYNOPSIS
Reject another identity, install scope, version or missing license.
#>
function Assert-InstallerIdentity
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [psobject]$Product)

   $properties = @{}
   foreach($row in Read-InstallerTable 'SELECT * FROM `Property`') { $properties.Add($row[0], $row[1]) }
   $identity = @{
      ProductName           = $Product.Title
      Manufacturer          = 'KofTwentyTwo'
      ApplicationFolderName = $Product.Id
      WixAppFolder          = 'WixPerUserFolder'
      WIXUI_INSTALLDIR      = 'INSTALLFOLDER'
      RustMainExeFileName   = 'Unda22.exe'
      RustStubFileName      = "$($Product.Title).exe"
      RustAppVersion        = $Product.Version
      ProductVersion        = ($Product.Version.Split('-')[0] + '.0')
   }
   foreach($key in $identity.Keys)
   {
      if($properties[$key] -cne $identity[$key]) { throw "Incorrect MSI property $key." }
   }
   $summary = $database.SummaryInformation(0)
   if($summary.Property(7) -cnotlike 'x64;*' -or $properties.ContainsKey('ALLUSERS') -or
      [guid]::Parse($properties.ProductCode) -eq [guid]::Empty -or [guid]::Parse($properties.UpgradeCode) -eq [guid]::Empty)
   {
      throw 'Expected a per-user x64 installer.'
   }
   $controls = @(Read-InstallerTable 'SELECT `Dialog_`, `Control`, `Text` FROM `Control`')
   $license = $controls.Where({ $_[0] -ceq 'LicenseAgreementDlg' -and $_[1] -ceq 'LicenseText' })
   if($license.Count -ne 1 -or $license[0][2] -cnotlike '*MIT License*Permission is hereby granted*')
   {
      throw 'Missing MSI license.'
   }
   $media = @(Read-InstallerTable 'SELECT * FROM `Media`')
   if($media.Count -ne 1 -or $media[0][3] -cne '#app.cab' -or $media[0][1] -ne [string]$expected.Count)
   {
      throw 'Expected one complete embedded MSI cabinet.'
   }
}



<#
.SYNOPSIS
Resolve the installed path of every file through the component and directory tables.
#>
function Get-InstallerFileMap
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param()

   $directories = @{}
   foreach($row in Read-InstallerTable 'SELECT * FROM `Directory`') { $directories.Add($row[0], $row) }
   $files = @{}
   $query = 'SELECT `File`.`File`, `File`.`FileName`, `Component`.`Directory_` FROM `File`, `Component` WHERE `File`.`Component_`=`Component`.`Component`'
   $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   foreach($row in Read-InstallerTable $query)
   {
      $id, $name, $folder = $row
      $path = $name.Split('|')[-1]
      for($depth = 0; $folder -cne 'INSTALLFOLDER'; ++$depth)
      {
         if(!$directories.ContainsKey($folder) -or $depth -gt 32) { throw 'Unresolved MSI directory.' }
         $directory = $directories[$folder]
         $path = $directory[2].Split('|')[-1] + '/' + $path
         $folder = $directory[1]
      }
      if($id -cnotmatch '\Afls[A-Za-z0-9_.]+\z' -or !$expected.ContainsKey($path) -or !$paths.Add($path))
      {
         throw "Unexpected or duplicate MSI file $path."
      }
      $files.Add($id, $path)
   }
   if($files.Count -ne $expected.Count) { throw 'Incomplete MSI file table.' }
   return $files
}



<#
.SYNOPSIS
Stream the embedded cabinet to a private temporary file, independent of the system codepage.
#>
function Export-InstallerCabinet
{
   [CmdletBinding(SupportsShouldProcess)]
   param([Parameter(Mandatory)] [string]$Destination)

   if(!$PSCmdlet.ShouldProcess($Destination, 'Read embedded cabinet')) { return }
   $view = $database.OpenView('SELECT `Data` FROM `_Streams` WHERE `Name`=''app.cab''')
   try
   {
      $null = $view.Execute()
      $record = $view.Fetch()
      $output = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew)
      try
      {
         # msiReadStreamBytes returns a string with one byte per character.
         for($remaining = $record.DataSize(1); $remaining -gt 0; $remaining -= $size)
         {
            $size = [Math]::Min([int]$remaining, 1MB)
            $block = [Text.Encoding]::Latin1.GetBytes($record.ReadStream(1, $size, 1))
            if($block.Length -ne $size) { throw 'Truncated embedded MSI cabinet.' }
            $output.Write($block, 0, $size)
         }
      }
      finally { $output.Dispose() }
   }
   finally { $null = $view.Close() }
}



$expected = Get-UndaMsiEntry -Archive $Portable
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = $installer.OpenDatabase($Msi.FullName, 0)
Assert-InstallerIdentity -Product $Release
$map = Get-InstallerFileMap
$temp = [IO.Directory]::CreateTempSubdirectory('unda22-msi-')
try
{
   $cab = Join-Path $temp.FullName 'app.cab'
   Export-InstallerCabinet -Destination $cab
   $expand = Join-Path ([Environment]::SystemDirectory) 'expand.exe'
   # Only extract opaque, unique WiX keys that have already been mapped to known files.
   $listed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
   foreach($line in (& $expand -D $cab))
   {
      if(!$line.StartsWith($cab + ': ', [StringComparison]::OrdinalIgnoreCase)) { continue }
      $id = $line.Substring($cab.Length + 2)
      if(!$map.ContainsKey($id) -or !$listed.Add($id)) { throw 'Unexpected MSI cabinet member.' }
   }
   if($listed.Count -ne $map.Count) { throw 'Incomplete MSI cabinet.' }
   $null = & $expand $cab '-F:*' $temp.FullName
   foreach($id in $map.Keys)
   {
      $digest = (Get-FileHash -LiteralPath (Join-Path $temp.FullName $id)).Hash
      if($digest -cne $expected[$map[$id]]) { throw "MSI payload mismatch for $($map[$id])." }
   }
   Write-Output "Verified the per-user x64 MSI identity, license and all $($map.Count) embedded files."
}
finally
{
   # The private directory is created above. Remove only the listed flat files.
   foreach($file in Get-ChildItem -LiteralPath $temp.FullName -File -Force)
   {
      Remove-Item -LiteralPath $file.FullName -Force
   }
   [IO.Directory]::Delete($temp.FullName)
}
