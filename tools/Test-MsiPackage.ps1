# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Inspect the per-user Windows Installer database without starting an installation.
.DESCRIPTION
Read the MSI tables and its single embedded cabinet. Compare every destination
and every content digest to the independently verified portable distribution.
With InstalledDirectory, also check a quiet installation before its first launch.
For a single AppKit update on Quit, keep the original MSI inputs and supply
UpdatedReleaseRoot with the independently verified target before relaunch.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [IO.FileInfo]$Msi,
   [Parameter(Mandatory)] [IO.FileInfo]$Portable,
   [Parameter(Mandatory)] [psobject]$Release,
   [IO.DirectoryInfo]$InstalledDirectory,
   [IO.DirectoryInfo]$UpdatedReleaseRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Scope Local
if($UpdatedReleaseRoot -and !$InstalledDirectory) { throw 'UpdatedReleaseRoot requires InstalledDirectory.' }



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
   finally
   {
      $null = $view.Close()
      $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
   }
}



<#
.SYNOPSIS
Check the pinned per-channel upgrade family and both interactive and quiet paths.
#>
function Assert-InstallerUpgrade
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Properties)

   $code = $Properties.UpgradeCode
   $version = $Properties.ProductVersion
   $secure = $Properties.SecureCustomProperties.Split(';')
   # WiX migrates earlier versions (1) and only detects newer ones (2).
   # Both bounds are exclusive so the installed product can enter maintenance.
   $rules = @(foreach($row in Read-InstallerTable 'SELECT * FROM `Upgrade`') { $row -join '|' })
   if($rules.Count -ne 2 -or $rules -cnotcontains "$code||$version|1033|1||WIX_UPGRADE_DETECTED" -or
      $rules -cnotcontains "$code|$version||1033|2||WIX_DOWNGRADE_DETECTED" -or
      $secure -cnotcontains 'WIX_UPGRADE_DETECTED' -or $secure -cnotcontains 'WIX_DOWNGRADE_DETECTED')
   {
      throw 'Incorrect MSI upgrade rules.'
   }
   $conditions = @(Read-InstallerTable 'SELECT * FROM `LaunchCondition`')
   if(!$conditions.Where({ $_[0] -ceq 'NOT WIX_DOWNGRADE_DETECTED' }).Count)
   {
      throw 'Missing MSI downgrade protection.'
   }

   foreach($table in 'InstallUISequence', 'InstallExecuteSequence')
   {
      $steps = @('FindRelatedProducts', 'LaunchConditions')
      if($table -ceq 'InstallExecuteSequence') { $steps += 'InstallValidate', 'RemoveExistingProducts', 'InstallInitialize' }
      $query = 'SELECT `Action`, `Condition`, `Sequence` FROM `' + $table + '` ORDER BY `Sequence`'
      $found = @(foreach($row in Read-InstallerTable $query)
         {
            if($row[0] -cin $steps -and !$row[1] -and [int]$row[2] -gt 0) { $row[0] }
         })
      if(($found -join ',') -cne ($steps -join ',')) { throw "Incorrect MSI upgrade sequence in $table." }
   }
}



<#
.SYNOPSIS
Require a quiet install to honor the test directory before Windows resolves destinations.
#>
function Assert-InstallerDestination
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Properties)

   $actions = @(Read-InstallerTable 'SELECT `Action`, `Type`, `Source`, `Target` FROM `CustomAction`')
   $override = $actions.Where({ $_[0] -ceq 'SetINSTALLFOLDER' })
   $default = $actions.Where({ $_[0] -ceq 'SetQuietDefaultInstallFolder' })
   if($Properties.SecureCustomProperties.Split(';') -cnotcontains 'VELOPACK_INSTALLDIR' -or
      $override.Count -ne 1 -or ($override[0] -join '|') -cne 'SetINSTALLFOLDER|51|INSTALLFOLDER|[VELOPACK_INSTALLDIR]' -or
      $default.Count -ne 1 -or ($default[0] -join '|') -cne 'SetQuietDefaultInstallFolder|51|INSTALLFOLDER|[LocalAppDataFolder][ApplicationFolderName]')
   {
      throw 'Incorrect MSI installation directory properties.'
   }
   $sequence = @(Read-InstallerTable 'SELECT `Action`, `Condition`, `Sequence` FROM `InstallExecuteSequence`')
   $set = $sequence.Where({ $_[0] -ceq 'SetINSTALLFOLDER' })
   $fallback = $sequence.Where({ $_[0] -ceq 'SetQuietDefaultInstallFolder' })
   $cost = $sequence.Where({ $_[0] -ceq 'CostFinalize' })
   if($set.Count -ne 1 -or $set[0][1] -cne 'VELOPACK_INSTALLDIR' -or
      $fallback.Count -ne 1 -or $fallback[0][1] -cne 'NOT Installed AND NOT VELOPACK_INSTALLDIR AND UILevel<5' -or
      $cost.Count -ne 1 -or [int]$set[0][2] -le 0 -or [int]$set[0][2] -ge [int]$cost[0][2] -or
      [int]$fallback[0][2] -le 0 -or [int]$fallback[0][2] -ge [int]$cost[0][2])
   {
      throw 'Incorrect MSI quiet destination sequence.'
   }
}



