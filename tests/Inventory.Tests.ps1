# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
   Import-Module (Join-Path $PSScriptRoot '../tools/PackageInventory.psm1') -Force
}

Describe 'Package restore identity' {
   BeforeEach {
      $script:work = (New-Item -ItemType Directory -Path "$TestDrive/$([guid]::NewGuid().ToString('N'))").FullName
      $script:folder = (New-Item -ItemType Directory -Path "$work/obj/Unda22").FullName
      $script:assetsFile = Join-Path $folder 'project.assets.json'
      $script:version = '1.0.0-alpha.0.1'
      $script:graph = @{
         project   = @{
            version = $version
            restore = @{
               projectName           = 'Unda22'
               restoreLockProperties = @{ restoreLockedMode = $true }
            }
         }
         libraries = @{ "Unda22.Core/$version" = @{ type = 'project' }; "Unda22.Graphics/$version" = @{ type = 'project' } }
         targets   = @{ 'net10.0-windows10.0.19041.0/win-x64' = @{} }
      }
   }

   It 'uses the isolated locked application graph' {
      $graph | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $assetsFile
      (Read-UndaPackageRestore -BuildDirectory $work -Version $version).project.version | Should -BeExactly $version
   }

   It 'does not fall back to the desktop restore when the package graph is missing' {
      { Read-UndaPackageRestore -BuildDirectory $work -Version $version } | Should -Throw '*project.assets.json*'
   }

   It 'rejects the <Fault> graph before generating a package inventory' -ForEach @(
      @{ Fault = 'desktop version'; Edit = { $graph.project.version = '1.0.0-dev' } }
      @{ Fault = 'test project'; Edit = { $graph.project.restore.projectName = 'Unda22.UiTests' } }
      @{ Fault = 'unlocked'; Edit = { $graph.project.restore.restoreLockProperties.restoreLockedMode = $false } }
      @{ Fault = 'text instead of lock flag'; Edit = { $graph.project.restore.restoreLockProperties.restoreLockedMode = 'false' } }
      @{ Fault = 'stale Core'; Edit = { $graph.libraries.Remove("Unda22.Core/$version"); $graph.libraries['Unda22.Core/1.0.0-dev'] = @{ type = 'project' } } }
      @{ Fault = 'missing Graphics'; Edit = { $graph.libraries.Remove("Unda22.Graphics/$version") } }
      @{ Fault = 'wrong architecture'; Edit = { $graph.targets = @{ 'net10.0-windows10.0.19041.0/win-arm64' = @{} } } }
   ) {
      . $Edit
      $graph | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $assetsFile
      { Read-UndaPackageRestore -BuildDirectory $work -Version $version } | Should -Throw '*package restore*'
   }
}

Describe 'Published native attribution' {
   BeforeEach {
      $script:cache = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $script:id = 'Example.Drawing/2.1.0'
      $script:path = 'runtimes-framework/win-x64/native/Drawing.dll'
      $script:leaf = "$cache/Drawing.dll"
      $script:components = @(@{
            type = 'application'; name = 'Drawing'
            properties = @(@{ name = 'syft:location:0:path'; value = '/Drawing.dll' })
         })
      $script:assets = @{
         packageFolders = @{ $cache = @{} }
         libraries      = @{ $id = @{ type = 'package'; files = @($path) } }
      }
      $script:deps = @{ libraries = @{} }
      $null = New-Item -ItemType Directory -Path (Split-Path -Parent "$cache/$id/$path")
      Set-Content -LiteralPath "$cache/$id/$path" -Value 'package'
      Copy-Item -LiteralPath "$cache/$id/$path" -Destination $leaf
   }

   It 'recognizes a framework DLL absent from deps.json by matching the locked package bytes' {
      (Get-UndaNativeOwner $cache $components $assets $deps)['Drawing.dll'] | Should -BeExactly $id
   }

   It 'rejects a filename match with different bytes' {
      Set-Content -LiteralPath $leaf -Value 'unknown'
      { Get-UndaNativeOwner $cache $components $assets $deps } | Should -Throw '*No matching locked native binary*'
   }

   It 'rejects a second package claiming identical bytes' {
      $assets.libraries['Other/1'] = $assets.libraries[$id]
      $null = New-Item -ItemType Directory -Path (Split-Path -Parent "$cache/Other/1/$path")
      Copy-Item -LiteralPath $leaf -Destination "$cache/Other/1/$path"
      { Get-UndaNativeOwner $cache $components $assets $deps } | Should -Throw '*Ambiguous native attribution*'
   }

   It 'rejects locations outside the published files' {
      $components[0].properties[0].value = '/../Drawing.dll'
      { Get-UndaNativeOwner $cache $components $assets $deps } | Should -Throw '*Unexpected native inventory location*'
   }
}

