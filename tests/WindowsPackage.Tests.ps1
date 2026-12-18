# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
}

Describe 'Windows shell identity' -Skip:(!$IsWindows) {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
      $script:Icon = (Get-Item -LiteralPath "$PSScriptRoot/../src/Unda22/Assets/Brand/app.ico").FullName
   }

   It 'reads the eclipse at all nine Windows shell sizes' {
      { Assert-UndaShellIcon -File $script:Icon } | Should -Not -Throw
   }

   It 'rejects a different executable icon even when the first file is correct' {
      { Assert-UndaShellIcon -File $script:Icon, "$PSHOME/pwsh.exe" } | Should -Throw '*icon*pwsh.exe*'
   }
}

Describe 'Published portable player identity' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
      $dot = [char]0xB7
      foreach($version in 6, 7)
      {
         $files = New-Item -ItemType Directory -Path "$TestDrive/$version/files"
         $record = @{
            release     = @{ Channel = 'dev'; Version = "1.0.0-alpha.$version" }
            revision    = "$version" * 40
            publishDate = "2026-12-1$version"
         }
         $record | ConvertTo-Json | Set-Content -LiteralPath "$files/player.build.json"
      }
      $script:OverlayBefore = "Portable before $dot DEV $dot Version 1.0.0-alpha.6  $dot  Build 666666666 | Published 2026-12-16 $dot Splash and About matched. Both eclipse frames presented."
      $script:OverlayAfter = "Portable after $dot DEV $dot Version 1.0.0-alpha.7  $dot  Build 777777777 | Published 2026-12-17 $dot Splash and About matched. Both eclipse frames presented."
      $script:OverlayStart = "<TestRun><UnitTestResult testName='Unda22.UiTests.PublishedUpdateTests.RehearsePrivateApply' outcome='Passed'><Output><StdOut>"
      $script:OverlayEnd = '</StdOut></Output></UnitTestResult></TestRun>'
   }

   It 'distinguishes a restart on one version from an actual upgrade' {
      $cold = $script:OverlayAfter.Replace('Portable after', 'Portable cold')
      $again = $script:OverlayAfter.Replace('Portable after', 'Portable reopen')
      $xml = "$($script:OverlayStart.Replace('RehearsePrivateApply', 'MatchesPublishedPlayer'))$cold`n$again$script:OverlayEnd"
      Assert-UndaPortableIdentity -Report $xml -ReleaseRoot "$TestDrive/7" | Should -Be @($cold, $again)
      { Assert-UndaPortableIdentity -Report $xml -ReleaseRoot "$TestDrive/7" -PreviousReleaseRoot "$TestDrive/6" } | Should -Throw '*RehearsePrivateApply*'
   }

   It 'requires both matching observations in order under the successful apply test' {
      $options = @{ ReleaseRoot = "$TestDrive/7"; PreviousReleaseRoot = "$TestDrive/6" }
      $xml = "$script:OverlayStart$script:OverlayBefore`r`r`n$script:OverlayAfter$script:OverlayEnd"
      Assert-UndaPortableIdentity -Report $xml @options | Should -Be @($script:OverlayBefore, $script:OverlayAfter)
      $bad = @(
         $xml.Replace($script:OverlayBefore, ''),
         $xml.Replace($script:OverlayAfter, ''),
         "$script:OverlayStart$script:OverlayAfter`n$script:OverlayBefore$script:OverlayEnd",
         "$script:OverlayStart$script:OverlayBefore`n$script:OverlayAfter`n$script:OverlayAfter$script:OverlayEnd",
         $xml.Replace('Build 777777777', 'Build 666666666'),
         $xml.Replace('2026-12-16', '2026-12-17'),
         $xml.Replace('alpha.7', 'alpha.6'),
         $xml.Replace('DEV', 'NIGHTLY'),
         $xml.Replace('Both eclipse frames presented.', '')
      )
      foreach($invalid in $bad)
      {
         { Assert-UndaPortableIdentity -Report $invalid @options } | Should -Throw '*portable player overlay evidence*'
      }
      { Assert-UndaPortableIdentity -Report $xml.Replace('Passed', 'Failed') @options } | Should -Throw '*RehearsePrivateApply*'
   }
}

