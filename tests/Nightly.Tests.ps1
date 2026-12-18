# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Maintainer nightly trigger' {
   BeforeAll {
      $script:daily = Join-Path $TestDrive 'Invoke-Nightly.ps1'
      $source = Get-Content -LiteralPath "$PSScriptRoot/../tools/Invoke-Nightly.ps1" -Raw
      # Never open a real credentials provider or a remote in this suite.
      $source = $source.Replace('GiteaRelease.psm1', 'NightlyFixture.psm1')
      $source = $source.Replace("git ", "Invoke-FixtureGit ").Replace("[Environment]::GetFolderPath('LocalApplicationData')", "'$TestDrive'")
      $source | Set-Content -LiteralPath $daily
      'function Get-UndaReleasePolicy { param($Revision, $Token) @{ RequiredChecks = 12 } }' |
         Set-Content -LiteralPath "$TestDrive/NightlyFixture.psm1"
      $null = New-Item -ItemType Directory -Path "$TestDrive/Unda22/Nightly"
      $script:sha = '1' * 40
      $script:today = [DateTime]::UtcNow.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)

      <#
      .SYNOPSIS
      Return only the fake credential and revision for this test. Never invoke Git.
      #>
      function Invoke-FixtureGit
      {
         $action = $args -join ' '
         $fixture.calls.Add($action)
         switch -Regex ($action)
         {
            '^credential fill' { 'password=fixture' }
            '^ls-remote' { $fixture.existingTags }
            'rev-parse FETCH_HEAD' { $fixture.tip }
            ' verify-commit ' { if($fixture.invalid) { throw 'Invalid signature.' } }
            ' show ' { '{"nightly":"v1.0.0-nightly","preview":"v1.0.0-alpha.5"}' }
         }
      }
   }

   BeforeEach {
      $fixture = @{ calls = [Collections.Generic.List[string]]::new(); tip = $sha; existingTags = @(); state = 'completed'; invalid = $false }
      Mock Invoke-RestMethod {
         if($Uri -like '*/branches/main') { return @{ commit = @{ id = $sha } } }
         return @{ workflow_runs = @(@{ path = 'release.yaml@refs/tags/v1.0.0-alpha.2'; status = $fixture.state }) }
      }
      Mock Invoke-WebRequest {
         return @{ StatusCode = 200; Content = '{"draft":false,"prerelease":true,"tag_name":"v1.0.0-nightly.20251231"}' }
      }
   }

   It 'verifies the signed approval before its only push of the exact reviewed main revision' {
      & $daily
      $fixture.calls[-3] | Should -Match "verify-commit $sha"
      $fixture.calls[-2] | Should -Match 'tools/ReleaseChannels.json'
      $fixture.calls[-1] | Should -Match "push https://git.kof22.com/KofTwentyTwo/Unda22.git $($sha):refs/tags/v1.0.0-nightly.$today$"
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 1
   }

   It 'refuses a numbered release outside the signed declaration' {
      { & $daily -Preview 'v1.0.0-alpha.6' } | Should -Throw '*does not approve*'
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 0
   }

   It 'checks the signed main tree without changing the mirror, tag or log in a dry run' {
      $log = Join-Path $TestDrive 'Unda22/Nightly/trigger.log'
      Set-Content -LiteralPath $log -Value 'unchanged'
      & $daily -Preview 'v1.0.0-alpha.5' -WhatIf
      $fixture.calls.Count | Should -Be 4
      $fixture.calls[-2] | Should -Match "verify-commit $sha"
      $fixture.calls[-1] | Should -Match "show ${sha}:tools/ReleaseChannels.json"
      Get-Content -LiteralPath $log | Should -BeExactly 'unchanged'
   }

   It 'rejects <Case> before a dry run can report readiness' -ForEach @(
      @{ Case = 'an undeclared preview'; Preview = 'v1.0.0-alpha.6'; Invalid = $false; State = 'completed'; Message = '*does not approve*' }
      @{ Case = 'an invalid signature'; Preview = 'v1.0.0-alpha.5'; Invalid = $true; State = 'completed'; Message = '*Invalid signature*' }
      @{ Case = 'an active release'; Preview = 'v1.0.0-alpha.5'; Invalid = $false; State = 'in_progress'; Message = '*in progress*' }
   ) {
      $fixture.invalid = $Invalid
      $fixture.state = $State
      { & $daily -Preview $Preview -WhatIf } | Should -Throw $Message
      @($fixture.calls | Where-Object { $_ -match '\b(init|fetch|push)\b' }).Count | Should -Be 0
   }

   It 'skips a second tag on the same day' {
      $fixture.existingTags = @("$sha refs/tags/v1.0.0-nightly.$today")
      & $daily | Should -Match 'Already tagged'
      $fixture.calls.Count | Should -Be 2
   }

   It 'skips a commit already publicly released on the nightly channel' {
      $fixture.existingTags = @("$sha refs/tags/v1.0.0-nightly.20251231^{}")
      & $daily | Should -Match 'Already published'
      $fixture.calls.Count | Should -Be 2
   }

   It 'does not race a versioned release' {
      $fixture.state = 'in_progress'
      { & $daily } | Should -Throw '*release is in progress*'
      $fixture.calls.Count | Should -Be 2
   }

   It 'refuses a main branch change between policy approval and signing' {
      $fixture.tip = '2' * 40
      { & $daily } | Should -Throw '*main moved*'
      $fixture.calls[-1] | Should -Match 'rev-parse FETCH_HEAD'
   }
}
