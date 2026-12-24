# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force

   <#
   .SYNOPSIS
   Create the two renderer failure cases with optional hardware observations.
   #>
   function Get-GraphicsFixture
   {
      [CmdletBinding()]
      param([switch]$Live)

      $rows = foreach($name in 'Unda22.Graphics.dll', 'Vortice.Direct3D11.dll')
      {
         $id = 'Unda22.UiTests.LaunchTests.MissingGraphicsKeepsPlayerUsable(missing: "' + $name + '")'
         $info = @(
            if($Live)
            {
               'Surface off 0x0, 1.200 s, 0 presents, 0.00 FPS, target 0, 115200 frames, 0 underruns, 0 late renders'
               'Surface off 0x0, 1.200 s, 0 presents, 0.00 FPS, target 0, 115200 frames, 0 underruns, 0 late renders'
               'Audio across failure 4.250 s, 408000 frames, 0 presents, 0 underruns, 0 late renders'
            }
            'Live region - visuals unavailable'
            "Graphics recovery - $name"
         ) -join "`n"
         "<UnitTestResult testName='$id' outcome='Passed'><Output><StdOut>$info</StdOut></Output></UnitTestResult>"
      }
      $rows -join ''
   }
}

Describe 'Listener release notes' {
   It 'offers 1.2 to stable listeners without moving Dev or Nightly installations' {
      $tag = 'v1.2.1'
      $release = Get-UndaRelease $tag
      $release.Id | Should -BeExactly 'Unda22'
      $release.Channel | Should -BeExactly 'stable'
      Get-UndaMsiVersion $release | Should -BeExactly '1.2.1.0'
      Test-UndaUpgrade -Current 'v1.1.1' -Candidate $tag | Should -BeTrue
      foreach($current in $tag, 'v1.1.2-rc.1', 'v1.0.0-nightly.20261222')
      {
         Test-UndaUpgrade -Current $current -Candidate $tag | Should -BeFalse
      }
      $notes = Get-UndaReleaseNote $release
      $notes | Should -BeLikeExactly '# Unda22 1.2.1 for Windows 11 x64*mini player*Ctrl+Shift+H*## Unda22 for Windows*'
   }

   It 'publishes 1.0 under the production identity with stable-only updates' {
      $release = Get-UndaRelease 'v1.0.0'
      $release.Id | Should -BeExactly 'Unda22'
      $release.Channel | Should -BeExactly 'stable'
      Get-UndaMsiVersion $release | Should -BeExactly '1.0.0.0'
      $notes = Get-UndaReleaseNote $release
      foreach($file in 'Unda22-stable-Setup.exe', 'Unda22-stable-Portable.zip', 'Unda22-stable.msi')
      {
         $notes.Contains($file) | Should -BeTrue
      }
      Test-UndaUpgrade -Current 'v1.0.0' -Candidate 'v1.0.1' | Should -BeTrue
      foreach($preview in 'v1.0.1-rc.1', 'v1.0.1-nightly.20261219')
      {
         Test-UndaUpgrade -Current 'v1.0.0' -Candidate $preview | Should -BeFalse
      }
   }

   It 'keeps the declared Dev preview separate from Nightly and ships its listener notes' {
      $channels = Get-Content -LiteralPath "$PSScriptRoot/../tools/ReleaseChannels.json" -Raw | ConvertFrom-Json
      $preview = Get-UndaRelease $channels.preview
      $preview.Channel | Should -BeExactly 'dev'
      $channels.nightly | Should -BeExactly 'v1.0.0-nightly'
      $notes = Get-UndaReleaseNote $preview
      $summary = Get-Content -LiteralPath "$PSScriptRoot/../docs/releases/$($channels.preview).md" -Raw
      $notes | Should -BeLikeExactly "# Unda22 Dev $($preview.Version) for Windows 11 x64*"
      $notes.Contains($summary.TrimEnd() + "`n`n## Unda22 for Windows") | Should -BeTrue
   }

   It 'offers 1.1.2 RC1 to RC2 without crossing channels' {
      $candidate = 'v1.1.2-rc.1'
      Get-UndaMsiVersion (Get-UndaRelease $candidate) | Should -BeExactly '1.1.2701.0'
      Test-UndaUpgrade -Current 'v1.0.0-rc.2' -Candidate $candidate | Should -BeTrue
      Test-UndaUpgrade -Current 'v1.0.0-rc.2' -Candidate $candidate -Portable | Should -BeFalse
      foreach($current in $candidate, 'v1.0.0-nightly.20261222', 'v1.1.1')
      {
         Test-UndaUpgrade -Current $current -Candidate $candidate | Should -BeFalse
      }
      $notes = Get-UndaReleaseNote (Get-UndaRelease $candidate)
      $notes | Should -BeLikeExactly '# Unda22 Dev 1.1.2-rc.1*Changes since 1.0.0-rc.2*'
   }

   It 'offers RC2 to installed Alpha 7 players only on the Dev channel' {
      $candidate = 'v1.0.0-rc.2'
      Get-UndaMsiVersion (Get-UndaRelease $candidate) | Should -BeExactly '1.0.702.0'
      Test-UndaUpgrade -Current 'v1.0.0-alpha.7' -Candidate $candidate | Should -BeTrue
      Test-UndaUpgrade -Current 'v1.0.0-alpha.7' -Candidate $candidate -Portable | Should -BeFalse
      Test-UndaUpgrade -Current 'v1.0.0-alpha.7' -Candidate $candidate -Draft | Should -BeFalse
      foreach($current in $candidate, 'v1.0.0-nightly.20261218', 'v1.0.0')
      {
         Test-UndaUpgrade -Current $current -Candidate $candidate | Should -BeFalse
      }
   }

   It 'explains held passages, the tray update and manual upgrades in RC2' {
      $notes = Get-UndaReleaseNote (Get-UndaRelease 'v1.0.0-rc.2')
      $notes | Should -Match '(?s)## Changes in RC2.+Stay here.+Install now.+Alpha 4.+## Unda22 for Windows'
      $notes | Should -Not -Match '## Changes in Alpha 7'
   }

   It 'introduces the changes in Alpha 7 before the player guide' {
      $notes = Get-UndaReleaseNote (Get-UndaRelease 'v1.0.0-alpha.7')
      $notes | Should -Match '^# Unda22 Dev 1\.0\.0-alpha\.7 for Windows 11 x64'
      $notes | Should -Match 'Alpha 4'
      $notes | Should -Match 'Listening guide'
      $notes | Should -Match '(?s)## Changes in Alpha 7.+## Unda22 for Windows'
   }

   It 'rejects a preview presented as a stable release' {
      $wrong = Get-UndaRelease 'v1.0.0-alpha.7'
      $wrong.Channel = 'stable'
      { Get-UndaReleaseNote $wrong } | Should -Throw '*match the product and channel*'
   }

   It 'keeps the Alpha 7 changes out of <Tag>' -ForEach @(
      @{ Tag = 'v1.0.0-rc.2' }
      @{ Tag = 'v1.0.0-alpha.6' }
      @{ Tag = 'v1.0.0-nightly.20261218' }
      @{ Tag = 'v1.0.0' }
   ) {
      $notes = Get-UndaReleaseNote (Get-UndaRelease $Tag)
      $notes | Should -Not -Match 'Changes in Alpha 7'
      $notes | Should -Match '## Unda22 for Windows'
   }

   It 'keeps RC2 notes out of <Tag>' -ForEach @(
      @{ Tag = 'v1.0.0-alpha.7' }
      @{ Tag = 'v1.0.0-nightly.20261218' }
      @{ Tag = 'v1.0.0' }
   ) {
      Get-UndaReleaseNote (Get-UndaRelease $Tag) | Should -Not -Match '## Changes in RC2'
   }
}

