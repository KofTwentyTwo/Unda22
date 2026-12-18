# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"



<#
.SYNOPSIS
Read the default Windows shell image at one size without launching the executable.
#>
function Get-UndaIconDigest
{
   [CmdletBinding()]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Path,
      [Parameter(Mandatory)] [int]$Size
   )

   $icon = [Drawing.Icon]::ExtractIcon($Path, 0, $Size)
   if(!$icon) { throw "Missing icon in $Path." }
   try
   {
      if($icon.Width -ne $Size -or $icon.Height -ne $Size) { throw "Incorrect icon size in $Path." }
      $image = $icon.ToBitmap()
      $buffer = [IO.MemoryStream]::new()
      try
      {
         $image.Save($buffer, [Drawing.Imaging.ImageFormat]::Png)
         return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($buffer.ToArray()))
      }
      finally
      {
         $buffer.Dispose()
         $image.Dispose()
      }
   }
   finally { $icon.Dispose() }
}



<#
.SYNOPSIS
Compare Windows-rendered icons using the same decoder for the source ICO and executable resources.
#>
function Assert-UndaShellIcon
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string[]]$File)

   $source = (Get-Item -LiteralPath "$PSScriptRoot/../src/Unda22/Assets/Brand/app.ico").FullName
   foreach($size in 16, 20, 24, 32, 40, 48, 64, 128, 256)
   {
      $expected = Get-UndaIconDigest -Path $source -Size $size
      foreach($path in $File)
      {
         if((Get-UndaIconDigest -Path $path -Size $size) -cne $expected)
         {
            throw "Unexpected $size px shell icon in $path."
         }
      }
   }
}



<#
.SYNOPSIS
Describe a fresh Setup installation or one verified update on Quit, before relaunch.
.DESCRIPTION
Root contains the independently verified target release. Velopack 1.2.161 keeps
the running helper and replaces current and the launcher. Setup keeps its original
full package under a filename without the channel suffix.
#>
function Get-UndaInstalledRelease
{
   [CmdletBinding()]
   [OutputType([pscustomobject])]
   param(
      [Parameter(Mandatory)] [string]$Root,
      [Parameter(Mandatory)] [ValidateSet('Msi', 'Setup')] [string]$Installer,
      [ValidateNotNullOrEmpty()] [string]$InstalledVersion,
      [ValidatePattern('\A[A-F0-9]{64}\z')] [string]$HelperHash,
      [ValidatePattern('\A[A-F0-9]{64}\z')] [string]$PreviousPackageHash
   )

   if(!$InstalledVersion -and ($Installer -eq 'Msi' -or $HelperHash -or $PreviousPackageHash))
   {
      throw 'Only a fresh Setup installation can omit the installed version.'
   }
   if($InstalledVersion -and !$HelperHash) { throw 'An update requires the original helper hash.' }
   if($InstalledVersion -and $Installer -eq 'Setup' -and !$PreviousPackageHash) { throw 'Missing original package hash.' }
   if($Installer -eq 'Msi' -and $PreviousPackageHash) { throw 'Unexpected original package for MSI.' }

   $files = Join-Path $Root 'files'
   $records = @(Get-ChildItem -LiteralPath $files -File -Filter '*.build.json')
   if($records.Count -ne 1 -or $records[0].LinkType) { throw 'Expected one update build record.' }
   $record = Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json
   $tag = "v$($record.release.Version)"
   $release = Get-UndaRelease $tag
   $stem = "$($release.Id)-$($release.Version)"
   if($records[0].Name -cne "$stem.build.json" -or $record.dirty -isnot [bool] -or $record.dirty -or
      $record.release.Id -cne $release.Id -or $record.release.Channel -cne $release.Channel -or
      $record.revision -cnotmatch '\A[a-f0-9]{40}\z' -or $record.publishDate -cnotmatch '\A\d{4}-\d{2}-\d{2}\z')
   {
      throw 'Invalid update build record.'
   }
   if($InstalledVersion -and !(Test-UndaUpgrade -Current "v$InstalledVersion" -Candidate $tag))
   {
      throw 'Expected a newer release on the same channel.'
   }

   Assert-UndaDownload -Directory $files -ChecksumFile "$Root/SHA256SUMS"
   Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local
   $portable = "$files/$($release.Id)-$($release.Channel)-Portable.zip"
   $entries = Get-UndaInstalledEntry -Installer $Installer -Archive $portable
   if(!$entries.ContainsKey('Update.exe')) { throw 'Missing target update helper.' }
   $package = "$stem-$($release.Channel)-full.nupkg"
   $packageHash = (Get-FileHash -LiteralPath "$files/$package").Hash
   if($InstalledVersion)
   {
      $entries['Update.exe'] = $HelperHash
      $entries.Add("packages/$package", $packageHash)
   }
   if($Installer -eq 'Setup')
   {
      $original = $InstalledVersion ? $InstalledVersion : $release.Version
      $entries.Add("packages/$($release.Id)-$original-full.nupkg", ($InstalledVersion ? $PreviousPackageHash : $packageHash))
   }
   [pscustomobject]@{
      Entries        = $entries
      Record         = $record
      DisplayVersion = $release.Version.Split('-')[0]
      PackageHash    = $packageHash
   }
}



