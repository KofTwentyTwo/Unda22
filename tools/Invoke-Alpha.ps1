# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Run the headless Windows acceptance suite with the manual alpha job's pinned tools.
.DESCRIPTION
Uses a private temporary directory. Does not install tools on the host, sign,
publish or dispatch a workflow. The host provides PowerShell, Git, Visual Studio,
and the Windows SDK. The build uses the private .NET SDK specified by global.json.
.EXAMPLE
pwsh -NoProfile -NonInteractive -File ./tools/Invoke-Alpha.ps1
#>
[CmdletBinding()]
param([scriptblock]$Action, [switch]$SdkOnly, [switch]$CompileOnly)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

<#
.SYNOPSIS
Verify the entire upstream package before extracting any executable content.
#>
function Expand-AlphaTool
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Name,
      [Parameter(Mandatory)] [uri]$Uri,
      [Parameter(Mandatory)] [ValidatePattern('^[A-F0-9]{64}$')] [string]$Sha256,
      [Parameter(Mandatory)] [string]$Destination
   )

   $archive = Join-Path $tools "$Name.zip"
   Invoke-WebRequest -Uri $Uri -OutFile $archive -ConnectionTimeoutSeconds 30 -OperationTimeoutSeconds 300 -ProgressAction SilentlyContinue
   if((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -cne $Sha256)
   {
      throw "$Name checksum mismatch."
   }
   [IO.Compression.ZipFile]::ExtractToDirectory($archive, $Destination)
}

$previousPath = $env:PATH
$previousDotnet = $env:DOTNET_ROOT
$previousModules = $env:PSModulePath
$previousCI = $env:CI
$previousReuse = $env:MSBUILDDISABLENODEREUSE
$previousCompiler = $env:UseSharedCompilation
$previousServer = $env:DOTNET_CLI_USE_MSBUILD_SERVER
$tools = [IO.Directory]::CreateTempSubdirectory('unda22-build-').FullName
try
{
   $cmake = 'cmake-4.2.3-windows-x86_64'
   $media = 'ffmpeg-9.1-essentials_build'
   if(!$SdkOnly)
   {
      Expand-AlphaTool -Name $cmake -Destination $tools `
         -Uri "https://github.com/Kitware/CMake/releases/download/v4.2.3/$cmake.zip" `
         -Sha256 'EB4EBF5155DBB05436D675706B2A08189430DF58904257AE5E91BCBA4C86933C'
   }
   if(!$SdkOnly -and !$CompileOnly)
   {
      Expand-AlphaTool -Name $media -Destination $tools `
         -Uri "https://github.com/GyanD/codexffmpeg/releases/download/9.1/$media.zip" `
         -Sha256 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD'
      Expand-AlphaTool -Name Pester -Destination "$tools/modules/Pester/5.7.1" `
         -Uri 'https://www.powershellgallery.com/api/v2/package/Pester/5.7.1' `
         -Sha256 '4A27904C6814A5FBE4758F8E49861F6A1994AEE77B71165A5C43C0371BA6C580'
      Expand-AlphaTool -Name PSScriptAnalyzer -Destination "$tools/modules/PSScriptAnalyzer/1.25.0" `
         -Uri 'https://www.powershellgallery.com/api/v2/package/PSScriptAnalyzer/1.25.0' `
         -Sha256 '14E634C828EB98EFB9F40B2918BA90F139ED5ECCDF663A2A747736D996995D60'
   }
   Expand-AlphaTool -Name dotnet -Destination "$tools/dotnet" `
      -Uri 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.403/dotnet-sdk-10.0.403-win-x64.zip' `
      -Sha256 'F398979A9CAC2DBA760771C4E01F16E431DCD6BCFB2213E3E8F5B3D354095CC0'

   $env:DOTNET_ROOT = "$tools/dotnet"
   $env:CI = 'true'
   # The private SDK disappears when this step ends. No build servers may outlive it.
   $env:MSBUILDDISABLENODEREUSE = '1'
   $env:UseSharedCompilation = 'false'
   $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
   $env:PATH = "$tools\$cmake\bin;$tools\$media\bin;$env:DOTNET_ROOT;$previousPath"
   $env:PSModulePath = "$tools\modules;$PSHOME\Modules"
   if($Action) { & $Action }
   else { pwsh -NoProfile -NonInteractive -File "$PSScriptRoot/Test-Windows.ps1" }
}
finally
{
   $env:DOTNET_ROOT = $previousDotnet
   $env:CI = $previousCI
   $env:MSBUILDDISABLENODEREUSE = $previousReuse
   $env:UseSharedCompilation = $previousCompiler
   $env:DOTNET_CLI_USE_MSBUILD_SERVER = $previousServer
   $env:PSModulePath = $previousModules
   $env:PATH = $previousPath
   $target = (Resolve-Path -LiteralPath $tools).Path
   $tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
   if($target -eq $tools -and (Split-Path -Parent $target) -eq $tempRoot -and
      (Split-Path -Leaf $target) -like 'unda22-build-*' -and !(Get-Item -LiteralPath $target -Force).LinkType)
   {
      for($retry = 0; $retry -lt 6; $retry++)
      {
         try
         {
            Remove-Item -LiteralPath $target -Force -Recurse -ErrorAction Stop
            break
         }
         catch
         {
            # A locked SDK file must never obscure a verification failure.
            if($retry -eq 5) { Write-Warning "Temporary SDK cleanup deferred for $target." }
            else { Start-Sleep -Seconds 2 }
         }
      }
   }
}