Describe 'Native source and Windows endpoint comparison' {
   BeforeEach {
      $script:MixReport = Join-Path $TestDrive 'mix.xml'
      $script:MixCases = foreach($mix in 48000, 96000, 44100)
      {
         foreach($source in 96000, 48000)
         {
            "<testcase name='mix.$mix.$source' status='run'><system-out>source $source Hz, mix $mix Hz, $($source * 2) frames, 198 packets, 2.000 s, first refill 1.100 ms, reported latency 0.00 ms, process CPU 0.010%, queue underruns 0</system-out></testcase>"
         }
      }
      $script:MixXml = "<testsuite tests='6' failures='0' skipped='0'>$($MixCases -join '')</testsuite>"
   }

   It 'accepts all six combinations in any order' {
      Set-Content -LiteralPath $MixReport -Value $MixXml
      { Assert-UndaMix -Report $MixReport } | Should -Not -Throw
   }

   It 'distinguishes a targeted host check from complete hardware coverage' {
      $partial = "<testsuite tests='4' failures='0' skipped='0'>$($MixCases[0..3] -join '')</testsuite>"
      Set-Content -LiteralPath $MixReport -Value $partial
      { Assert-UndaMix -Report $MixReport -MixHz 48000, 96000 } | Should -Not -Throw
      { Assert-UndaMix -Report $MixReport -MixHz 44100, 48000 } | Should -Throw '*mix result*'
      { Assert-UndaMix -Report $MixReport -MixHz 48000, 48000 } | Should -Throw '*mix result*'
      { Assert-UndaMix -Report $MixReport } | Should -Throw '*mix result*'
   }

   It 'rejects <Case> in a source and mix report' -ForEach @(
      @{ Case = 'a missing case'; Old = "name='mix.44100.96000'"; New = "name='other'" }
      @{ Case = 'a duplicated case'; Old = 'mix.48000.48000'; New = 'mix.48000.96000' }
      @{ Case = 'a skipped test'; Old = "status='run'"; New = "status='notrun'" }
      @{ Case = 'a hidden failure'; Old = '</testcase>'; New = '<failure/></testcase>' }
      @{ Case = 'a disabled result'; Old = "tests='6'"; New = "tests='6' disabled='1'" }
      @{ Case = 'a summary error'; Old = "failures='0'"; New = "failures='1'" }
      @{ Case = 'a different endpoint rate'; Old = 'mix 44100 Hz'; New = 'mix 48000 Hz' }
      @{ Case = 'a different source'; Old = 'source 96000 Hz'; New = 'source 48000 Hz' }
      @{ Case = 'a truncated Reference run'; Old = '192000 frames'; New = '96000 frames' }
      @{ Case = 'a short render'; Old = '96000 frames'; New = '95999 frames' }
      @{ Case = 'a missing timing'; Old = '2.000 s, '; New = '' }
      @{ Case = 'an impossible duration'; Old = '2.000 s'; New = '0.010 s' }
      @{ Case = 'a missing refill'; Old = '198 packets'; New = '1 packets' }
      @{ Case = 'more packets than frames'; Old = '198 packets'; New = '192001 packets' }
      @{ Case = 'an impossible refill time'; Old = '1.100 ms'; New = '3000.000 ms' }
      @{ Case = 'impossible CPU'; Old = '0.010%'; New = '101.000%' }
      @{ Case = 'an empty stream'; Old = '198 packets'; New = '0 packets' }
      @{ Case = 'an underrun'; Old = 'underruns 0'; New = 'underruns 1' }
      @{ Case = 'a missing measurement'; Old = 'system-out'; New = 'system-err' }
   ) {
      Set-Content -LiteralPath $MixReport -Value $MixXml.Replace($Old, $New)
      { Assert-UndaMix -Report $MixReport } | Should -Throw '*mix result*'
   }
}

Describe 'Native coverage' {
   BeforeEach {
      $script:CoveragePath = Join-Path $TestDrive 'coverage.xml'
      $script:Fixture = @'
<coverage><packages><package><classes>
<class filename="R:\src\engine\engine.cpp"><lines><line number="5" hits="1" /></lines></class>
<class filename="R:\src\cli\main.c"><lines><line number="39" hits="0" /><line number="125" hits="2" /></lines></class>
<class filename="R:/src/cli/main.c"><lines><line number="39" hits="3" /></lines></class>
<class filename="R:\tests\cli_faults.c"><lines><line number="5" hits="0" /></lines></class>
</classes></package></packages></coverage>
'@
   }

   It 'merges the same source line across the production and test executables' {
      Set-Content -LiteralPath $CoveragePath -Value $Fixture
      Assert-UndaNativeCoverage $CoveragePath | Should -Be @('engine coverage 1/1', 'cli coverage 2/2')
   }

   It 'rejects a report with <Problem>' -ForEach @(
      @{ Problem = 'an uncovered CLI line'; Find = 'hits="3"'; Replacement = 'hits="0"' }
      @{ Problem = 'an uncovered engine line'; Find = 'hits="1"'; Replacement = 'hits="0"' }
      @{ Problem = 'a missing entry point'; Find = 'main.c'; Replacement = 'other.c' }
      @{ Problem = 'a missing engine implementation'; Find = 'engine.cpp'; Replacement = 'other.hpp' }
   ) {
      Set-Content -LiteralPath $CoveragePath -Value $Fixture.Replace($Find, $Replacement)
      { Assert-UndaNativeCoverage $CoveragePath } | Should -Throw '*Missing or insufficient*'
   }
}

Describe 'Version tags' {
   It 'keeps <Tag> on <Channel> with <Id>' -ForEach @(
      @{ Tag = 'v1.0.0'; Channel = 'stable'; Id = 'Unda22' }
      @{ Tag = 'v1.0.0-alpha.0.1'; Channel = 'dev'; Id = 'Unda22.dev' }
      @{ Tag = 'v2.1.3-rc.1'; Channel = 'dev'; Id = 'Unda22.dev' }
   ) {
      $version = Get-UndaRelease -Tag $Tag
      $version.Version | Should -BeExactly $Tag.Substring(1)
      $version.Channel | Should -BeExactly $Channel
      $version.Id | Should -BeExactly $Id
   }

   It 'rejects <_>' -ForEach @('V1.0.0', 'refs/heads/main', 'v1.2', 'v01.2.3', 'v1.2.3-01',
      'v1.0.0+other', 'v1.0.0.0', 'v1.0.0-rc..5', 'v1.0.0-', 'v1.2.3-beta.02', 'v1.0.0 ', "v1.0.0`n") {
      $tag = $_
      { Get-UndaRelease -Tag $tag } | Should -Throw '*tag*'
   }
}