Describe 'Versioned release evidence' {
   BeforeEach {
      Mock Get-UndaPlayerStamp -ModuleName Delivery { @{ Identity = "1.0.0-rc.1+$('a' * 40)"; PublishDate = '2024-02-29' } }
      $script:release = Get-UndaRelease 'v1.0.0-rc.1'
      $script:revision = 'a' * 40
      $script:root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $script:folder = Join-Path $root 'evidence'
      $script:stem = Join-Path $folder 'Unda22.dev-1.0.0-rc.1'
      $null = New-Item -ItemType Directory -Path $folder, "$root/app", "$root/artifacts", "$root/portable/current", "$root/package/lib/app"
      $components = foreach($id in 'Unda22', 'Unda22.Core', 'Unda22.Graphics', 'unda22_engine', 'unda22_player', 'Example')
      {
         @{ type = 'library'; 'bom-ref' = $id; name = $id; version = $release.Version; licenses = @(@{ expression = 'MIT' }) }
      }
      $components += @{
         type       = 'application'
         'bom-ref'  = 'native'
         name       = 'Native binary'
         version    = '2.0'
         properties = @(@{ name = 'unda22:package'; value = 'Example/1.0.0-rc.1' })
         licenses   = @(@{ license = @{ name = 'Example package license' } })
      }
      $deps = @{ libraries = @{ 'Example/1.0.0-rc.1' = @{ type = 'package' } } }
      $deps | ConvertTo-Json -Depth 4 | Set-Content "$root/app/Unda22.deps.json"
      Set-Content -LiteralPath "$root/app/Unda22.exe" -Value 'player'
      Set-Content -LiteralPath "$root/app/MainWindow.xbf" -Value 'duplicate bytes'
      Set-Content -LiteralPath "$root/app/App.xbf" -Value 'duplicate bytes'
      Set-Content -LiteralPath "$folder/THIRD-PARTY-NOTICES.txt" -Value '---- Example/1.0.0-rc.1 ----'
      Copy-Item -LiteralPath "$folder/THIRD-PARTY-NOTICES.txt" -Destination "$root/app"
      $hash = (Get-FileHash "$root/app/Unda22.exe").Hash
      $components += @{ type = 'file'; 'bom-ref' = 'original'; name = 'Unda22.exe'; hashes = @(@{ alg = 'SHA-1'; content = '1' * 40 }, @{ alg = 'SHA-256'; content = $hash }) }
      $bill = @{
         bomFormat    = 'CycloneDX'
         specVersion  = '1.6'
         metadata     = @{ component = @{ 'bom-ref' = 'app'; name = $release.Id; version = $release.Version } }
         components   = $components
         dependencies = @(@{ ref = 'app'; dependsOn = @('original') })
      }
      $bill | ConvertTo-Json -Depth 8 | Set-Content "$root/runtime.cdx.json"
      @{ revision = $revision; release = $release; publishDate = '2024-02-29' } | ConvertTo-Json | Set-Content "$stem.build.json"
      Set-Content -LiteralPath "$stem.md" -Value (Get-UndaReleaseNote $release)
      foreach($dir in 'portable/current', 'package/lib/app')
      {
         Get-ChildItem "$root/app" -File | Copy-Item -Destination "$root/$dir"
      }
      Set-Content -LiteralPath "$root/portable/Unda22 Dev.exe" -Value 'launcher'
      Set-Content -LiteralPath "$root/package/lib/app/Squirrel.exe" -Value 'updater'
      $output = "$root/artifacts"
      Set-Content -LiteralPath "$output/Unda22.dev-dev.msi" -Value 'msi'
      Set-Content -LiteralPath "$root/portable/.portable" -Value '' -NoNewline
      Set-Content -LiteralPath "$output/Unda22.dev-dev-Setup.exe" -Value 'setup'
      $full = "$output/Unda22.dev-1.0.0-rc.1-dev-full.nupkg"
      [IO.Compression.ZipFile]::CreateFromDirectory("$root/portable", "$output/Unda22.dev-dev-Portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$root/package", $full)
      $asset = @{
         Type      = 'Full'
         FileName  = Split-Path -Leaf $full
         Version   = $release.Version
         PackageId = $release.Id
         Size      = (Get-Item $full).Length
         SHA256    = (Get-FileHash $full).Hash
      }
      @{ Assets = @($asset) } | ConvertTo-Json -Depth 4 | Set-Content "$output/releases.dev.json"
      Set-Content -LiteralPath "$output/assets.dev.json", "$output/RELEASES-dev" -Value 'local'
      $script:payload = @(Get-UndaPayload $release $output)
      New-UndaInventory -Run $root -Release $release -Payload $payload
   }

   It 'collects separate inventories bound to Setup, MSI, portable and the full package' {
      (Get-UndaEvidence $release $folder $revision).Count | Should -Be 7
      $ids = foreach($kind in 'setup', 'portable', 'full', 'msi')
      {
         $bill = Get-Content -LiteralPath "$stem-$kind.cdx.json" -Raw | ConvertFrom-Json
         $subject = $payload[@('setup', 'portable', 'full', 'feed', 'msi').IndexOf($kind)]
         $bill.metadata.component.name | Should -BeExactly $subject.Name
         $bill.metadata.component.hashes[0].content | Should -Be (Get-FileHash $subject.FullName).Hash
         $files = @($bill.components | Where-Object type -EQ 'file')
         $files.Count | Should -Be ($kind -eq 'full' ? 6 : 7)
         if($kind -eq 'msi')
         {
            $files.name | Should -Contain '.msi-installed'
            $files.name | Should -Not -Contain '.portable'
         }
         $files.Where({ $_.name -like '*.xbf' }).Count | Should -Be 2
         $files.'bom-ref' | Should -Contain 'original'
         $files.hashes.Count | Should -Be $files.Count
         $files.hashes.alg | Should -Not -Contain 'SHA-1'
         $bill.serialNumber
      }
      ($ids | Sort-Object -Unique).Count | Should -Be 4
   }

   It 'rejects a missing <_> document' -ForEach @('setup', 'portable', 'full', 'msi') {
      Remove-Item -LiteralPath "$stem-$_.cdx.json"
      { Get-UndaEvidence $release $folder $revision } | Should -Throw '*evidence*'
   }

   It 'rejects <_> inside a plausible portable inventory' -ForEach @(
      'an altered digest', 'an unchecked digest', 'a repeated digest', 'an omitted file', 'a repeated file', 'a renamed file',
      'a repeated reference', 'a broken link', 'a missing owner', 'an unknown owner', 'a missing license', 'a blank license', 'a missing library', 'a different subject'
   ) {
      $path = "$stem-portable.cdx.json"
      $bill = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable
      $entry = $bill.components.Where({ $_.name -ceq 'current/Unda22.exe' })[0]
      switch($_)
      {
         'an altered digest' { $entry.hashes[0].content = '0' * 64 }
         'an unchecked digest' { $entry.hashes += @{ alg = 'SHA-1'; content = '0' * 40 } }
         'a repeated digest' { $entry.hashes += $entry.hashes[0] }
         'an omitted file' { $bill.components = @($bill.components.Where({ $_.name -cne 'current/App.xbf' })) }
         'a repeated file' { $bill.components += $entry }
         'a renamed file' { $entry.name = 'current/UNDA22.exe' }
         'a repeated reference' { $entry['bom-ref'] = 'app' }
         'a broken link' { $bill.dependencies[0].dependsOn = @('absent') }
         'a missing owner' { $bill.components.Where({ $_.type -eq 'application' })[0].properties = @() }
         'an unknown owner' { $bill.components.Where({ $_.type -eq 'application' })[0].properties[0].value = 'Absent/1' }
         'a missing license' { $bill.components.Where({ $_.name -eq 'Example' })[0].licenses = @() }
         'a blank license' { $bill.components.Where({ $_.name -eq 'Example' })[0].licenses = @(@{ license = @{ name = ' ' } }) }
         'a missing library' { $bill.components = @($bill.components.Where({ $_.name -ne 'Example' })) }
         'a different subject' { $bill.metadata.component.hashes[0].content = '0' * 64 }
      }
      $bill | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path
      { Get-UndaEvidence $release $folder $revision } | Should -Throw '*inventory*'
   }

   It 'rejects changed contents even if the portable ZIP digest was refreshed' {
      $zip = $payload[1].FullName
      $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Update)
      try
      {
         $archive.GetEntry('current/MainWindow.xbf').Delete()
         $null = $archive.CreateEntry('current/MainWindow.xbf')
      }
      finally { $archive.Dispose() }
      $path = "$stem-portable.cdx.json"
      $bill = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable
      $bill.metadata.component.hashes[0].content = (Get-FileHash $zip).Hash
      $bill | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path
      { Get-UndaEvidence $release $folder $revision } | Should -Throw '*Inventory digest mismatch for current/MainWindow.xbf*'
   }

   It 'rejects a notice that differs from the shipped file' {
      Add-Content -LiteralPath "$folder/THIRD-PARTY-NOTICES.txt" -Value 'unreviewed'
      { Get-UndaEvidence $release $folder $revision } | Should -Throw '*notice*'
   }

   It 'rejects <Fault>' -ForEach @(
      @{ Fault = 'wrong component'; Suffix = 'full.cdx.json'; From = 'Unda22.Core'; To = 'Other' }
      @{ Fault = 'wrong inventory version'; Suffix = 'full.cdx.json'; From = '1.0.0-rc.1'; To = '0.9.0' }
      @{ Fault = 'wrong publish date'; Suffix = 'build.json'; From = '2024-02-29'; To = '2024-03-01' }
      @{ Fault = 'wrong checkout'; Suffix = 'build.json'; From = 'aaaaaaaa'; To = 'bbbbbbbb' }
      @{ Fault = 'wrong identity'; Suffix = 'build.json'; From = 'Unda22.dev'; To = 'Unda22' }
      @{ Fault = 'stale release notes'; Suffix = 'md'; From = '1.0.0-rc.1'; To = '0.1.0' }
   ) {
      $file = $Suffix -like '*.cdx.json' ? "$script:stem-$Suffix" : "$script:stem.$Suffix"
      $text = Get-Content -LiteralPath $file -Raw
      $text | Should -Match ([regex]::Escape($From))
      Set-Content -LiteralPath $file -Value $text.Replace($From, $To)
      { Get-UndaEvidence $script:release $script:folder $script:revision } | Should -Throw ($Suffix -like '*.cdx.json' ? '*inventory*' : '*evidence*')
   }

   It 'never includes a private staging file' {
      Set-Content -LiteralPath "$script:folder/preserved.json" -Value 'unrelated'
      { Get-UndaEvidence $script:release $script:folder $script:revision } | Should -Throw '*evidence*'
   }

   It 'requires the release notes' {
      Remove-Item -LiteralPath "$script:stem.md"
      { Get-UndaEvidence $script:release $script:folder $script:revision } | Should -Throw '*evidence*'
   }
}
