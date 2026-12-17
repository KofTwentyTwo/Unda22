# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Script quality gate' {
   It 'rejects a real <Rule> violation' -ForEach @(
      @{ Rule = 'PSAvoidUsingWriteHost'; Source = "Write-Host 'deliberate finding'" }
      @{ Rule = 'PSUseCorrectCasing'; Source = 'get-childitem' }
      @{ Rule = 'PSAvoidUsingCmdletAliases'; Source = 'gci' }
   ) {
      $fixture = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $null = New-Item -ItemType Directory -Path "$fixture/tools", "$fixture/tests"
      foreach($file in 'Test-Script.ps1', 'PSScriptAnalyzerSettings.psd1')
      {
         Copy-Item -LiteralPath "$PSScriptRoot/../tools/$file" -Destination "$fixture/tools"
      }
      Set-Content -LiteralPath "$fixture/tests/Invalid.Tests.ps1" -Value $Source
      $log = Join-Path $fixture 'analysis.log'
      $PSNativeCommandUseErrorActionPreference = $false
      pwsh -NoProfile -NonInteractive -File "$fixture/tools/Test-Script.ps1" *> $log
      $LASTEXITCODE | Should -Not -Be 0
      $result = Get-Content -LiteralPath $log -Raw
      $result | Should -Match "Invalid\.Tests\.ps1\s+1\s+$Rule\b"
      $result | Should -Not -Match 'analysis passed'
   }
}