Describe 'AppKit update after a fresh installation' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   }

   BeforeEach {
      $script:root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $script:files = (New-Item -ItemType Directory -Path "$root/files").FullName
      $script:record = @{
         release     = Get-UndaRelease 'v1.0.0-alpha.7'
         dirty       = $false
         revision    = 'a' * 40
         publishDate = '2026-12-18'
      }
      $script:build = "$files/Unda22.dev-1.0.0-alpha.7.build.json"
      $record | ConvertTo-Json | Set-Content -LiteralPath $build
      $script:package = 'Unda22.dev-1.0.0-alpha.7-dev-full.nupkg'
      Set-Content -LiteralPath "$files/$package" -Value 'download'
      $null = New-Item -ItemType Directory -Path "$root/app/current"
      foreach($name in '.portable', 'Update.exe', 'Unda22 Dev.exe', 'current/Unda22.exe')
      {
         Set-Content -LiteralPath "$root/app/$name" -Value "new $name"
      }
      [IO.Compression.ZipFile]::CreateFromDirectory("$root/app", "$files/Unda22.dev-dev-Portable.zip")
      $script:options = @{ Root = $root; InstalledVersion = '1.0.0-alpha.6'; HelperHash = 'B' * 64 }
      $hashes = foreach($file in Get-ChildItem -LiteralPath $files -File)
      {
         "$((Get-FileHash -LiteralPath $file.FullName).Hash)  $($file.Name)"
      }
      $hashes | Set-Content -LiteralPath "$root/SHA256SUMS"
   }

   It 'retains the old MSI helper while validating the new launcher, runtime and package' {
      $update = Get-UndaInstalledRelease @options -Installer Msi
      $update.DisplayVersion | Should -BeExactly '1.0.0'
      $update.Record.release.Version | Should -BeExactly '1.0.0-alpha.7'
      $update.Entries['Update.exe'] | Should -BeExactly $options.HelperHash
      foreach($name in 'Unda22 Dev.exe', 'current/Unda22.exe')
      {
         $update.Entries[$name] | Should -BeExactly (Get-FileHash -LiteralPath "$root/app/$name").Hash
      }
      $update.Entries["packages/$package"] | Should -BeExactly (Get-FileHash -LiteralPath "$files/$package").Hash
      $update.Entries.ContainsKey('.portable') | Should -BeFalse
      $update.Entries.ContainsKey('.msi-installed') | Should -BeTrue
      Add-Content -LiteralPath "$files/$package" -Value 'changed'
      { Get-UndaInstalledRelease @options -Installer Msi } | Should -Throw '*Invalid checksum*'
   }

   It 'keeps the exact Setup cache and helper alongside a newly verified package' {
      $first = Get-UndaInstalledRelease -Root $root -Installer Setup
      $first.Entries['Update.exe'] | Should -BeExactly (Get-FileHash -LiteralPath "$root/app/Update.exe").Hash
      $first.Entries.ContainsKey('.msi-installed') | Should -BeFalse
      $first.Entries.ContainsKey('.portable') | Should -BeFalse
      $first.Entries.ContainsKey("packages/$package") | Should -BeFalse
      $cached = 'packages/Unda22.dev-1.0.0-alpha.7-full.nupkg'
      $first.Entries[$cached] | Should -BeExactly (Get-FileHash -LiteralPath "$files/$package").Hash

      $old = 'packages/Unda22.dev-1.0.0-alpha.6-full.nupkg'
      $update = Get-UndaInstalledRelease @options -Installer Setup -PreviousPackageHash ('C' * 64)
      $update.Entries[$old] | Should -BeExactly ('C' * 64)
      $update.Entries['Update.exe'] | Should -BeExactly $options.HelperHash
      $update.Entries["packages/$package"] | Should -BeExactly $first.Entries[$cached]
      $update.Entries.ContainsKey($cached) | Should -BeFalse
      $update.Entries.ContainsKey('.msi-installed') | Should -BeFalse
   }

   It 'cannot validate a Setup update without the original cache digest' {
      { Get-UndaInstalledRelease @options -Installer Setup } | Should -Throw '*original package*'
   }

   It 'refuses to treat an update as a fresh installation when an input is missing' {
      { Get-UndaInstalledRelease -Root $root -Installer Msi } | Should -Throw '*installed version*'
      { Get-UndaInstalledRelease -Root $root -Installer Setup -HelperHash $options.HelperHash } | Should -Throw '*installed version*'
      { Get-UndaInstalledRelease -Root $root -Installer Setup -InstalledVersion $options.InstalledVersion } | Should -Throw '*original helper*'
      { Get-UndaInstalledRelease @options -Installer Msi -PreviousPackageHash ('C' * 64) } | Should -Throw '*original package*'
   }

   It 'rejects <Problem> on disk even when the release metadata matches' -ForEach @(
      @{ Problem = 'missing package'; Name = 'packages/old.nupkg'; Missing = $true }
      @{ Problem = 'changed player'; Name = 'current/Unda22.exe'; Missing = $false }
      @{ Problem = 'extra package'; Name = 'packages/foreign.nupkg'; Missing = $false }
      @{ Problem = 'nonempty lock'; Name = 'packages/.velopack_lock'; Missing = $false }
   ) {
      $directory = New-Item -ItemType Directory -Path "$root/installed"
      $null = New-Item -ItemType Directory -Path "$directory/current", "$directory/packages"
      $entries = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
      foreach($path in 'current/Unda22.exe', 'packages/old.nupkg')
      {
         Set-Content -LiteralPath "$directory/$path" -Value $path
         $entries.Add($path, (Get-FileHash -LiteralPath "$directory/$path").Hash)
      }
      $null = New-Item -ItemType File -Path "$directory/packages/.velopack_lock"
      { Assert-UndaInstalledPayload -Directory $directory -Entries $entries } | Should -Throw '*velopack_lock*'
      Assert-UndaInstalledPayload -Directory $directory -Entries $entries -AllowLock
      if($Missing) { Remove-Item -LiteralPath "$directory/$Name" }
      else { Set-Content -LiteralPath "$directory/$Name" -Value 'changed' }
      { Assert-UndaInstalledPayload -Directory $directory -Entries $entries -AllowLock } | Should -Throw '*installed*'
   }

   It 'refuses an invalid update from <Version>' -ForEach @(
      @{ Version = '1.0.0-alpha.7' }
      @{ Version = '1.0.0-alpha.8' }
      @{ Version = '1.0.0-nightly.20261217' }
      @{ Version = '0.9.0' }
   ) {
      $options.InstalledVersion = $Version
      { Get-UndaInstalledRelease @options -Installer Msi } | Should -Throw '*newer release on the same channel*'
   }

   It 'rejects a mislabeled build record' {
      $record.release.Id = 'Unda22'
      $record | ConvertTo-Json | Set-Content -LiteralPath $build
      { Get-UndaInstalledRelease @options -Installer Msi } | Should -Throw '*update build record*'
   }
}

