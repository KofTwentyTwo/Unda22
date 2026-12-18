# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Manual Windows alpha' {
   BeforeAll {
      $script:job = Join-Path $PSScriptRoot '../.gitea/workflows/build.yaml'
      $script:launcher = Join-Path $PSScriptRoot '../tools/Invoke-Alpha.ps1'
   }

   It 'keeps the pinned main-only workflow manual and delegates to the local launcher' {
      $workflow = Get-Content -LiteralPath $script:job -Raw
      $workflow | Should -Match '(?m)^on:\s+workflow_dispatch:\s+inputs:\s+policy_only:(?:[^\n]*\n){5}permissions:\s+contents: read\s+jobs:'
      $workflow | Should -Match "(?m)^    if: github\.ref == 'refs/heads/main'$"
      $workflow | Should -Match '(?m)^    uses: self:KofTwentyTwo/ci-workflows/\.gitea/workflows/windows\.yaml@[0-9a-f]{40}$'
      $workflow | Should -Match '(?m)^        pwsh -NoProfile -NonInteractive -File \./tools/Invoke-Alpha\.ps1\r?$'
      $workflow | Should -Not -Match '(?i)secrets:|artifacts:|publish|signing|dotnet-version:'
   }

   It 'requires the declared parser checks before the protected gates on each branch' {
      $record = (Get-Content -LiteralPath "$PSScriptRoot/../docs/security/assurance.json" -Raw | ConvertFrom-Json).fuzzing
      $record.workflow | Should -BeExactly '.gitea/workflows/checks.yaml'
      $record.command | Should -BeExactly 'pwsh -NoProfile -NonInteractive -File ./tools/Test-UpdateParsers.ps1 -FetchPester'
      $workflow = Get-Content -LiteralPath "$PSScriptRoot/../$($record.workflow)" -Raw
      $workflow | Should -Match ('(?m)^        run: ' + [regex]::Escape($record.command) + '\r?$')
      $workflow | Should -Match '(?m)^  gates:\s+needs: parsers\s+uses: self:KofTwentyTwo/ci-workflows/'
      foreach($target in $record.targets)
      {
         Test-Path -LiteralPath "$PSScriptRoot/../$target" -PathType Leaf | Should -BeTrue
      }
   }

   Context 'Isolated build tools' {
      BeforeAll {
         $script:tools = (New-Item -ItemType Directory -Path "$TestDrive/tools").FullName
         Copy-Item -LiteralPath $script:launcher -Destination $script:tools
         $script:invoke = Join-Path $script:tools 'Invoke-Alpha.ps1'
         $script:probe = Join-Path $script:tools 'Test-Windows.ps1'
         $script:archives = @{
            'dotnet-sdk-10.0.403-win-x64.zip' = 'dotnet.exe'
            'cmake-4.2.3-windows-x86_64.zip'  = 'cmake-4.2.3-windows-x86_64/bin/cmake.exe'
            'ffmpeg-9.1-essentials_build.zip' = 'ffmpeg-9.1-essentials_build/bin/ffmpeg.exe'
            'Pester'                          = 'Pester.psd1'
            'PSScriptAnalyzer'                = 'PSScriptAnalyzer.psd1'
         }
      }

      BeforeEach {
         $fixture = @{ Paths = [Collections.Generic.List[string]]::new(); Bad = ''; Archives = $script:archives }
         $script:originalPath = $env:PATH
         $script:originalDotnet = $env:DOTNET_ROOT
         $script:originalModules = $env:PSModulePath
         $script:originalCI = $env:CI
         Mock Invoke-WebRequest {
            $key = switch -Regex ($Uri.ToString())
            {
               '/Pester/5\.7\.1$' { 'Pester' }
               '/PSScriptAnalyzer/1\.25\.0$' { 'PSScriptAnalyzer' }
               default { ([uri]$Uri).Segments[-1] }
            }
            $fixture.Paths.Add($OutFile)
            $archive = [IO.Compression.ZipFile]::Open($OutFile, 'Create')
            try
            {
               $null = $archive.CreateEntry($fixture.Archives[$key])
               if($key -like 'ffmpeg*') { $null = $archive.CreateEntry('ffmpeg-9.1-essentials_build/bin/ffprobe.exe') }
            }
            finally { $archive.Dispose() }
         }
         Mock Get-FileHash {
            $hash = if((Split-Path -Leaf $LiteralPath) -like "$($fixture.Bad)*" -and $fixture.Bad) { '0' * 64 }
            else
            {
               switch -Wildcard (Split-Path -Leaf $LiteralPath)
               {
                  'dotnet*'           { 'F398979A9CAC2DBA760771C4E01F16E431DCD6BCFB2213E3E8F5B3D354095CC0' }
                  'cmake*'            { 'EB4EBF5155DBB05436D675706B2A08189430DF58904257AE5E91BCBA4C86933C' }
                  'ffmpeg*'           { 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD' }
                  'Pester*'           { '4A27904C6814A5FBE4758F8E49861F6A1994AEE77B71165A5C43C0371BA6C580' }
                  'PSScriptAnalyzer*' { '14E634C828EB98EFB9F40B2918BA90F139ED5ECCDF663A2A747736D996995D60' }
               }
            }
            @{ Hash = $hash }
         }
         @'
$ErrorActionPreference = 'Stop'
if($env:CI -ne 'true' -or $args.Count) { throw 'Unexpected build mode' }
$native = @($env:PATH -split ';' | Where-Object { $_ -like '*unda22-build-*' })
$modules = @($env:PSModulePath -split ';' | Where-Object { $_ -like '*unda22-build-*' })[0]
if($native[2] -cne $env:DOTNET_ROOT) { throw 'Unexpected SDK directory' }
foreach($file in "$env:DOTNET_ROOT/dotnet.exe", "$($native[0])/cmake.exe", "$($native[1])/ffmpeg.exe", "$($native[1])/ffprobe.exe",
   "$modules/Pester/5.7.1/Pester.psd1", "$modules/PSScriptAnalyzer/1.25.0/PSScriptAnalyzer.psd1")
{
   if(!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
}
'Build reached'
'@ | Set-Content -LiteralPath $script:probe
      }

      AfterEach {
         $env:DOTNET_ROOT | Should -BeExactly $script:originalDotnet
         $env:PATH | Should -BeExactly $script:originalPath
         $env:PSModulePath | Should -BeExactly $script:originalModules
         $env:CI | Should -BeExactly $script:originalCI
         foreach($file in $fixture.Paths) { Split-Path -Parent $file | Should -Not -Exist }
      }

      It 'provides all five verified downloads exclusively to the child build' {
         (& $script:invoke) | Should -Contain 'Build reached'
         Should -Invoke Invoke-WebRequest -Times 5 -Exactly
         Should -Invoke Get-FileHash -ParameterFilter { $Algorithm -eq 'SHA256' } -Times 5 -Exactly
      }

      It 'rejects an altered <_> archive before calling the build' -ForEach @('dotnet', 'cmake', 'ffmpeg', 'Pester', 'PSScriptAnalyzer') {
         $fixture.Bad = $_
         { & $script:invoke } | Should -Throw '*checksum mismatch*'
      }

      It 'preserves a failing child exit status' {
         'exit 17' | Set-Content -LiteralPath $script:probe
         { & $script:invoke } | Should -Throw '*17*'
      }
   }
}
