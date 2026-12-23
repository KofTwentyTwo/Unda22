# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Maintainer registration' -Skip:(!$IsWindows) {
   BeforeAll {
      $script:register = "$PSScriptRoot/../tools/Register-Nightly.ps1"
      <#
      .SYNOPSIS
      Return the fixture without reading the maintainer's scheduler.
      #>
      function Get-ScheduledTask
      {
         return $fixtureTask
      }
   }

   It 'recognizes only versioned trigger directories under <Root>' -ForEach @(
      @{ Root = 'Unda22/Nightly'; Owned = $true }
      @{ Root = 'KofTwentyTwo/ReleaseTools/Unda22'; Owned = $true }
      @{ Root = 'Unda22/Nightly-other'; Owned = $false }
      @{ Root = 'KofTwentyTwo/ReleaseTools/Unda22/other'; Owned = $false }
   ) {
      $base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) $Root
      $directory = Join-Path $base ('A' * 64)
      $fixtureTask = @{
         Description = 'Create signed Unda22 nightly tags for Gitea Actions.'
         Actions     = @(@{
               WorkingDirectory = $directory
               Arguments        = "-WindowStyle Hidden -NoProfile -NonInteractive -File `"$directory\Invoke-Nightly.ps1`""
            })
      }
      if($Owned)
      {
         { & $register -WhatIf } | Should -Not -Throw
         $fixtureTask.Actions[0].Arguments += ' -Preview v1.0.0-alpha.1'
      }
      { & $register -WhatIf } | Should -Throw '*unrelated task*'
   }
}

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
      $null = New-Item -ItemType Directory -Path "$TestDrive/KofTwentyTwo/ReleaseTools/Unda22"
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
            '^ls-remote'
            {
               $fixture.tagReads++
               if($fixture.tagReads -le $fixture.tagErrors.Count)
               {
                  Set-Variable -Name LASTEXITCODE -Scope 1 -Value 128 -WhatIf:$false
                  $fixture.tagErrors[$fixture.tagReads - 1]
               }
               else
               {
                  Set-Variable -Name LASTEXITCODE -Scope 1 -Value 0 -WhatIf:$false
                  $fixture.existingTags
               }
            }
            ' push ' { if($fixture.pushFailure) { throw $fixture.pushFailure } }
            'rev-parse FETCH_HEAD' { $fixture.tip }
            ' verify-commit ' { if($fixture.invalid) { throw 'Invalid signature.' } }
            ' show ' { '{"nightly":"v1.0.0-nightly","preview":"v1.0.0-alpha.5"}' }
         }
      }
   }

   BeforeEach {
      $fixture = @{ calls = [Collections.Generic.List[string]]::new(); tip = $sha; existingTags = @(); state = 'completed'; invalid = $false }
      $fixture.reads = 0
      $fixture.tagReads = 0
      $fixture.tagErrors = @()
      $fixture.errors = @()
      $fixture.pushFailure = $null
      $fixture.revision = $sha
      $fixture.pages = @()
      $script:activity = Join-Path $TestDrive 'KofTwentyTwo/ReleaseTools/Unda22/trigger.log'
      Set-Content -LiteralPath $activity -Value 'start'
      Mock Start-Sleep {}
      Mock Invoke-RestMethod {
         if($Uri -like '*/branches/main')
         {
            $fixture.reads++
            if($fixture.reads -le $fixture.errors.Count) { throw $fixture.errors[$fixture.reads - 1] }
            return @{ commit = @{ id = $fixture.revision } }
         }
         if($Uri -cmatch '/actions/workflows/release\.yaml/runs\?limit=50&page=([1-9][0-9]*)$')
         {
            if($fixture.pages.Count) { return $fixture.pages[[int]$Matches[1] - 1] }
            $run = @{ id = 123; path = 'release.yaml@refs/tags/v1.0.0-alpha.2'; status = $fixture.state }
            return @{ total_count = 1; workflow_runs = @($run) }
         }
         # Unrelated pushes can fill the first page of the repository-wide listing.
         if($Uri -like '*/actions/runs?limit=50') { return @{ workflow_runs = @() } }
         throw 'Unexpected request.'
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
      $log = Join-Path $TestDrive 'KofTwentyTwo/ReleaseTools/Unda22/trigger.log'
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

   It 'skips an existing <Tag> before authenticating or reading main' -ForEach @(
      @{ Tag = 'nightly'; Parameters = @{} }
      @{ Tag = 'preview'; Parameters = @{ Preview = 'v1.0.0-alpha.5' } }
   ) {
      $name = $Tag -eq 'nightly' ? "v1.0.0-nightly.$today" : $Parameters.Preview
      $fixture.existingTags = @("$('2' * 40) refs/tags/$name")
      $fixture.errors = @([Net.Http.HttpRequestException]::new('unavailable'))
      & $daily @Parameters | Should -Match 'Already tagged'
      $fixture.calls.Count | Should -Be 1
      $fixture.calls[0] | Should -Match '^ls-remote'
      $fixture.reads | Should -Be 0
   }

   It 'rechecks the remote after temporary failures and respects a newly visible tag' {
      $fixture.tagErrors = @('fatal: Could not resolve host: private', 'fatal: Failed to connect to private')
      $fixture.existingTags = @("$sha refs/tags/v1.0.0-nightly.$today")
      & $daily | Should -Match 'Already tagged'
      $fixture.tagReads | Should -Be 3
      $fixture.calls.Count | Should -Be 3
      Should -Invoke Start-Sleep -Times 2 -Exactly
      Get-Content $activity -Raw | Should -Not -Match 'private'
   }

   It 'stops before reading main after <Attempts> failed tag queries' -ForEach @(
      @{ Message = 'Could not resolve host: private'; Attempts = 3 }
      @{ Message = 'The requested URL returned error: 503'; Attempts = 3 }
      @{ Message = 'Authentication failed for private'; Attempts = 1 }
      @{ Message = 'SSL certificate problem: private'; Attempts = 1 }
      @{ Message = 'Connection reset by peer. Authentication failed for private'; Attempts = 1 }
      @{ Message = 'unclassified private error'; Attempts = 1 }
   ) {
      $fixture.tagErrors = @($Message) * 3
      { & $daily } | Should -Throw '*Tag lookup failed*'
      $fixture.tagReads | Should -Be $Attempts
      $fixture.calls.Count | Should -Be $Attempts
      $fixture.reads | Should -Be 0
      Get-Content $activity -Raw | Should -Match "Tag lookup stopped on attempt $Attempts"
      Get-Content $activity -Raw | Should -Not -Match 'private'
   }

   It 'recovers from interrupted reads with exactly one verified push' {
      $fixture.errors = @(
         [Net.Http.HttpRequestException]::new([Net.Http.HttpRequestError]::ConnectionError, 'private', $null, $null)
         [Microsoft.PowerShell.Commands.HttpResponseException]::new('private', [Net.Http.HttpResponseMessage]::new(503))
      )
      & $daily
      $fixture.reads | Should -Be 3
      Should -Invoke Start-Sleep -Times 2 -Exactly
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 1
      $fixture.calls[-3] | Should -Match "verify-commit $sha"
      $log = Get-Content -LiteralPath $activity -Raw
      $log | Should -Match 'ConnectionError'
      $log | Should -Match 'HTTP 503'
      $log | Should -Not -Match 'private|fixture'
   }

   It 'stops after <Reads> main reads on HTTP <Code> and records only safe details' -ForEach @(
      @{ Code = 401; Reads = 1 }
      @{ Code = 403; Reads = 1 }
      @{ Code = 429; Reads = 1 }
      @{ Code = 502; Reads = 3 }
   ) {
      $fixture.errors = @([Microsoft.PowerShell.Commands.HttpResponseException]::new('private', [Net.Http.HttpResponseMessage]::new($Code))) * 4
      { & $daily } | Should -Throw
      $fixture.reads | Should -Be $Reads
      Should -Invoke Start-Sleep -Times ($Reads - 1) -Exactly
      @($fixture.calls | Where-Object { $_ -match '\b(init|fetch|push)\b' }).Count | Should -Be 0
      $log = Get-Content -LiteralPath $activity -Raw
      $log | Should -Match "HTTP $Code"
      $log | Should -Not -Match 'private|fixture'
   }

   It 'does not retry a failed secure connection' {
      $fixture.errors = @([Net.Http.HttpRequestException]::new([Net.Http.HttpRequestError]::SecureConnectionError, 'private', $null, $null))
      { & $daily } | Should -Throw
      $fixture.reads | Should -Be 1
      Should -Invoke Start-Sleep -Times 0 -Exactly
      $fixture.calls.Count | Should -Be 2
      Get-Content -LiteralPath $activity -Raw | Should -Match 'SecureConnectionError'
   }

   It 'rejects an invalid main identity before fetching anything' {
      $fixture.revision = 'invalid'
      { & $daily } | Should -Throw '*main revision*'
      Should -Invoke Start-Sleep -Times 0 -Exactly
      $fixture.calls.Count | Should -Be 2
   }

   It 'never retries the tag push after an ambiguous failure' {
      $fixture.pushFailure = [Net.Http.HttpRequestException]::new('private', $null, 502)
      { & $daily } | Should -Throw
      $fixture.reads | Should -Be 1
      Should -Invoke Start-Sleep -Times 0 -Exactly
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 1
      Get-Content -LiteralPath $activity -Raw | Should -Not -Match 'private|fixture|Triggered'
   }

   It 'leaves no log or mirror changes on a failed dry run' {
      $fixture.errors = @([Net.Http.HttpRequestException]::new('private', $null, 504)) * 4
      { & $daily -WhatIf } | Should -Throw
      $fixture.reads | Should -Be 3
      Get-Content -LiteralPath $activity | Should -BeExactly 'start'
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

   It 'blocks <Trigger> when an earlier release is <State> on a later page' -ForEach @(
      @{ Trigger = 'Nightly'; Parameters = @{}; State = 'queued' }
      @{ Trigger = 'Dev'; Parameters = @{ Preview = 'v1.0.0-alpha.5' }; State = 'in_progress' }
   ) {
      $first = @(1..50 | ForEach-Object { @{ id = $_; path = "release.yaml@refs/tags/v1.0.0-alpha.$_"; status = 'completed' } })
      $retry = @{ id = 51; path = 'release.yaml@refs/tags/v1.0.0-nightly.20251231'; status = $State }
      $fixture.pages = @(
         @{ total_count = 51; workflow_runs = $first }
         @{ total_count = 51; workflow_runs = @($retry) }
      )
      { & $daily @Parameters } | Should -Throw '*release is in progress*'
      $fixture.calls.Count | Should -Be 2
   }

   It 'only pushes after reading the complete release history with a smaller server page size' {
      $fixture.pages = foreach($id in 1..2)
      {
         $run = @{ id = $id; path = "release.yaml@refs/tags/v1.0.0-alpha.$id"; status = 'completed' }
         @{ total_count = 2; workflow_runs = @($run) }
      }
      & $daily
      Should -Invoke Invoke-RestMethod -Times 1 -Exactly -ParameterFilter { $Uri -like '*/workflows/release.yaml/runs?limit=50&page=2' }
      @($fixture.calls | Where-Object { $_ -match ' push ' }).Count | Should -Be 1
   }

   It 'refuses a <Fault> release listing before the mirror or tag can change' -ForEach @(
      @{ Fault = 'truncated' }
      @{ Fault = 'repeated' }
      @{ Fault = 'changing' }
      @{ Fault = 'misdirected' }
   ) {
      $run = @{ id = 1; path = 'release.yaml@refs/tags/v1.0.0-alpha.1'; status = 'completed' }
      $second = @{ id = 2; path = 'release.yaml@refs/tags/v1.0.0-alpha.2'; status = 'completed' }
      $next = @{ total_count = 2; workflow_runs = @($second) }
      switch($Fault)
      {
         'truncated' { $next.workflow_runs = @() }
         'repeated' { $second.id = $run.id }
         'changing' { $next.total_count = 3 }
         'misdirected' { $second.path = 'checks.yaml@refs/heads/main' }
      }
      $fixture.pages = @(@{ total_count = 2; workflow_runs = @($run) }, $next)
      { & $daily } | Should -Throw '*release listing*'
      $fixture.calls.Count | Should -Be 2
   }

   It 'refuses a main branch change between policy approval and signing' {
      $fixture.tip = '2' * 40
      { & $daily } | Should -Throw '*main moved*'
      $fixture.calls[-1] | Should -Match 'rev-parse FETCH_HEAD'
   }
}
