# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/GiteaRelease.psm1') -Force
}

Describe 'Gitea publishing protocol' {
   BeforeEach {
      $script:root = 'https://git.kof22.com/api/v1/repos/KofTwentyTwo/Unda22'
      $script:revision = 'c' * 40
      $script:tag = 'v1.0.0-beta.2'
      $script:token = [securestring]::new()
      $script:run = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $null = New-Item -ItemType Directory -Path $script:run
      $jobs = @{
         401 = @('checks / gates', 'checks / docs', 'lint / lint', 'pr-gates / dco', 'pr-gates / assurance', 'pr-gates / binaries', 'pr-gates / conventional-commits')
         402 = @('security / security', 'security / workflows', 'security / secrets', 'security / malware', 'security / sca')
      }
      $runs = @{}
      $statuses = @()
      $jobId = 500
      foreach($runId in $jobs.Keys)
      {
         $workflow = if($runId -eq 401) { 'checks' } else { 'security' }
         $runs[$runId] = @{
            id          = $runId
            event       = 'push'
            path        = "$workflow.yaml@refs/heads/main"
            head_sha    = $script:revision
            run_attempt = 2
            status      = 'completed'
            conclusion  = 'success'
         }
         $results = foreach($context in $jobs[$runId])
         {
            ++$jobId
            $statuses += @{
               context    = "$context (push)"
               status     = 'success'
               target_url = "/KofTwentyTwo/Unda22/actions/runs/$runId/jobs/$jobId"
            }
            @{
               id          = $jobId
               name        = ($context -split ' / ')[1]
               run_id      = $runId
               run_attempt = 2
               head_sha    = $script:revision
               status      = 'completed'
               conclusion  = 'success'
            }
         }
         if($runId -eq 401)
         {
            $results += @{ id = 490; name = 'parsers'; run_id = 401; run_attempt = 2; head_sha = $script:revision; status = 'completed'; conclusion = 'success' }
         }
         else
         {
            $results += @{ id = 491; name = 'codeql'; run_id = 402; run_attempt = 2; head_sha = $script:revision; status = 'completed'; conclusion = 'success' }
         }
         $runs["jobs-$runId"] = @{ jobs = @($results); total_count = $results.Count }
      }
      $script:fixture = @{
         runs     = $runs
         signed   = $true
         contexts = @($statuses.context)
         statuses = $statuses
         owners   = @('james.maes')
         teams    = @()
         pattern  = 'v*'
         canPush  = $false
         writes   = [Collections.Generic.List[string]]::new()
         jobs     = @('build', 'verify', 'signing')
         failed   = $null
         attempt  = 1
         status   = 'in_progress'
         result   = $null
         release  = $null
         tag      = $script:tag
         bytes    = @{}
         change   = 'none'
         private  = $false
         protect  = $true
         rule     = 'main'
         sha      = $script:revision
         corrupt  = $false
         stopAt   = 0
         attempts = 0
         related  = @()
         pages    = [Collections.Generic.List[string]]::new()
         feed     = [Collections.Generic.List[int]]::new()
         fetched  = [Collections.Generic.List[string]]::new()
      }
      $script:parameters = @{
         Run             = $script:run
         Ref             = "refs/tags/$script:tag"
         Revision        = $script:revision
         WorkflowRun     = 123
         WorkflowAttempt = 1
         Token           = $script:token
         ExpectedSubject = 'CN=Fixture'
         Trust           = @{ Builder = 'fixture'; PublicKey = 'fixture.pub'; KeyHash = 'd' * 64 }
      }
      $script:files = @{}
      foreach($name in 'proof.sigstore.json', 'Setup.exe')
      {
         $file = Join-Path $script:run $name
         [IO.File]::WriteAllBytes($file, [byte[]](0, 255, 1, $name.Length))
         $script:files[$name] = Get-Item -LiteralPath $file
      }

      Mock Assert-MaintainerTag -ModuleName GiteaRelease {
         if($Tag -cne $script:fixture.tag -or $Revision -cne $script:revision -or $Token -ne $script:token)
         {
            throw 'Unexpected release tag verification inputs.'
         }
         if($script:fixture.change -eq 'signature') { throw 'Invalid maintainer signature.' }
      }
      Mock Get-SignedPayload -ModuleName GiteaRelease { $script:files['Setup.exe'] }
      Mock Get-UndaVerifiedAttestation -ModuleName GiteaRelease {
         if($Inputs.WorkflowRun -ne 123 -or $Inputs.Revision -cne $script:revision -or $Inputs.Builder -cne 'fixture' -or
            $PublicKey -cne 'fixture.pub' -or $KeyHash -cne ('d' * 64) -or $Inputs.Assets[0].Name -cne $script:files['Setup.exe'].Name)
         {
            throw 'Missing protected release inputs.'
         }
         if($script:fixture.change -eq 'bad proof') { throw 'Unverified signature.' }
         if($script:fixture.change -eq 'cancel before draft') { $script:fixture.status = 'completed' }
         $hashes = @{}
         foreach($file in $script:files.Values) { $hashes[$file.Name] = (Get-FileHash $file.FullName).Hash }
         if($script:fixture.change -eq 'swap after proof') { $hashes['Setup.exe'] = '0' * 64 }
         return @{ Files = @($script:files['proof.sigstore.json']); Key = 'fixture public key'; Hashes = $hashes }
      }
      Mock Invoke-WebRequest -ModuleName GiteaRelease {
         $state = $script:fixture
         $prefix = "$script:root/releases?tag_filter=$($state.tag)&limit=50&draft="
         $path = $Uri.ToString()
         if($path -cmatch '/releases\?draft=false&limit=20&page=([1-9][0-9]*)$')
         {
            $number = [int]$Matches[1]
            if($path -cne "$script:root/releases?draft=false&limit=20&page=$number" -or $Method -ne 'GET' -or
               $PesterBoundParameters.ContainsKey('Token') -or $PesterBoundParameters.ContainsKey('Authentication') -or
               $MaximumRedirection -ne 0 -or !$state.release -or $state.release.draft)
            {
               throw 'Unexpected anonymous release request.'
            }
            $state.feed.Add($number)
            $public = $state.release | ConvertTo-Json -Depth 10 | ConvertFrom-Json -AsHashtable
            $all = @(@{ id = 17; tag_name = 'v0.0.4'; draft = $false; published_at = '2026-12-01T03:00:00Z' }, $public)
            $code = 200
            switch($state.change)
            {
               'hidden release' { $all = @($all[0]) }
               'different ID' { $public.id = 49 }
               'different timestamp' { $public.published_at = '2026-12-17T03:00:01Z' }
               'different revision' { $public.target_commitish = 'b' * 40 }
               'different channel' { $public.prerelease = !$public.prerelease }
               'different size' { ++$public.assets[0].size }
               'reordered assets' { [array]::Reverse($public.assets) }
               'different release notes' { $public.body = 'different' }
               'invisible asset' { $public.assets = @($public.assets[0]) }
               'different UUID' { $public.assets[0].uuid = [guid]::NewGuid().ToString() }
               'anonymous draft' { $public.draft = $true }
               'anonymous redirect' { $code = 302 }
               'anonymous duplicate' { $all += @{ id = 19; tag_name = $state.tag; draft = $false } }
               'oversized public page' { $public.body = 'x' * 1048577 }
            }
            $headers = @{ 'X-Total-Count' = @([string]$all.Count) }
            $items = if($number -eq 2 -and $state.change -eq 'anonymous lost page') { , @() } else { , @($all[$number - 1]) }
            return @{ Headers = $headers; StatusCode = $code; Content = ConvertTo-Json -InputObject $items -Depth 10 -Compress }
         }
         if($Method -ne 'GET' -or $Token -ne $script:token -or $MaximumRedirection -ne 0 -or $Authentication -ne 'Bearer' -or
            !$path.StartsWith($prefix, [StringComparison]::Ordinal) -or
            $path.Substring($prefix.Length) -cnotmatch '^(true|false)&page=([1-9][0-9]*)$')
         {
            throw 'Unexpected release page request.'
         }
         $draft = $Matches[1] -ceq 'true'
         $number = [int]$Matches[2]
         $state.pages.Add("$($Matches[1])/$number")
         $all = @($state.related.Where({ $_.draft -eq $draft }))
         if($state.release -and $state.release.draft -eq $draft) { $all += $state.release }
         $headers = @{ 'X-Total-Count' = @([string]$all.Count) }
         # Serve a single row even when the caller asks for a larger maximum.
         $items = if($number -le $all.Count) { , @($all[$number - 1]) } else { , @() }
         $code = 200
         switch($state.change)
         {
            'missing total' { $headers.Clear() }
            'repeated total' { $headers['X-Total-Count'] += '1' }
            'changing total' { if($number -eq 2) { $headers['X-Total-Count'] = @('3') } }
            'lost page' { if($number -eq 2) { $items = @() } }
            'repeated page' { if($number -eq 2) { $items = @($all[0]) } }
            'wrong draft' { $items[0].draft = !$draft }
            'partial content' { $code = 206 }
         }
         return @{ Headers = $headers; StatusCode = $code; Content = ConvertTo-Json -InputObject $items -Depth 10 -Compress }
      }
      Mock Invoke-ReleaseDownload -ModuleName GiteaRelease {
         $state = $script:fixture
         if($Request.Method -ne 'GET' -or $Request.MaximumRedirection -ne 0 -or
            $Request.Uri -cnotmatch '^https://git\.kof22\.com/attachments/([0-9a-f-]{36})$')
         {
            throw 'Unexpected release download.'
         }
         $uuid = $Matches[1]
         if($state.release.draft)
         {
            if($Request.Token -ne $script:token -or $Request.Authentication -ne 'Bearer') { throw 'Missing draft credentials.' }
         }
         else
         {
            if($Request.ContainsKey('Token') -or $Request.ContainsKey('Authentication')) { throw 'Public download used credentials.' }
            $state.fetched.Add($uuid)
            if($state.change -eq 'denied download') { throw 'Public download denied.' }
            if($state.change -eq 'partial download') { return 206 }
         }
         $bytes = $state.bytes[$uuid]
         if($state.corrupt -or (!$state.release.draft -and $state.change -eq 'changed public bytes')) { $bytes = [byte[]](9, 9, 9, 9) }
         [IO.File]::WriteAllBytes($Request.OutFile, $bytes)
         return 200
      }
      Mock Invoke-RestMethod -ModuleName GiteaRelease {
         if($Token -ne $script:token -or $MaximumRedirection -ne 0 -or $Authentication -ne 'Bearer')
         {
            throw 'Unexpected transport options.'
         }
         $path = $Uri.ToString()
         $state = $script:fixture
         if(!$path.StartsWith($script:root, [StringComparison]::Ordinal)) { throw 'Unexpected API host.' }
         $route = $path.Substring($script:root.Length)
         if($Method -ne 'GET') { $state.writes.Add("$Method $route") }
         switch -Regex ("$Method $route")
         {
            '^GET $' { return @{ full_name = 'KofTwentyTwo/Unda22'; private = $state.private; default_branch = 'main' } }
            '^GET /branches/main$'
            {
               return @{
                  protected                        = $state.protect
                  effective_branch_protection_name = $state.rule
                  user_can_push                    = $state.canPush
                  enable_status_check              = $true
                  status_check_contexts            = $state.contexts
                  commit                           = @{ id = $state.sha; verification = @{ verified = $state.signed } }
               }
            }
            '^GET /commits/[a-f0-9]{40}/status'
            {
               return @{ sha = $state.sha; statuses = $state.statuses; total_count = $state.statuses.Count }
            }
            '^GET /tag_protections'
            {
               if($state.change -eq 'tag') { return @() }
               $rule = [pscustomobject]@{ name_pattern = $state.pattern; whitelist_teams = $state.teams; whitelist_usernames = $state.owners }
               if($state.change -eq 'array') { return , @($rule) }
               return $rule
            }
            '^GET /actions/runs/(401|402)$' { return $state.runs[[int]$Matches[1]] }
            '^GET /actions/runs/(401|402)/attempts/2/jobs\?limit=50$' { return $state.runs["jobs-$($Matches[1])"] }
            '^GET /tags/' { return @{ name = $state.tag; commit = @{ sha = $state.sha } } }
            '^GET /actions/runs/123$'
            {
               $action = [pscustomobject]@{
                  id          = 123
                  event       = 'push'
                  path        = "release.yaml@refs/tags/$($state.tag)"
                  head_sha    = $state.sha
                  run_attempt = $state.attempt
                  status      = $state.status
               }
               switch($state.change)
               {
                  'wrong run'    { $action.id = 124 }
                  'manual run'   { $action.event = 'workflow_dispatch' }
                  'other tag'    { $action.path = 'release.yaml@refs/tags/v0.9.0' }
                  'other commit' { $action.head_sha = 'b' * 40 }
               }
               if($state.result) { $action | Add-Member -NotePropertyName conclusion -NotePropertyValue $state.result }
               return $action
            }
            '^GET /actions/runs/123/attempts/([0-9]+)/jobs'
            {
               $attempt = [int]$Matches[1]
               if($state.change -eq 'old release jobs') { --$attempt }
               $jobs = @(foreach($name in $state.jobs)
                  {
                     $result = $name -ceq $state.failed ? 'failure' : 'success'
                     @{ name = $name; run_id = 123; run_attempt = $attempt; status = 'completed'; conclusion = $result; head_sha = $state.sha }
                  })
               return @{ jobs = $jobs; total_count = $jobs.Count }
            }
            '^POST /releases$'
            {
               if($state.release) { throw 'Duplicate draft.' }
               $state.release = [Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json -AsHashtable
               if(!$state.release.draft) { throw 'Direct publication.' }
               if($state.change -eq 'file') { Set-Content -LiteralPath $script:files['Setup.exe'].FullName -Value 'changed' }
               $state.release.id = 42
               $state.release.assets = @()
               return $state.release
            }
            '^POST /releases/42/assets\?name=(.+)$'
            {
               $name = $Matches[1]
               ++$state.attempts
               if($state.stopAt -eq $state.attempts) { throw 'Interrupted upload.' }
               if(!$state.release.draft -or $Form.attachment.Name -cne $name) { throw 'Unsafe upload.' }
               $uuid = [guid]::NewGuid().ToString()
               $state.bytes[$uuid] = [IO.File]::ReadAllBytes($Form.attachment.FullName)
               $asset = @{ uuid = $uuid; name = $name; size = $state.bytes[$uuid].Length }
               $state.release.assets += $asset
               if($state.change -eq 'cancel during upload') { $state.status = 'completed'; $state.result = 'cancelled' }
               if($state.change -eq 'new attempt' -and $state.attempts -eq 1) { ++$state.attempt }
               if($state.change -eq 'retry at publication' -and $state.attempts -eq 3) { ++$state.attempt }
               if($state.change -eq 'move') { $state.sha = 'd' * 40 }
               if($state.change -eq 'lost proof') { $state.change = 'signature' }
               if($state.change -eq 'push failure') { $state.runs['jobs-401'].jobs[0].conclusion = 'failure' }
               if($state.change -eq 'duplicate') { $state.release.assets += $asset }
               return $asset
            }
            '^PATCH /releases/42$'
            {
               $patch = [Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json -AsHashtable
               if($patch.draft -ne $false -or !$state.release.draft) { throw 'Unsafe publication.' }
               $state.release.draft = $false
               $state.release.published_at = '2026-12-17T03:00:00Z'
               if($state.change -eq 'missing publication time') { $state.release.published_at = $null }
               if($state.change -eq 'invalid publication time') { $state.release.published_at = 'unknown' }
               if($state.change -eq 'after') { $state.corrupt = $true }
               return $state.release
            }
            default { throw "Unexpected operation $Method $route" }
         }
      }
   }

   It 'requires verified signed statements before creating a draft or checksum file' {
      $fixture.change = 'bad proof'
      { Publish-UndaRelease @parameters } | Should -Throw '*Unverified signature*'
      $fixture.writes.Count | Should -Be 0
      Join-Path $run 'SHA256SUMS' | Should -Not -Exist
   }

   It 'does not seal a file swapped after attestation' {
      $fixture.change = 'swap after proof'
      { Publish-UndaRelease @parameters } | Should -Throw '*changed after attestation*'
      $fixture.writes.Count | Should -Be 0
      Join-Path $run 'SHA256SUMS' | Should -Not -Exist
   }

   It 'rejects <Fault> before sending any release files' -ForEach @(
      @{ Fault = 'empty payload'; Length = 0; AssetName = 'Setup.exe' }
      @{ Fault = 'oversized payload'; Length = 512MB + 1; AssetName = 'Setup.exe' }
      @{ Fault = 'oversized checksum list'; Length = 4; AssetName = 'z' * 4096 }
   ) {
      # Keep large inputs virtual. The test still seals a real four-byte file.
      $files['Setup.exe'] = [pscustomobject]@{ Name = $AssetName; Length = $Length; FullName = $files['Setup.exe'].FullName }
      { Publish-UndaRelease @parameters } | Should -Throw '*update reader*'
      $fixture.writes.Count | Should -Be 0
      Join-Path $run 'SHA256SUMS' | Should -Not -Exist
   }

   It 'publishes the matching <Title> changes above the listener guide and proof' -ForEach @(
      @{ Tag = 'v1.0.0-alpha.7'; Title = 'Alpha 7' }
      @{ Tag = 'v1.0.0-rc.2'; Title = 'RC2' }
   ) {
      $fixture.tag = $Tag
      $parameters.Ref = "refs/tags/$($fixture.tag)"
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.body | Should -Match "(?s)## Changes in $Title.+## Unda22 for Windows.+Cosign public key"
   }

   It 'confirms the same release on the anonymous listener feed for <Tag>' -ForEach @(
      @{ Tag = 'v1.0.0' }
      @{ Tag = 'v1.0.0-alpha.2' }
   ) {
      $fixture.tag = $Tag
      $parameters.Ref = "refs/tags/$Tag"
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.feed | Should -Be @(1, 2)
      $fixture.fetched.Count | Should -Be 3
      $fixture.fetched | Sort-Object | Should -Be ($fixture.release.assets.uuid | Sort-Object)
      $fixture.change = 'reordered assets'
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.fetched.Count | Should -Be 6
      $fixture.writes.Count | Should -Be 5
   }

   It 'leaves a published release alone when listeners encounter <Fault>' -ForEach @(
      @{ Fault = 'hidden release'; Message = '*public release*' }
      @{ Fault = 'different ID'; Message = '*public release*' }
      @{ Fault = 'different timestamp'; Message = '*public release*' }
      @{ Fault = 'different revision'; Message = '*public release*' }
      @{ Fault = 'different channel'; Message = '*public release*' }
      @{ Fault = 'different size'; Message = '*public release*' }
      @{ Fault = 'partial download'; Message = '*attachment response*' }
      @{ Fault = 'different release notes'; Message = '*public release*' }
      @{ Fault = 'invisible asset'; Message = '*public release*' }
      @{ Fault = 'different UUID'; Message = '*public release*' }
      @{ Fault = 'anonymous draft'; Message = '*filtered response*' }
      @{ Fault = 'anonymous redirect'; Message = '*page count*' }
      @{ Fault = 'anonymous lost page'; Message = '*incomplete*' }
      @{ Fault = 'anonymous duplicate'; Message = '*ambiguous*' }
      @{ Fault = 'oversized public page'; Message = '*release page*' }
      @{ Fault = 'denied download'; Message = '*public download denied*' }
      @{ Fault = 'changed public bytes'; Message = '*changed release asset*' }
   ) {
      $fixture.change = $Fault
      { Publish-UndaRelease @parameters } | Should -Throw $Message
      $fixture.release.draft | Should -BeFalse
      { Publish-UndaRelease @parameters } | Should -Throw $Message
      $fixture.writes.Count | Should -Be 5
      $fixture.change = 'none'
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.writes.Count | Should -Be 5
   }

   It 'includes proof bytes in the verified release and the public key in its notes' {
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.assets.name | Should -Contain 'proof.sigstore.json'
      $fixture.release.body | Should -Match 'fixture public key'
      $hash = (Get-FileHash $files['proof.sigstore.json'].FullName).Hash
      Get-Content -LiteralPath "$run/SHA256SUMS" | Should -Contain "$hash  proof.sigstore.json"
   }

   It 'downloads, verifies and publishes once, then retries without mutations' {
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.prerelease | Should -BeTrue
      $fixture.release.draft | Should -BeFalse
      $fixture.writes.Count | Should -Be 5
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.writes.Count | Should -Be 5
      Should -Invoke Invoke-ReleaseDownload -ModuleName GiteaRelease -Times 9 -Exactly
   }

   It 'leaves partial uploads in draft and resumes missing names only' {
      $fixture.stopAt = 2
      { Publish-UndaRelease @parameters } | Should -Throw '*interrupted*'
      $fixture.release.draft | Should -BeTrue
      $fixture.release.assets.Count | Should -Be 1
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.attempts | Should -Be 4
   }

   It 'keeps corrupt bytes out of the feed even at the same size' {
      $fixture.corrupt = $true
      { Publish-UndaRelease @parameters } | Should -Throw '*changed*'
      $fixture.release.draft | Should -BeTrue
      $fixture.writes.Count | Should -Be 4
   }

   It 'protects a published release when its downloaded bytes no longer match' {
      $fixture.change = 'after'
      { Publish-UndaRelease @parameters } | Should -Throw '*changed*'
      $fixture.release.draft | Should -BeFalse
      { Publish-UndaRelease @parameters } | Should -Throw '*changed*'
      $fixture.writes.Count | Should -Be 5
   }

   It 'never publishes a draft after <_>' -ForEach @('file', 'move', 'duplicate', 'push failure') {
      $fixture.change = $_
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.release.draft | Should -BeTrue
      $fixture.writes | Should -Not -Contain 'PATCH /releases/42'
   }

   It 'resolves tag-shadowed parents only from the complete signed main attempt' {
      foreach($status in $fixture.statuses)
      {
         if($status.context -cin 'checks / gates (push)', 'checks / docs (push)', 'security / security (push)')
         {
            $status.status = 'skipped'
            $status.target_url = ''
         }
      }
      $policy = Get-UndaReleasePolicy -Token $token -Revision $revision
      $policy.RequiredChecks | Should -Be 12
      $fixture.runs['jobs-401'].jobs[0].conclusion = 'skipped'
      { Get-UndaReleasePolicy -Token $token -Revision $revision } | Should -Throw '*unsuccessful*'
   }

   It 'reads the single-element JSON array returned by Invoke-RestMethod without needing a release tag' {
      $fixture.change = 'array'
      $policy = Get-UndaReleasePolicy -Token $token -Revision $revision
      $policy.RequiredChecks | Should -Be 12
      $policy.PushRuns.checks | Should -Be 401
      $policy.PushRuns.security | Should -Be 402
      Should -Invoke Assert-MaintainerTag -ModuleName GiteaRelease -Times 0 -Exactly
      Should -Invoke Invoke-RestMethod -ModuleName GiteaRelease -ParameterFilter { $Uri -like '*/tags/*' } -Times 0 -Exactly
      $fixture.writes.Count | Should -Be 0
   }

   It 'requires stable tag proof before signing and publishing when the rule is <Visibility>' -ForEach @(
      @{ Visibility = 'visible'; Rule = 'main' }
      @{ Visibility = 'hidden'; Rule = '' }
   ) {
      $fixture.rule = $Rule
      $fixture.tag = 'v1.0.0'
      $parameters.Ref = "refs/tags/$($fixture.tag)"
      $fixture.change = 'signature'
      $sign = @{ Token = $token; Revision = $revision; Tag = $fixture.tag; WorkflowRun = 123; WorkflowAttempt = 1 }
      { Assert-UndaSigningRun @sign } | Should -Throw '*Invalid maintainer signature*'
      { Publish-UndaRelease @parameters } | Should -Throw '*Invalid maintainer signature*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'does not write during a read-only check' {
      Publish-UndaRelease @parameters -WhatIf
      $fixture.writes.Count | Should -Be 0
   }

   It 'keeps the uploaded draft private if tag verification fails at promotion' {
      $fixture.change = 'lost proof'
      { Publish-UndaRelease @parameters } | Should -Throw '*Invalid maintainer signature*'
      $fixture.release.assets.Count | Should -Be 3
      $fixture.release.draft | Should -BeTrue
      $fixture.writes | Should -Not -Contain 'PATCH /releases/42'
   }

   It 'checks the signed ref and completed build and verification before signing is allowed' {
      $fixture.jobs = @('build', 'verify')
      Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 1
      $fixture.jobs = @('build')
      { Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 1 } | Should -Throw '*verify*'
      $fixture.jobs = @('build', 'verify')
      $fixture.tag = 'v9.0.0'
      { Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 1 } | Should -Throw '*tag*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'withholds signing and publication when the <Job> job failed' -ForEach @(
      @{ Job = 'build' }
      @{ Job = 'verify' }
   ) {
      $fixture.failed = $Job
      $reason = "*unsuccessful release job $Job.*"
      { Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 1 } | Should -Throw $reason
      { Publish-UndaRelease @parameters } | Should -Throw $reason
      $fixture.writes.Count | Should -Be 0
   }

   It 'withholds signing and publication from a <Reason>' -ForEach @(
      @{ Reason = 'cancelled run'; Status = 'completed'; Result = 'cancelled'; Attempt = 1 }
      @{ Reason = 'completed run'; Status = 'completed'; Result = 'success'; Attempt = 1 }
      @{ Reason = 'queued run'; Status = 'queued'; Result = $null; Attempt = 1 }
      @{ Reason = 'superseded attempt'; Status = 'in_progress'; Result = $null; Attempt = 2 }
      @{ Reason = 'contradictory run'; Status = 'in_progress'; Result = 'failure'; Attempt = 1 }
   ) {
      $fixture.status = $Status
      $fixture.result = $Result
      $fixture.attempt = $Attempt
      { Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 1 } | Should -Throw '*release*'
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'rejects <_> even when the current release jobs all passed' -ForEach @('wrong run', 'manual run', 'other tag', 'other commit') {
      $fixture.change = $_
      { Publish-UndaRelease @parameters } | Should -Throw '*release workflow*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'does not let a retry reuse successful job results from the original attempt' {
      $fixture.change = 'old release jobs'
      $fixture.attempt = $parameters.WorkflowAttempt = 2
      { Assert-UndaSigningRun -Token $token -Revision $revision -Tag $tag -WorkflowRun 123 -WorkflowAttempt 2 } | Should -Throw '*release job*'
      { Publish-UndaRelease @parameters } | Should -Throw '*release job*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'does not create a draft when cancelled during local verification' {
      $fixture.change = 'cancel before draft'
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'stops after the first upload on <_>' -ForEach @('cancel during upload', 'new attempt') {
      $fixture.change = $_
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.release.draft | Should -BeTrue
      $fixture.attempts | Should -Be 1
      $fixture.writes.Count | Should -Be 2
   }

   It 'leaves a complete draft private if a retry takes over before publication' {
      $fixture.change = 'retry at publication'
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.release.draft | Should -BeTrue
      $fixture.attempts | Should -Be 3
      $fixture.writes | Should -Not -Contain 'PATCH /releases/42'
   }

   It 'lets the current attempt resume only missing assets after a retry' {
      $fixture.change = 'new attempt'
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.release.assets.Count | Should -Be 1
      $first = $fixture.release.assets[0].uuid
      $parameters.WorkflowAttempt = 2
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.assets[0].uuid | Should -Be $first
      $fixture.attempts | Should -Be 3
      $fixture.writes.Count | Should -Be 5
   }

   It 'publishes and retries <Tag> when Gitea also returns <Neighbor>' -ForEach @(
      @{ Tag = 'v1.0.0'; Neighbor = 'v1.0.0-alpha.0.1' }
      @{ Tag = 'v1.0.0-beta.2'; Neighbor = 'v1.0.0-beta.20' }
   ) {
      $fixture.tag = $Tag
      $parameters.Ref = "refs/tags/$Tag"
      $fixture.related = @(
         @{ id = 20; tag_name = $Neighbor; draft = $false }
         @{ id = 21; tag_name = "$Neighbor.1"; draft = $true }
      )
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.tag_name | Should -BeExactly $Tag
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.writes.Count | Should -Be 5
      $fixture.pages | Should -Contain 'false/2'
      $fixture.pages | Should -Contain 'true/2'
   }

   It 'resumes only the matching draft beyond the first page' {
      $fixture.related = @(@{ id = 45; tag_name = "$tag.1"; draft = $true })
      $fixture.stopAt = 2
      { Publish-UndaRelease @parameters } | Should -Throw '*interrupted*'
      $first = $fixture.release.assets[0].uuid
      (Publish-UndaRelease @parameters).Action | Should -BeExactly 'Complete'
      $fixture.release.assets[0].uuid | Should -BeExactly $first
      $fixture.attempts | Should -Be 4
      $fixture.writes | Should -Not -Contain 'PATCH /releases/45'
   }

   It 'will not create a draft after a <_> response' -ForEach @(
      'missing total', 'repeated total', 'changing total', 'lost page', 'repeated page', 'wrong draft', 'partial content'
   ) {
      $fixture.related = @(
         @{ id = 20; tag_name = "$tag.1"; draft = $false }
         @{ id = 21; tag_name = "$tag.2"; draft = $false }
      )
      $fixture.change = $_
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'rejects the same tag in both listings even after a similar published tag' {
      $fixture.related = @(
         @{ id = 20; tag_name = "$tag.1"; draft = $false }
         @{ id = 21; tag_name = $tag; draft = $false }
         @{ id = 22; tag_name = $tag; draft = $true }
      )
      { Publish-UndaRelease @parameters } | Should -Throw '*Ambiguous release*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'refuses to confirm a published release with <_> and preserves it on retry' -ForEach @(
      'missing publication time', 'invalid publication time'
   ) {
      $fixture.change = $_
      { Publish-UndaRelease @parameters } | Should -Throw '*publication time*'
      $fixture.release.draft | Should -BeFalse
      { Publish-UndaRelease @parameters } | Should -Throw '*publication time*'
      $fixture.writes.Count | Should -Be 5
   }

   It 'rejects a conflicting exact release beyond a similar tag without writing' {
      $fixture.related = @(
         @{ id = 20; tag_name = "$tag.1"; draft = $true }
         @{ id = 21; tag_name = $tag; draft = $true; target_commitish = 'f' * 40 }
      )
      { Publish-UndaRelease @parameters } | Should -Throw '*Conflicting release*'
      $fixture.writes.Count | Should -Be 0
   }

   It 'publishes stable with the correct channel metadata' {
      $parameters.Ref = 'refs/tags/v1.0.0'
      $fixture.tag = 'v1.0.0'
      (Publish-UndaRelease @parameters).Channel | Should -BeExactly 'stable'
      $fixture.release.prerelease | Should -BeFalse
   }

   It 'rejects <Fault> before sending a write' -ForEach @(
      @{ Fault = 'failed protected status'; Modify = { $fixture.statuses[0].status = 'failure' } }
      @{ Fault = 'unsigned main'; Modify = { $fixture.signed = $false } }
      @{ Fault = 'release token with push access to main'; Modify = { $fixture.canPush = $true } }
      @{ Fault = 'dropped required security check'; Modify = { $fixture.contexts = $fixture.contexts[0..10] } }
      @{ Fault = 'duplicate status'; Modify = { $fixture.statuses += $fixture.statuses[0] } }
      @{ Fault = 'tag rule with another maintainer'; Modify = { $fixture.owners += 'another' } }
      @{ Fault = 'tag rule with a team'; Modify = { $fixture.teams = @('everyone') } }
      @{ Fault = 'unreviewed tag pattern'; Modify = { $fixture.pattern = '*' } }
      @{ Fault = 'unrelated status link'; Modify = { $fixture.statuses[0].target_url = 'https://example.invalid' } }
      @{ Fault = 'success linked to a different job'; Modify = { $fixture.statuses[2].target_url = $fixture.statuses[1].target_url } }
      @{ Fault = 'foreign workflow'; Modify = { $fixture.runs[401].path = 'other.yaml@refs/heads/main' } }
      @{ Fault = 'stale workflow'; Modify = { $fixture.runs[402].head_sha = 'e' * 40 } }
      @{ Fault = 'failed workflow'; Modify = { $fixture.runs[401].conclusion = 'failure' } }
      @{ Fault = 'partial job list'; Modify = { ++$fixture.runs['jobs-401'].total_count } }
      @{ Fault = 'different job attempt'; Modify = { $fixture.runs['jobs-402'].jobs[0].run_attempt = 1 } }
      @{ Fault = 'job from another commit'; Modify = { $fixture.runs['jobs-401'].jobs[0].head_sha = 'e' * 40 } }
      @{ Fault = 'skipped security job'; Modify = { $fixture.runs['jobs-402'].jobs[1].conclusion = 'skipped' } }
      @{ Fault = 'skipped CodeQL analysis'; Modify = { $fixture.runs['jobs-402'].jobs[-1].conclusion = 'skipped' } }
      @{ Fault = 'missing CodeQL analysis'; Modify = { $fixture.runs['jobs-402'].jobs[-1].name = 'unrelated' } }
      @{ Fault = 'stale CodeQL analysis'; Modify = { $fixture.runs['jobs-402'].jobs[-1].head_sha = 'e' * 40 } }
      @{ Fault = 'skipped parser checks'; Modify = { $fixture.runs['jobs-401'].jobs[-1].conclusion = 'skipped' } }
      @{ Fault = 'missing parser checks'; Modify = { $fixture.runs['jobs-401'].jobs[-1].name = 'unrelated' } }
      @{ Fault = 'no protected tags'; Modify = { $fixture.change = 'tag' } }
      @{ Fault = 'private repository'; Modify = { $fixture.private = $true } }
      @{ Fault = 'unprotected main'; Modify = { $fixture.protect = $false } }
      @{ Fault = 'different commit'; Modify = { $fixture.sha = 'd' * 40 } }
      @{ Fault = 'missing signing result'; Modify = { $fixture.jobs = @('build', 'verify') } }
      @{ Fault = 'unknown ref'; Modify = { $parameters.Ref = 'refs/heads/main' } }
   ) {
      & $Modify
      { Publish-UndaRelease @parameters } | Should -Throw '*release*'
      $fixture.writes.Count | Should -Be 0
   }
}