<#
.SYNOPSIS
Require both per-user shortcuts to open the expected executable without arguments.
#>
function Assert-UndaShortcutTarget
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Title,
      [Parameter(Mandatory)] [string]$Target
   )

   $shell = New-Object -ComObject WScript.Shell
   try
   {
      foreach($location in 'DesktopDirectory', 'Programs')
      {
         $link = Join-Path ([Environment]::GetFolderPath($location)) "$Title.lnk"
         if(!(Test-Path -LiteralPath $link -PathType Leaf)) { throw 'Missing installed shortcut.' }
         $shortcut = $shell.CreateShortcut($link)
         try
         {
            if($shortcut.TargetPath -ine $Target -or $shortcut.Arguments) { throw 'Incorrect installed shortcut.' }
         }
         finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut) }
      }
   }
   finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) }
}



<#
.SYNOPSIS
Check every installed path and byte. Only an empty updater lock is optional.
#>
function Assert-UndaInstalledPayload
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [IO.DirectoryInfo]$Directory,
      [Parameter(Mandatory)] [Collections.Generic.Dictionary[string, string]]$Entries,
      [switch]$AllowLock
   )

   if(!$Directory.Exists -or $Directory.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Invalid install root.' }
   $count = 0
   foreach($item in Get-ChildItem -LiteralPath $Directory.FullName -Force -Recurse)
   {
      if($item.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected installed link.' }
      if($item.PSIsContainer) { continue }
      $name = [IO.Path]::GetRelativePath($Directory.FullName, $item.FullName).Replace('\', '/')
      if($AllowLock -and $name -ceq 'packages/.velopack_lock' -and $item.Length -eq 0) { continue }
      if(!$Entries.ContainsKey($name) -or (Get-FileHash -LiteralPath $item.FullName).Hash -cne $Entries[$name])
      {
         throw "Unexpected or changed installed file $name."
      }
      $count++
   }
   if($count -ne $Entries.Count) { throw 'Incomplete installed payload.' }
}



<#
.SYNOPSIS
Fingerprint the existing Release player and restore graphs without requiring a prior desktop build.
#>
function Get-UndaDesktopSnapshot
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Root)

   $player = 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64'
   $paths = @(
      foreach($name in 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll',
         'unda22_player.dll', 'unda22_engine.dll', 'Unda22.deps.json', 'Unda22.pri', 'App.xbf', 'MainWindow.xbf', 'BlueHourOverlay.xbf', 'UpdateDialog.xbf')
      {
         "$player/$name"
      }
      foreach($area in 'src', 'tests')
      {
         $directory = Join-Path $Root $area
         if(!(Test-Path -LiteralPath $directory)) { continue }
         foreach($project in Get-ChildItem -LiteralPath $directory -Directory -Filter 'Unda22*')
         {
            "$area/$($project.Name)/obj/project.assets.json"
         }
      }
   )
   foreach($item in ($paths | Sort-Object))
   {
      $path = Join-Path $Root $item
      if(Test-Path -LiteralPath $path -PathType Leaf)
      {
         "$item $((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash)"
      }
   }
}



