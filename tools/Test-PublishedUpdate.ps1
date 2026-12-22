# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Exercise anonymous update discovery, signed handoff and optional isolated replacement.
.DESCRIPTION
Use a verified release folder containing SHA256SUMS, files and the extracted portable player.
By default test the checkout. To test a shipped client, supply the independently approved
Core digest and Windows publisher. Supply PreviousReleaseRoot to take the installed
identity, helper and client from an earlier verified release on the same channel.
By default all handoffs are intercepted. ApplyWithPreviousZipHash opts into running the
previous release's updater in a disposable portable directory without restarting the player.
Use the independently verified SHA-256 of the previous portable ZIP.
VerifyOverlays adds private WinUI checks of Splash and About before and after that replacement.
VerifyPlayerZipHash launches the actual signed portable player on an idle channel. Supply the
independent target ZIP digest. Alone it checks cold start and reopen without invoking the feed or updater.
With ApplyWithPreviousZipHash it checks the private copy before and after the real replacement.
PreparedRestartOnly checks Later followed by restart approval on a client with Install now.
It intercepts the handoff and cannot run the updater.
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $verified -PublishedCoreHash $digest -ExpectedSubject $publisher
.EXAMPLE
./tools/Test-PublishedUpdate.ps1 -ReleaseRoot $new -PreviousReleaseRoot $old -PublishedCoreHash $oldDigest -ExpectedSubject $publisher
#>
[CmdletBinding(DefaultParameterSetName = 'Source')]
param(
   [Parameter(Mandatory)] [string]$ReleaseRoot,
   [switch]$PreparedRestartOnly,
   [Parameter(ParameterSetName = 'Published')] [ValidateNotNullOrEmpty()] [string]$PreviousReleaseRoot,
   [Parameter(ParameterSetName = 'Published')] [ValidatePattern('^[0-9a-fA-F]{64}$')] [string]$ApplyWithPreviousZipHash,
   [Parameter(ParameterSetName = 'Published')] [switch]$VerifyOverlays,
   [Parameter(ParameterSetName = 'Published')] [ValidatePattern('^[0-9a-fA-F]{64}$')] [string]$VerifyPlayerZipHash,
   [Parameter(Mandatory, ParameterSetName = 'Published')] [ValidatePattern('^[0-9a-fA-F]{64}$')] [string]$PublishedCoreHash,
   [Parameter(Mandatory, ParameterSetName = 'Published')] [ValidateNotNullOrEmpty()] [string]$ExpectedSubject,
   [Parameter(ParameterSetName = 'Published')] [switch]$ManualOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Delivery.psm1" -Force
$root = (Get-Item -LiteralPath $ReleaseRoot).FullName
$project = (Get-Item -LiteralPath "$PSScriptRoot/../tests/Unda22.UiTests").FullName
$client = $PSCmdlet.ParameterSetName.ToLowerInvariant()
$originalClient = $env:UNDA22_UPDATE_CLIENT
$originalRelease = $env:UNDA22_VERIFIED_RELEASE
$originalPrevious = $env:UNDA22_PREVIOUS_RELEASE
$originalZip = $env:UNDA22_PREVIOUS_ZIP_HASH
$originalPlayerZip = $env:UNDA22_PLAYER_ZIP_HASH
$originalHost = $env:UNDA22_PROMPT_HOST

<#
.SYNOPSIS
Identify the release from its single build record before selecting any executable code.
#>
function Get-PublishedTag
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Directory)

   $records = @(Get-ChildItem -LiteralPath "$Directory/files" -File -Filter '*.build.json')
   if($records.Count -ne 1 -or $records[0].LinkType) { throw 'Expected one release build record.' }
   $record = Get-Content -LiteralPath $records[0].FullName -Raw | ConvertFrom-Json
   $tag = "v$($record.release.Version)"
   $identity = Get-UndaRelease -Tag $tag
   if($record.release.Channel -cne $identity.Channel -or $record.release.Id -cne $identity.Id)
   {
      throw 'Build record does not match the release channel.'
   }
   return $tag
}



<#
.SYNOPSIS
Check the independent archive digest before selecting or extracting executable files.
#>
function Assert-PortableArchive
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [string]$Digest,
      [switch]$Previous
   )

   $zip = @(Get-ChildItem -LiteralPath "$Directory/files" -File -Filter '*-Portable.zip')
   if($zip.Count -ne 1 -or $zip[0].LinkType -or (Get-FileHash -LiteralPath $zip[0].FullName).Hash -ne $Digest)
   {
      if($Previous) { throw 'Expected one previous portable ZIP with the trusted SHA-256.' }
      throw 'Expected one portable player ZIP with the trusted SHA-256.'
   }
}