<#
.SYNOPSIS
Reject another identity, install scope, version or missing license.
#>
function Assert-InstallerIdentity
{
   [CmdletBinding()]
   [OutputType([hashtable])]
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
      ProductLanguage       = '1033'
      # Velopack 1.2.161 uses UUIDv5 in the OID namespace with "<packId>:UpgradeCode".
      UpgradeCode           = @{
         dev     = '{24519B28-6524-5C31-91FC-013B7AA1F053}'
         stable  = '{B490E715-B121-5179-8062-79E9A0A725AC}'
         nightly = '{9A34BF27-5A13-5609-8083-D5C1D845A590}'
      }[$Product.Channel]
   }
   foreach($key in $identity.Keys)
   {
      if($properties[$key] -cne $identity[$key]) { throw "Incorrect MSI property $key." }
   }
   if($properties.ProductVersion -cne (Get-UndaMsiVersion $Product)) { throw 'Incorrect MSI property ProductVersion.' }
   Assert-InstallerUpgrade -Properties $properties
   Assert-InstallerDestination -Properties $properties
   $summary = $database.SummaryInformation(0)
   try { $platform = $summary.Property(7) }
   finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($summary) }
   if($platform -cnotlike 'x64;*' -or $properties.ContainsKey('ALLUSERS') -or
      [guid]::Parse($properties.ProductCode) -eq [guid]::Empty)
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
   return $properties
}



<#
.SYNOPSIS
Both shortcuts and Installed apps must use the branded launcher for this channel.
#>
function Assert-InstallerBrand
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [psobject]$Product)

   $launcher = "[INSTALLFOLDER]$($Product.Title).exe"
   $shortcuts = @(Read-InstallerTable 'SELECT `Directory_`, `Name`, `Target`, `Arguments`, `Icon_` FROM `Shortcut`')
   $destinations = @(foreach($item in $shortcuts)
      {
         if($item[1].Split('|')[-1] -ceq $Product.Title -and $item[2] -ceq $launcher -and !$item[3] -and !$item[4]) { $item[0] }
      })
   if($shortcuts.Count -ne 2 -or $destinations -cnotcontains 'DesktopFolder' -or $destinations -cnotcontains 'ProgramMenuFolder')
   {
      throw 'Incorrect MSI shell shortcuts.'
   }
   $key = "Software\Microsoft\Windows\CurrentVersion\Uninstall\MSI:$($Product.Id)"
   $display = @(Read-InstallerTable 'SELECT `Root`, `Key`, `Value` FROM `Registry` WHERE `Name`=''DisplayIcon''')
   if($display.Count -ne 1 -or $display[0][0] -cne '-1' -or $display[0][1] -cne $key -or $display[0][2] -cne $launcher)
   {
      throw 'Incorrect MSI Installed apps icon.'
   }

   $source = Get-Item -LiteralPath "$PSScriptRoot/../src/Unda22/Assets/Brand/app.ico"
   $view = $database.OpenView('SELECT `Data` FROM `Icon` WHERE `Name`=''appicon''')
   $record = $null
   try
   {
      $null = $view.Execute()
      $record = $view.Fetch()
      if(!$record -or $record.DataSize(1) -ne $source.Length) { throw 'Missing or incorrect MSI eclipse icon.' }
      $bytes = [Text.Encoding]::Latin1.GetBytes($record.ReadStream(1, [int]$source.Length, 1))
      if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne (Get-FileHash -LiteralPath $source.FullName).Hash)
      {
         throw 'Missing or incorrect MSI eclipse icon.'
      }
   }
   finally
   {
      if($record) { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) }
      $null = $view.Close()
      $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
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
      finally
      {
         $output.Dispose()
         $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
      }
   }
   finally
   {
      $null = $view.Close()
      $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
   }
}