Describe 'Windows Installer version ordering' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   }

   It 'agrees with the player on supported releases and ordering in each channel' {
      $cases = Get-Content -LiteralPath "$PSScriptRoot/references/windows-versions.json" -Raw | ConvertFrom-Json
      foreach($channel in 'stable', 'dev', 'nightly')
      {
         $previous = $null
         foreach($value in $cases.$channel)
         {
            $release = Get-UndaRelease "v$value"
            $release.Channel | Should -BeExactly $channel -Because $value
            $version = [version](Get-UndaMsiVersion $release)
            if($previous) { $version.CompareTo($previous) | Should -Be 1 -Because $value }
            $previous = $version
         }
      }
      foreach($value in $cases.invalid)
      {
         { Get-UndaMsiVersion (Get-UndaRelease "v$value") } | Should -Throw -Because $value
      }
   }

   It 'uses an independent increasing MSI version across the nightly year boundary' {
      $first = Get-UndaRelease 'v1.0.0-nightly.20261231'
      $second = Get-UndaRelease 'v1.0.0-nightly.20270101'
      $first.Id | Should -BeExactly 'Unda22.nightly'
      $first.Channel | Should -BeExactly 'nightly'
      [version](Get-UndaMsiVersion $second) | Should -BeGreaterThan ([version](Get-UndaMsiVersion $first))
      { Get-UndaMsiVersion (Get-UndaRelease 'v1.0.0-nightly.20260229') } | Should -Throw
   }

   It 'requires both semantic and Windows Installer versions to advance on the same Nightly channel' {
      $current = 'v1.0.1-nightly.20261217'
      Test-UndaUpgrade $current 'v1.0.2-nightly.20261216' | Should -BeFalse
      Test-UndaUpgrade $current 'v1.0.2-nightly.20261217' | Should -BeFalse
      Test-UndaUpgrade $current 'v1.0.0-nightly.20261218' | Should -BeFalse
      Test-UndaUpgrade $current 'v1.0.2-nightly.20261218' | Should -BeTrue
      Test-UndaUpgrade $current 'v1.1.0-nightly.20261217' | Should -BeTrue
   }

   It 'distinguishes the two development previews from legacy 1.0.0.0 using the first three fields' {
      Get-UndaMsiVersion (Get-UndaRelease 'v1.0.0-alpha.0.8') | Should -BeExactly '1.0.8.0'
      Get-UndaMsiVersion (Get-UndaRelease 'v1.0.0-alpha.0.9') | Should -BeExactly '1.0.9.0'
   }

   It 'keeps the stable channel independent and preserves <Tag>' -ForEach @(
      @{ Tag = 'v1.0.0'; Expected = '1.0.0.0' }
      @{ Tag = 'v2.3.4'; Expected = '2.3.4.0' }
      @{ Tag = 'v255.255.65535'; Expected = '255.255.65535.0' }
   ) {
      Get-UndaMsiVersion (Get-UndaRelease $Tag) | Should -BeExactly $Expected
   }

   It 'orders the transitions across preview, alpha, beta, candidate, patch, minor and major' {
      $previous = [version]'1.0.0'
      foreach($tag in 'v1.0.0-alpha.0.1', 'v1.0.0-alpha.0.99', 'v1.0.0-alpha.1', 'v1.0.0-alpha.199',
         'v1.0.0-beta.0.1', 'v1.0.0-beta.2', 'v1.0.0-beta.10', 'v1.0.0-beta.199', 'v1.0.0-rc.0.1',
         'v1.0.0-rc.1', 'v1.0.0-rc.199', 'v1.0.1-alpha.0.1', 'v1.0.64-rc.199', 'v1.1.0-alpha.0.1',
         'v1.255.64-rc.199', 'v2.0.0-alpha.0.1')
      {
         $current = [version](Get-UndaMsiVersion (Get-UndaRelease $tag))
         $current.Build | Should -BeLessOrEqual 65535
         $previous.CompareTo([version]$current.ToString(3)) | Should -Be -1 -Because $tag
         $previous = [version]$current.ToString(3)
      }
   }

   It 'rejects unrepresentable or ambiguous MSI version <_> before packing' -ForEach @(
      'v256.1.1', 'v1.256.0', 'v1.0.65536', 'v999999999999999999999999999.0.0', 'v1.0.65-alpha.1',
      'v1.0.0-rc.0.100', 'v1.0.0-beta.200', 'v1.0.0-alpha.0', 'v1.0.0-alpha.0.0',
      'v1.0.0-alpha.1.1', 'v1.0.0-Alpha.1', 'v1.0.0-nightly.1'
   ) {
      { Get-UndaMsiVersion (Get-UndaRelease $_) } | Should -Throw '*MSI version*'
   }
}

