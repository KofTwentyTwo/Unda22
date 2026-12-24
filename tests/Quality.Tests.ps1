# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   $script:gate = Join-Path $PSScriptRoot '../tools/Test-SourceQuality.ps1'
   $script:scan = Join-Path $PSScriptRoot '../tools/Test-CodeQL.ps1'
   foreach($folder in 'src', 'include', 'tests', 'tools')
   {
      $null = New-Item -Path "$TestDrive/$folder" -ItemType Directory
   }
}

Describe 'Player parity' {
   It 'keeps development versions on the same release line' {
      $root = Join-Path $PSScriptRoot '..'
      $windows = [xml](Get-Content "$root/Directory.Build.props" -Raw)
      $prefix = [version]$windows.SelectSingleNode('//VersionPrefix').InnerText
      $lines = Get-Content "$root/apple/Store/Version.xcconfig" | Where-Object { $_ -match '^\w+ =' }
      $settings = ConvertFrom-StringData -StringData ($lines -join "`n")
      $local = [xml](Get-Content "$root/apple/Info.plist" -Raw)
      $settings.MARKETING_VERSION | Should -BeExactly $prefix.ToString(2)
      $local.SelectSingleNode("//key[.='CFBundleShortVersionString']/following-sibling::string[1]").InnerText | Should -BeExactly $settings.MARKETING_VERSION
      $local.SelectSingleNode("//key[.='CFBundleVersion']/following-sibling::string[1]").InnerText | Should -BeExactly $settings.CURRENT_PROJECT_VERSION
   }

   It 'binds the <Action> shortcut only to its player command' -ForEach @(
      @{ Action = 'Toggle'; Key = 'P'; Modifiers = 'Control' }
      @{ Action = 'ToggleMute'; Key = 'U'; Modifiers = 'Control' }
      @{ Action = 'Stay'; Key = 'H'; Modifiers = 'Control,Shift' }
      @{ Action = 'Move'; Key = 'Right'; Modifiers = 'Control' }
   ) {
      $view = [xml](Get-Content "$PSScriptRoot/../src/Unda22/MainWindow.xaml" -Raw)
      $binding = $view.SelectNodes("//*[local-name()='KeyboardAccelerator' and @Key='$Key' and @Modifiers='$Modifiers']")
      $binding.Count | Should -Be 1
      $binding[0].ParentNode.ParentNode.GetAttribute('Command') | Should -BeExactly "{x:Bind Model.$($Action)Command}"
   }
}

Describe 'Source quality' {
   It 'accepts documented attributed and private methods' {
      $fixture = @(
         '/// <summary>Verify a private test hook.</summary>'
         'class Fixture'
         '{'
         '   /// <summary>Keep reflection callers on the fixture.</summary>'
         '   [Obsolete]'
         '   private void Check() { }'
         '}'
      )
      [IO.File]::WriteAllText("$TestDrive/src/Fixture.cs", ($fixture -join [char]10) + [char]10)
      { & $script:gate -Root $TestDrive } | Should -Not -Throw
   }

   It 'rejects <Name>' -ForEach @(
      @{ Name = 'missing private summary'; File = 'Bad.cs'; Text = '/// <summary>Example type.</summary>\nclass Sample { private void Run() {} }' }
      @{ Name = 'undocumented native method'; File = 'Bad.cpp'; Text = 'int value()\n{\n   return 1;\n}' }
      @{ Name = 'undocumented export'; File = 'Bad.h'; Text = 'UNDA22_API int example(void);' }
      @{ Name = 'missing field summary'; File = 'Bad.cs'; Text = '/// <summary>Example type.</summary>\nclass Sample { private int value; }' }
      @{ Name = 'crowded members'; File = 'Bad.cs'; Text = '/// <summary>Example.</summary>\nclass Sample\n{\n/// <summary>First.</summary>\nint first;\n/// <summary>Second.</summary>\nint second;\n}' }
      @{ Name = 'missing help'; File = 'Bad.ps1'; Text = 'function Get-Example { return 1 }' }
      @{ Name = 'untracked work'; File = 'Bad.cs'; Text = '//' + ' TODO review' }
   ) {
      $filePath = Join-Path $TestDrive "src/$File"
      [IO.File]::WriteAllText($filePath, $Text.Replace('\n', [string][char]10) + [char]10)
      try { { & $script:gate -Root $TestDrive } | Should -Throw '*Source quality failed*' }
      finally { Remove-Item -LiteralPath $filePath }
   }
}

Describe 'CodeQL severity and extraction' {
   BeforeEach {
      foreach($language in 'cpp', 'csharp')
      {
         $prefix = if($language -eq 'cpp') { 'cpp' } else { 'cs' }
         $notes = foreach($diagnostic in 'baseline/expected-extracted-files', 'diagnostics/successfully-extracted-files')
         {
            @{
               descriptor = @{ id = "$prefix/$diagnostic" }
               locations  = @(@{ physicalLocation = @{ artifactLocation = @{ uri = 'source' } } })
            }
         }
         $rule = @{ id = 'example'; properties = @{ 'security-severity' = '6.9' } }
         $analysis = @{
            tool        = @{ driver = @{ name = 'CodeQL'; rules = @($rule) } }
            results     = @(@{ ruleId = 'example'; level = 'warning' })
            invocations = @(@{ executionSuccessful = $true; toolExecutionNotifications = $notes })
         }
         @{ version = '2.1.0'; runs = @($analysis) } | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath "$TestDrive/$language.sarif"
      }
   }

   It 'accepts complete reports below the threshold' {
      { & $script:scan -Directory $TestDrive } | Should -Not -Throw
   }

   It 'ignores the empty C# extraction notification without counting it as a file' {
      $path = "$TestDrive/csharp.sarif"
      $report = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
      $invocation = $report.runs[0].invocations[0]
      $summary = @{ descriptor = @{ id = 'cs/diagnostics/successfully-extracted-files' }; level = 'none'; message = @{ text = '' } }
      $invocation.toolExecutionNotifications += $summary
      $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $path
      { & $script:scan -Directory $TestDrive } | Should -Not -Throw

      $invocation.toolExecutionNotifications = @($invocation.toolExecutionNotifications[0], $summary)
      $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $path
      { & $script:scan -Directory $TestDrive } | Should -Throw '*Missing files*source*'
   }

   It 'identifies a missing native file even when the counts match' {
      $path = "$TestDrive/cpp.sarif"
      $report = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
      $notes = $report.runs[0].invocations[0].toolExecutionNotifications
      $notes[0].locations[0].physicalLocation.artifactLocation.uri = 'include/Example.h'
      $notes[1].locations[0].physicalLocation.artifactLocation.uri = 'include/example.h'
      $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $path
      { & $script:scan -Directory $TestDrive } | Should -Throw '*Missing files*include/Example.h*'
   }

   It 'blocks <Name>' -ForEach @(
      @{ Name = 'high severity warning'; From = '6.9'; To = '7.0'; Reason = '*Blocking*' }
      @{ Name = 'missing extraction'; From = 'successfully-extracted-files'; To = 'unknown'; Reason = '*extraction*' }
      @{ Name = 'invalid score'; From = '6.9'; To = 'NaN'; Reason = '*Invalid severity*' }
   ) {
      $report = "$TestDrive/csharp.sarif"
      Set-Content -LiteralPath $report -Value (Get-Content -LiteralPath $report -Raw).Replace($From, $To)
      { & $script:scan -Directory $TestDrive } | Should -Throw $Reason
   }
}