<#
.SYNOPSIS
Check the shared module digest before loading any of its signing or verification commands.
#>
function Get-UndaSigningModule
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$SigningModule)

   $moduleHash = '0DD06438B3626F9BE019B8F4CC3D9F2A9500E29732FB97528F724595A34CBCD3'
   if((Get-FileHash -LiteralPath $SigningModule -Algorithm SHA256).Hash -cne $moduleHash)
   {
      throw 'Unexpected signing verifier. Use standards f896215ec96854b18883191759259fd9866ee9be.'
   }
   return (Get-Item -LiteralPath $SigningModule).FullName
}



<#
.SYNOPSIS
Read the tag and checkout identity directly at each packaging boundary.
#>
function Get-UndaPackageOrigin
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param([Parameter(Mandatory)] [string]$Tag, [switch]$Gitea)

   $PSNativeCommandUseErrorActionPreference = $true
   $source = Join-Path $PSScriptRoot '..'
   $workflow = if($Gitea)
   {
      @{
         Repository = $env:GITHUB_REPOSITORY
         Server     = $env:GITHUB_SERVER_URL
         RunId      = $env:GITHUB_RUN_ID
         Ref        = $env:GITHUB_REF
         Sha        = $env:GITHUB_SHA
         Event      = $env:GITHUB_EVENT_NAME
      }
   }
   Get-UndaBuildOrigin -Revision (git -C $source rev-parse HEAD) -Tag $Tag `
      -Dirty ([bool](git -C $source status --porcelain)) -Workflow $workflow
}



<#
.SYNOPSIS
Check that the published native files came from the same Release output as the smoke probe.
#>
function Assert-UndaNativeBuild
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$PublishDirectory, [Parameter(Mandatory)] [string]$NativeDirectory)

   foreach($name in 'unda22_engine.dll', 'unda22_player.dll')
   {
      if((Get-FileHash -LiteralPath "$PublishDirectory/$name").Hash -cne (Get-FileHash -LiteralPath "$NativeDirectory/$name").Hash)
      {
         throw "The published $name does not match the native build."
      }
   }
}



<#
.SYNOPSIS
Carry only the verified content and engine versions from the build to the packaging job.
#>
function Get-UndaNativeRecord
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param([Parameter(Mandatory)] [psobject]$Probe)

   if($Probe.passed -isnot [bool] -or !$Probe.passed) { throw 'The native content probe failed.' }
   foreach($value in $Probe.engine, $Probe.content)
   {
      if(($value -isnot [int] -and $value -isnot [long]) -or $value -lt 1 -or $value -gt [int]::MaxValue)
      {
         throw 'Invalid native content probe version.'
      }
   }
   return @{ passed = $true; engine = $Probe.engine; content = $Probe.content }
}



<#
.SYNOPSIS
Bind the entire self-contained application and the original ownership and build records to one digest.
.PARAMETER ApplicationOnly
Compare app files across independent builds. Always use the full digest for transfers and signing.
#>
function Get-UndaStageDigest
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Run, [switch]$ApplicationOnly)

   $root = (Get-Item -LiteralPath $Run).FullName
   $items = @(Get-Item -LiteralPath "$root/app")
   if(!$ApplicationOnly)
   {
      $items += @(Get-Item -LiteralPath "$root/preserved.json", "$root/owned.txt", "$root/stage.json")
   }
   $items += @(Get-ChildItem -LiteralPath "$root/app" -Recurse -Force)
   $rows = [Collections.Generic.List[string]]::new()
   foreach($item in $items)
   {
      if($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked package input.' }
      if($item.PSIsContainer) { continue }
      $name = [IO.Path]::GetRelativePath($root, $item.FullName).Replace('\', '/')
      $rows.Add("$((Get-FileHash -LiteralPath $item.FullName).Hash)  $name")
   }
   $rows.Sort([StringComparer]::Ordinal)
   $bytes = [Text.Encoding]::UTF8.GetBytes(($rows -join "`n") + "`n")
   return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}



<#
.SYNOPSIS
Accept only the exact files generated by Velopack in this run's fresh workspace.
#>
function Get-UndaHelper
{
   [CmdletBinding()]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$File
   )

   $root = (Get-Item -LiteralPath $Run).FullName
   $item = Get-Item -LiteralPath $File
   $name = [IO.Path]::GetRelativePath($root, $item.FullName).Replace('\', '/')
   if($item.PSIsContainer -or $name -cnotmatch '\Apacking/temp\.[0-9]+/(.+)\z')
   {
      throw 'Unexpected Velopack signing target.'
   }
   $relative = $Matches[1]
   while($item.FullName -cne $root)
   {
      if($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked signing target.' }
      $item = $item -is [IO.DirectoryInfo] ? $item.Parent : $item.Directory
   }
   if($relative -ceq 'PreprocessPackDirWin/Squirrel.exe') { return 'updater' }
   if($relative -ceq "PreprocessPackDirWin/$($Release.Title)_ExecutionStub.exe") { return 'launcher' }
   if($relative -ceq "$($Release.Id)-$($Release.Channel).msi") { return 'msi' }
   if($relative -ceq "$($Release.Id)-$($Release.Channel)-Setup.exe") { return 'installer' }
   throw 'Unexpected Velopack signing target.'
}



<#
.SYNOPSIS
Pass one unsigned file to the pinned signer supplied by the trusted shared Windows job.
#>
function Invoke-UndaSigner
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$File,
      [Parameter(Mandatory)] [string]$Signer,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-fA-F]{64}\z')] [string]$SignerHash
   )

   $tool = Get-Item -LiteralPath $Signer
   if($tool.LinkType -or $tool.Extension -cne '.ps1' -or (Get-FileHash -LiteralPath $tool.FullName).Hash -ne $SignerHash)
   {
      throw 'Untrusted shared signer digest.'
   }
   if((Get-AuthenticodeSignature -LiteralPath $File).Status -ne 'NotSigned')
   {
      throw 'Refusing to replace an existing or invalid signature.'
   }
   & "$PSHOME/pwsh.exe" -NoProfile -NonInteractive -File $tool.FullName -FilePath $File
   if($LASTEXITCODE -ne 0 -or (Get-AuthenticodeSignature -LiteralPath $File).Status -ne 'Valid')
   {
      throw 'The shared signer did not produce a valid signature.'
   }
}



<#
.SYNOPSIS
Check both packaged copies of each signed helper and the final installer against the hook results.
#>
function Assert-UndaHelperDigest
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$Installer,
      [Parameter(Mandatory)] [string]$Msi,
      [Parameter(Mandatory)] [string]$Portable,
      [Parameter(Mandatory)] [string]$Full
   )

   $hashes = @{}
   $folder = Join-Path $Run 'hooks'
   if(@(Get-ChildItem -LiteralPath $folder -Force).Count -ne 4) { throw 'Incomplete Velopack signing receipts.' }
   foreach($kind in 'launcher', 'updater', 'installer', 'msi')
   {
      $hash = Get-Content -LiteralPath "$folder/$kind.sha256" -Raw
      if($hash -cnotmatch '\A[0-9A-F]{64}\z') { throw "Invalid signing receipt for $kind." }
      $hashes[$kind] = $hash
   }
   if((Get-FileHash -LiteralPath $Installer).Hash -cne $hashes.installer) { throw 'Installer changed after the signing hook.' }
   if((Get-FileHash -LiteralPath $Msi).Hash -cne $hashes.msi) { throw 'MSI changed after the signing hook.' }
   foreach($path in $Portable, $Full)
   {
      $archive = [IO.Compression.ZipFile]::OpenRead($path)
      try
      {
         $names = if($path -ceq $Portable)
         {
            @{ launcher = "$($Release.Title).exe"; updater = 'Update.exe' }
         }
         else
         {
            @{ launcher = "lib/app/$($Release.Title)_ExecutionStub.exe"; updater = 'lib/app/Squirrel.exe' }
         }
         foreach($kind in $names.Keys)
         {
            $entry = $archive.GetEntry($names[$kind])
            if(!$entry) { throw "Missing packaged $kind." }
            $stream = $entry.Open()
            try { $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if($digest -cne $hashes[$kind]) { throw "Packaged $kind changed after the signing hook." }
         }
      }
      finally { $archive.Dispose() }
   }
}



<#
.SYNOPSIS
Require both launches in order and bind each screen observation to its own build record.
#>
function Assert-UndaPortableIdentity
{
   [CmdletBinding()]
   [OutputType([string[]])]
   param(
      [Parameter(Mandatory)] [xml]$Report,
      [Parameter(Mandatory)] [string]$ReleaseRoot,
      [string]$PreviousReleaseRoot
   )

   $case = $PreviousReleaseRoot ? 'RehearsePrivateApply' : 'MatchesPublishedPlayer'
   $name = "Unda22.UiTests.PublishedUpdateTests.$case"
   $results = $Report.SelectNodes("//*[local-name()='UnitTestResult' and @testName='$name']")
   if($results.Count -ne 1 -or $results[0].outcome -cne 'Passed') { throw "Expected one passing $case result." }
   $log = $results[0].SelectNodes("./*[local-name()='Output']/*[local-name()='StdOut']")
   if($log.Count -ne 1) { throw "Missing $case output." }
   $stages = if($PreviousReleaseRoot) { 'before', 'after' } else { 'cold', 'reopen' }
   $dot = [char]0xB7
   $expected = foreach($stage in $stages)
   {
      $root = $stage -ceq 'before' ? $PreviousReleaseRoot : $ReleaseRoot
      $file = @(Get-ChildItem -LiteralPath "$root/files" -Filter '*.build.json' -File)
      if($file.Count -ne 1 -or $file[0].LinkType) { throw 'Expected one portable build record.' }
      $record = Get-Content -LiteralPath $file[0].FullName -Raw | ConvertFrom-Json
      $channel = $record.release.Channel.ToUpperInvariant()
      $label = "Version $($record.release.Version)  $dot  Build $($record.revision.Substring(0, 9)) | Published $($record.publishDate)"
      "Portable $stage $dot $channel $dot $label $dot Splash and About matched. Both eclipse frames presented."
   }
   $actual = $log[0].InnerText -split '[\r\n]+' -cmatch '^Portable\b'
   if(($actual -join "`n") -cne ($expected -join "`n")) { throw 'Missing or incorrect portable player overlay evidence.' }
   return $actual
}

Export-ModuleMember -Function Get-UndaMsiVersion, Get-UndaInstalledRelease, Assert-UndaShortcutTarget, Assert-UndaInstalledPayload, Get-UndaDesktopSnapshot, Assert-UndaNativeBuild, Get-UndaNativeRecord, Get-UndaSigningModule, Get-UndaPackageOrigin, Get-UndaStageDigest, Get-UndaHelper, Invoke-UndaSigner, Assert-UndaHelperDigest, Assert-UndaShellIcon, Assert-UndaPortableIdentity
