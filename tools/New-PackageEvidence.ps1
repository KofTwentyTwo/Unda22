# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Generate a versioned Windows inventory from the published runtime and its locked packages.
.DESCRIPTION
Use the pinned Syft binary and the local package cache. Normalize Syft's file locations,
preserve dependency licenses and notices, and identify the local checkout accurately.
.EXAMPLE
./tools/New-PackageEvidence.ps1 -Run out/alpha-check -Tag v1.0.0-alpha.0.1
#>
[CmdletBinding(SupportsShouldProcess)]
param(
   [Parameter(Mandatory)] [string]$Run,
   [Parameter(Mandatory)] [string]$Tag,
   [string]$BuildDirectory = "$Run.build",
   [switch]$Gitea
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force
$release = Get-UndaRelease $Tag
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Force
$origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
$root = (Get-Item -LiteralPath $Run).FullName
$stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
$native = Get-UndaNativeRecord -Probe $stage.native
$publish = Join-Path $root 'app'
$stamp = Assert-UndaVersion $publish $release.Version -Revision $origin.revision -PassThru
$output = Join-Path $root 'evidence'
if(Test-Path -LiteralPath $output) { throw 'Evidence already exists. Use a new staging directory.' }
if(!$PSCmdlet.ShouldProcess($output, 'Scan release dependencies and collect local evidence')) { return }

Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local
$assets = Read-UndaPackageRestore -BuildDirectory $BuildDirectory -Version $release.Version

<#
.SYNOPSIS
Acquire the exact Windows counterpart to the standards CycloneDX builder.
#>
function Get-SyftTool
{
   [CmdletBinding()]
   param()

   $folder = Join-Path $PSScriptRoot '../out/tools/syft-1.54.1'
   $program = Join-Path $folder 'syft.exe'
   if(!(Test-Path -LiteralPath $program))
   {
      $null = New-Item -ItemType Directory -Path $folder -Force
      $archive = Join-Path $folder 'syft.zip'
      Invoke-WebRequest 'https://github.com/anchore/syft/releases/download/v1.54.1/syft_1.54.1_windows_amd64.zip' `
         -OutFile $archive -TimeoutSec 120
      if((Get-FileHash -LiteralPath $archive).Hash -ne '8b56e8285e295e0bbed26eeea9b16ed51c493be97ccdf42dae6326c84fe8e19f')
      {
         throw 'Syft archive checksum mismatch.'
      }
      [IO.Compression.ZipFile]::ExtractToDirectory($archive, $folder)
   }
   if((Get-FileHash -LiteralPath $program).Hash -ne 'b7e78564e72dc550301ff221c9e034d9ece77d16f8e5cc0f7782caa302addbc6')
   {
      throw 'Syft executable checksum mismatch.'
   }
   return $program
}

$syft = Get-SyftTool
$null = New-Item -ItemType Directory -Path $output
$originalCheck = $env:SYFT_CHECK_FOR_APP_UPDATE
Push-Location $root
try
{
   $env:SYFT_CHECK_FOR_APP_UPDATE = 'false'
   $raw = & $syft scan dir:app --source-name $release.Id --source-version $release.Version --exclude './createdump.exe' --exclude './**/*.pdb' --output cyclonedx-json@1.6 --quiet
   $bill = $raw | ConvertFrom-Json -AsHashtable
}
finally
{
   $env:SYFT_CHECK_FOR_APP_UPDATE = $originalCheck
   Pop-Location
}
if($bill.bomFormat -cne 'CycloneDX' -or $bill.specVersion -cne '1.6' -or !$bill.components.Count)
{
   throw 'Missing or incompatible CycloneDX inventory.'
}

$cache = $assets.packageFolders.Keys
$licenses = @{}
$notices = [Collections.Generic.List[string]]::new()
$notices.Add((Get-Content -LiteralPath "$PSScriptRoot/../LICENSE" -Raw))
$deps = Get-Content -LiteralPath "$publish/Unda22.deps.json" -Raw | ConvertFrom-Json -AsHashtable
$owners = Get-UndaNativeOwner -PublishDirectory $publish -Components $bill.components -Assets $assets -Dependencies $deps
$packages = @($deps.libraries.Keys.Where({ $deps.libraries[$_].type -in 'package', 'runtimepack' }))
foreach($id in ($packages + @($owners.Values) | Sort-Object -Unique))
{
   $name, $version = $id.Split('/')
   $package = $name -replace '^runtimepack\.', ''
   $folder = $cache | ForEach-Object { Join-Path $_ "$package/$version" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
   if(!$folder) { throw "Missing package metadata for $id." }
   [xml]$spec = Get-Content -LiteralPath "$folder/$package.nuspec" -Raw
   $metadata = $spec.package.metadata
   $license = $metadata.SelectSingleNode("*[local-name()='license']")
   $url = $metadata.SelectSingleNode("*[local-name()='licenseUrl']")
   $notices.Add("---- $id ----")
   $notices.Add($metadata.authors)
   $copyright = $metadata.SelectSingleNode("*[local-name()='copyright']")
   if($copyright) { $notices.Add($copyright.InnerText) }
   if($license -and $license.type -eq 'expression')
   {
      $licenses[$name] = @(@{ expression = $license.InnerText })
      $notices.Add($license.InnerText)
   }
   elseif($license -and $license.type -eq 'file')
   {
      $path = [IO.Path]::GetFullPath((Join-Path $folder $license.InnerText))
      if([IO.Path]::GetDirectoryName($path) -ne $folder) { throw "Unexpected license path for $id." }
      $licenses[$name] = @(@{ license = @{ name = "$package license" } })
      $notices.Add((Get-Content -LiteralPath $path -Raw))
   }
   elseif($url -and $url.InnerText.StartsWith('https://', [StringComparison]::Ordinal))
   {
      $licenses[$name] = @(@{ license = @{ name = "$package license"; url = $url.InnerText } })
      $notices.Add($url.InnerText)
   }
   else { throw "No license declared for $id." }
   foreach($notice in Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match '^(NOTICE|THIRD.PARTY.NOTICES|THIRDPARTYNOTICES|LICENSE)\.(txt|md)$')
   {
      if(!$license -or $license.InnerText -ne $notice.Name) { $notices.Add((Get-Content -LiteralPath $notice.FullName -Raw)) }
   }
}

$licenses['Microsoft.Web.WebView2.Core.Projection'] = $licenses['Microsoft.Web.WebView2']
$prefix = '/' + $publish.Substring(0, 1).ToLowerInvariant() + $publish.Substring(2).Replace('\', '/') + '/'
foreach($item in $bill.components)
{
   if($item.type -ceq 'file')
   {
      if(!$item.name.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected SBOM source path.' }
      $item.name = $item.name.Substring($prefix.Length)
   }
   elseif($item.name -in 'Unda22', 'Unda22.Core', 'Unda22.Graphics', 'unda22_engine', 'unda22_player')
   {
      $item.licenses = @(@{ expression = 'MIT' })
      if($item.name -in 'unda22_engine', 'unda22_player') { $item.version = $release.Version }
   }
   elseif($item.type -ceq 'application')
   {
      $leaf = $item.properties.Where({ $_.name -ceq 'syft:location:0:path' })[0].value.TrimStart('/')
      $owner = $owners[$leaf]
      $item.licenses = $licenses[$owner.Split('/')[0]]
      $item.properties += @{ name = 'unda22:package'; value = $owner }
   }
   elseif($licenses.ContainsKey($item.name))
   {
      $item.licenses = $licenses[$item.name]
   }
   elseif($item.type -ceq 'library') { throw "No package attribution for $($item.name)." }
}
# Framework payloads can come from locked packages absent from the runtime dependency list.
foreach($id in ($owners.Values | Sort-Object -Unique))
{
   if($id -in $packages) { continue }
   $name, $version = $id.Split('/')
   $bill.components += [ordered]@{
      type      = 'library'
      'bom-ref' = "pkg:nuget/$name@$version"
      name      = $name
      version   = $version
      licenses  = $licenses[$name]
      purl      = "pkg:nuget/$name@$version"
   }
}
# Syft may omit local project references. Assert-UndaVersion has checked the actual PE versions.
foreach($name in 'Unda22.Core', 'Unda22.Graphics')
{
   if($name -cnotin $bill.components.name)
   {
      $digest = (Get-FileHash -LiteralPath "$publish/$name.dll" -Algorithm SHA256).Hash
      $bill.components += [ordered]@{
         type      = 'library'
         'bom-ref' = "urn:sha256:$digest"
         name      = $name
         version   = $release.Version
         licenses  = @(@{ expression = 'MIT' })
         hashes    = @(@{ alg = 'SHA-256'; content = $digest })
      }
   }
}
foreach($required in 'Unda22', 'Unda22.Core', 'Unda22.Graphics', 'unda22_engine', 'unda22_player', 'Velopack', 'Vortice.Direct3D11')
{
   if($required -notin $bill.components.name) { throw "Incomplete inventory. Missing $required." }
}

$json = $bill | ConvertTo-Json -Depth 60
if($json.Contains($prefix, [StringComparison]::OrdinalIgnoreCase) -or $json -match '(?i)\b[A-Z]:[\\/]|/Users/|/Git\.Local/')
{
   throw 'Unexpected machine path in the inventory.'
}
$stem = "$($release.Id)-$($release.Version)"
Get-UndaReleaseNote $release | Set-Content -LiteralPath "$output/$stem.md" -Encoding utf8NoBOM
$json | Set-Content -LiteralPath "$root/runtime.cdx.json" -Encoding utf8NoBOM
$notices | Set-Content -LiteralPath "$output/THIRD-PARTY-NOTICES.txt" -Encoding utf8NoBOM

[ordered]@{
   release     = $release
   build       = $origin.build
   revision    = $origin.revision
   publishDate = $stamp.PublishDate
   dirty       = $origin.dirty
   workflowRun = $origin.workflowRun
   content     = $native.content
   engine      = $native.engine
   sdk         = (dotnet --version)
   velopack    = '1.2.161'
   syft        = '1.54.1'
   nativeHash  = (Get-FileHash -LiteralPath "$publish/unda22_engine.dll").Hash
   adapterHash = (Get-FileHash -LiteralPath "$publish/unda22_player.dll").Hash
} | ConvertTo-Json | Set-Content -LiteralPath "$output/$stem.build.json" -Encoding utf8NoBOM
Write-Output "Recorded $($bill.components.Count) components and $($licenses.Count) dependency license entries."
