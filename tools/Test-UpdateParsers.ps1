# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Run the portable quality, playback mode, update feed and package checks without building a Windows application.
.DESCRIPTION
Use a fresh build directory and require the mutation cases by name. The CI container
fetches pinned Pester and PSScriptAnalyzer packages for the full script checks. Local parser-only runs can use an existing Pester 5.7.1.
.EXAMPLE
pwsh -NoProfile -NonInteractive -File ./tools/Test-UpdateParsers.ps1 -FetchPester
#>
[CmdletBinding()]
param([switch]$FetchPester)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$work = [IO.Directory]::CreateTempSubdirectory('unda22-parsers-').FullName
$original = $env:PSModulePath
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   if($FetchPester)
   {
      $archive = Join-Path $work 'Pester.zip'
      Invoke-WebRequest -Uri 'https://www.powershellgallery.com/api/v2/package/Pester/5.7.1' -OutFile $archive `
         -ConnectionTimeoutSeconds 15 -OperationTimeoutSeconds 45 -ProgressAction SilentlyContinue
      if((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -cne '4A27904C6814A5FBE4758F8E49861F6A1994AEE77B71165A5C43C0371BA6C580')
      {
         throw 'Pester checksum mismatch.'
      }
      [IO.Compression.ZipFile]::ExtractToDirectory($archive, "$work/modules/Pester/5.7.1")
      $analyzer = Join-Path $work 'PSScriptAnalyzer.zip'
      Invoke-WebRequest -Uri 'https://www.powershellgallery.com/api/v2/package/PSScriptAnalyzer/1.25.0' -OutFile $analyzer `
         -ConnectionTimeoutSeconds 15 -OperationTimeoutSeconds 45 -ProgressAction SilentlyContinue
      if((Get-FileHash -LiteralPath $analyzer -Algorithm SHA256).Hash -cne '14E634C828EB98EFB9F40B2918BA90F139ED5ECCDF663A2A747736D996995D60')
      {
         throw 'PSScriptAnalyzer checksum mismatch.'
      }
      [IO.Compression.ZipFile]::ExtractToDirectory($analyzer, "$work/modules/PSScriptAnalyzer/1.25.0")
      # A loaded Pester.dll stays locked on Windows until its PowerShell process exits.
      $env:PSModulePath = "$work/modules" + [IO.Path]::PathSeparator + "$PSHOME/Modules"
      pwsh -NoProfile -NonInteractive -File ./tools/Test-Script.ps1
      pwsh -NoProfile -NonInteractive -File $PSCommandPath
      return
   }
   Import-Module Pester -RequiredVersion 5.7.1

   $quality = Invoke-Pester -Path ./tests/Quality.Tests.ps1 -PassThru
   if($quality.Result -cne 'Passed' -or $quality.PassedCount -lt 13 -or $quality.TotalCount -ne $quality.PassedCount)
   {
      throw 'Incomplete quality guard tests.'
   }

   $project = 'tests/Unda22.Core.Tests'
   dotnet restore $project --locked-mode --artifacts-path "$work/build" -p:UndaParserTests=true
   $focusTest = 'Unda22.Core.Tests.PlayerTests.FocusFollowsSubmittedAudio'
   dotnet test $project -c Release --no-restore --artifacts-path "$work/build" -p:UndaParserTests=true `
      --filter "FullyQualifiedName~UpdateFeedTests|FullyQualifiedName=$focusTest" --logger 'trx;LogFileName=feed.trx' --results-directory $work
   [xml]$report = Get-Content -LiteralPath "$work/feed.trx" -Raw
   $cases = @($report.TestRun.Results.UnitTestResult)
   if(@($cases.Where({ $_.testName -ceq $focusTest })).Count -ne 1) { throw 'Missing or duplicate focus transition case.' }
   if($cases.Count -lt 59 -or @($cases.Where({ $_.outcome -cne 'Passed' })).Count)
   {
      throw 'Incomplete update feed checks.'
   }
   foreach($variant in 'False', 'True')
   {
      $name = "Unda22.Core.Tests.UpdateFeedTests.RejectsMutatedReleaseNames(checksum: $variant)"
      if(@($cases.Where({ $_.testName -ceq $name })).Count -ne 1) { throw "Missing or duplicate mutation case $name." }
   }
   $result = Invoke-Pester -Path ./tests/PackageBytes.Tests.ps1 -PassThru
   $generated = @($result.Tests.Where({ $_.Name -ceq 'rejects generated unlisted archive names before any extraction' }))
   if($generated.Count -ne 1 -or $result.Result -cne 'Passed' -or $result.PassedCount -lt 27 -or $result.TotalCount -ne $result.PassedCount)
   {
      throw 'Incomplete package archive checks.'
   }
}
finally
{
   $env:PSModulePath = $original
   Pop-Location
   $target = (Resolve-Path -LiteralPath $work).Path
   if($target -eq $work -and (Split-Path -Parent $target) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
      (Split-Path -Leaf $target) -like 'unda22-parsers-*' -and !(Get-Item -LiteralPath $target -Force).LinkType)
   {
      Remove-Item -LiteralPath $target -Recurse -Force
   }
}
