# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module "$PSScriptRoot/../tools/ChangeCoverage.psm1" -Force
   $root = (Get-Item $TestDrive).FullName
   $first = Join-Path $root 'first.xml'
   $next = Join-Path $root 'next.xml'
   $script:diff = @('+++ b/src/engine/Demo.cpp', '@@ -1 +3,3 @@ function', '@@ -8,0 +11 @@', '@@ -11 +15,0 @@',
      '+++ b/src/Unda22/One.cs', '@@ -18 +18 @@', '+++ b/tests/Other.cs', '@@ -1 +1 @@')
   $cpp = Join-Path $root 'src/engine/Demo.cpp'
   $cs = Join-Path $root 'src/Unda22/One.cs'
   Set-Content -LiteralPath $first -Value @"
<coverage><packages><package><classes>
<class filename="$cpp"><lines>
<line number="2" hits="0"/><line number="3" hits="1"/><line number="4" hits="0"/>
<line number="5" hits="2"/><line number="11" hits="0"/><line number="15" hits="0"/>
</lines></class>
<class filename="$cs"><lines><line number="18" hits="1"/></lines></class>
</classes></package></packages></coverage>
"@
   Set-Content -LiteralPath $next -Value @"
<coverage><packages><package><classes>
<class filename="$cpp"><lines><line number="3" hits="0"/><line number="4" hits="1"/></lines></class>
</classes></package></packages></coverage>
"@
}

Describe 'Changed source coverage' {
   It 'merges unique executable lines across reports, keeps single-line additions and ignores deletion-only hunks' {
      $result = Measure-UndaChangeCoverage -Root $root -Diff $script:diff -Reports $first, $next, $first
      $result.Measured | Should -Be 5
      $result.Covered | Should -Be 4
      $result.Percent | Should -Be 80
      $result.Files.Count | Should -Be 2
      $result.Files[0].Missing | Should -Be 11
      { Assert-UndaChangeCoverage -Result $result } | Should -Not -Throw
   }

   It 'fails on uncovered lines even when there are unrelated passing tests' {
      $result = Measure-UndaChangeCoverage -Root $root -Diff $script:diff -Reports $first
      { Assert-UndaChangeCoverage -Result $result } | Should -Throw '*80%*'
   }

   It 'compares counts before rounding the displayed percentage' {
      { Assert-UndaChangeCoverage -Result ([pscustomobject]@{ Covered = 79999; Measured = 100000; Percent = 80 }) } | Should -Throw '*80%*'
   }

   It 'distinguishes a documentation-only diff from missing coverage for actual source' {
      $docs = Measure-UndaChangeCoverage -Root $root -Diff @('+++ b/docs/Index.md', '@@ -1 +2 @@') -Reports $first
      $docs.Measured | Should -Be 0
      { Assert-UndaChangeCoverage -Result $docs } | Should -Not -Throw
      $other = Measure-UndaChangeCoverage -Root $root -Diff @('+++ b/src/engine/Other.cpp', '@@ -1 +2 @@') -Reports $first
      { Assert-UndaChangeCoverage -Result $other } | Should -Throw '*no measured*'
   }

   It 'rejects malformed report data' {
      $bad = Join-Path $root 'bad.xml'
      Set-Content -LiteralPath $bad -Value (Get-Content -LiteralPath $first -Raw).Replace('hits="1"', 'hits="-1"')
      { Measure-UndaChangeCoverage -Root $root -Diff $script:diff -Reports $bad } | Should -Throw '*invalid*'
   }
}
