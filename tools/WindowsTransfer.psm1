# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/WindowsPackage.psm1"



<#
.SYNOPSIS
Validate a package against the checkout of the receiving job. Never trust paths from another host.
#>
function Assert-TransferOrigin
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [psobject]$Record,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [hashtable]$Origin
   )

   if($Record.tag -cne $Tag -or $Record.origin.revision -cne $Origin.revision -or
      $Record.origin.build -cne $Origin.build -or $Record.origin.dirty -isnot [bool] -or
      $Record.origin.dirty -ne $Origin.dirty -or $Record.origin.workflowRun -ne $Origin.workflowRun)
   {
      throw 'The package transfer does not match this checkout and workflow.'
   }
}



<#
.SYNOPSIS
Check local ownership and inventory on both sides of the handoff. Publication separately requires signatures.
#>
function Assert-TransferContent
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$Revision,
      [switch]$Distribution
   )

   Assert-UndaVersion -PublishDirectory "$Run/app" -Version $Release.Version -Revision $Revision
   Assert-UndaCatalog -Run $Run -BeforeSigning:(!$Distribution)
   if($Distribution)
   {
      $setup, $portable, $full, $feed, $msi = Get-UndaPayload -Release $Release -Directory "$Run/artifacts"
      $null = Get-UndaEvidence -Release $Release -Directory "$Run/evidence" -Revision $Revision
      Assert-UndaHelperDigest -Run $Run -Release $Release -Installer $setup.FullName -Portable $portable.FullName -Full $full.FullName -Msi $msi.FullName
   }
}



<#
.SYNOPSIS
Allow only ordinary Windows filenames and the exact directories needed by this job.
#>
function Assert-TransferEntry
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Name, [switch]$Distribution)

   if($Name -ceq 'catalog.json') { return }
   if(!$Name.StartsWith('app/', [StringComparison]::Ordinal) -and
      !($Distribution -and $Name -cmatch '\A(?:hooks|evidence|artifacts)/[^/]+\z'))
   {
      throw "Unexpected package transfer entry $Name."
   }
   foreach($part in $Name.Split('/'))
   {
      if($part -cnotmatch '\A[A-Za-z0-9_+-][A-Za-z0-9_+. -]*\z' -or $part -match '[. ]$' -or
         $part -match '^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)')
      {
         throw "Invalid Windows package entry $Name."
      }
   }
}



<#
.SYNOPSIS
Write one private job artifact without transferring absolute paths, scratch files or signing configuration.
.DESCRIPTION
Use StageHash for an application build. Use Distribution only after packaging.
Pass the returned SHA-256 to the next job separately from the ZIP.
#>
function Export-UndaTransfer
{
   [CmdletBinding(DefaultParameterSetName = 'Build')]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory, ParameterSetName = 'Build')] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$StageHash,
      [Parameter(Mandatory, ParameterSetName = 'Packed')] [switch]$Distribution,
      [switch]$Gitea
   )

   $root = (Get-Item -LiteralPath $Run).FullName
   $product = Get-UndaRelease -Tag $Tag
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   if(!$Distribution -and (Get-UndaStageDigest $root) -ne $StageHash) { throw 'The application stage changed.' }
   $stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
   Assert-TransferOrigin -Record $stage -Tag $Tag -Origin $origin
   Assert-TransferContent -Run $root -Release $product -Revision $origin.revision -Distribution:$Distribution
   $catalog = Get-Content -LiteralPath "$root/preserved.json" -Raw | ConvertFrom-Json
   $record = [ordered]@{
      tag          = $Tag
      origin       = $origin
      native       = Get-UndaNativeRecord -Probe $stage.native
      distribution = [bool]$Distribution
      files        = @($catalog | Select-Object relativePath, owned, sha256)
   }
   $folders = @('app')
   if($Distribution) { $folders += 'hooks', 'artifacts', 'evidence' }
   $files = foreach($folder in $folders)
   {
      $base = Get-Item -LiteralPath "$root/$folder"
      if($base.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked transfer folder.' }
      foreach($item in Get-ChildItem -LiteralPath $base.FullName -Recurse -Force)
      {
         if($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked transfer input.' }
         if(!$item.PSIsContainer) { $item }
      }
   }
   $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Archive)
   $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
   try
   {
      $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
      try
      {
         $writer = [IO.StreamWriter]::new($zip.CreateEntry('catalog.json').Open())
         try { $writer.Write(($record | ConvertTo-Json -Depth 5 -Compress)) }
         finally { $writer.Dispose() }
         foreach($item in $files)
         {
            $name = [IO.Path]::GetRelativePath($root, $item.FullName).Replace('\', '/')
            Assert-TransferEntry -Name $name -Distribution:$Distribution
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $item.FullName, $name, [IO.Compression.CompressionLevel]::Fastest)
         }
      }
      finally { $zip.Dispose() }
      if(!$Distribution -and (Get-UndaStageDigest $root) -ne $StageHash) { throw 'The application stage changed during transfer.' }
      $stream.Position = 0
      return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
   }
   finally { $stream.Dispose() }
}



