# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Build an unsigned, offline dev rehearsal and test the exact packaged player.
.DESCRIPTION
Requires the Release native binaries, .NET SDK, pinned WindowsSigning module,
and Velopack CLI. Creates a fresh output tree. Never signs, installs or uploads.
.PARAMETER Offscreen
Use a private WinUI host to verify the packaged visuals, build labels and controls without launching the player.
.PARAMETER Reproducible
Repeat the locked publish in another directory and compare every application filename and hash.
.EXAMPLE
./tools/Test-Package.ps1 -Desktop -Reproducible
#>
[CmdletBinding()]
param(
   [string]$Tag = 'v1.0.0-alpha.0.1',
   [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1'),
   [switch]$Reproducible,
   [switch]$Offscreen,
   [switch]$Pointer,
   [switch]$Desktop,
   [switch]$Hardware
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1') -Force
$release = Get-UndaRelease -Tag $Tag
if($release.Channel -ne 'dev') { throw 'An unsigned rehearsal requires a prerelease tag.' }
if($Pointer -and !($Desktop -and $Hardware)) { throw 'Pointer tests require -Desktop and -Hardware.' }
if($Hardware -and !$Desktop) { throw 'Add -Desktop to run muted playback on a physical display.' }
Import-Module "$PSScriptRoot/WindowsPackage.psm1" -Force
Import-Module "$PSScriptRoot/WindowsTransfer.psm1" -Force
$SigningModule = Get-UndaSigningModule $SigningModule

$originalPlayer = $env:K22_UITEST_EXE
$originalPointer = $env:UNDA22_POINTER_TEST
$originalLive = $env:UNDA22_LIVE_TEST
$originalPackage = $env:UNDA22_TEST_PACKAGE
$originalHost = $env:UNDA22_PROMPT_HOST
$originalCapture = $env:UNDA22_CAPTURE_DIR
Push-Location (Join-Path $PSScriptRoot '..')
try
{
   $desktopInputs = @(Get-UndaDesktopSnapshot -Root $PWD)
   $version = $release.Version
   $publishDate = [datetime]::UtcNow
   $build = & "$PSScriptRoot/New-PackageStage.ps1" -Tag $Tag -PublishDate $publishDate -SigningModule $SigningModule
   if($Reproducible)
   {
      $repeat = & "$PSScriptRoot/New-PackageStage.ps1" -Tag $Tag -PublishDate $publishDate -SigningModule $SigningModule
      $expected = Get-UndaStageDigest -Run $build.Run -ApplicationOnly
      if((Get-UndaStageDigest -Run $repeat.Run -ApplicationOnly) -cne $expected)
      {
         throw 'The repeated publish produced different application files.'
      }
      Write-Output "Verified reproducible application files in two independent publishes. SHA-256 $expected"
   }
   $buildDirectory = $build.BuildDirectory
   $application = Join-Path $build.Run 'application.zip'
   $digest = Export-UndaTransfer -Run $build.Run -Tag $Tag -Archive $application -StageHash $build.StageHash
   $check = Import-UndaTransfer -Archive $application -Digest $digest -Tag $Tag -Destination "$($build.Run)/verification"
   if((Get-UndaStageDigest -Run $check.Run) -cne $check.StageHash) { throw 'The verification workspace changed.' }
   $stage = Import-UndaTransfer -Archive $application -Digest $digest -Tag $Tag -Destination "$($build.Run)/packaging"
   & "$PSScriptRoot/Complete-Package.ps1" -Run $stage.Run -Tag $Tag -StageHash $stage.StageHash -SigningModule $SigningModule `
      -BuildDirectory $buildDirectory

   $distribution = Join-Path $build.Run 'distribution.zip'
   $packed = Export-UndaTransfer -Run $stage.Run -Tag $Tag -Archive $distribution -Distribution
   $destination = Join-Path $PWD "out/packages/$version-$([guid]::NewGuid().ToString('N'))"
   $received = Import-UndaTransfer -Archive $distribution -Digest $packed -Tag $Tag -Destination $destination -Distribution
   $run = $received.Run
   [ordered]@{ tag = $Tag; application = $digest; distribution = $packed } | ConvertTo-Json | Set-Content -LiteralPath "$run/transfer.json"
   Write-Output 'Verified both private transfers in fresh verification, packaging and publication workspaces.'
   $setup, $portable, $full, $feed, $msi = Get-UndaPayload -Release $release -Directory "$run/artifacts"

   # Even an intact package must not pass for another prerelease of the same numeric version.
   $other = $release.PSObject.Copy()
   $other.Version = "$($release.Version).1"
   try
   {
      & "$PSScriptRoot/Test-MsiPackage.ps1" -Msi $msi -Portable $portable -Release $other
      throw 'Accepted an incorrect MSI prerelease.'
   }
   catch
   {
      if($_.Exception.Message -cne 'Incorrect MSI property RustAppVersion.') { throw }
   }

   # Corrupt only private copies of the generated MSI. The verifier must reject each for its specific defect.
   $installer = New-Object -ComObject WindowsInstaller.Installer
   $firstInstallOnly = 'UPDATE `InstallExecuteSequence` SET `Condition`=''NOT Installed'' WHERE `Action`=''InstallFiles'''
   $cases = [ordered]@{
      'UPDATE `Property` SET `Value`=''0.0.0.0'' WHERE `Property`=''ProductVersion'''  = 'Incorrect MSI property ProductVersion.'
      'DELETE FROM `Upgrade`'                                                          = 'Incorrect MSI upgrade rules.'
      'DELETE FROM `LaunchCondition`'                                                  = 'Missing MSI downgrade protection.'
      'DELETE FROM `InstallUISequence` WHERE `Action`=''FindRelatedProducts'''         = 'Incorrect MSI action sequence in InstallUISequence.'
      'DELETE FROM `InstallExecuteSequence` WHERE `Action`=''RemoveExistingProducts''' = 'Incorrect MSI action sequence in InstallExecuteSequence.'
      $firstInstallOnly                                                                = 'Incorrect MSI action sequence in InstallExecuteSequence.'
      'UPDATE `Feature` SET `Level`=0'                                                 = 'Incorrect MSI default feature.'
      'DELETE FROM `FeatureComponents`'                                                = 'Incorrect MSI file repair component.'
      'UPDATE `Component` SET `KeyPath`=''MissingFile'' WHERE `Attributes`=256'        = 'Incorrect MSI file repair component.'
      'UPDATE `Component` SET `Condition`=''NOT Installed'' WHERE `Attributes`=256'    = 'Incorrect MSI file repair component.'
      'DELETE FROM `CustomAction` WHERE `Action`=''SetINSTALLFOLDER'''                 = 'Incorrect MSI installation directory properties.'
      'DELETE FROM `InstallExecuteSequence` WHERE `Action`=''SetINSTALLFOLDER'''       = 'Incorrect MSI quiet destination sequence.'
      'DELETE FROM `Icon` WHERE `Name`=''appicon'''                                    = 'Missing or incorrect MSI eclipse icon.'
      'UPDATE `Shortcut` SET `Target`=''[INSTALLFOLDER]Update.exe'''                   = 'Incorrect MSI shell shortcuts.'
      'DELETE FROM `Registry` WHERE `Name`=''DisplayIcon'''                            = 'Incorrect MSI Installed apps icon.'
   }
   foreach($case in $cases.GetEnumerator())
   {
      $copy = Copy-Item -LiteralPath $msi.FullName -Destination "$run/$([guid]::NewGuid()).msi" -PassThru
      try
      {
         $database = $installer.OpenDatabase($copy.FullName, 1)
         try
         {
            $view = $database.OpenView($case.Key)
            try { $null = $view.Execute() }
            finally
            {
               $null = $view.Close()
               $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
            }
            $null = $database.Commit()
         }
         finally { $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) }

         try
         {
            & "$PSScriptRoot/Test-MsiPackage.ps1" -Msi $copy -Portable $portable -Release $release
            throw "Accepted a damaged MSI. Expected $($case.Value)"
         }
         catch
         {
            if($_.Exception.Message -cne $case.Value) { throw }
         }
      }
      finally { Remove-Item -LiteralPath $copy.FullName -Force }
   }
   Write-Output 'Rejected incorrect MSI version, upgrade rules, downgrade protection, repair components, installation sequences, icons and shortcuts.'

   # Compare the real cabinet to an independently altered copy of the same portable release.
   $changed = Join-Path $run 'mismatched.zip'
   Copy-Item -LiteralPath $portable.FullName -Destination $changed
   $zip = [IO.Compression.ZipFile]::Open($changed, [IO.Compression.ZipArchiveMode]::Update)
   try
   {
      $zip.GetEntry('current/Unda22.exe').Delete()
      $null = $zip.CreateEntry('current/Unda22.exe')
   }
   finally { $zip.Dispose() }
   try
   {
      & "$PSScriptRoot/Test-MsiPackage.ps1" -Msi $msi -Portable (Get-Item -LiteralPath $changed) -Release $release
      throw 'Accepted different player bytes in the MSI and portable release.'
   }
   catch
   {
      if($_.Exception.Message -cne 'MSI payload mismatch for current/Unda22.exe.') { throw }
   }
   finally { Remove-Item -LiteralPath $changed -Force }

   # Exercise the production verifier on the actual unsigned rehearsal. An unrelated failure is fatal.
   Import-Module $SigningModule -Scope Local
   $signTool = Get-WindowsSignTool
   if((Get-AuthenticodeSignature -LiteralPath $signTool).Status -ne 'Valid')
   {
      throw 'The SDK verification tool is not trusted.'
   }
   $null = & $signTool verify /pa /all $signTool
   if($LASTEXITCODE -ne 0) { throw 'SignTool did not accept the signed SDK control.' }
   try
   {
      $null = & "$PSScriptRoot/Test-SignedPackage.ps1" -Run $run -Tag $Tag -SigningModule $SigningModule `
         -ExpectedSubject 'CN=Unsigned negative fixture'
      throw 'The distribution gate accepted an unsigned package.'
   }
   catch
   {
      if($_.Exception.Message -cnotmatch "^SignTool verification failed for '(.+)'\.$") { throw }
      $failed = $Matches[1]
      $ownedPaths = @(Get-Content -LiteralPath "$run/preserved.json" -Raw | ConvertFrom-Json | Where-Object owned | ForEach-Object path)
      if($failed -cnotin $ownedPaths -or (Get-AuthenticodeSignature -LiteralPath $failed).Status -ne 'NotSigned') { throw }
      Write-Output 'SignTool rejected the unsigned rehearsal as expected.'
   }

   $extracted = Join-Path $run 'portable'
   [IO.Compression.ZipFile]::ExtractToDirectory($portable.FullName, $extracted)
   Assert-UndaShellIcon -File $setup.FullName, "$extracted/$($release.Title).exe", "$extracted/current/Unda22.exe"

   $env:UNDA22_TEST_PACKAGE = $run
   if($Offscreen -or $Hardware)
   {
      dotnet build tests/Unda22.PromptHost -c Release -p:Platform=x64 --no-restore --artifacts-path $buildDirectory "-p:Version=$version"
      $fixture = Join-Path $buildDirectory 'bin/Unda22.PromptHost/release_win-x64'
      $env:UNDA22_PROMPT_HOST = (Get-Item -LiteralPath "$fixture/Unda22.PromptHost.exe").FullName
      $env:UNDA22_CAPTURE_DIR = (New-Item -ItemType Directory -Path "$run/captures").FullName
      foreach($file in 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'KofTwentyTwo.AppKit.WinUI.dll', 'unda22_player.dll', 'unda22_engine.dll')
      {
         Copy-Item -LiteralPath "$extracted/current/$file" -Destination "$fixture/$file" -Force
      }
      $env:UNDA22_LIVE_TEST = '0'
      dotnet test tests/Unda22.UiTests -c Release -p:Platform=x64 --no-restore --artifacts-path $buildDirectory `
         "-p:Version=$version" --filter 'FullyQualifiedName~Unda22.UiTests.LayoutTests' `
         --logger 'trx;LogFileName=identity.trx' --results-directory $run
      $revision = (git rev-parse HEAD).Substring(0, 9)
      $date = $publishDate.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
      Assert-UndaTestRun -Path "$run/identity.trx" -Minimum 14 -Layout -Composition `
         -OverlayReceipt "Version $version  `u{00b7}  Build $revision | Published $date"
   }
   if($Desktop)
   {
      $env:UNDA22_POINTER_TEST = $Pointer ? '1' : '0'
      $env:K22_UITEST_EXE = Join-Path $extracted 'current/Unda22.exe'
      $env:UNDA22_LIVE_TEST = $Hardware ? '1' : '0'
      $filter = Get-UndaDesktopFilter -Portable -Hardware:$Hardware
      dotnet test tests/Unda22.UiTests -c Release -p:Platform=x64 --no-restore --artifacts-path $buildDirectory `
         "-p:Version=$version" --filter $filter --logger 'trx;LogFileName=portable.trx' --results-directory $run
      $required = Get-UndaSuiteMinimum
      $minimum = $Hardware ? $required.PortableHardware : $required.Portable
      Assert-UndaTestRun -Path "$run/portable.trx" -Minimum $minimum -Portable -Player $env:K22_UITEST_EXE -Live:$Hardware -Pointer:$Pointer
   }

   # A plausible JSON document with an invalid component must fail the same schema check as a release.
   $invalid = Join-Path $run 'invalid-inventory.json'
   '{"bomFormat":"CycloneDX","specVersion":"1.6","components":[{"type":"invalid","name":"test"}]}' |
      Set-Content -LiteralPath $invalid -Encoding utf8NoBOM
   try
   {
      & "$PSScriptRoot/Assert-InventorySchema.ps1" -Path $invalid
      throw 'Schema control unexpectedly passed.'
   }
   catch
   {
      if($_.Exception.Message -cne 'Invalid CycloneDX 1.6 inventory in invalid-inventory.json.') { throw }
   }

   $assets = @($setup, $portable, $full, $feed, $msi) + @(Get-UndaEvidence $release "$run/evidence" (git rev-parse HEAD))
   $assets += @(& "$PSScriptRoot/Test-LocalAttestation.ps1" -Run $run -Tag $Tag)
   if($assets.Count -ne 17) { throw 'Missing attestation files in the local distribution.' }
   Write-Output 'Verified five Cosign attestations. Rejected an unrelated key, hosted replay and damaged signature.'
   $download = (New-Item -ItemType Directory -Path "$run/download").FullName
   foreach($asset in $assets)
   {
      "$((Get-FileHash -LiteralPath $asset.FullName -Algorithm SHA256).Hash)  $($asset.Name)" |
         Add-Content -LiteralPath "$run/UNSIGNED-SHA256SUMS" -Encoding ascii
      Copy-Item -LiteralPath $asset.FullName -Destination $download
   }
   Assert-UndaDownload -Directory $download -ChecksumFile "$run/UNSIGNED-SHA256SUMS"
   # The project build supplies the test harness. Exercise the DLLs shipped in the portable ZIP.
   foreach($suite in 'Core', 'Graphics')
   {
      dotnet build "tests/Unda22.$suite.Tests" -c Release --no-restore --artifacts-path $buildDirectory "-p:Version=$version"
   }
   $setupDigest = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash
   $fullDigest = (Get-FileHash -LiteralPath $full.FullName -Algorithm SHA256).Hash
   Test-UndaStagedLibrary -Application "$extracted/current" -LibraryHashes $check.LibraryHashes -Results $run `
      -CoreTests "$buildDirectory/bin/Unda22.Core.Tests/release" -GraphicsTests "$buildDirectory/bin/Unda22.Graphics.Tests/release" `
      -StagingReceipt "Staged $version $setupDigest $fullDigest"
   $after = @(Get-UndaDesktopSnapshot -Root $PWD)
   if(($desktopInputs -join "`n") -cne ($after -join "`n"))
   {
      throw 'Packaging changed the desktop build or its dependency graph.'
   }
   Write-Output "Preserved $($after.Count) existing desktop build and restore files."
   Write-Output "Verified unsigned local rehearsal $run"
}
finally
{
   $env:K22_UITEST_EXE = $originalPlayer
   $env:UNDA22_LIVE_TEST = $originalLive
   $env:UNDA22_POINTER_TEST = $originalPointer
   $env:UNDA22_TEST_PACKAGE = $originalPackage
   $env:UNDA22_PROMPT_HOST = $originalHost
   $env:UNDA22_CAPTURE_DIR = $originalCapture
   Pop-Location
}
