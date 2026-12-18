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
            'rev-parse v' { $sha }
         }
      }
   }

   BeforeEach {
      $fixture = @{ calls = [Collections.Generic.List[string]]::new(); tip = $sha; existingTags = @(); state = 'completed' }
      Mock Invoke-RestMethod {
         if($Uri -like '*/branches/main') { return @{ commit = @{ id = $sha } } }
         return @{ workflow_runs = @(@{ path = 'release.yaml@refs/tags/v1.0.0-alpha.2'; status = $fixture.state }) }
      }
      Mock Invoke-WebRequest {
         return @{ StatusCode = 200; Content = '{"draft":false,"prerelease":true,"tag_name":"v1.0.0-nightly.20251231"}' }
      }
   }

   It 'signs and verifies the dated tag on the checked revision before its only push' {
      & $daily
      $fixture.calls[-4] | Should -Match "tag -s .*v1.0.0-nightly.$today on protected main.*$sha$"
      $fixture.calls[-3] | Should -Match 'verify-tag'
      $fixture.calls[-1] | Should -Match "push https://git.kof22.com/KofTwentyTwo/Unda22.git refs/tags/v1.0.0-nightly.$today$"
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 1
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