<#
.SYNOPSIS
Rebuild runner-local catalog paths from the extracted inventory. The signing decision stays with the verifier.
#>
function Write-LocalCatalog
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Root, [Parameter(Mandatory)] [psobject]$Record)

   $files = foreach($item in $Record.files)
   {
      $name = $item.relativePath
      Assert-TransferEntry -Name $name
      if($name -cnotmatch '\Aapp/.+\.(?i:dll|exe)\z') { throw 'Invalid binary catalog entry.' }
      [ordered]@{
         path         = [IO.Path]::GetFullPath("$Root/$name")
         relativePath = $name
         owned        = $item.owned
         sha256       = $item.sha256
      }
   }
   $files | ConvertTo-Json -AsArray | Set-Content -LiteralPath "$Root/preserved.json"
   $files | Where-Object { $_.owned } | ForEach-Object { $_.relativePath.Replace('/', '\') } | Set-Content -LiteralPath "$Root/owned.txt"
   [ordered]@{ tag = $Record.tag; origin = $Record.origin; native = Get-UndaNativeRecord -Probe $Record.native } | ConvertTo-Json | Set-Content -LiteralPath "$Root/stage.json"
}



<#
.SYNOPSIS
Restore a private artifact in a new workspace only after verifying its digest on the same open handle.
.DESCRIPTION
The expected digest comes from a trusted job output, never from the downloaded artifact.
Return a local StageHash only for pre-signing packages. Distribution still requires signature verification.
#>
function Import-UndaTransfer
{
   [CmdletBinding()]
   [OutputType([pscustomobject])]
   param(
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$Digest,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Destination,
      [switch]$Distribution,
      [switch]$Gitea
   )

   $product = Get-UndaRelease -Tag $Tag
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   $stream = [IO.File]::OpenRead((Get-Item -LiteralPath $Archive).FullName)
   try
   {
      if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $Digest)
      {
         throw 'Package transfer digest mismatch.'
      }
      $stream.Position = 0
      $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
      try
      {
         $index = $zip.GetEntry('catalog.json')
         if(!$index -or $index.Length -gt 4MB) { throw 'Missing or oversized package catalog.' }
         $reader = [IO.StreamReader]::new($index.Open())
         try { $record = $reader.ReadToEnd() | ConvertFrom-Json }
         finally { $reader.Dispose() }
         if($record.distribution -isnot [bool] -or $record.distribution -ne [bool]$Distribution) { throw 'Incorrect transfer phase.' }
         Assert-TransferOrigin -Record $record -Tag $Tag -Origin $origin
         $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
         $size = 0L
         foreach($entry in $zip.Entries)
         {
            Assert-TransferEntry -Name $entry.FullName -Distribution:$Distribution
            $size += $entry.Length
            if(!$seen.Add($entry.FullName) -or $size -gt 2GB -or $seen.Count -gt 4096)
            {
               throw 'Duplicate or oversized transfer entry.'
            }
         }
         $root = (New-Item -ItemType Directory -Path $Destination -ErrorAction Stop).FullName
         foreach($entry in $zip.Entries)
         {
            if($entry.FullName -ceq 'catalog.json') { continue }
            $path = Join-Path $root $entry.FullName
            $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $false)
         }
      }
      finally { $zip.Dispose() }
   }
   finally { $stream.Dispose() }

   Write-LocalCatalog -Root $root -Record $record
   Assert-TransferContent -Run $root -Release $product -Revision $origin.revision -Distribution:$Distribution
   if($Distribution) { return [pscustomobject]@{ Run = $root } }
   return [pscustomobject]@{ Run = $root; StageHash = Get-UndaStageDigest -Run $root }
}



