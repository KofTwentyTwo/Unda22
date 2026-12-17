# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
}

Describe 'Source and workflow identity' {
   BeforeEach {
      $script:request = @{
         Revision = 'd' * 40
         Tag      = 'v1.0.0'
         Dirty    = $false
         Workflow = @{
            Repository = 'KofTwentyTwo/Unda22'
            Server     = 'https://git.kof22.com'
            RunId      = '812'
            Ref        = 'refs/tags/v1.0.0'
            Sha        = 'd' * 40
            Event      = 'push'
         }
      }
   }

   It 'binds the release record to the exact Gitea push and source' {
      $result = Get-UndaBuildOrigin @request
      $result.build | Should -BeExactly 'Gitea Actions'
      $result.workflowRun | Should -Be 812
      $result.revision | Should -BeExactly $request.Revision
      $result.dirty | Should -BeFalse
   }

   It 'does not claim a hosted run for a local rehearsal' {
      $request.Remove('Workflow')
      $request.Dirty = $true
      $result = Get-UndaBuildOrigin @request
      $result.build | Should -BeExactly 'local unsigned rehearsal'
      $result.dirty | Should -BeTrue
      $result.workflowRun | Should -BeNullOrEmpty
   }

   It 'rejects <Problem> before producing a hosted record' -ForEach @(
      @{ Problem = 'a fork'; Field = 'Repository'; Value = 'fork/Unda22' }
      @{ Problem = 'another origin'; Field = 'Server'; Value = 'https://example.invalid' }
      @{ Problem = 'unreviewed event'; Field = 'Event'; Value = 'pull_request' }
      @{ Problem = 'missing run'; Field = 'RunId'; Value = '' }
      @{ Problem = 'non-decimal run'; Field = 'RunId'; Value = '1e3' }
      @{ Problem = 'a different tag'; Field = 'Ref'; Value = 'refs/tags/v1.0.1' }
      @{ Problem = 'a branch'; Field = 'Ref'; Value = 'refs/heads/main' }
      @{ Problem = 'another commit'; Field = 'Sha'; Value = 'a' * 40 }
   ) {
      $request.Workflow[$Field] = $Value
      { Get-UndaBuildOrigin @request } | Should -Throw '*workflow*'
   }

   It 'refuses to attribute local changes to a clean workflow commit' {
      $request.Dirty = $true
      { Get-UndaBuildOrigin @request } | Should -Throw '*workflow*'
   }
}