<#
.SYNOPSIS
Verify the MSI owner separately from the installed player after installation or one update on Quit.
#>
function Assert-InstalledMsi
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [IO.DirectoryInfo]$Directory,
      [Parameter(Mandatory)] [hashtable]$Properties
   )

   $code = $Properties.ProductCode
   $related = @($installer.RelatedProducts($Properties.UpgradeCode))
   if($related.Count -ne 1 -or $related[0] -cne $code -or $installer.ProductState($code) -ne 5 -or
      $installer.ProductInfo($code, 'VersionString') -cne $Properties.ProductVersion)
   {
      throw 'Expected only this MSI version in the installed upgrade family.'
   }
   $title = $Properties.ProductName
   $launcher = Join-Path $Directory.FullName "$title.exe"
   $payload = $expected
   $version = $Properties.RustAppVersion
   if($UpdatedReleaseRoot)
   {
      $update = Get-UndaMsiUpdate -Root $UpdatedReleaseRoot.FullName -InstalledVersion $version -HelperHash $expected['Update.exe']
      $payload = $update.Entries
      $version = $update.DisplayVersion
   }

   $base = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
   $id = $Properties.ApplicationFolderName
   if(Test-Path -LiteralPath "$base\$id") { throw 'Duplicate Setup registration for the MSI channel.' }
   $entry = Get-ItemProperty -LiteralPath "$base\MSI:$id"
   if($entry.DisplayName -cne $title -or $entry.DisplayVersion -cne $version -or
      $entry.DisplayIcon -ine $launcher -or $entry.UninstallString -ine "msiexec.exe /x $code")
   {
      throw 'Incorrect installed MSI registration.'
   }

   $shell = New-Object -ComObject WScript.Shell
   try
   {
      foreach($location in 'DesktopDirectory', 'Programs')
      {
         $link = Join-Path ([Environment]::GetFolderPath($location)) "$title.lnk"
         if(!(Test-Path -LiteralPath $link -PathType Leaf)) { throw 'Missing installed MSI shortcut.' }
         $shortcut = $shell.CreateShortcut($link)
         try
         {
            if($shortcut.TargetPath -ine $launcher -or $shortcut.Arguments) { throw 'Incorrect installed MSI shortcut.' }
         }
         finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut) }
      }
   }
   finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }

   if(!$Directory.Exists -or $Directory.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Invalid MSI install root.' }
   $count = 0
   foreach($item in Get-ChildItem -LiteralPath $Directory.FullName -Force -Recurse)
   {
      if($item.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected installed MSI link.' }
      if($item.PSIsContainer) { continue }
      $name = [IO.Path]::GetRelativePath($Directory.FullName, $item.FullName).Replace('\', '/')
      if($UpdatedReleaseRoot -and $name -ceq 'packages/.velopack_lock' -and $item.Length -eq 0) { continue }
      if(!$payload.ContainsKey($name) -or (Get-FileHash -LiteralPath $item.FullName).Hash -cne $payload[$name])
      {
         throw "Unexpected or changed installed MSI file $name."
      }
      $count++
   }
   if($count -ne $payload.Count) { throw 'Incomplete installed MSI payload.' }
   if($UpdatedReleaseRoot)
   {
      Import-Module "$PSScriptRoot/Delivery.psm1" -Scope Local
      $record = $update.Record
      $stamp = Assert-UndaVersion -PublishDirectory "$($Directory.FullName)/current" -Version $record.release.Version `
         -Revision $record.revision -PublishDate $record.publishDate -PassThru
      Write-Output "Verified updated player $($stamp.Identity) published $($stamp.PublishDate) with MSI owner $($Properties.ProductVersion)."
   }
   Write-Output "Verified $title $($entry.DisplayVersion), one registered product, both shortcuts and $count installed files."
}



$expected = Get-UndaMsiEntry -Archive $Portable
$installer = New-Object -ComObject WindowsInstaller.Installer
$temp = [IO.Directory]::CreateTempSubdirectory('unda22-msi-')
try
{
   $cab = Join-Path $temp.FullName 'app.cab'
   $database = $installer.OpenDatabase($Msi.FullName, 0)
   try
   {
      $identity = Assert-InstallerIdentity -Product $Release
      Assert-InstallerBrand -Product $Release
      $map = Get-InstallerFileMap
      Export-InstallerCabinet -Destination $cab
   }
   finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) }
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
   Write-Output "Verified the per-user x64 MSI identity, upgrade rules, license and all $($map.Count) embedded files."
   if($InstalledDirectory) { Assert-InstalledMsi -Directory $InstalledDirectory -Properties $identity }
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