<#
.SYNOPSIS
Verify the published client or all six owned binaries when launching a private copy.
#>
function Assert-PublishedPlayer
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [string]$Publisher,
      [switch]$CoreOnly
   )

   $files = if($CoreOnly) { 'Unda22.Core.dll' }
   else { 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll' }
   foreach($file in $files)
   {
      $signature = Get-AuthenticodeSignature -LiteralPath "$Directory/player/current/$file"
      if($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or $signature.SignerCertificate.Subject -cne $Publisher)
      {
         throw "Published player requires the expected Windows publisher and timestamp on $file."
      }
   }
}



try
{
   $env:UNDA22_PREVIOUS_RELEASE = $null
   $env:UNDA22_PREVIOUS_ZIP_HASH = $null
   $env:UNDA22_PLAYER_ZIP_HASH = $null
   $env:UNDA22_PROMPT_HOST = $null
   if($PreparedRestartOnly -and ($ManualOnly -or $ApplyWithPreviousZipHash -or $VerifyOverlays -or $VerifyPlayerZipHash))
   {
      throw 'PreparedRestartOnly requires an intercepted startup check without other exercises.'
   }
   if($VerifyOverlays -and !$ApplyWithPreviousZipHash)
   {
      throw 'VerifyOverlays requires ApplyWithPreviousZipHash.'
   }
   if($ApplyWithPreviousZipHash -and (!$PreviousReleaseRoot -or $ManualOnly))
   {
      throw 'Isolated apply requires PreviousReleaseRoot and the automatic Quit test.'
   }
   if($VerifyPlayerZipHash -and ($ManualOnly -or ($PreviousReleaseRoot -and !$ApplyWithPreviousZipHash)))
   {
      throw 'VerifyPlayerZipHash requires a single release or a private apply with both ZIP hashes.'
   }
   if($client -ceq 'published')
   {
      $clientRoot = $root
      if($PreviousReleaseRoot)
      {
         $clientRoot = (Get-Item -LiteralPath $PreviousReleaseRoot).FullName
         if(!(Test-UndaUpgrade -Current (Get-PublishedTag $clientRoot) -Candidate (Get-PublishedTag $root)))
         {
            throw 'Expected an earlier release on the same channel.'
         }
         $env:UNDA22_PREVIOUS_RELEASE = $clientRoot
         if($ApplyWithPreviousZipHash)
         {
            Assert-PortableArchive -Directory $clientRoot -Digest $ApplyWithPreviousZipHash -Previous
            $env:UNDA22_PREVIOUS_ZIP_HASH = $ApplyWithPreviousZipHash.ToUpperInvariant()
         }
      }
      if($VerifyPlayerZipHash)
      {
         Assert-PortableArchive -Directory $root -Digest $VerifyPlayerZipHash
         Assert-PublishedPlayer -Directory $root -Publisher $ExpectedSubject
         if($ApplyWithPreviousZipHash)
         {
            Assert-PublishedPlayer -Directory $clientRoot -Publisher $ExpectedSubject
         }
         $env:UNDA22_PLAYER_ZIP_HASH = $VerifyPlayerZipHash.ToUpperInvariant()
      }
      $core = Join-Path $clientRoot 'player/current/Unda22.Core.dll'
      if((Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $PublishedCoreHash)
      {
         throw 'Published update client differs from the trusted digest.'
      }
      if(!$VerifyPlayerZipHash) { Assert-PublishedPlayer -Directory $clientRoot -Publisher $ExpectedSubject -CoreOnly }
   }

   dotnet build $project -c Release --no-restore
   if($VerifyOverlays)
   {
      $hostProject = Join-Path $PSScriptRoot '../tests/Unda22.PromptHost'
      dotnet build $hostProject -c Release -p:Platform=x64 --no-restore
      $env:UNDA22_PROMPT_HOST = (Get-Item -LiteralPath "$hostProject/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.PromptHost.exe").FullName
   }
   $run = (New-Item -ItemType Directory -Path "$PSScriptRoot/../out/public-updates/$([guid]::NewGuid().ToString('N'))").FullName
   $bin = Join-Path $run 'tests'
   Copy-Item -LiteralPath "$project/bin/Release/net10.0-windows10.0.19041.0" -Destination $bin -Recurse
   if($client -ceq 'published')
   {
      Copy-Item -LiteralPath $core -Destination "$bin/Unda22.Core.dll" -Force
      if((Get-FileHash -LiteralPath "$bin/Unda22.Core.dll" -Algorithm SHA256).Hash -ne $PublishedCoreHash)
      {
         throw 'Unexpected client in the private test directory.'
      }
   }

   if($ApplyWithPreviousZipHash)
   {
      # Use the previous player's settings reader, including its release-specific signature.
      $zip = Get-ChildItem -LiteralPath "$clientRoot/files" -File -Filter '*-Portable.zip'
      $stream = [IO.File]::OpenRead($zip.FullName)
      try
      {
         if((Get-FileHash -InputStream $stream).Hash -ne $ApplyWithPreviousZipHash)
         {
            throw 'Previous portable ZIP changed before loading AppKit.'
         }
         $stream.Position = 0
         $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
         try
         {
            $reader = $archive.GetEntry('current/KofTwentyTwo.AppKit.dll')
            [IO.Compression.ZipFileExtensions]::ExtractToFile($reader, "$bin/KofTwentyTwo.AppKit.dll", $true)
         }
         finally { $archive.Dispose() }
      }
      finally { $stream.Dispose() }
   }
   $env:UNDA22_UPDATE_CLIENT = $client
   $env:UNDA22_VERIFIED_RELEASE = $root
   $cases = @('Unda22.UiTests.PublishedUpdateTests.ManualRestart')
   if($PreparedRestartOnly) { $cases = @('Unda22.UiTests.PublishedUpdateTests.PreparedRestart') }
   elseif($ApplyWithPreviousZipHash) { $cases += 'Unda22.UiTests.PublishedUpdateTests.RehearsePrivateApply' }
   elseif($VerifyPlayerZipHash) { $cases = @('Unda22.UiTests.PublishedUpdateTests.MatchesPublishedPlayer') }
   elseif(!$ManualOnly) { $cases += 'Unda22.UiTests.PublishedUpdateTests.AutomaticQuit' }
   $filter = ($cases | ForEach-Object { "FullyQualifiedName=$_" }) -join '|'
   # Confine inspection of interrupted downloads to this test process, away from the listener's temp files.
   $transfer = (New-Item -ItemType Directory -Path "$run/transfer").FullName
   dotnet test "$bin/Unda22.UiTests.dll" --filter $filter --logger 'trx;LogFileName=published.trx' --results-directory $run `
      --environment "TMP=$transfer" --environment "TEMP=$transfer"
   $report = Assert-UndaTestRun -Path "$run/published.trx" -Minimum $cases.Count -PassThru
   if(Compare-Object $cases @($report.TestRun.Results.UnitTestResult.testName) -CaseSensitive)
   {
      throw 'Unexpected public update test results.'
   }
   $scope = $ManualOnly ? 'intercepted manual restart' : 'intercepted manual restart and automatic Quit'
   if($PreparedRestartOnly) { $scope = 'intercepted restart after Later on a prepared update' }
   if($ApplyWithPreviousZipHash)
   {
      # Run both the updated settings model and its actual AppKit reader in a fresh process.
      foreach($library in 'Unda22.Core.dll', 'KofTwentyTwo.AppKit.dll')
      {
         $updated = "$bin/rehearsal/$library"
         $signature = Get-AuthenticodeSignature -LiteralPath $updated
         if($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or $signature.SignerCertificate.Subject -cne $ExpectedSubject -or
            (Get-FileHash -LiteralPath $updated).Hash -cne (Get-FileHash -LiteralPath "$root/player/current/$library").Hash)
         {
            throw "Updated $library must match the verified target and expected Windows publisher."
         }
         Copy-Item -LiteralPath $updated -Destination "$bin/$library" -Force
      }
      $readback = 'Unda22.UiTests.PublishedUpdateTests.ReadsPreviousPreferences'
      dotnet test "$bin/Unda22.UiTests.dll" --filter "FullyQualifiedName=$readback" --logger 'trx;LogFileName=preferences.trx' --results-directory $run
      $result = Assert-UndaTestRun -Path "$run/preferences.trx" -Minimum 1 -PassThru
      if($result.TestRun.Results.UnitTestResult.testName -cne $readback) { throw 'Unexpected preference test result.' }
      $scope = 'intercepted manual restart, isolated updater recovery on Quit and cross-version preferences'
      if($VerifyOverlays)
      {
         foreach($stage in 'before', 'after')
         {
            # The test checks each required size by name and also saves accessibility captures.
            if(!(Test-Path -LiteralPath "$bin/rehearsal/$stage" -PathType Container)) { throw "Missing $stage overlay captures." }
         }
         $scope += ', Splash and About on both versions'
      }
   }
   if($VerifyPlayerZipHash)
   {
      Import-Module "$PSScriptRoot/WindowsPackage.psm1"
      Assert-UndaPortableIdentity -Report $report -ReleaseRoot $root -PreviousReleaseRoot $PreviousReleaseRoot
      $scope = $ApplyWithPreviousZipHash ? "$scope, real player before and after replacement" : 'real player cold start and reopen'
   }
   Write-Output "Verified $client client for $scope. See $run/published.trx."
}
finally
{
   $env:UNDA22_UPDATE_CLIENT = $originalClient
   $env:UNDA22_VERIFIED_RELEASE = $originalRelease
   $env:UNDA22_PREVIOUS_RELEASE = $originalPrevious
   $env:UNDA22_PREVIOUS_ZIP_HASH = $originalZip
   $env:UNDA22_PLAYER_ZIP_HASH = $originalPlayerZip
   $env:UNDA22_PROMPT_HOST = $originalHost
}