Describe 'Test evidence' {
   It 'requires all consent and cancellation paths exactly once even when the total looks right' {
      $report = Join-Path $TestDrive 'prompts.trx'
      $cases = foreach($scenario in 'cancel', 'failure', 'unavailable', 'conflict', 'current', 'decline', 'interrupt', 'later', 'restart', 'readyRestart', 'readyLater', 'close', 'launchFailure', 'enable', 'disable', 'cancelOptions')
      {
         '<UnitTestResult testName="Unda22.UiTests.UpdatePromptTests.RequiresEachExplicitDecision(scenario: &quot;' + $scenario + '&quot;)" outcome="Passed"/>'
      }
      $cases += '<UnitTestResult testName="Unda22.UiTests.LayoutTests.KeepsHelpAndUpdatesSeparate" outcome="Passed"/>'
      $compact = '<UnitTestResult testName="Unda22.UiTests.LayoutTests.FitsUpdateConsent" outcome="Passed"/>'
      $cases += $compact
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='18' executed='18' passed='18'/></ResultSummary><Results>$($cases -join '')</Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 18 -UpdateDialogs } | Should -Not -Throw
      foreach($bad in $xml.Replace('FitsUpdateConsent', 'Unrelated'), $xml.Replace($compact, $compact + $compact))
      {
         Set-Content -LiteralPath $report -Value $bad
         { Assert-UndaTestRun $report 18 -UpdateDialogs } | Should -Throw '*compact update consent*'
      }
      Set-Content -LiteralPath $report -Value $xml.Replace('KeepsHelpAndUpdatesSeparate', 'Unrelated')
      { Assert-UndaTestRun $report 18 -UpdateDialogs } | Should -Throw '*help and update dialog*'
      foreach($missing in 'unavailable', 'conflict', 'interrupt', 'readyRestart', 'readyLater', 'close', 'launchFailure', 'enable', 'disable', 'cancelOptions')
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($missing, 'unrelated')
         { Assert-UndaTestRun $report 18 -UpdateDialogs } | Should -Throw '*update dialog case*'
      }
   }

   It 'requires the real composition result and a complete size and scene matrix' {
      $report = Join-Path $TestDrive 'composition.trx'
      $lines = foreach($place in 'player', 'portrait', 'compact', 'wide', 'surface', 'vertical', 'uhd', 'ultrawide')
      {
         $size = switch($place)
         {
            'surface' { '2000x843 2000x843' }
            'vertical' { '1080x1920 1080x1920' }
            'uhd' { '3840x2160 3840x2160' }
            'ultrawide' { '5120x2160 5120x2160' }
            default { '1142x1242 810x543' }
         }
         foreach($style in 'spectrum', 'vu', 'eclipse') { "$place-$style $size 1.25" }
      }
      $case = "<UnitTestResult testName='Unda22.UiTests.LayoutTests.FitsComposedVisuals' outcome='Passed'><Output><StdOut>$($lines -join [Environment]::NewLine)</StdOut></Output></UnitTestResult>"
      $overlay = "<UnitTestResult testName='Unda22.UiTests.LayoutTests.ShowsBrandedOverlays' outcome='Passed'/>"
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='2' executed='2' passed='2'/></ResultSummary><Results>$case$overlay</Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 2 -Composition } | Should -Not -Throw
      Set-Content -LiteralPath $report -Value $xml.Replace('2000x843 2000x843', '2000x843 1999x844')
      { Assert-UndaTestRun $report 2 -Composition } | Should -Not -Throw
      foreach($bad in $xml.Replace('ShowsBrandedOverlays', 'Other'), $xml.Replace('FitsComposedVisuals', 'Unrelated'), $xml.Replace($case, $case * 2),
         $xml.Replace('2000x843 2000x843', '2000x843 1998x843'), $xml.Replace('1080x1920 1080x1920', '1080x1920 1080x1922'),
         $xml.Replace('3840x2160', '1920x1080'), $xml.Replace('5120x2160', '3840x2160'),
         $xml.Replace('3840x2160 3840x2160', '3840x2160 3840x2158'), $xml.Replace('5120x2160 5120x2160', '5120x2160 5118x2160'),
         $xml.Replace('ultrawide-vu', 'uhd-vu'), $xml.Replace('2000x843', '800x600'), $xml.Replace('1080x1920', '720x1280'),
         $xml.Replace('810x543', '1144x543'), $xml.Replace('810x543', '810x1244'),
         $xml.Replace('portrait-vu', 'player-vu'), $xml.Replace('810x543', '0x0'), $xml.Replace($lines[-1], ''))
      {
         Set-Content -LiteralPath $report -Value $bad
         { Assert-UndaTestRun $report 1 -Composition } | Should -Throw '*composition*'
      }
   }

   It 'requires each player text measurement once, including compact at double text size' {
      $report = Join-Path $TestDrive 'layouts.trx'
      $cases = foreach($sample in '320, percent: 100', '320, percent: 200', '340, percent: 125', '440, percent: 200', '460, percent: 150', '640, percent: 200', '1440, percent: 100', '2048, percent: 125')
      {
         '<UnitTestResult testName="Unda22.UiTests.LayoutTests.FitsPlayerText(width: ' + $sample + ')" outcome="Passed"/>'
      }
      $cases += '<UnitTestResult testName="Unda22.UiTests.LayoutTests.ResizePlayerContinuously" outcome="Passed"/>'
      $cases += '<UnitTestResult testName="Unda22.UiTests.LayoutTests.ShowsAudioRecovery" outcome="Passed"/>'
      $cases += '<UnitTestResult testName="Unda22.UiTests.LayoutTests.RecoversPreferencesAfterLock" outcome="Passed"/>'
      $cases += '<UnitTestResult testName="Unda22.UiTests.LayoutTests.StopsPlaybackBeforeUpdateHandoff" outcome="Passed"/>'
      $chooser = '<UnitTestResult testName="Unda22.UiTests.LayoutTests.FitsVisualChooser" outcome="Passed"/>'
      $cases += $chooser
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='13' executed='13' passed='13'/></ResultSummary><Results>$($cases -join '')</Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 13 -Layout } | Should -Not -Throw
      Set-Content -LiteralPath $report -Value $xml.Replace('ResizePlayerContinuously', 'Unrelated')
      { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*layout sweep*'
      foreach($bad in $xml.Replace('FitsVisualChooser', 'Unrelated'), $xml.Replace($chooser, $chooser + $chooser))
      {
         Set-Content -LiteralPath $report -Value $bad
         { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*visual chooser*'
      }
      Set-Content -LiteralPath $report -Value $xml.Replace('ShowsAudioRecovery', 'Unrelated')
      { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*audio recovery*'
      Set-Content -LiteralPath $report -Value $xml.Replace('RecoversPreferencesAfterLock', 'Unrelated')
      { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*preferences recovery*'
      Set-Content -LiteralPath $report -Value $xml.Replace('StopsPlaybackBeforeUpdateHandoff', 'Unrelated')
      { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*update shutdown*'
      foreach($change in '640, percent: 200', '320, percent: 100', '320, percent: 20')
      {
         Set-Content -LiteralPath $report -Value $xml.Replace('320, percent: 200', $change)
         { Assert-UndaTestRun $report 13 -Layout } | Should -Throw '*player layout*'
      }
   }

   It 'requires both the installer and the retried handoff to match the exact same package' {
      $report = Join-Path $TestDrive 'update.trx'
      $digests = "1.0.0-alpha.1 $('A' * 64) $('B' * 64)"
      $expected = "Staged $digests"
      $first = "<UnitTestResult testName='Unda22.Core.Tests.UpdateFeedTests.StagesDevelopmentSetup' outcome='Passed'><Output><StdOut>$expected</StdOut></Output></UnitTestResult>"
      $second = "<UnitTestResult testName='Unda22.Core.Tests.InstalledUpdatesTests.RetriesFailedHandoffWithFreshConsent' outcome='Passed'><Output><StdOut>Retried $digests</StdOut></Output></UnitTestResult>"
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='2' executed='2' passed='2'/></ResultSummary><Results>$first$second</Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 2 -StagingReceipt $expected } | Should -Not -Throw
      $changes = @(
         $xml.Replace('StagesDevelopmentSetup', 'AnotherTest')
         $xml.Replace($second, $first)
         $xml.Replace('Retried 1.0.0-alpha.1', 'Retried 1.0.0-alpha.2')
         $xml.Replace($second, $second.Replace('A' * 64, 'C' * 64))
         $xml.Replace($second, $second.Replace('B' * 64, 'D' * 64))
      )
      foreach($change in $changes)
      {
         Set-Content -LiteralPath $report -Value $change
         { Assert-UndaTestRun $report 2 -StagingReceipt $expected } | Should -Throw '*staging receipt*'
      }
   }

   It 'requires matching <Channel> splash and About labels from the packaged player and both audio states' -ForEach @(
      @{ Version = '1.0.0-alpha.0.8'; Channel = 'DEV' }
      @{ Version = '1.0.0-nightly.20261218'; Channel = 'NIGHTLY' }
      @{ Version = '1.0.0'; Channel = 'STABLE' }
   ) {
      $report = Join-Path $TestDrive 'identity.trx'
      $label = "Version $Version  `u{00b7}  Build 123456789 | Published 2026-12-01"
      $xml = @"
<TestRun><ResultSummary outcome='Completed'><Counters total='3' executed='3' passed='3'/></ResultSummary><Results>
<UnitTestResult testName='Unda22.UiTests.LayoutTests.KeepsHelpAndUpdatesSeparate' outcome='Passed'/>
<UnitTestResult testName='Unda22.UiTests.LayoutTests.ShowsAudioRecovery' outcome='Passed'/>
<UnitTestResult testName='Unda22.UiTests.LayoutTests.ShowsBrandedOverlays' outcome='Passed'>
<Output><StdOut>Splash | $label
ABOUT UNDA22  `u{00b7}  $Channel | $label</StdOut></Output></UnitTestResult></Results></TestRun>
"@
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 3 -OverlayReceipt $label } | Should -Not -Throw
      { Assert-UndaTestRun $report 3 -OverlayReceipt $label.Replace('Published', 'Draft') } | Should -Throw '*expected overlay receipt*'
      Set-Content -LiteralPath $report -Value $xml.Replace('KeepsHelpAndUpdatesSeparate', 'AnotherTest')
      { Assert-UndaTestRun $report 3 -OverlayReceipt $label } | Should -Throw '*help and update dialog*'
      foreach($other in 'DEV', 'NIGHTLY', 'STABLE')
      {
         if($other -ceq $Channel) { continue }
         Set-Content -LiteralPath $report -Value $xml.Replace("  $Channel |", "  $other |")
         { Assert-UndaTestRun $report 3 -OverlayReceipt $label } | Should -Throw '*packaged identity*'
      }
      foreach($bad in $xml.Replace('Splash | Version 1', 'Splash | Version 2'),
         $xml.Replace('123456789', '123456788'), $xml.Replace('2026-12-01', '2026-12-02'), $xml.Replace('ShowsAudioRecovery', 'AnotherTest'))
      {
         Set-Content -LiteralPath $report -Value $bad
         { Assert-UndaTestRun $report 3 -OverlayReceipt $label } | Should -Throw '*packaged identity*'
      }
   }

   It 'requires both the actual root launcher and repair case in portable results' {
      $report = Join-Path $TestDrive 'portable.trx'
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='3' executed='3' passed='3'/></ResultSummary><Results><UnitTestResult testName='Unda22.UiTests.LaunchTests.StartsThroughPortableLauncher' outcome='Passed'/><UnitTestResult testName='Unda22.UiTests.LaunchTests.IncompleteInstallGivesRecoveryAdvice' outcome='Passed'/></Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml.Replace('StartsThroughPortableLauncher', 'AnotherTest')
      { Assert-UndaTestRun $report 3 -Portable } | Should -Throw '*launcher*'
      Set-Content -LiteralPath $report -Value $xml.Replace('IncompleteInstallGivesRecoveryAdvice', 'AnotherTest')
      { Assert-UndaTestRun $report 3 -Portable } | Should -Throw '*recovery*'
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 3 -Portable } | Should -Not -Throw
   }

   It 'requires a complete shell registration receipt for the actual player' {
      $report = Join-Path $TestDrive 'tray.trx'
      $player = Join-Path $TestDrive 'Unda22.exe'
      $files = 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll'
      $hashes = foreach($file in $files)
      {
         $path = Join-Path $TestDrive $file
         Set-Content -LiteralPath $path -Value $file
         "Player $file $((Get-FileHash -LiteralPath $path).Hash)"
      }
      $order = 'Transport Mute Volume Stay Move Visuals Settings Quit'
      $receipt = "Keyboard normal - $order`r`nKeyboard compact - $order`r`nTray registration - present, removed, restored, released on Quit"
      $activation = 'Tray activation - single opens mini, double restores foreground, one transport'
      $size = 'Compact save - 425x450 pixels at 120 DPI'
      $restart = 'Restart - compact bounds and volume restored, ready without playback'
      $log = 'Activity log - two requests, one live window, released on Quit'
      $receipt += "`r`n$activation`r`n$size`r`n$restart`r`n$log"
      $receipt += "`r`n" + ($hashes -join "`r`n")
      $guide = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.ReadsListeningGuideWithKeyboard' outcome='Passed'/>"
      $gestures = @(
         'Tray callback - single opens mini, double restores original window, one transport'
         'Tray dismissal - Escape, Dismiss and Close reuse one mini player'
         'Tray exit - icon removed, volume saved, no playback'
      )
      $tray = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.RestoresOneQuietPlayerFromTray' outcome='Passed'><Output><StdOut>$(($hashes + $gestures) -join "`r`n")</StdOut></Output></UnitTestResult>"
      $eclipse = 'About eclipse - Escape and Close returned focus to Settings'
      $fallback = 'About fallback - Escape and Close returned focus to Settings'
      $about = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.DismissesAboutAndRestoresFocus' outcome='Passed'><Output><StdOut>$eclipse`r`n$fallback</StdOut></Output></UnitTestResult>"
      $launches = @(
         'Startup splash - Blue Hour'
         'Startup direct - Blue Hour'
         'Startup direct - Hi-Fi Spectrum'
         'Startup direct - Stereo VU'
         'Startup direct - Off'
      )
      $startup = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.RestoresVisualsInPlayerOnStartup' outcome='Passed'><Output><StdOut>$($launches -join "`r`n")</StdOut></Output></UnitTestResult>"
      $xml = "<TestRun><ResultSummary outcome='Completed'><Counters total='5' executed='5' passed='5'/></ResultSummary><Results><UnitTestResult testName='Unda22.UiTests.LaunchTests.OpensOneQuietPlayer' outcome='Passed'><Output><StdOut>$receipt</StdOut></Output></UnitTestResult>$guide$tray$about$startup$(Get-GraphicsFixture)</Results></TestRun>"
      Set-Content -LiteralPath $report -Value $xml
      { Assert-UndaTestRun $report 1 -Player $player } | Should -Not -Throw
      foreach($replacement in '', "$tray$tray", $tray.Replace('Passed', 'Failed'), $tray.Replace($hashes[0], $hashes[1]),
         $tray.Replace($gestures[0], $activation), $tray.Replace($gestures[1], ''), $tray.Replace($gestures[2], $gestures[1]))
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($tray, $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '* tray *'
      }
      foreach($replacement in '', "$guide$guide", $guide.Replace('Passed', 'Failed'))
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($guide, $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*Listening guide*'
      }
      foreach($replacement in '', "$about$about", $about.Replace('Passed', 'Failed'), $about.Replace($eclipse, ''), $about.Replace($fallback, $eclipse))
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($about, $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*About*'
      }
      foreach($replacement in '', "$startup$startup", $startup.Replace('Passed', 'Failed'), $startup.Replace('splash', 'direct'),
         $startup.Replace($launches[1], ''), $startup.Replace($launches[2], $launches[3]), $startup.Replace($launches[4], ''))
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($startup, $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*visual startup*'
      }
      foreach($file in $files)
      {
         $path = Join-Path $TestDrive $file
         Set-Content -LiteralPath $path -Value 'rebuilt'
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*player binary*'
         Set-Content -LiteralPath $path -Value $file
      }
      foreach($replacement in '', ($hashes[1] + "`n" + $hashes[1]), $hashes[0])
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($hashes[1], $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*player binary*'
      }
      foreach($line in $activation, $restart, $log)
      {
         $label = ($line -split ' - ')[0]
         foreach($replacement in '', "$line`n$line", "$label - incomplete")
         {
            Set-Content -LiteralPath $report -Value $xml.Replace($line, $replacement)
            { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw "*$label*"
         }
      }
      foreach($replacement in '', "$size`n$size", 'Compact save - 531x563 pixels at 120 DPI', 'Compact save - 425x487 pixels at 120 DPI',
         'Compact save - 425x450 pixels at 96 DPI', 'Compact save - 0x0 pixels at 0 DPI')
      {
         Set-Content -LiteralPath $report -Value $xml.Replace($size, $replacement)
         { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*compact*'
      }
      Set-Content -LiteralPath $report -Value $xml.Replace('Keyboard compact', 'Keyboard normal')
      { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*keyboard*'
      Set-Content -LiteralPath $report -Value $xml.Replace('Mute Volume', 'Volume Mute')
      { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*keyboard*'
      Set-Content -LiteralPath $report -Value $xml.Replace('restored, ', '')
      { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*tray*'
      Set-Content -LiteralPath $report -Value $xml.Replace('OpensOneQuietPlayer', 'AnotherTest')
      { Assert-UndaTestRun $report 1 -Player $player } | Should -Throw '*tray*'
   }

   It 'keeps public updates and dedicated package tests out of desktop and coverage runs' {
      Get-UndaDesktopFilter -Hardware | Should -BeExactly 'Category!=Portable&Category!=Installed&Category!=InstalledFeed&Category!=InstalledStartup&Category!=InstalledRecovery&Category!=Reinstall&Category!=Published'
      Get-UndaDesktopFilter | Should -BeExactly 'Category!=Portable&Category!=Installed&Category!=InstalledFeed&Category!=InstalledStartup&Category!=InstalledRecovery&Category!=Reinstall&Category!=Published&Category!=Composition&Category!=TrayPlayback&Category!=FullScreen'
      Get-UndaDesktopFilter -Portable | Should -BeExactly 'FullyQualifiedName~Unda22.UiTests.LaunchTests&Category!=Composition&Category!=TrayPlayback&Category!=FullScreen'
      Get-UndaDesktopFilter -Portable -Hardware | Should -BeExactly 'FullyQualifiedName~Unda22.UiTests.LaunchTests'
   }

   It 'rejects a <Case> public client before loading any release code' -Skip:(!$IsWindows) -ForEach @(
      @{ Case = 'changed'; Message = '*trusted digest*' }
      @{ Case = 'unsigned'; Message = '*publisher and timestamp*' }
   ) {
      $folder = New-Item -ItemType Directory -Path "$TestDrive/$Case/player/current"
      $file = Join-Path $folder.FullName 'Unda22.Core.dll'
      Set-Content -LiteralPath $file -Value 'unsigned fixture'
      $digest = $Case -eq 'changed' ? ('A' * 64) : (Get-FileHash -LiteralPath $file).Hash
      $options = @{ ReleaseRoot = "$TestDrive/$Case"; PublishedCoreHash = $digest; ExpectedSubject = 'CN=Fixture' }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw $Message
   }

   It 'rejects a <Case> previous release before loading any client' -ForEach @(
      @{ Case = 'same version'; Version = '1.0.0-alpha.7' }
      @{ Case = 'newer version'; Version = '1.0.0-alpha.8' }
      @{ Case = 'nightly'; Version = '1.0.0-nightly.20261218' }
      @{ Case = 'stable'; Version = '1.0.0' }
   ) {
      $folder = Join-Path $TestDrive $Case
      foreach($part in 'current', 'previous')
      {
         $files = New-Item -ItemType Directory -Path "$folder/$part/files"
         $tag = $part -ceq 'current' ? 'v1.0.0-alpha.7' : "v$Version"
         @{ release = Get-UndaRelease $tag } | ConvertTo-Json | Set-Content -LiteralPath "$files/player.build.json"
      }
      $options = @{
         ReleaseRoot         = "$folder/current"
         PreviousReleaseRoot = "$folder/previous"
         PublishedCoreHash   = 'A' * 64
         ExpectedSubject     = 'CN=Fixture'
      }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*earlier release on the same channel*'
   }

   It 'requires an explicit private apply before checking both overlays and restores the host' {
      $original = $env:UNDA22_PROMPT_HOST
      try
      {
         $env:UNDA22_PROMPT_HOST = 'unchanged'
         $options = @{ ReleaseRoot = $TestDrive; PublishedCoreHash = 'A' * 64; ExpectedSubject = 'CN=Fixture' }
         { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -VerifyOverlays } | Should -Throw '*requires ApplyWithPreviousZipHash*'
         $env:UNDA22_PROMPT_HOST | Should -BeExactly 'unchanged'
      }
      finally { $env:UNDA22_PROMPT_HOST = $original }
   }

   It 'requires an explicit earlier release and automatic Quit for the private updater' {
      $options = @{
         ReleaseRoot              = $TestDrive
         PublishedCoreHash        = 'A' * 64
         ApplyWithPreviousZipHash = 'B' * 64
         ExpectedSubject          = 'CN=Fixture'
      }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*requires PreviousReleaseRoot and the automatic Quit test*'
      $options.PreviousReleaseRoot = $TestDrive
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -ManualOnly } | Should -Throw '*requires PreviousReleaseRoot and the automatic Quit test*'
   }

   It 'never launches a portable player as part of a check for manual updates or an intercepted handoff' {
      $options = @{
         ReleaseRoot         = $TestDrive
         PublishedCoreHash   = 'A' * 64
         ExpectedSubject     = 'CN=Fixture'
         VerifyPlayerZipHash = 'B' * 64
      }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -ManualOnly } | Should -Throw '*single release or a private apply*'
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -PreviousReleaseRoot $TestDrive } | Should -Throw '*both ZIP hashes*'
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -PreparedRestartOnly } | Should -Throw '*intercepted startup check*'
   }

   It 'rejects <Case> before executing a published portable player and restores the environment' -ForEach @(
      @{ Case = 'a missing player ZIP'; Count = 0 }
      @{ Case = 'an untrusted player ZIP'; Count = 1 }
      @{ Case = 'duplicate player ZIPs'; Count = 2 }
   ) {
      $root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $files = New-Item -ItemType Directory -Path "$root/files"
      for($i = 0; $i -lt $Count; ++$i) { Set-Content -LiteralPath "$files/$i-Portable.zip" -Value 'changed' }
      $options = @{
         ReleaseRoot         = $root
         PublishedCoreHash   = 'A' * 64
         ExpectedSubject     = 'CN=Fixture'
         VerifyPlayerZipHash = 'B' * 64
      }
      $original = $env:UNDA22_PLAYER_ZIP_HASH
      try
      {
         $env:UNDA22_PLAYER_ZIP_HASH = 'unchanged'
         { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*portable player ZIP with the trusted SHA-256*'
         $env:UNDA22_PLAYER_ZIP_HASH | Should -BeExactly 'unchanged'
      }
      finally { $env:UNDA22_PLAYER_ZIP_HASH = $original }
   }

   It 'rejects an unsigned player even with the expected archive digest' -Skip:(!$IsWindows) {
      $root = Join-Path $TestDrive 'untrusted-player'
      $null = New-Item -ItemType Directory -Path "$root/files", "$root/player/current"
      Set-Content -LiteralPath "$root/player/current/Unda22.exe" -Value 'unsigned'
      Set-Content -LiteralPath "$root/files/client-Portable.zip" -Value 'archive'
      $options = @{
         ReleaseRoot         = $root
         PublishedCoreHash   = 'A' * 64
         ExpectedSubject     = 'CN=Fixture'
         VerifyPlayerZipHash = (Get-FileHash -LiteralPath "$root/files/client-Portable.zip").Hash
      }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*publisher and timestamp on Unda22.exe*'
   }

   It 'keeps prepared restart verification separate from a manual-only check or applying an update' {
      $options = @{
         ReleaseRoot         = $TestDrive
         PublishedCoreHash   = 'A' * 64
         ExpectedSubject     = 'CN=Fixture'
         PreparedRestartOnly = $true
      }
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -ManualOnly } | Should -Throw '*intercepted startup check*'
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -VerifyOverlays } | Should -Throw '*intercepted startup check*'
      { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options -ApplyWithPreviousZipHash ('B' * 64) } | Should -Throw '*intercepted startup check*'
   }

   It 'refuses <Case> before loading an updater and restores the caller environment' -ForEach @(
      @{ Case = 'a missing ZIP'; Count = 0 }
      @{ Case = 'a changed ZIP'; Count = 1 }
      @{ Case = 'two ZIPs'; Count = 2 }
   ) {
      $root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      foreach($version in '6', '7')
      {
         $files = New-Item -ItemType Directory -Path "$root/$version/files"
         @{ release = Get-UndaRelease "v1.0.0-alpha.$version" } | ConvertTo-Json | Set-Content -LiteralPath "$files/player.build.json"
      }
      for($i = 0; $i -lt $Count; ++$i) { Set-Content -LiteralPath "$root/6/files/$i-Portable.zip" -Value 'changed' }
      $options = @{
         ReleaseRoot              = "$root/7"
         PreviousReleaseRoot      = "$root/6"
         PublishedCoreHash        = 'A' * 64
         ApplyWithPreviousZipHash = 'B' * 64
         ExpectedSubject          = 'CN=Fixture'
      }
      $original = $env:UNDA22_PREVIOUS_ZIP_HASH
      try
      {
         $env:UNDA22_PREVIOUS_ZIP_HASH = 'unchanged'
         { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*previous portable ZIP with the trusted SHA-256*'
         $env:UNDA22_PREVIOUS_ZIP_HASH | Should -BeExactly 'unchanged'
      }
      finally { $env:UNDA22_PREVIOUS_ZIP_HASH = $original }
   }

   It 'requires the earlier client digest and restores the previous environment after rejection' -Skip:(!$IsWindows) {
      $root = Join-Path $TestDrive 'digest'
      foreach($version in '6', '7')
      {
         $files = New-Item -ItemType Directory -Path "$root/$version/files"
         @{ release = Get-UndaRelease "v1.0.0-alpha.$version" } | ConvertTo-Json | Set-Content -LiteralPath "$files/player.build.json"
         $bin = New-Item -ItemType Directory -Path "$root/$version/player/current"
         Set-Content -LiteralPath "$bin/Unda22.Core.dll" -Value "client $version"
      }
      $options = @{
         ReleaseRoot         = "$root/7"
         PreviousReleaseRoot = "$root/6"
         PublishedCoreHash   = (Get-FileHash -LiteralPath "$root/7/player/current/Unda22.Core.dll").Hash
         ExpectedSubject     = 'CN=Fixture'
      }
      $original = $env:UNDA22_PREVIOUS_RELEASE
      try
      {
         $env:UNDA22_PREVIOUS_RELEASE = 'unchanged'
         { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*trusted digest*'
         $env:UNDA22_PREVIOUS_RELEASE | Should -BeExactly 'unchanged'
         $options.PublishedCoreHash = (Get-FileHash -LiteralPath "$root/6/player/current/Unda22.Core.dll").Hash
         { & "$PSScriptRoot/../tools/Test-PublishedUpdate.ps1" @options } | Should -Throw '*publisher and timestamp*'
      }
      finally { $env:UNDA22_PREVIOUS_RELEASE = $original }
   }

   It 'uses the solution test output in an x64 shell and restores the caller on failure' {
      Mock New-Item {} -ParameterFilter { $Path -like 'out/desktop-tests/*' }
      Mock dotnet {
         if($args[0] -in 'restore', 'build')
         {
            if(($args -join '') -notmatch '-p:?Platform=x64') { throw "Missing x64 solution platform in $args." }
            return
         }
         if($args[0] -eq 'test' -and '--no-build' -in $args -and !$env:Platform) { throw 'Reached solution tests.' }
         throw "Unexpected test selection on platform '$env:Platform'."
      }
      $original = $env:Platform
      try
      {
         $env:Platform = 'x64'
         { & "$PSScriptRoot/../tools/Test-Desktop.ps1" } | Should -Throw '*Reached solution tests*'
         $env:Platform | Should -BeExactly 'x64'
      }
      finally { $env:Platform = $original }
   }

   It 'isolates changed-line coverage from the shell platform even when a running player blocks profiling' {
      Mock Get-Process {
         if($env:Platform) { throw 'Coverage inherited the shell platform.' }
         'running player'
      } -ParameterFilter { $Name -contains 'Unda22' }
      $original = $env:Platform
      try
      {
         $env:Platform = 'x64'
         $revision = 'a' * 40
         { & "$PSScriptRoot/../tools/Test-ChangeCoverage.ps1" -Base $revision -Revision $revision } | Should -Throw '*existing player*'
         $env:Platform | Should -BeExactly 'x64'
      }
      finally { $env:Platform = $original }
   }

   It 'requires an explicit live desktop for the <Script> pointer test' -ForEach @(
      @{ Script = 'Test-Windows'; Options = @{} }
      @{ Script = 'Test-Desktop'; Options = @{ Hardware = $true } }
      @{ Script = 'Test-Package'; Options = @{ Desktop = $true; SigningModule = 'missing-module.psm1' } }
   ) {
      { & "$PSScriptRoot/../tools/$Script.ps1" -Pointer @Options } | Should -Throw '*require -Desktop and -Hardware*'
   }

   It 'requires live phase results when the hardware and desktop suites run together' {
      $report = Join-Path $TestDrive 'desktop.trx'
      $head = "<TestRun><ResultSummary outcome='Completed'><Counters total='2' executed='2' passed='2'/></ResultSummary><Results><UnitTestResult testName='Unda22.UiTests.LaunchTests.OpensOneQuietPlayer' outcome='Passed'><Output><StdOut>"
      $firstClock = 'Clock 48000 Hz - held, paused, interrupted, restored, resumed, no clock announcements'
      $secondClock = $firstClock.Replace('48000', '96000')
      $clock = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.KeepsListeningTimeThroughTrayPlayback' outcome='Passed'><Output><StdOut>$firstClock`n$secondClock</StdOut></Output></UnitTestResult>"
      $scene = "<UnitTestResult testName='Unda22.UiTests.LaunchTests.ReleasesFullScreenWindowAfterExit' outcome='Passed'><Output><StdOut>Full screen - Blue Hour frame, original window, quiet exit</StdOut></Output></UnitTestResult>"
      $foot = "</StdOut></Output></UnitTestResult>$(Get-GraphicsFixture -Live)$clock$scene</Results></TestRun>"
      $phases = 'visible', 'hidden', 'visible', 'covered', 'visible', 'off', 'visible', 'off', 'visible', 'off', 'visible', 'off', 'tray', 'off', 'visible', 'off', 'visible', 'off', 'visible', 'off', 'visible', 'paused', 'off', 'visible', 'paused', 'off'
      $rows = foreach($phase in $phases)
      {
         switch($phase)
         {
            'visible' { 'Surface visible 5120x2160, 3.500 s, 210 presents, 60.00 FPS, target 60, 336000 frames, 0 underruns, 0 late renders' }
            'paused' { 'Surface paused 0x0, 1.200 s, 0 presents, 0.00 FPS, target 0, 0 frames, 0 underruns, 0 late renders' }
            { $_ -in 'hidden', 'covered' } { "Surface $phase 5120x2160, 1.200 s, 0 presents, 0.00 FPS, target 60, 115200 frames, 0 underruns, 0 late renders" }
            default { "Surface $phase 0x0, 1.200 s, 0 presents, 0.00 FPS, target 0, 115200 frames, 0 underruns, 0 late renders" }
         }
      }
      $lines = $rows -join "`r`n"
      $lines += "`r`nIdle controls - hidden, keyboard focus, hidden"
      $lines += "`r`nVisuals off - player dismissed the scene during playback"
      $lines += "`r`nExit full screen - scene button returned to audio"
      $lines += "`r`nEscape - returned to audio from idle with original player bounds"
      $lines += "`r`nLive region - output check and Play after suspend"
      $lines += "`r`nLive region - output check and Play after automatic wake"
      $lines += "`r`nLive region - pause and output check"
      $lines += "`r`nMedia keys - restored after Play, released after waking from pause"
      $lines += "`r`nRecovery after suspend paused at 1200, resumed through 78000`r`n"
      $lines += "Recovery after automatic wake paused at 79000, resumed through 152000`r`n"
      Set-Content -LiteralPath $report -Value "$head$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*phase*'
      Set-Content -LiteralPath $report -Value "$head$lines$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Not -Throw
      foreach($invalidScene in '', $scene.Replace('quiet exit', 'missing'), $scene.Replace('Passed', 'Failed'), ($scene + $scene))
      {
         Set-Content -LiteralPath $report -Value "$head$lines$($foot.Replace($scene, $invalidScene))"
         { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*full-screen exit*'
      }
      foreach($invalidClock in '', $clock.Replace($secondClock, $firstClock), $clock.Replace($firstClock, ''), ($clock + $clock))
      {
         Set-Content -LiteralPath $report -Value "$head$lines$($foot.Replace($clock, $invalidClock))"
         { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*tray clock*'
      }
      $badGraphics = @(
         $foot.Replace('Unda22.Graphics.dll', 'Vortice.Direct3D11.dll'),
         $foot.Replace('Graphics recovery - Vortice.Direct3D11.dll', 'wrong assembly'),
         $foot.Replace('Live region - visuals unavailable', 'Missing live event'),
         $foot.Replace('Live region - visuals unavailable', "Live region - visuals unavailable`nLive region - visuals unavailable"),
         $foot.Replace('Audio across failure', 'missing interval'),
         $foot.Replace('408000 frames', '1000 frames'),
         $foot.Replace('0 presents, 0 underruns', '1 presents, 0 underruns'),
         $foot.Replace('0 underruns, 0 late renders', '1 underruns, 0 late renders'),
         $foot.Replace('Surface off', 'Surface tray'),
         $foot.Replace((Get-GraphicsFixture -Live), (Get-GraphicsFixture))
      )
      foreach($invalidResult in $badGraphics)
      {
         $invalidResult | Should -Not -BeExactly $foot
         Set-Content -LiteralPath $report -Value "$head$lines$invalidResult"
         { Assert-UndaTestRun $report 2 -Live } | Should -Throw
      }
      Set-Content -LiteralPath $report -Value "$head$lines$foot"
      { Assert-UndaTestRun $report 2 -Pointer } | Should -Throw '*live playback*'
      { Assert-UndaTestRun $report 2 -Live -Pointer } | Should -Throw '*playback control*'
      $pointer = $lines.Replace('Visuals off -', "Pointer - revealed Exit on the test display`r`nVisuals off -")
      Set-Content -LiteralPath $report -Value "$head$pointer$foot"
      { Assert-UndaTestRun $report 2 -Live -Pointer } | Should -Not -Throw
      { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*playback control*'
      $invalid = @(
         $lines.Replace('visible 5120x2160, 3.500 s', 'visible 5120x2160, 0.500 s'),
         $lines.Replace('visible 5120x2160', 'visible 0x0'),
         $lines.Replace('210 presents, 60.00', '210 presents, 61.00'),
         $lines.Replace('210 presents, 60.00', '105 presents, 30.00'),
         $lines.Replace('target 60', 'target 59'),
         $lines.Replace('tray 0x0, 1.200 s, 0 presents, 0.00', 'tray 0x0, 1.200 s, 12 presents, 10.00'),
         $lines.Replace('115200 frames', '0 frames'),
         $lines.Replace('115200 frames', '57600 frames'),
         $lines.Replace('target 0, 0 frames', 'target 0, 1 frames'),
         $lines.Replace('0 underruns', '1 underruns'),
         $lines.Replace('0 late renders', ''),
         $lines.Replace('Recovery after automatic wake', 'Recovery after suspend'),
         $lines.Replace('Recovery after suspend', 'Recovery after automatic wake'),
         $lines.Replace('Recovery after automatic wake', 'Missing recovery'),
         ($lines + "Recovery after automatic wake paused at 153000, resumed through 192000`r`n"),
         $lines.Replace('paused at 79000', 'paused at 77000'),
         $lines.Replace('resumed through 152000', 'resumed through 79000'),
         $lines.Replace('Live region - pause', 'Missing - pause'),
         $lines.Replace('Live region - output check and Play after suspend', 'Live region - output check and Play after automatic wake'),
         $lines.Replace('Live region - output check and Play after automatic wake', 'Wrong event'),
         $lines.Replace('Media keys -', 'Other -'),
         $lines.Replace('Idle controls -', 'Other -'),
         $lines.Replace('keyboard focus', 'unknown'),
         $lines.Replace('Visuals off -', 'Other -'),
         $lines.Replace('Exit full screen -', 'Other -'),
         $lines.Replace('Escape -', 'Other -'),
         $lines.Replace('Escape -', "Exit full screen - scene button returned to audio`r`nEscape -")
      )
      foreach($bad in $invalid)
      {
         $bad | Should -Not -BeExactly $lines
         Set-Content -LiteralPath $report -Value "$head$bad$foot"
         { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*playback*'
      }
      $fallback = $lines.Replace('210 presents, 60.00 FPS, target 60', '42 presents, 12.00 FPS, target 12')
      Set-Content -LiteralPath $report -Value "$head$fallback$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Not -Throw
      Set-Content -LiteralPath $report -Value "$head$($lines.Replace('paused at 1200', 'paused at 78000'))$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*recovery*'
      Set-Content -LiteralPath $report -Value "$head$($lines.Replace('Surface paused', 'Surface off'))$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*phase*'
      Set-Content -LiteralPath $report -Value "$head$($lines.Replace('tray', 'off'))$foot"
      { Assert-UndaTestRun $report 2 -Live } | Should -Throw '*phase*'
   }

   It 'guards against a suite reporting <Passed> of <Total> with a floor of <Minimum>' -ForEach @(
      @{ Total = 0; Passed = 0; Minimum = 1; Valid = $false }
      @{ Total = 1; Passed = 1; Minimum = 2; Valid = $false }
      @{ Total = 3; Passed = 2; Minimum = 2; Valid = $false }
      @{ Total = 3; Passed = 3; Minimum = 2; Valid = $true }
   ) {
      $report = Join-Path $TestDrive 'result.trx'
      "<TestRun><ResultSummary outcome='Completed'><Counters total='$Total' executed='$Passed' passed='$Passed'/></ResultSummary></TestRun>" |
         Set-Content -LiteralPath $report
      if($Valid)
      {
         { Assert-UndaTestRun $report $Minimum } | Should -Not -Throw
      }
      else
      {
         { Assert-UndaTestRun $report $Minimum } | Should -Throw '*incomplete*'
      }
   }

   It 'rejects a stale development project version in the runtime manifest' {
      $file = Join-Path $TestDrive 'Unda22.deps.json'
      '{"libraries":{"Unda22/1.0.0-alpha.1":{},"Unda22.Core/1.0.0-dev":{},"Unda22.Graphics/1.0.0-alpha.1":{}}}' |
         Set-Content -LiteralPath $file
      { Assert-UndaVersion $TestDrive '1.0.0-alpha.1' } | Should -Throw '*Stale project version*Unda22.Core*'
   }

   It 'checks the complete binary revision even for matching version numbers' {
      $file = Join-Path $TestDrive 'Unda22.deps.json'
      '{"libraries":{"Unda22/1.0.0":{},"Unda22.Core/1.0.0":{},"Unda22.Graphics/1.0.0":{}}}' |
         Set-Content -LiteralPath $file
      Mock Get-Item -ModuleName Delivery {
         $sha = $LiteralPath.EndsWith('Unda22.Graphics.dll', [StringComparison]::Ordinal) ? ('a' * 40) : ('b' * 40)
         @{ VersionInfo = @{ ProductVersion = "1.0.0+$sha" } }
      }
      { Assert-UndaVersion $TestDrive '1.0.0' -Revision ('b' * 40) } | Should -Throw '*revision*Unda22.Graphics.dll*'
   }

   It 'checks <Case> compiler records when verifying managed release binaries' -ForEach @(
      @{ Case = 'mapped'; Core = @('/_/build/obj/Unda22.Core/release/Unda22.Core.pdb'); Valid = $true }
      @{ Case = 'local'; Core = @('C:\temp\run.build\obj\Unda22.Core\release\Unda22.Core.pdb'); Valid = $false }
      @{ Case = 'other project'; Core = @('/_/build/obj/Unda22.Graphics/release/Unda22.Graphics.pdb'); Valid = $false }
      @{ Case = 'absent'; Core = @(); Valid = $false }
      @{ Case = 'extra'; Core = @('/_/build/obj/Unda22.Core/release/Unda22.Core.pdb', 'local.pdb'); Valid = $false }
   ) {
      '{"libraries":{"Unda22/1.0.0":{},"Unda22.Core/1.0.0":{},"Unda22.Graphics/1.0.0":{}}}' |
         Set-Content -LiteralPath "$TestDrive/Unda22.deps.json"
      Mock Get-Item -ModuleName Delivery { @{ VersionInfo = @{ ProductVersion = '1.0.0' } } }
      Mock Get-UndaPlayerStamp -ModuleName Delivery { @{ Identity = '1.0.0'; PublishDate = '2024-02-29' } }
      Mock Get-UndaSymbolPath -ModuleName Delivery {
         switch([IO.Path]::GetFileName($Path))
         {
            'Unda22.dll' { '/_/build/obj/Unda22/release_win-x64/Unda22.pdb' }
            'Unda22.Core.dll' { $Core }
            'Unda22.Graphics.dll' { '/_/build/obj/Unda22.Graphics/release/Unda22.Graphics.pdb' }
         }
      }
      if($Valid)
      {
         { Assert-UndaVersion $TestDrive '1.0.0' } | Should -Not -Throw
      }
      else
      {
         { Assert-UndaVersion $TestDrive '1.0.0' } | Should -Throw '*symbol path*Unda22.Core.dll*'
      }
   }

   It 'checks the displayed package identity with <Case>' -ForEach @(
      @{ Case = 'leap day'; Dates = @('2024-02-29'); Failure = '' }
      @{ Case = 'no stamp'; Dates = @(); Failure = '*publish date*' }
      @{ Case = 'two stamps'; Dates = @('2024-02-29', '2024-03-01'); Failure = '*publish date*' }
      @{ Case = 'impossible day'; Dates = @('2026-02-29'); Failure = '*publish date*' }
      @{ Case = 'localized date'; Dates = @('2/29/2024'); Failure = '*publish date*' }
      @{ Case = 'wrong day'; Dates = @('2024-03-01'); Failure = '*differs from*publish date*' }
      @{ Case = 'different build'; Dates = @('2024-02-29'); Failure = '*informational version*' }
   ) {
      $revision = 'a' * 40
      $version = $Case -ceq 'different build' ? "1.0.0+$('b' * 40)" : "1.0.0+$revision"
      $fields = foreach($day in $Dates) { '[assembly: AssemblyMetadata("UndaPublishDate", "' + $day + '")]' }
      $app = (New-Item -ItemType Directory -Path "$TestDrive/$([guid]::NewGuid().ToString('N'))").FullName
      Add-Type -OutputAssembly "$app/Unda22.dll" -TypeDefinition @"
using System.Reflection;
[assembly: AssemblyInformationalVersion("$version")]
[assembly: AssemblyMetadata("RepositoryUrl", "UndaPublishDate")]
$fields
"@
      '{"libraries":{"Unda22/1.0.0":{},"Unda22.Core/1.0.0":{},"Unda22.Graphics/1.0.0":{}}}' |
         Set-Content -LiteralPath "$app/Unda22.deps.json"
      Mock Get-Item -ModuleName Delivery { @{ VersionInfo = @{ ProductVersion = "1.0.0+$('a' * 40)" } } }
      Mock Get-UndaSymbolPath -ModuleName Delivery {
         $name = [IO.Path]::GetFileNameWithoutExtension($Path)
         $target = $name -ceq 'Unda22' ? 'release_win-x64' : 'release'
         "/_/build/obj/$name/$target/$name.pdb"
      }
      $verify = { Assert-UndaVersion $app '1.0.0' -Revision $revision -PublishDate '2024-02-29' -PassThru }
      if($Failure) { $verify | Should -Throw $Failure }
      else { (& $verify).PublishDate | Should -BeExactly '2024-02-29' }
   }

   It 'refuses to package an unsigned stable build' {
      { & "$PSScriptRoot/../tools/Test-Package.ps1" -Tag v1.0.0 } | Should -Throw '*requires a prerelease*'
   }

   It 'rejects a modified signing verifier before building' {
      $verifier = Join-Path $TestDrive 'invalid.psm1'
      Set-Content -LiteralPath $verifier -Value 'throw "Module was invoked"'
      { & "$PSScriptRoot/../tools/Test-Package.ps1" -SigningModule $verifier } | Should -Throw '*Unexpected signing verifier*'
   }
}

Describe 'Feed and package inventory' {
   BeforeEach {
      $script:Root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $null = New-Item -Path $script:Root -ItemType Directory
      $script:Version = Get-UndaRelease 'v1.0.0-rc.1'
      $file = 'Unda22.dev-1.0.0-rc.1-dev-full.nupkg'
      foreach($name in $file, 'Unda22.dev-dev-Setup.exe', 'Unda22.dev-dev-Portable.zip', 'Unda22.dev-dev.msi', 'RELEASES-dev', 'assets.dev.json')
      {
         Set-Content -LiteralPath (Join-Path $script:Root $name) -Value 'fixture'
      }
      $script:Package = Join-Path $script:Root $file
      $script:Feed = Join-Path $script:Root 'releases.dev.json'
      $asset = @{
         PackageId = 'Unda22.dev'
         FileName  = $file
         Size      = (Get-Item -LiteralPath $script:Package).Length
         Version   = '1.0.0-rc.1'
         Type      = 'Full'
         SHA256    = (Get-FileHash -LiteralPath $script:Package).Hash
      }
      @{ Assets = @($asset) } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $script:Feed
   }

   It 'selects only the four transport assets from an exact build' {
      (Get-UndaPayload -Release $script:Version -Directory $script:Root).Count | Should -Be 5
   }

   It 'rejects a missing Windows Installer package' {
      Remove-Item -LiteralPath "$script:Root/Unda22.dev-dev.msi"
      { Get-UndaPayload $script:Version $script:Root } | Should -Throw '*inventory*'
   }

   It 'rejects a stale or unverified delta' {
      Set-Content -LiteralPath "$script:Root/old-delta.nupkg" -Value 'unexpected'
      { Get-UndaPayload $script:Version $script:Root } | Should -Throw '*inventory*'
   }

   It 'rejects an omitted installer' {
      Remove-Item -LiteralPath "$script:Root/Unda22.dev-dev-Setup.exe"
      { Get-UndaPayload $script:Version $script:Root } | Should -Throw '*inventory*'
   }

   It 'compares the full SHA256 even for a same-length mutation' {
      Set-Content -LiteralPath $script:Package -Value 'changed'
      { Get-UndaPayload $script:Version $script:Root } | Should -Throw '*feed*'
   }

   It 'rejects a wrong channel or version in a correctly named feed' {
      (Get-Content -LiteralPath $script:Feed -Raw).Replace('1.0.0-rc.1', '1.0.0') | Set-Content -LiteralPath $script:Feed
      { Get-UndaPayload $script:Version $script:Root } | Should -Throw '*feed*'
   }
}
