# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
}

Describe 'Immutable release inventory' {
   BeforeEach {
      $script:inputs = @{
         Ref          = 'refs/tags/v1.0.0-alpha.1'
         Revision     = 'b' * 40
         MainRevision = 'b' * 40
         Expected     = @{ 'first.zip' = '1' * 64; 'second.exe' = '2' * 64 }
         Checks       = @{ build = 'success'; verify = 'success'; signing = 'success' }
      }
      $script:draft = @{
         Tag        = 'v1.0.0-alpha.1'
         Revision   = 'b' * 40
         Prerelease = $true
         Draft      = $true
         Hashes     = @{ 'first.zip' = '1' * 64 }
      }
   }

   It 'rehearses new, interrupted, verified and published states without overwriting anything' {
      (Get-UndaDraftStep @inputs).Action | Should -BeExactly 'CreateDraft'
      $step = Get-UndaDraftStep @inputs -Remote $draft
      $step.Action | Should -BeExactly 'Resume'
      $step.Missing | Should -Be @('second.exe')
      $draft.Hashes['second.exe'] = '2' * 64
      (Get-UndaDraftStep @inputs -Remote $draft).Action | Should -BeExactly 'Ready'
      $draft.Draft = $false
      (Get-UndaDraftStep @inputs -Remote $draft).Action | Should -BeExactly 'Complete'
   }

   It 'isolates a stable dry run' {
      $inputs.Ref = 'refs/tags/v1.0.0'
      (Get-UndaDraftStep @inputs).Channel | Should -BeExactly 'stable'
      { Get-UndaDraftStep @inputs -Remote $draft } | Should -Throw '*identity*'
   }

   It 'rejects <Reason>' -ForEach @(
      @{ Reason = 'untrusted ref'; Change = { $inputs.Ref = 'refs/heads/main' } }
      @{ Reason = 'tag outside main'; Change = { $inputs.MainRevision = 'c' * 40 } }
      @{ Reason = 'failed build'; Change = { $inputs.Checks.build = 'failure' } }
      @{ Reason = 'missing signing evidence'; Change = { $inputs.Checks.Remove('signing') } }
      @{ Reason = 'unfinished verification'; Change = { $inputs.Checks.verify = 'pending' } }
      @{ Reason = 'a stale remote revision'; Change = { $draft.Revision = 'c' * 40 } }
      @{ Reason = 'a stale remote channel'; Change = { $draft.Prerelease = $false } }
      @{ Reason = 'a conflicting hash'; Change = { $draft.Hashes['first.zip'] = '3' * 64 } }
      @{ Reason = 'an incomplete published inventory'; Change = { $draft.Draft = $false } }
      @{ Reason = 'an extra remote file'; Change = { $draft.Hashes['secret'] = '4' * 64 } }
      @{ Reason = 'empty inventory'; Change = { $inputs.Expected = @{} } }
   ) {
      & $Change
      { Get-UndaDraftStep @inputs -Remote $draft } | Should -Throw '*release*'
   }
}

Describe 'Offline channel and recovery checks' {
   It 'offers only a newer published build on the installed channel' {
      Test-UndaUpgrade -Current 'v1.0.0-beta.2' -Candidate 'v1.0.0-beta.10' | Should -BeTrue
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.0.1' | Should -BeTrue
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.0.1' -Draft | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.0.1' -Portable | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.1.0-beta.3' | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0-beta.10' -Candidate 'v1.0.0-beta.2' | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.0.0' | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0' | Should -BeFalse
   }

   It 'rejects corruption, interrupted downloads and files outside the inventory' {
      $folder = Join-Path $TestDrive 'download'
      $null = New-Item -Path $folder -ItemType Directory
      $path = Join-Path $folder 'Setup.exe'
      Set-Content -LiteralPath $path -Value 'right'
      $hash = (Get-FileHash -LiteralPath $path).Hash
      $manifest = Join-Path $TestDrive 'SHA256SUMS'
      "$hash  Setup.exe" | Set-Content -LiteralPath $manifest
      Assert-UndaDownload -Directory $folder -ChecksumFile $manifest
      Set-Content -LiteralPath $path -Value 'wrong'
      { Assert-UndaDownload $folder $manifest } | Should -Throw '*checksum*'
      Set-Content -LiteralPath $path -Value 'right'
      Set-Content -LiteralPath "$folder/extra" -Value 'wrong'
      { Assert-UndaDownload $folder $manifest } | Should -Throw '*unexpected*'
      Remove-Item -LiteralPath $path
      { Assert-UndaDownload $folder $manifest } | Should -Throw '*missing*'
      "$hash  ../SHA256SUMS" | Set-Content -LiteralPath $manifest
      { Assert-UndaDownload $folder $manifest } | Should -Throw '*invalid*'
   }
}