Describe 'Desktop output isolation' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   }

   It 'distinguishes missing, added, changed and removed local <File> files' -ForEach @(
      @{ File = 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.exe' }
      @{ File = 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.Core.dll' }
      @{ File = 'src/Unda22/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/Unda22.deps.json' }
      @{ File = 'src/Unda22/obj/project.assets.json' }
      @{ File = 'tests/Unda22.UiTests/obj/project.assets.json' }
   ) {
      $filePath = Join-Path $TestDrive $File
      @((Get-UndaDesktopSnapshot -Root $TestDrive)) | Should -BeNullOrEmpty
      $null = New-Item -ItemType Directory -Path (Split-Path $filePath -Parent) -Force
      'first' | Set-Content -LiteralPath $filePath
      $before = @(Get-UndaDesktopSnapshot -Root $TestDrive)
      $before | Should -HaveCount 1
      'other' | Set-Content -LiteralPath $filePath
      (Get-UndaDesktopSnapshot -Root $TestDrive) | Should -Not -BeExactly $before[0]
      Remove-Item -LiteralPath $filePath
      @((Get-UndaDesktopSnapshot -Root $TestDrive)) | Should -BeNullOrEmpty
   }
}

Describe 'Velopack signing boundary' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   }

   BeforeEach {
      $script:root = (New-Item -ItemType Directory -Path "$TestDrive/with spaces $([guid]::NewGuid().ToString('N'))").FullName
      $script:release = Get-UndaRelease 'v1.0.0-alpha.0.1'
      $script:scratch = (New-Item -ItemType Directory -Path "$root/packing/temp.1/PreprocessPackDirWin").FullName
      $null = New-Item -ItemType Directory -Path "$root/app"
      $script:stub = "$scratch/Unda22 Dev_ExecutionStub.exe"
      Set-Content -LiteralPath $stub -Value 'stub'
      Set-Content -LiteralPath "$root/app/Unda22.exe" -Value 'original'
      Set-Content -LiteralPath "$root/preserved.json" -Value '[]'
      Set-Content -LiteralPath "$root/owned.txt" -Value 'app\Unda22.exe'
      Set-Content -LiteralPath "$root/stage.json" -Value 'origin'
   }

   It 'recognizes the generated files for each channel, including spaces in the development name' {
      Get-UndaHelper -Run $root -Release $release -File $stub | Should -BeExactly 'launcher'
      Set-Content -LiteralPath "$scratch/Squirrel.exe" -Value 'updater'
      Get-UndaHelper -Run $root -Release $release -File "$scratch/Squirrel.exe" | Should -BeExactly 'updater'
      $stable = Get-UndaRelease 'v1.0.0'
      Set-Content -LiteralPath "$root/packing/temp.1/Unda22-stable.msi" -Value 'msi'
      Get-UndaHelper -Run $root -Release $stable -File "$root/packing/temp.1/Unda22-stable.msi" | Should -BeExactly 'msi'
      Set-Content -LiteralPath "$root/packing/temp.1/Unda22-stable-Setup.exe" -Value 'setup'
      Get-UndaHelper -Run $root -Release $stable -File "$root/packing/temp.1/Unda22-stable-Setup.exe" | Should -BeExactly 'installer'
   }

   It 'refuses a callback for <_>' -ForEach @(
      'app/Unda22.exe', 'app/Squirrel.exe', 'packing/temp.1/PreprocessPackDirWin/Other_ExecutionStub.exe',
      'packing/temp.1/PreprocessPackDirWin/Unda22_ExecutionStub.exe', 'packing/temp.1/Unda22-stable-Setup.exe',
      'packing/temp.1/PreprocessPackDirWin/coreclr.dll', 'packing/temp.1/Update.exe'
   ) {
      $file = Join-Path $root $_
      Set-Content -LiteralPath $file -Value 'changed'
      { Get-UndaHelper -Run $root -Release $release -File $file } | Should -Throw '*signing target*'
   }

   It 'detects a change to <_> before the first signature' -ForEach @(
      'app/Unda22.exe', 'app/App.xbf', 'app/new.dll', 'owned.txt', 'preserved.json', 'stage.json'
   ) {
      $digest = Get-UndaStageDigest -Run $root
      $digest | Should -Match '^[A-F0-9]{64}$'
      Set-Content -LiteralPath (Join-Path $root $_) -Value 'changed'
      Get-UndaStageDigest -Run $root | Should -Not -BeExactly $digest
   }

   It 'refuses an altered stage before invoking any packaging tools' {
      $digest = Get-UndaStageDigest -Run $root
      Set-Content -LiteralPath "$root/app/Unda22.exe" -Value 'changed'
      { & "$PSScriptRoot/../tools/Complete-Package.ps1" -Run $root -StageHash $digest -Tag 'v1.0.0-alpha.0.1' } |
         Should -Throw '*stage changed*'
      Test-Path -LiteralPath "$root/hooks" | Should -BeFalse
   }

   It 'never enters local rehearsal for a stable application' {
      { & "$PSScriptRoot/../tools/New-PackageStage.ps1" -Tag 'v1.0.0' } | Should -Throw '*prerelease*'
      { & "$PSScriptRoot/../tools/Complete-Package.ps1" -Run $root -StageHash ('0' * 64) -Tag 'v1.0.0' } |
         Should -Throw '*prerelease*'
   }

   It 'rejects a successful signer exit without an actual signature' {
      $signer = Join-Path $root 'empty.ps1'
      Set-Content -LiteralPath $signer -Value 'param([string]$FilePath) exit 0'
      Mock Get-AuthenticodeSignature -ModuleName WindowsPackage { @{ Status = 'NotSigned' } }
      $hash = (Get-FileHash -LiteralPath $signer).Hash
      { Invoke-UndaSigner -File $stub -Signer $signer -SignerHash $hash } | Should -Throw '*valid signature*'
      Should -Invoke Get-AuthenticodeSignature -ModuleName WindowsPackage -Times 2 -Exactly
   }

   It 'refuses to re-sign a binary belonging to any publisher' {
      $signer = Join-Path $root 'fail.ps1'
      Set-Content -LiteralPath $signer -Value 'throw "Unexpected signer call"'
      Mock Get-AuthenticodeSignature -ModuleName WindowsPackage { @{ Status = 'Valid' } }
      $hash = (Get-FileHash -LiteralPath $signer).Hash
      { Invoke-UndaSigner -File $stub -Signer $signer -SignerHash $hash } | Should -Throw '*replace*'
   }

   It 'accepts only the same launcher and updater in the full package and the portable archive' {
      $null = New-Item -ItemType Directory -Path "$root/hooks", "$root/portable", "$root/full/lib/app"
      foreach($name in 'launcher', 'updater', 'installer', 'msi')
      {
         Set-Content -LiteralPath "$root/$name" -Value $name
         $hash = (Get-FileHash -LiteralPath "$root/$name").Hash
         Set-Content -NoNewline -LiteralPath "$root/hooks/$name.sha256" -Value $hash
      }
      Copy-Item -LiteralPath "$root/launcher" -Destination "$root/portable/Unda22 Dev.exe"
      Copy-Item -LiteralPath "$root/launcher" -Destination "$root/full/lib/app/Unda22 Dev_ExecutionStub.exe"
      Copy-Item -LiteralPath "$root/updater" -Destination "$root/portable/Update.exe"
      Copy-Item -LiteralPath "$root/updater" -Destination "$root/full/lib/app/Squirrel.exe"
      $inputs = @{
         Run       = $root
         Release   = $release
         Installer = "$root/installer"
         Msi       = "$root/msi"
         Portable  = "$root/portable.zip"
         Full      = "$root/full.nupkg"
      }
      [IO.Compression.ZipFile]::CreateFromDirectory("$root/portable", $inputs.Portable)
      [IO.Compression.ZipFile]::CreateFromDirectory("$root/full", $inputs.Full)
      { Assert-UndaHelperDigest @inputs } | Should -Not -Throw
      foreach($fault in 'portable/Unda22 Dev.exe', 'portable/Update.exe', 'full/lib/app/Unda22 Dev_ExecutionStub.exe', 'full/lib/app/Squirrel.exe')
      {
         $part = $fault.Split('/')[0]
         $original = $inputs[$part]
         $file = "$root/$fault"
         $bytes = [IO.File]::ReadAllBytes($file)
         Set-Content -LiteralPath $file -Value 'changed'
         $inputs[$part] = "$root/$([guid]::NewGuid()).zip"
         [IO.Compression.ZipFile]::CreateFromDirectory("$root/$part", $inputs[$part])
         { Assert-UndaHelperDigest @inputs } | Should -Throw '*changed after*'
         $inputs[$part] = $original
         [IO.File]::WriteAllBytes($file, $bytes)
      }
      Set-Content -LiteralPath $inputs.Msi -Value 'changed'
      { Assert-UndaHelperDigest @inputs } | Should -Throw '*MSI changed*'
      Set-Content -LiteralPath $inputs.Msi -Value 'msi'
      Set-Content -LiteralPath $inputs.Installer -Value 'changed'
      { Assert-UndaHelperDigest @inputs } | Should -Throw '*Installer changed*'
      Set-Content -LiteralPath "$root/hooks/unexpected" -Value 'extra'
      { Assert-UndaHelperDigest @inputs } | Should -Throw '*receipts*'
   }

   It 'never passes a file to a changed shared signer' {
      $signer = Join-Path $root 'signer.ps1'
      Set-Content -LiteralPath $signer -Value 'throw "Signer was invoked"'
      { Invoke-UndaSigner -File $stub -Signer $signer -SignerHash ('0' * 64) } | Should -Throw '*signer digest*'
   }
}
