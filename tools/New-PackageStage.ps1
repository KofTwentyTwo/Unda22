# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Publish the tagged Windows application once and return the digest to the verification job.
.DESCRIPTION
Use the returned local digest when exporting the build through WindowsTransfer.psm1.
Pass the resulting archive digest to verification independently of the staged files. This command does not require a signing or publishing credential.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Tag,
   [switch]$Gitea,
   [long]$WorkflowAttempt,
   [DateTimeOffset]$PublishDate = [DateTimeOffset]::UtcNow,
   [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force
$release = Get-UndaRelease -Tag $Tag
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Force
if(!$Gitea -and $release.Channel -cne 'dev') { throw 'Local packaging requires a prerelease tag.' }
if(($Gitea -and $WorkflowAttempt -lt 1) -or (!$Gitea -and $WorkflowAttempt)) { throw 'Invalid workflow attempt for the package stage.' }
$null = Get-UndaMsiVersion $release
if($env:AZURE_CLIENT_SECRET) { throw 'Keep signing credentials out of the build process.' }
Import-Module (Get-UndaSigningModule $SigningModule) -Scope Local
$origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   $version = $release.Version
   $stamp = $PublishDate.UtcDateTime.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
   $tools = Join-Path $PWD 'out/tools'
   if(!(Test-Path -LiteralPath "$tools/vpk.exe"))
   {
      dotnet tool install vpk --tool-path $tools --version 1.2.161 --configfile nuget.config | Out-Host
   }
   if(!(dotnet tool list --tool-path $tools | Select-String '^vpk\s+1\.2\.161\s+'))
   {
      throw 'This version of the package tests requires Velopack CLI 1.2.161.'
   }
   $run = (New-Item -ItemType Directory -Path "out/packages/$version-$([guid]::NewGuid().ToString('N'))").FullName
   $publish = Join-Path $run 'app'
   # Isolate tag-specific binaries and restore graphs from the measured desktop build.
   $build = "$run.build"
   dotnet restore Unda22.slnx --locked-mode -p:Platform=x64 "-p:Version=$version" --artifacts-path $build | Out-Host
   # Keep the random staging directory out of compiler records and debug symbols.
   dotnet publish src/Unda22/Unda22.csproj -c Release -r win-x64 --self-contained true --no-restore -p:Platform=x64 `
      --artifacts-path $build "-p:PathMap=$build=/_/build" -p:ContinuousIntegrationBuild=true `
      "-p:Version=$version" "-p:UndaPublishDate=$stamp" -p:PublishDocumentationFiles=false -p:CopyOutputSymbolsToPublishDirectory=false -o $publish | Out-Host
   $owned = @('Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll')
   $required = $owned + @('App.xbf', 'MainWindow.xbf', 'BlueHourOverlay.xbf', 'UpdateDialog.xbf', 'Unda22.pri', 'coreclr.dll', 'Microsoft.ui.xaml.dll',
      'Microsoft.WindowsAppRuntime.dll', 'Assets/Brand/app.ico', 'Unda22.runtimeconfig.json')
   foreach($name in $required)
   {
      $file = Get-Item -LiteralPath (Join-Path $publish $name)
      if(!$file.Length) { throw "Empty dependency $name." }
   }
   Assert-UndaVersion -PublishDirectory $publish -Version $version -Revision $origin.revision -PublishDate $stamp
   $forbidden = @(Get-ChildItem -LiteralPath $publish -File -Recurse | Where-Object {
         $_.Extension -in '.hlsl', '.cpp', '.wav', '.flac', '.mp3', '.gguf', '.onnx' -or
         $_.Name -match 'tests?\.|^ff(mpeg|probe)|^vpk\.|^unda22.*\.html$|^Vortice\.D3DCompiler'
      })
   if($forbidden.Count) { throw "Unexpected runtime content $($forbidden.Name)." }

   Copy-Item -LiteralPath 'LICENSE' -Destination "$publish/LICENSE.txt"

   $catalog = Join-Path $run 'owned.txt'
   $manifest = Join-Path $run 'preserved.json'
   $targets = @($owned | ForEach-Object { "app/$_" })
   $targets += @((Get-UndaSigningDependencyMap).Keys | Where-Object { Test-Path -LiteralPath "$run/$_" -PathType Leaf })
   New-WindowsSigningCatalog -Root $run -Patterns $targets `
      -CatalogPath $catalog -ManifestPath $manifest -PreserveOtherBinaries
   Assert-UndaCatalog -Run $run -BeforeSigning
   $nativeDirectory = Join-Path $PWD 'out/windows-x64/Release'
   Assert-UndaNativeBuild -PublishDirectory $publish -NativeDirectory $nativeDirectory
   $probe = & "$nativeDirectory/unda22.exe" --smoke | ConvertFrom-Json
   $record = [ordered]@{ tag = $Tag; origin = $origin; native = Get-UndaNativeRecord -Probe $probe }
   if($Gitea) { $record.workflowAttempt = $WorkflowAttempt }
   $record | ConvertTo-Json | Set-Content -LiteralPath "$run/stage.json"
   [pscustomobject]@{ Run = $run; BuildDirectory = $build; StageHash = Get-UndaStageDigest -Run $run }
}
finally { Pop-Location }
