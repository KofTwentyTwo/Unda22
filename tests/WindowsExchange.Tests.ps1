# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module "$PSScriptRoot/../tools/WindowsExchange.psm1" -Force
}

Describe 'Private Windows release exchange' {
   It 'accepts a dedicated DNS share with all three protections on the exact path' {
      InModuleScope WindowsExchange {
         Mock Get-ExchangeShare { '\\files.example.test\Unda22$' }
         Mock Get-ExchangePolicy { 'RequirePrivacy=1, RequireMutualAuthentication=1, RequireIntegrity=1' }
         Get-ExchangeRoot | Should -BeExactly '\\files.example.test\Unda22$'
         Should -Invoke Get-ExchangePolicy -Times 1 -Exactly -ParameterFilter { $Share -ceq '\\files.example.test\Unda22$' }
      }
   }

   It 'rejects an unsafe share before looking up policy or opening a connection' {
      InModuleScope WindowsExchange {
         Mock Get-ExchangePolicy { throw 'Unexpected policy lookup.' }
         foreach($path in 'X:\Unda22', '\\?\UNC\files.example.test\Unda22', '\\host\share', '\\127.0.0.1\share',
            '\\files.example.test\C$', '\\files.example.test\ADMIN$', '\\files.example.test\share\..\outside',
            '\\files.example.test@SSL\DavWWWRoot', '\\files.example.test\one\two', '\\files.example.test\share\')
         {
            { Assert-ExchangeShare -Share $path } | Should -Throw '*dedicated UNC*'
         }
         Should -Invoke Get-ExchangePolicy -Times 0 -Exactly
      }
   }

   It 'never uses a profile to bypass a missing or incomplete Windows policy' {
      InModuleScope WindowsExchange {
         Mock Get-ExchangeShare { '\\files.example.test\Unda22$' }
         Mock Get-ExchangePolicy {}
         { Get-ExchangeRoot } | Should -Throw '*Missing Windows policy*'
         Mock Get-ExchangePolicy { 'RequireMutualAuthentication=1,RequireIntegrity=1,RequirePrivacy=0' }
         { Get-ExchangeRoot } | Should -Throw '*privacy*'
         Mock Get-ExchangePolicy { 'RequireMutualAuthentication=1,RequireIntegrity=1,RequirePrivacy=1,RequireIntegrity=0' }
         { Get-ExchangeRoot } | Should -Throw '*integrity*'
      }
   }

   It 'keeps the original single-runner path when the machine has no setting' {
      InModuleScope WindowsExchange {
         Mock Get-ExchangeShare {}
         $localData = [Environment]::GetFolderPath('LocalApplicationData')
         Get-ExchangeRoot | Should -BeExactly ([IO.Path]::Combine($localData, 'KofTwentyTwo', 'Unda22-transfers'))
      }
   }

   It 'shares only the current attempt across clean checkouts on the standard runner' {
      Mock -ModuleName WindowsExchange Get-ExchangeShare {}
      $root = [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'KofTwentyTwo', 'Unda22-transfers')
      $run = [Random]::Shared.NextInt64(1000000000000, 2000000000000)
      $directory = Get-UndaExchangeDirectory -WorkflowRun $run -WorkflowAttempt 1 -Create
      try
      {
         $directory | Should -BeExactly (Join-Path $root "$run-1")
         Get-UndaExchangeDirectory -WorkflowRun $run -WorkflowAttempt 1 | Should -BeExactly $directory
         { Get-UndaExchangeDirectory -WorkflowRun $run -WorkflowAttempt 2 } | Should -Throw '*ordinary*'
      }
      finally { [IO.Directory]::Delete($directory) }
   }

   It 'ignores a share supplied through the workflow process' {
      InModuleScope WindowsExchange {
         $original = $env:UNDA22_TRANSFER_SHARE
         try
         {
            $env:UNDA22_TRANSFER_SHARE = '\\untrusted.example.test\other'
            Get-ExchangeShare | Should -BeExactly ([Environment]::GetEnvironmentVariable('UNDA22_TRANSFER_SHARE', 'Machine'))
         }
         finally { $env:UNDA22_TRANSFER_SHARE = $original }
      }
   }

   It 'isolates each workflow attempt and refuses to recreate an existing exchange' {
      Mock -ModuleName WindowsExchange Get-ExchangeRoot { $TestDrive }
      $directory = Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 1 -Create
      Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 1 | Should -BeExactly $directory
      { Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 1 -Create } | Should -Throw
      { Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 2 } | Should -Throw '*ordinary*'
      { Get-UndaExchangeDirectory -WorkflowRun 43 -WorkflowAttempt 1 } | Should -Throw '*ordinary*'
      { Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 0 -Create } | Should -Throw
      Get-UndaExchangeDirectory -WorkflowRun 42 -WorkflowAttempt 2 -Create | Should -Not -Be $directory
   }

   It 'refuses a redirected attempt directory' {
      Mock -ModuleName WindowsExchange Get-ExchangeRoot { $TestDrive }
      $target = New-Item -ItemType Directory -Path "$TestDrive/unrelated"
      $link = New-Item -ItemType Junction -Path "$TestDrive/44-1" -Target $target.FullName
      try
      {
         { Get-UndaExchangeDirectory -WorkflowRun 44 -WorkflowAttempt 1 } | Should -Throw '*ordinary*'
         Get-ChildItem -LiteralPath $target.FullName -Force | Should -BeNullOrEmpty
      }
      finally { Remove-Item -LiteralPath $link.FullName }
   }

   It 'does not replace an existing copy or leave partial bytes after a failed transfer' {
      $inputFile = Join-Path $TestDrive 'input.zip'
      $outputFile = Join-Path $TestDrive 'output.zip'
      Set-Content -LiteralPath $inputFile -Value 'original'
      $hash = (Get-FileHash -LiteralPath $inputFile).Hash
      Copy-UndaExchangeArchive -Source $inputFile -Destination $outputFile -Digest $hash
      Set-Content -LiteralPath $inputFile -Value 'replacement'
      $replacement = (Get-FileHash -LiteralPath $inputFile).Hash
      { Copy-UndaExchangeArchive -Source $inputFile -Destination $outputFile -Digest $replacement } | Should -Throw
      (Get-FileHash -LiteralPath $outputFile).Hash | Should -BeExactly $hash
      $other = Join-Path $TestDrive 'other.zip'
      { Copy-UndaExchangeArchive -Source $inputFile -Destination $other -Digest $hash } | Should -Throw '*digest mismatch*'
      Clear-Content -LiteralPath $inputFile
      { Copy-UndaExchangeArchive -Source $inputFile -Destination $other -Digest $hash } | Should -Throw '*length*'
      { Copy-UndaExchangeArchive -Source $TestDrive -Destination $other -Digest $hash } | Should -Throw '*ordinary*'
      { Copy-UndaExchangeArchive -Source $other -Destination $inputFile -Digest $hash } | Should -Throw
      Test-Path -LiteralPath $other | Should -BeFalse
      Get-ChildItem -LiteralPath $TestDrive -Filter '*.partial' -Force | Should -BeNullOrEmpty
   }
}
