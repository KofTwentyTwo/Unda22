# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/WindowsPackage.psm1') -Force
   Import-Module (Join-Path $PSScriptRoot '../tools/WindowsTransfer.psm1') -Force
   Import-Module (Join-Path $PSScriptRoot '../tools/WindowsExchange.psm1') -Force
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
         $stage.LibraryHashes['Unda22.Core.dll'] | Should -BeExactly (Get-FileHash "$source/app/Unda22.Core.dll").Hash
         $stage.LibraryHashes['Unda22.Graphics.dll'] | Should -BeExactly (Get-FileHash "$source/app/Unda22.Graphics.dll").Hash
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

   It 'detects library changes (<Where>) and leaves the original test output alone' -ForEach @(
      @{ Where = 'before the run'; Calls = 0 }
      @{ Where = 'application'; Calls = 2 }
      @{ Where = 'test copy'; Calls = 2 }
      @{ Where = 'between suites'; Calls = 2 }
   ) {
      $stage = Import-UndaTransfer @receive -Digest (Export-UndaTransfer @build)
      $test = (New-Item -ItemType Directory -Path "$source/fixture").FullName
      Set-Content -LiteralPath "$test/Unda22.Core.dll" -Value 'separate build'
      if($Where -eq 'before the run') { Add-Content -LiteralPath "$folder/app/Unda22.Core.dll" -Value 'changed' }
      Mock -ModuleName WindowsTransfer dotnet {
         if('--list-tests' -in $args) { '    Unda22.Core.Tests.DistributionTests.ReportsLoadedLibraries' }
      }
      Mock -ModuleName WindowsTransfer Assert-StagedResult {
         if($Where -eq 'between suites')
         {
            Add-Content -LiteralPath "$folder/app/Unda22.Graphics.dll" -Value 'changed'
            return
         }
         $target = $Where -eq 'application' ? "$folder/app" : "$source/Core-tests"
         Add-Content -LiteralPath "$target/Unda22.Core.dll" -Value 'changed'
      }
      $inputs = @{
         Application   = "$folder/app"
         LibraryHashes = $stage.LibraryHashes
         CoreTests     = $test
         GraphicsTests = $test
         Results       = $source
      }
      { Test-UndaStagedLibrary @inputs } | Should -Throw '*Changed staged binary*'
      Get-Content -LiteralPath "$test/Unda22.Core.dll" | Should -BeExactly 'separate build'
      { Test-UndaStagedLibrary @inputs } | Should -Throw '*fresh workspace*'
      Should -Invoke -ModuleName WindowsTransfer dotnet -Times $Calls -Exactly
   }

   It 'preserves Unicode discovery evidence and exact test names for both staged suites' {
      $stage = Import-UndaTransfer @receive -Digest (Export-UndaTransfer @build)
      $fixture = (New-Item -ItemType Directory -Path "$source/fixture").FullName
      $caseName = "Notes.Matches(name: F`u{266F} `u{B7} G`u{266F}, level: `u{221E})"
      Mock -ModuleName WindowsTransfer dotnet {
         if('--list-tests' -in $args)
         {
            $suite = [IO.Path]::GetFileNameWithoutExtension($args[1])
            'The following tests are available:'
            "    $suite.$caseName"
         }
      }
      Mock -ModuleName WindowsTransfer Assert-StagedResult {
         $Discovered | Should -BeExactly @("Unda22.$Suite.Tests.$caseName")
      }
      Test-UndaStagedLibrary -Application "$folder/app" -LibraryHashes $stage.LibraryHashes -Results $source `
         -CoreTests $fixture -GraphicsTests $fixture
      foreach($suite in 'Core', 'Graphics')
      {
         $raw = [IO.File]::ReadAllLines("$source/$suite.list", [Text.UTF8Encoding]::new($false, $true))
         $raw[1] | Should -BeExactly "    Unda22.$suite.Tests.$caseName"
      }
      Should -Invoke -ModuleName WindowsTransfer Assert-StagedResult -Times 2 -Exactly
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
         { & $isolated { param($Root) Invoke-StageSuite -Run $Root -LibraryHashes @{} } $source } | Should -Throw '*17*'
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
      { Import-UndaTransfer @receive -Digest $digest -Gitea -WorkflowAttempt 1 } | Should -Throw '*workflow*'
   }

   Context 'Hosted release attempts' {
      BeforeEach {
         $origin = @{ revision = 'a' * 40; build = 'Gitea Actions'; dirty = $false; workflowRun = 312 }
         $script:job = @{
            Tag    = $tag
            Origin = $origin
            Active = @{
               id = 312L; run_attempt = 2L; head_sha = $origin.revision
               event = 'push'; path = "release.yaml@refs/tags/$tag"; status = 'in_progress'
            }
         }
         Mock -ModuleName WindowsTransfer Get-UndaPackageOrigin {
            @{ revision = 'a' * 40; build = 'Gitea Actions'; dirty = $false; workflowRun = 312 }
         }
         @{ tag = $tag; origin = $origin; native = $native; workflowAttempt = 2 } |
            ConvertTo-Json | Set-Content -LiteralPath "$source/stage.json"
         $build.StageHash = Get-UndaStageDigest $source
         $build.Gitea = $true
         $receive.Gitea = $true
      }

      It 'uses only the attempt the job was assigned' {
         $identity = Get-UndaTransferIdentity @job -JobAttempt '2'
         $identity.Gitea | Should -BeTrue
         $identity.Tag | Should -BeExactly $tag
         $identity.WorkflowAttempt | Should -Be 2
         foreach($invalid in '', '1', '3', '0', '02', '2.0', "2`n")
         {
            { Get-UndaTransferIdentity @job -JobAttempt $invalid } | Should -Throw '*job attempt*'
         }
      }

      It 'rejects a matching attempt on an unexpected <Field>' -ForEach @(
         @{ Field = 'id'; Value = 313L }
         @{ Field = 'head_sha'; Value = 'b' * 40 }
         @{ Field = 'event'; Value = 'workflow_dispatch' }
         @{ Field = 'path'; Value = 'release.yaml@refs/heads/main' }
         @{ Field = 'status'; Value = 'completed' }
      ) {
         $job.Active[$Field] = $Value
         { Get-UndaTransferIdentity @job -JobAttempt '2' } | Should -Throw '*inactive release*'
      }

      It 'rejects a missing or different attempt even with a valid stage digest' {
         { Export-UndaTransfer @build } | Should -Throw '*attempt*'
         { Export-UndaTransfer @build -WorkflowAttempt 1 } | Should -Throw '*attempt*'
         Test-Path $archive | Should -BeFalse
      }

      It 'rejects a previous attempt before extraction or desktop verification' {
         $digest = Export-UndaTransfer @build -WorkflowAttempt 2
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {}
         { Test-UndaTransfer @receive -Digest $digest -WorkflowAttempt 3 } | Should -Throw '*attempt*'
         { Import-UndaTransfer @receive -Digest $digest } | Should -Throw '*attempt*'
         Should -Invoke -ModuleName WindowsTransfer Invoke-StageSuite -Times 0 -Exactly
         Test-Path $folder | Should -BeFalse
      }

      It 'verifies and imports independent copies after the build archive is gone' {
         $identity = Get-UndaTransferIdentity @job -JobAttempt '2'
         $hash = Export-UndaTransfer @identity -Archive $archive -Run $source -StageHash $build.StageHash
         $shared = Join-Path $TestDrive 'exchange.zip'
         $verify = Join-Path $TestDrive 'verification.zip'
         $sign = Join-Path $TestDrive 'signing.zip'
         Copy-UndaExchangeArchive -Source $archive -Destination $shared -Digest $hash
         Remove-Item -LiteralPath $archive
         Copy-UndaExchangeArchive -Source $shared -Destination $verify -Digest $hash
         Mock -ModuleName WindowsTransfer Invoke-StageSuite {
            @{ engine = 1; content = 2; engineSHA256 = (Get-FileHash -LiteralPath "$Run/app/unda22_engine.dll").Hash }
         }
         $verified = Test-UndaTransfer @identity -Archive $verify -Digest $hash -Destination $folder
         $verified | Should -BeExactly $hash
         Should -Invoke -ModuleName WindowsTransfer Invoke-StageSuite -Exactly -Times 1 -ParameterFilter { $Run -eq $folder }
         Remove-Item -LiteralPath $verify
         Copy-UndaExchangeArchive -Source $shared -Destination $sign -Digest $verified
         Add-Content -LiteralPath $shared -Value 'changed after Prepare'
         $stage = Import-UndaTransfer @identity -Archive $sign -Digest $verified -Destination "$TestDrive/signer"
         Test-Path -LiteralPath "$($stage.Run)/app/Unda22.exe" | Should -BeTrue
         Add-Content -LiteralPath $sign -Value 'changed before Sign'
         { Import-UndaTransfer @identity -Archive $sign -Digest $verified -Destination "$TestDrive/changed" } | Should -Throw '*digest*'
      }

      Context 'Signing to publication' {
         BeforeEach {
            $digest = Export-UndaTransfer @build -WorkflowAttempt 2
            $sign = Import-UndaTransfer @receive -Digest $digest -WorkflowAttempt 2
            $root = $sign.Run
            foreach($directory in 'hooks', 'artifacts', 'evidence', 'attestations')
            {
               $null = New-Item -ItemType Directory -Path "$root/$directory"
            }
            $script:proofs = foreach($item in 'provenance', 'setup.cdx', 'portable.cdx', 'full.cdx', 'msi.cdx')
            {
               $file = "attestations/Unda22.dev-1.0.0-alpha.0.1-$item.sigstore.json"
               Set-Content -LiteralPath "$root/$file" -Value $item
               $file
            }
            Set-Content -LiteralPath "$root/key.pub" -Value 'public key fixture'
            Set-Content -LiteralPath "$root/private.key" -Value 'must stay local'
            $script:bundle = Join-Path $source 'sealed.zip'
            $script:publish = Join-Path $source 'publisher'
            $script:seal = @{ Run = $root; Archive = $bundle; Tag = $tag; Gitea = $true; Distribution = $true; WorkflowAttempt = 2 }
            $script:open = @{ Archive = $bundle; Tag = $tag; Gitea = $true; Distribution = $true; Destination = $publish }
            # Test the transfer boundary with tiny files. Real signatures are checked by the publisher.
            Mock -ModuleName WindowsTransfer Assert-TransferContent {}
         }

         It 'restores the public key and all five proofs from the distribution alone' {
            $hash = Export-UndaTransfer @seal
            $expected = @{}
            foreach($name in $proofs + 'key.pub') { $expected[$name] = (Get-FileHash "$folder/$name").Hash }
            $shared = Join-Path $TestDrive 'distribution.zip'
            Copy-UndaExchangeArchive -Source $bundle -Destination $shared -Digest $hash
            Remove-Item -LiteralPath $bundle
            Rename-Item -LiteralPath $folder -NewName 'offline'
            $open.Archive = Join-Path $TestDrive 'publisher.zip'
            Copy-UndaExchangeArchive -Source $shared -Destination $open.Archive -Digest $hash
            $stage = Import-UndaTransfer @open -Digest $hash -WorkflowAttempt 2
            foreach($name in $expected.Keys)
            {
               (Get-FileHash "$($stage.Run)/$name").Hash | Should -BeExactly $expected[$name]
            }
            Test-Path "$publish/private.key" | Should -BeFalse
            (Get-Content "$publish/stage.json" -Raw | ConvertFrom-Json).workflowAttempt | Should -Be 2
         }

         It 'rejects distribution replay on another attempt before extraction' {
            $hash = Export-UndaTransfer @seal
            { Import-UndaTransfer @open -Digest $hash -WorkflowAttempt 3 } | Should -Throw '*attempt*'
            Test-Path $publish | Should -BeFalse
         }

         It 'rejects invalid proof files (<_>) even with a new archive digest' -ForEach 'missing', 'extra', 'empty', 'oversized key' {
            $null = Export-UndaTransfer @seal
            $zip = [IO.Compression.ZipFile]::Open($bundle, [IO.Compression.ZipArchiveMode]::Update)
            try
            {
               switch($_)
               {
                  'missing' { $zip.GetEntry($proofs[0]).Delete() }
                  'extra' { $null = $zip.CreateEntry('attestations/other.sigstore.json') }
                  'empty' { $zip.GetEntry($proofs[1]).Delete(); $null = $zip.CreateEntry($proofs[1]) }
                  'oversized key'
                  {
                     $stream = $zip.GetEntry('key.pub').Open()
                     try { $stream.SetLength(4097) }
                     finally { $stream.Dispose() }
                  }
               }
            }
            finally { $zip.Dispose() }
            { Import-UndaTransfer @open -WorkflowAttempt 2 -Digest (Get-FileHash $bundle).Hash } | Should -Throw '*proof*'
            Test-Path $publish | Should -BeFalse
         }
      }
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

