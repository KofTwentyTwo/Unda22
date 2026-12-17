# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   Import-Module (Join-Path $PSScriptRoot '../tools/WindowsTransfer.psm1') -Force
}

Describe 'Private package transfer' {
   BeforeEach {
      $script:tag = 'v1.0.0-alpha.0.1'
      $script:source = (New-Item -ItemType Directory -Path "$TestDrive/build $([guid]::NewGuid().ToString('N'))").FullName
      $script:archive = Join-Path $source 'handoff.zip'
      $script:folder = Join-Path $source 'other runner'
      $null = New-Item -ItemType Directory -Path "$source/app"
      $entries = foreach($binary in 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll', 'runtime.dll')
      {
         $file = Join-Path $source "app/$binary"
         Set-Content -LiteralPath $file -Value $binary
         @{ path = $file; relativePath = "app/$binary"; owned = $binary -ne 'runtime.dll'; sha256 = (Get-FileHash $file).Hash }
      }
      $entries | ConvertTo-Json | Set-Content -LiteralPath "$source/preserved.json"
      $entries.Where({ $_.owned }) | ForEach-Object { $_.relativePath.Replace('/', '\') } | Set-Content -LiteralPath "$source/owned.txt"
      Set-Content -LiteralPath "$source/app/MainWindow.xbf" -Value 'compiled markup'
      Set-Content -LiteralPath "$source/local.log" -Value 'private local diagnostic'
      $origin = @{ revision = 'a' * 40; build = 'local unsigned rehearsal'; dirty = $true; workflowRun = $null }
      $script:native = @{ passed = $true; content = 2; engine = 1 }
      @{ tag = $tag; origin = $origin; native = $native } | ConvertTo-Json | Set-Content -LiteralPath "$source/stage.json"
      Mock -ModuleName WindowsTransfer Assert-UndaVersion {}
      Mock -ModuleName WindowsTransfer Get-UndaPackageOrigin {
         @{ revision = 'a' * 40; build = 'local unsigned rehearsal'; dirty = $true; workflowRun = $null }
      }
      $script:build = @{ Run = $source; Archive = $archive; Tag = $tag; StageHash = Get-UndaStageDigest $source }
      $script:receive = @{ Archive = $archive; Tag = $tag; Destination = $folder }
   }

   It 'checks reproducibility across folders and detects a <Change> file' -ForEach @(
      @{ Change = 'modified'; Edit = { Add-Content -LiteralPath "$folder/app/runtime.dll" -Value 'changed' } }
      @{ Change = 'renamed'; Edit = { Rename-Item -LiteralPath "$folder/app/MainWindow.xbf" -NewName 'Other.xbf' } }
      @{ Change = 'new'; Edit = { Set-Content -LiteralPath "$folder/app/additional.txt" -Value 'extra' } }
   ) {
      $null = New-Item -ItemType Directory -Path $folder
      Copy-Item -LiteralPath "$source/app" -Destination $folder -Recurse
      $expected = Get-UndaStageDigest -Run $source -ApplicationOnly
      (Get-UndaStageDigest -Run $folder -ApplicationOnly) | Should -BeExactly $expected
      $expected | Should -Not -BeExactly $build.StageHash
      . $Edit
      (Get-UndaStageDigest -Run $folder -ApplicationOnly) | Should -Not -BeExactly $expected
   }

   It 'moves one build to two workspaces without persisting original paths or job-local files' {
      $digest = Export-UndaTransfer @build
      $digest | Should -BeExactly (Get-FileHash $archive).Hash
      $bundle = [IO.Compression.ZipFile]::OpenRead($archive)
      try
      {
         $bundle.Entries.FullName | Should -Not -Contain 'local.log'
         $reader = [IO.StreamReader]::new($bundle.GetEntry('catalog.json').Open())
         try { $reader.ReadToEnd() | Should -Not -Match '"path"\s*:' }
         finally { $reader.Dispose() }
      }
      finally { $bundle.Dispose() }
      foreach($job in 'verification', 'packaging')
      {
         $receive.Destination = Join-Path $folder $job
         $stage = Import-UndaTransfer @receive -Digest $digest
         $stage.StageHash | Should -BeExactly (Get-UndaStageDigest $stage.Run)
         $record = Get-Content "$($stage.Run)/stage.json" -Raw | ConvertFrom-Json
         $record.native.content | Should -Be 2
         $record.native.engine | Should -Be 1
         $manifest = Get-Content "$($stage.Run)/preserved.json" -Raw | ConvertFrom-Json
         foreach($item in $manifest)
         {
            $item.path | Should -BeExactly ([IO.Path]::GetFullPath("$($stage.Run)/$($item.relativePath)"))
            (Get-FileHash $item.path).Hash | Should -BeExactly $item.sha256
         }
         (Get-FileHash "$($stage.Run)/app/MainWindow.xbf").Hash | Should -BeExactly (Get-FileHash "$source/app/MainWindow.xbf").Hash
         Test-Path "$($stage.Run)/local.log" | Should -BeFalse
      }
   }

   It 'passes the imported player to the desktop job and stops on its nonzero exit' {
      $tools = (New-Item -ItemType Directory -Path "$source/tools").FullName
      foreach($name in 'WindowsTransfer.psm1', 'Delivery.psm1', 'WindowsPackage.psm1')
      {
         Copy-Item -LiteralPath "$PSScriptRoot/../tools/$name" -Destination $tools
      }
      @'
param([switch]$Desktop, [string]$Player)
if(!$Desktop -or $args.Count -or !(Test-Path -LiteralPath $Player -PathType Leaf)) { exit 23 }
$Player | Set-Content -LiteralPath "$PSScriptRoot/player.txt"
exit 17
'@ | Set-Content -LiteralPath "$tools/Test-Windows.ps1"
      $isolated = Import-Module "$tools/WindowsTransfer.psm1" -PassThru -Scope Local -Prefix Fixture
      try
      {
         { & $isolated { param($Root) Invoke-StageSuite -Run $Root } $source } | Should -Throw '*17*'
         Get-Content -LiteralPath "$tools/player.txt" | Should -BeExactly (Join-Path $source 'app/Unda22.exe')
         Test-Path -LiteralPath "$source/render" | Should -BeFalse
      }
      finally { Remove-Module -ModuleInfo $isolated }
   }

   Context 'Verification before signing' {
      BeforeEach {
         $script:digest = Export-UndaTransfer @build
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {
            $stage = Get-Content -LiteralPath "$Run/stage.json" -Raw | ConvertFrom-Json
            [pscustomobject]@{
               engine       = $stage.native.engine
               content      = $stage.native.content
               engineSHA256 = (Get-FileHash -LiteralPath "$Run/app/unda22_engine.dll").Hash
            }
         }
      }

      It 'returns only the original archive digest after running the suites on the imported workspace' {
         $approved = @(Test-UndaTransfer @receive -Digest $digest)
         $approved.Count | Should -Be 1
         $approved[0] | Should -BeExactly $digest
         Should -Invoke -ModuleName WindowsTransfer Invoke-StageSuite -Times 1 -Exactly -ParameterFilter { $Run -eq $folder }
      }

      It 'never launches a player with a mismatched archive digest' {
         { Test-UndaTransfer @receive -Digest ('F' * 64) } | Should -Throw '*transfer digest mismatch*'
         Should -Invoke -ModuleName WindowsTransfer Invoke-StageSuite -Times 0 -Exactly
      }

      It 'rejects a failed suite' {
         Mock -ModuleName WindowsTransfer Invoke-StageSuite { throw 'Desktop verification failed.' }
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*Desktop verification failed*'
      }

      It 'rejects changes to compiled markup after a successful launch' {
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {
            Set-Content -LiteralPath "$Run/app/MainWindow.xbf" -Value 'replaced'
            @{ engine = 1; content = 2; engineSHA256 = (Get-FileHash "$Run/app/unda22_engine.dll").Hash }
         }
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*stage changed*'
      }

      It 'rejects an archive replaced during testing' {
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {
            Add-Content -LiteralPath "$archive" -Value 'replaced'
            @{ engine = 1; content = 2; engineSHA256 = (Get-FileHash "$Run/app/unda22_engine.dll").Hash }
         }
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*archive changed*'
      }

      It 'rejects a render from a different <field>' -ForEach @(
         @{ field = 'engine'; value = 2 }
         @{ field = 'content'; value = 1 }
         @{ field = 'engineSHA256'; value = 'F' * 64 }
      ) {
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {
            $proof = @{ engine = 1; content = 2; engineSHA256 = (Get-FileHash "$Run/app/unda22_engine.dll").Hash }
            $proof[$field] = $value
            $proof
         }
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*staged engine*'
      }

      It 'rejects a checkout that changed while testing' {
         $marker = Join-Path $folder 'stage.json'
         Mock -ModuleName WindowsTransfer Get-UndaPackageOrigin {
            $revision = if(Test-Path -LiteralPath $marker) { 'b' * 40 } else { 'a' * 40 }
            @{ revision = $revision; build = 'local unsigned rehearsal'; dirty = $true; workflowRun = $null }
         }
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*checkout*'
         Should -Invoke -ModuleName WindowsTransfer Invoke-StageSuite -Times 1 -Exactly
      }

      It 'refuses a stable version during an unsigned local rehearsal' {
         $receive.Tag = 'v1.0.0'
         { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*prerelease*'
         Test-Path $folder | Should -BeFalse
      }

      It 'keeps signing credentials out of the verification host' {
         $previous = $env:AZURE_CLIENT_SECRET
         try
         {
            $env:AZURE_CLIENT_SECRET = 'unexpected'
            { Test-UndaTransfer @receive -Digest $digest } | Should -Throw '*signing credentials*'
            Test-Path $folder | Should -BeFalse
         }
         finally { $env:AZURE_CLIENT_SECRET = $previous }
      }
   }

   It 'refuses changed inputs even when a binary catalog does not cover the file' {
      Set-Content -LiteralPath "$source/app/MainWindow.xbf" -Value 'different markup'
      { Export-UndaTransfer @build } | Should -Throw '*stage changed*'
      Test-Path $archive | Should -BeFalse
   }

   It 'refuses a different transfer before creating an output directory' {
      $digest = Export-UndaTransfer @build
      Add-Content -LiteralPath $archive -Value 'altered'
      { Import-UndaTransfer @receive -Digest $digest } | Should -Throw '*digest*'
      Test-Path $folder | Should -BeFalse
   }

   It 'refuses a stale tag, wrong phase or different build run' {
      $digest = Export-UndaTransfer @build
      { Import-UndaTransfer @receive -Digest $digest -Distribution } | Should -Throw '*phase*'
      $receive.Tag = 'v1.0.0-alpha.0.2'
      { Import-UndaTransfer @receive -Digest $digest } | Should -Throw '*workflow*'
      $receive.Tag = $tag
      Mock -ModuleName WindowsTransfer Get-UndaPackageOrigin {
         @{ revision = 'a' * 40; build = 'Gitea Actions'; dirty = $false; workflowRun = 312 }
      }
      { Import-UndaTransfer @receive -Digest $digest -Gitea } | Should -Throw '*workflow*'
   }

   It 'never overwrites the previous transfer or an existing workspace' {
      $digest = Export-UndaTransfer @build
      { Export-UndaTransfer @build } | Should -Throw
      (Get-FileHash $archive).Hash | Should -BeExactly $digest
      $null = New-Item -ItemType Directory -Path $folder
      Set-Content -LiteralPath "$folder/kept.txt" -Value 'kept'
      { Import-UndaTransfer @receive -Digest $digest } | Should -Throw
      (Get-Content "$folder/kept.txt") | Should -BeExactly 'kept'
   }

   It 'rejects a changed <Name> inside a newly hashed archive' -ForEach @(
      @{ Name = 'app/runtime.dll' }
      @{ Name = 'app/Unda22.dll' }
   ) {
      $null = Export-UndaTransfer @build
      $bundle = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Update)
      try
      {
         $bundle.GetEntry($Name).Delete()
         $writer = [IO.StreamWriter]::new($bundle.CreateEntry($Name).Open())
         try { $writer.Write('altered') }
         finally { $writer.Dispose() }
      }
      finally { $bundle.Dispose() }
      { Import-UndaTransfer @receive -Digest (Get-FileHash $archive).Hash } | Should -Throw '*catalog binary changed*'
   }

   It 'refuses invalid native metadata for <Field>' -ForEach @(
      @{ Field = 'content'; Value = 0 }
      @{ Field = 'engine'; Value = '1' }
      @{ Field = 'passed'; Value = $false }
      @{ Field = 'passed'; Value = 'true' }
   ) {
      $native[$Field] = $Value
      @{ tag = $tag; origin = $origin; native = $native } | ConvertTo-Json | Set-Content -LiteralPath "$source/stage.json"
      $build.StageHash = Get-UndaStageDigest $source
      { Export-UndaTransfer @build } | Should -Throw '*native content probe*'
      Test-Path $archive | Should -BeFalse
   }

   It 'refuses to attribute a different <_> to a successful probe' -ForEach 'unda22_engine.dll', 'unda22_player.dll' {
      $null = New-Item -ItemType Directory -Path "$source/native"
      Copy-Item -Path "$source/app/unda22_*.dll" -Destination "$source/native"
      Set-Content -LiteralPath "$source/native/$_" -Value 'new binary'
      { Assert-UndaNativeBuild -PublishDirectory "$source/app" -NativeDirectory "$source/native" } | Should -Throw '*native build*'
   }

   It 'resolves a relative output against the current PowerShell location' {
      Push-Location -LiteralPath $source
      try
      {
         $build.Archive = "$([guid]::NewGuid()).zip"
         $digest = Export-UndaTransfer @build
         (Get-FileHash -LiteralPath (Join-Path $source $build.Archive)).Hash | Should -BeExactly $digest
      }
      finally { Pop-Location }
   }

   It 'rejects an unexpected or ambiguous entry <Name> before extraction' -ForEach @(
      @{ Name = 'app/../sibling' }
      @{ Name = 'app/UNDA22.dll' }
      @{ Name = 'app/Unda22.exe:side' }
      @{ Name = 'app/dir./test' }
      @{ Name = 'app\other.dll' }
      @{ Name = 'hooks/extra.txt' }
      @{ Name = 'preserved.json' }
      @{ Name = 'app/CON.txt' }
   ) {
      $null = Export-UndaTransfer @build
      $bundle = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Update)
      try { $null = $bundle.CreateEntry($Name) }
      finally { $bundle.Dispose() }
      { Import-UndaTransfer @receive -Digest (Get-FileHash $archive).Hash } | Should -Throw '*entry*'
      Test-Path $folder | Should -BeFalse
   }
}