<#
.SYNOPSIS
Repeat the managed tests with the transferred binaries. Leave the source coverage build untouched.
#>
function Test-StagedLibrary
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Run)

   $PSNativeCommandUseErrorActionPreference = $true
   $tests = (New-Item -ItemType Directory -Path "$Run/tests").FullName
   foreach($type in 'Core', 'Graphics')
   {
      $graphics = $type -eq 'Graphics'
      $framework = $graphics ? 'net10.0-windows' : 'net10.0'
      $minimum = $graphics ? 42 : 147
      $assembly = "Unda22.$type.Tests"
      $bin = Join-Path $tests $type
      Copy-Item -LiteralPath "$PSScriptRoot/../tests/$assembly/bin/Release/$framework" -Destination $bin -Recurse
      $files = @('Unda22.Core.dll', 'unda22_player.dll', 'unda22_engine.dll')
      if($graphics) { $files += 'Unda22.Graphics.dll' }
      foreach($name in $files)
      {
         Copy-Item -LiteralPath "$Run/app/$name" -Destination "$bin/$name" -Force
      }
      dotnet test "$bin/$assembly.dll" --filter 'Category!=Hardware' --logger "trx;LogFileName=$type.trx" --results-directory $tests | Out-Host
      Assert-UndaTestRun -Path "$tests/$type.trx" -Minimum $minimum
      foreach($name in $files)
      {
         if((Get-FileHash -LiteralPath "$Run/app/$name").Hash -cne (Get-FileHash -LiteralPath "$bin/$name").Hash)
         {
            throw "Wrong staged binary in $type tests. Check $name."
         }
      }
   }
}



<#
.SYNOPSIS
Launch the transferred player and render the candidate with its exact engine in an isolated CLI folder.
#>
function Invoke-StageSuite
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Run)

   $PSNativeCommandUseErrorActionPreference = $true
   $player = Join-Path $Run 'app/Unda22.exe'
   pwsh -NoProfile -NonInteractive -File "$PSScriptRoot/Test-Windows.ps1" -Desktop -Player $player | Out-Host
   Test-StagedLibrary -Run $Run

   # Never copy the CLI into the app or replace the DLLs used by the source tests.
   $render = (New-Item -ItemType Directory -Path "$Run/render").FullName
   Copy-Item -LiteralPath "$PSScriptRoot/../out/windows-x64/Release/unda22.exe", "$Run/app/unda22_engine.dll" -Destination $render
   $proof = & "$PSScriptRoot/Test-BlueHour.ps1" -Full -Player "$render/unda22.exe"
   $report = [IO.Path]::ChangeExtension($proof.path, '.json')
   $take = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
   if($proof.status -cne 'passed' -or $proof.pcmSHA256 -cne $take.decodedSHA256 -or $take.seconds -ne 1800)
   {
      throw 'The staged application did not pass the full audio reference.'
   }
   return $take
}



<#
.SYNOPSIS
Return the original transfer digest only after the source, desktop and full audio checks pass.
.DESCRIPTION
Run on the verification host with a fresh destination. Keep the separate job output and
original archive for signing. Verification neither signs nor republishes the player.
#>
function Test-UndaTransfer
{
   [CmdletBinding()]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$Digest,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Destination,
      [switch]$Gitea
   )

   if($env:AZURE_CLIENT_SECRET) { throw 'Keep signing credentials out of verification.' }
   if(!$Gitea -and (Get-UndaRelease $Tag).Channel -cne 'dev') { throw 'Local verification requires a prerelease tag.' }
   $check = Import-UndaTransfer -Archive $Archive -Digest $Digest -Tag $Tag -Destination $Destination -Gitea:$Gitea
   $root = $check.Run
   $stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
   $take = Invoke-StageSuite -Run $root
   if((Get-UndaStageDigest -Run $root) -cne $check.StageHash) { throw 'The application stage changed during verification.' }
   if((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $Digest) { throw 'The archive changed during verification.' }
   if($take.engineSHA256 -cne (Get-FileHash -LiteralPath "$root/app/unda22_engine.dll").Hash -or
      $take.engine -ne $stage.native.engine -or $take.content -ne $stage.native.content)
   {
      throw 'The candidate render does not match the staged engine or content.'
   }
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   Assert-TransferOrigin -Record $stage -Tag $Tag -Origin $origin
   return $Digest
}

Export-ModuleMember -Function Export-UndaTransfer, Import-UndaTransfer, Test-UndaTransfer