Describe 'Library evidence from the staged test host' {
   BeforeAll {
      Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
   }

   It 'requires a full <Suite> run and exact hashes when <Scenario>' -ForEach @(
      @{ Suite = 'Core'; Scenario = 'complete' }
      @{ Suite = 'Graphics'; Scenario = 'complete' }
      @{ Suite = 'Core'; Scenario = 'below minimum' }
      @{ Suite = 'Graphics'; Scenario = 'below minimum' }
      @{ Suite = 'Core'; Scenario = 'wrong managed library' }
      @{ Suite = 'Graphics'; Scenario = 'wrong shader library' }
      @{ Suite = 'Core'; Scenario = 'missing audio library' }
      @{ Suite = 'Graphics'; Scenario = 'wrong test case' }
      @{ Suite = 'Core'; Scenario = 'duplicate output' }
      @{ Suite = 'Core'; Scenario = 'summary exceeds result count' }
      @{ Suite = 'Graphics'; Scenario = 'duplicate test' }
      @{ Suite = 'Graphics'; Scenario = 'substituted shader test' }
      @{ Suite = 'Core'; Scenario = 'case outside suite' }
      @{ Suite = 'Graphics'; Scenario = 'failed case' }
      @{ Suite = 'Core'; Scenario = 'duplicate discovery' }
   ) {
      $required = Get-UndaSuiteMinimum
      $count = $Suite -eq 'Core' ? $required.Core : $required.Warp
      if($Scenario -eq 'below minimum') { --$count }
      $case = $Suite -eq 'Core' ? 'DistributionTests' : 'SceneTests'
      $name = "Unda22.$Suite.Tests.$case.ReportsLoadedLibraries"
      $hashes = [ordered]@{
         'Unda22.Core.dll'   = 'A' * 64
         'unda22_player.dll' = 'B' * 64
         'unda22_engine.dll' = 'C' * 64
      }
      if($Suite -eq 'Graphics') { $hashes['Unda22.Graphics.dll'] = 'D' * 64 }
      $text = ($hashes.Keys | ForEach-Object { "$_ $($hashes[$_])" }) -join "`n"
      $discovered = @(
         $name
         if($Suite -eq 'Graphics') { 'Unda22.Graphics.Tests.SceneTests.CompilerContract' }
         else { 'Unda22.Core.Tests.UpdateFeedTests.StagesDevelopmentSetup' }
         foreach($number in 3..$count) { "Unda22.$Suite.Tests.Fixture.Case$number" }
      )
      $others = foreach($caseName in $discovered[1..($count - 1)])
      {
         "<UnitTestResult testName='$caseName' outcome='Passed'/>"
      }
      $output = "<StdOut>$text</StdOut>"
      $xml = @"
<TestRun>
   <ResultSummary outcome='Completed'><Counters total='$count' executed='$count' passed='$count'/></ResultSummary>
   <Results>
      <UnitTestResult testName='$name' outcome='Passed'><Output>$output</Output></UnitTestResult>
      $($others -join '')
   </Results>
</TestRun>
"@
      switch($Scenario)
      {
         'wrong managed library' { $xml = $xml.Replace('A' * 64, 'E' * 64) }
         'wrong shader library' { $xml = $xml.Replace('D' * 64, 'E' * 64) }
         'missing audio library' { $xml = $xml.Replace("unda22_player.dll $($hashes['unda22_player.dll'])", '') }
         'wrong test case' { $xml = $xml.Replace($name, "Unda22.$Suite.Tests.Fixture.Unrelated") }
         'substituted shader test' { $xml = $xml.Replace('SceneTests.CompilerContract', 'Fixture.Replacement') }
         'case outside suite' { $xml = $xml.Replace($discovered[-1], 'Unrelated') }
         'failed case' { $xml = $xml.Replace($others[0], $others[0].Replace('Passed', 'Failed')) }
         'duplicate discovery' { $discovered += $discovered[1] }
         'duplicate output' { $xml = $xml.Replace($output, $output + $output) }
         'summary exceeds result count' { $xml = $xml.Replace($others[-1], '') }
         'duplicate test' { $xml = $xml.Replace($others[-1], $others[0]) }
      }
      $path = Join-Path $TestDrive 'library.trx'
      Set-Content -LiteralPath $path -Value $xml
      $check = {
         & (Get-Module WindowsTransfer) {
            param($Report, $Type, $Expected, $Names)
            Assert-StagedResult -Report $Report -Suite $Type -Hashes $Expected -Discovered $Names
         } $path $Suite $hashes $discovered
      }
      if($Scenario -eq 'complete') { $check | Should -Not -Throw }
      elseif($Scenario -eq 'below minimum') { $check | Should -Throw '*incomplete test suite*' }
      elseif($Scenario -eq 'wrong test case') { $check | Should -Throw '*library evidence*' }
      elseif($Scenario -in 'substituted shader test', 'duplicate discovery') { $check | Should -Throw '*test discovery*' }
      else { $check | Should -Throw '*Invalid staged*' }
   }
}
