# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

<#
.SYNOPSIS
Resolve an exact tag into an installed identity without accepting branches or version metadata.
#>
function Get-UndaRelease
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Tag)

   $number = '(?:0|[1-9][0-9]*)'
   $identifier = "(?:$number|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
   if($Tag.Length -gt 96 -or $Tag -cnotmatch "\Av$number\.$number\.$number(?<pre>-$identifier(?:\.$identifier)*)?\z")
   {
      throw 'Invalid release tag. Use vMAJOR.MINOR.PATCH with an optional prerelease suffix.'
   }
   $dev = $Matches.ContainsKey('pre')
   $nightly = $dev -and $Matches.pre.StartsWith('-nightly.', [StringComparison]::Ordinal)
   if($nightly -and $Matches.pre -cnotmatch '\A-nightly\.[0-9]{8}\z') { throw 'Invalid nightly MSI version.' }
   [pscustomobject]@{
      Version = $Tag.Substring(1)
      Channel = $nightly ? 'nightly' : ($dev ? 'dev' : 'stable')
      Id      = $nightly ? 'Unda22.nightly' : ($dev ? 'Unda22.dev' : 'Unda22')
      Title   = $nightly ? 'Unda22 Nightly' : ($dev ? 'Unda22 Dev' : 'Unda22')
   }
}



<#
.SYNOPSIS
Verify a new Velopack output directory before selecting the files for listeners.
.DESCRIPTION
Reject unexpected assets and deltas. No prior signed package is available for the first release.
#>
function Get-UndaPayload
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$Directory
   )

   $channel = $Release.Channel
   $prefix = "$($Release.Id)-$channel"
   $full = "$($Release.Id)-$($Release.Version)-$channel-full.nupkg"
   $feed = "releases.$channel.json"
   $files = @("$prefix-Setup.exe", "$prefix-Portable.zip", $full, $feed, "$prefix.msi")
   $expected = $files + @("assets.$channel.json", "RELEASES-$channel")
   $found = @(Get-ChildItem -Force -LiteralPath $Directory)
   if($found.Count -ne $expected.Count -or $found.Where({
            $_.Name -cnotin $expected -or $_.PSIsContainer -or $_.LinkType -or !$_.Length
         }).Count)
   {
      throw 'Missing, empty or unexpected file in the package inventory.'
   }

   $package = Get-Item -LiteralPath (Join-Path $Directory $full)
   $index = Get-Content -LiteralPath (Join-Path $Directory $feed) -Raw | ConvertFrom-Json
   $asset = $index.Assets[0]
   if($index.Assets.Count -ne 1 -or $asset.Type -cne 'Full' -or $asset.FileName -cne $full -or
      $asset.Version -cne $Release.Version -or $asset.PackageId -cne $Release.Id -or
      $asset.Size -ne $package.Length -or $asset.SHA256 -ne (Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash)
   {
      throw 'The channel feed does not describe the exact full package.'
   }
   foreach($name in $files)
   {
      Get-Item -LiteralPath (Join-Path $Directory $name)
   }
}



<#
.SYNOPSIS
Require both native synthesis rates at every requested Windows mix rate.
#>
function Assert-UndaMix
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Report,
      [ValidateSet(44100, 48000, 96000)] [ValidateCount(1, 3)] [int[]]$MixHz = @(44100, 48000, 96000)
   )

   [xml]$data = Get-Content -LiteralPath $Report -Raw
   $count = 2 * $MixHz.Count
   $suite = $data.SelectSingleNode("/testsuite[@tests='$count' and @failures='0' and @skipped='0' and not(@errors != '0') and not(@disabled != '0') and count(testcase)=$count]")
   if(!$suite -or @($MixHz | Sort-Object -Unique).Count -ne $MixHz.Count)
   {
      throw 'Expected two successful mix results per distinct endpoint rate.'
   }
   $decimal = '[0-9]+\.[0-9]+'
   foreach($mix in $MixHz)
   {
      foreach($source in 48000, 96000)
      {
         $output = $suite.SelectSingleNode("testcase[@name='mix.$mix.$source' and @status='run' and not(failure or error or skipped) and count(system-out)=1]/system-out")
         $frames = 2 * $source
         $pattern = "\Asource $source Hz, mix $mix Hz, $frames frames, (?<packets>[1-9][0-9]{0,5}) packets, (?<seconds>$decimal) s, "
         $pattern += "first refill (?<refill>$decimal) ms, reported latency $decimal ms, process CPU (?<cpu>$decimal)%, queue underruns 0\z"
         if(!$output -or $output.InnerText.Trim() -cnotmatch $pattern -or [int]$Matches.packets -lt 2 -or [int]$Matches.packets -gt $frames -or
            [double]$Matches.seconds -lt 1.8 -or [double]$Matches.seconds -gt 2.25 -or
            [double]$Matches.refill -ge (1000 * [double]$Matches.seconds) -or [double]$Matches.cpu -gt 100)
         {
            throw "Missing or invalid mix result for $source Hz source and $mix Hz endpoint."
         }
      }
   }
}



<#
.SYNOPSIS
Require full source-line coverage across the production build and isolated fault probe.
#>
function Assert-UndaNativeCoverage
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Report)

   [xml]$results = Get-Content -Raw -LiteralPath $Report
   foreach($component in 'engine', 'cli')
   {
      $entry = $component -eq 'engine' ? 'engine.cpp' : 'main.c'
      $found = $false
      $lines = @{}
      foreach($type in $results.SelectNodes('//class'))
      {
         $source = $type.filename.Replace('\', '/')
         if($source -match "(?:^|/)src/$component/")
         {
            foreach($line in $type.SelectNodes('lines/line'))
            {
               $found = $found -or $source.EndsWith("/$entry", [StringComparison]::OrdinalIgnoreCase)
               $key = "$source@$($line.number)"
               $lines[$key] = $lines[$key] -or [int]$line.hits -gt 0
            }
         }
      }
      $covered = @($lines.Values | Where-Object { $_ }).Count
      Write-Output "$component coverage $covered/$($lines.Count)"
      if(!$found -or !$lines.Count -or $covered -ne $lines.Count)
      {
         throw "Missing or insufficient $component coverage"
      }
   }
}



<#
.SYNOPSIS
Check the recorded wall time, audio clock and actual presents before accepting a live phase.
#>
function Read-SurfacePhase
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Line, [Parameter(Mandatory)] [double]$MinimumSeconds)

   $pattern = '^Surface (?<state>[a-z]+) (?<width>[0-9]+)x(?<height>[0-9]+), (?<time>[0-9]+\.[0-9]{3}) s, '
   $pattern += '(?<draws>[0-9]+) presents, (?<fps>[0-9]+\.[0-9]{2}) FPS, target (?<rate>0|12|30|60), '
   $pattern += '(?<frames>[0-9]+) frames, 0 underruns, [0-9]+ late renders$'
   if($Line -cnotmatch $pattern) { throw 'Incomplete playback measurement or nonzero underruns.' }

   $seconds = [double]$Matches.time
   $draws = [long]$Matches.draws
   $frames = [long]$Matches.frames
   $target = [int]$Matches.rate
   $state = $Matches.state
   if($seconds -lt $MinimumSeconds) { throw 'Short playback measurement.' }
   $fps = $draws / $seconds
   if([math]::Abs($fps - [double]$Matches.fps) -gt 0.005001) { throw 'Inconsistent playback frame rate.' }

   if($state -ceq 'visible')
   {
      if(![int]$Matches.width -or ![int]$Matches.height -or !$target -or
         $fps -lt $target * 0.90 -or $fps -gt $target * 1.10)
      {
         throw 'Visible playback missed its presentation target.'
      }
   }
   elseif($draws) { throw 'Unexpected presents outside visible playback.' }

   if($state -ceq 'paused')
   {
      if($frames) { throw 'Playback advanced during the pause.' }
   }
   elseif($frames / $seconds -lt 91000 -or $frames / $seconds -gt 101000)
   {
      throw 'Playback phase clock outside the allowed range.'
   }
   return $state
}



<#
.SYNOPSIS
Check both isolated renderer failures and require the same audio clock across each live attempt.
#>
function Assert-GraphicsRecovery
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [xml]$Report, [switch]$Live)

   foreach($file in 'Unda22.Graphics.dll', 'Vortice.Direct3D11.dll')
   {
      $name = 'Unda22.UiTests.LaunchTests.MissingGraphicsKeepsPlayerUsable(missing: "' + $file + '")'
      $cases = $Report.SelectNodes("//*[local-name()='UnitTestResult' and @testName='$name' and @outcome='Passed']")
      if($cases.Count -ne 1) { throw "Expected one graphics recovery result for $file." }
      $records = $cases[0].SelectNodes("./*[local-name()='Output']/*[local-name()='StdOut']")
      if($records.Count -ne 1) { throw "Missing graphics recovery output for $file." }
      $lines = $records[0].InnerText -split '\r?\n'
      if(($lines -cmatch '^Live region\b') -join ' ' -cne 'Live region - visuals unavailable' -or
         ($lines -cmatch '^Graphics recovery -') -join ' ' -cne "Graphics recovery - $file")
      {
         throw "Incorrect graphics recovery result for $file."
      }
      if(!$Live) { continue }
      $states = foreach($row in ($lines -cmatch '^Surface\b'))
      {
         Read-SurfacePhase -Line $row -MinimumSeconds 1.2
      }
      $clock = @($lines -cmatch '^Audio across failure')
      if(($states -join ' ') -cne 'off off' -or $clock.Count -ne 1 -or
         $clock[0] -cnotmatch '^Audio across failure ([0-9]+\.[0-9]{3}) s, ([0-9]+) frames, 0 presents, 0 underruns, 0 late renders$')
      {
         throw "Incomplete playback evidence across graphics failure for $file."
      }
      $seconds = [double]$Matches[1]
      $frames = [long]$Matches[2]
      if($seconds -lt 1.2 -or $frames / $seconds -lt 91000 -or $frames / $seconds -gt 101000)
      {
         throw "Unexpected playback clock across graphics failure for $file."
      }
   }
}



<#
.SYNOPSIS
Select tests supported by the Windows session. Session zero cannot create a DXGI composition swap chain.
#>
function Get-UndaTestFilter
{
   [CmdletBinding()]
   [OutputType([string])]
   param([int]$SessionId = (Get-Process -Id $PID).SessionId)

   if($SessionId -eq 0) { return 'Category!=Hardware&Category!=Desktop' }
   return 'Category!=Hardware'
}



<#
.SYNOPSIS
Select the desktop or portable checks. Only hardware runs may open an audio endpoint.
#>
function Get-UndaDesktopFilter
{
   [CmdletBinding()]
   [OutputType([string])]
   param([switch]$Hardware, [switch]$Portable)

   $filter = if($Portable)
   {
      'FullyQualifiedName~Unda22.UiTests.LaunchTests'
   }
   else
   {
      'Category!=Portable&Category!=Installed&Category!=InstalledFeed&Category!=InstalledStartup&Category!=InstalledRecovery&Category!=Reinstall&Category!=Published'
   }
   if(!$Hardware) { $filter += '&Category!=Composition&Category!=TrayPlayback&Category!=FullScreen' }
   return $filter
}



<#
.SYNOPSIS
Use the same required test counts in the desktop run and its coverage replay.
#>
function Get-UndaSuiteMinimum
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param()

   return @{
      Core             = 268
      Warp             = 57
      Hardware         = 14
      Offscreen        = 36
      Desktop          = 44
      DesktopHardware  = 48
      Portable         = 14
      PortableHardware = 16
   }
}



<#
.SYNOPSIS
Require one successful player test and any ordered evidence from that test alone.
#>
function Assert-UndaLaunchResult
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [xml]$Report,
      [Parameter(Mandatory)] [string]$Name,
      [Parameter(Mandatory)] [string]$Description,
      [Parameter(Mandatory)] [string]$Path,
      [string[]]$Expected
   )

   $results = $Report.SelectNodes("//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LaunchTests.$Name']")
   if($results.Count -ne 1 -or $results[0].outcome -cne 'Passed')
   {
      throw "Missing, duplicate or failed $Description test in $Path."
   }
   if($Expected)
   {
      $log = $results[0].SelectNodes("./*[local-name()='Output']/*[local-name()='StdOut']")
      $prefix = [regex]::Escape($Expected[0].Split(' ')[0])
      if($log.Count -ne 1 -or (($log[0].InnerText -split '\r?\n' -cmatch "^$prefix\b") -join "`n") -cne ($Expected -join "`n"))
      {
         throw "Missing or incorrect $Description evidence in $Path."
      }
   }
}



<#
.SYNOPSIS
Fail a requested suite on missing, filtered-out, skipped or incomplete test cases.
#>
function Assert-UndaTestRun
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Path,
      [Parameter(Mandatory)] [ValidateRange(1, 100000)] [int]$Minimum,
      [switch]$Live,
      [switch]$Pointer,
      [string]$Player,
      [switch]$UpdateDialogs,
      [switch]$Layout,
      [switch]$Composition,
      [string]$OverlayReceipt,
      [string]$StagingReceipt,
      [switch]$Portable,
      [switch]$PassThru
   )

   if($Pointer -and !$Live) { throw 'Pointer verification requires live playback.' }
   [xml]$report = Get-Content -LiteralPath $Path -Raw -ErrorAction Stop
   $summary = $report.TestRun.ResultSummary
   $counts = $summary.Counters
   if($summary.outcome -notin 'Passed', 'Completed' -or [int]$counts.total -lt $Minimum -or
      $counts.total -ne $counts.executed -or $counts.passed -ne $counts.total)
   {
      throw "Failed or incomplete test suite in $Path. Expected at least $Minimum passing tests and no skips."
   }
   if($Layout)
   {
      $cases = $report.SelectNodes("//*[local-name()='UnitTestResult' and @outcome='Passed']")
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.ResizePlayerContinuously' })).Count -ne 1)
      {
         throw "Missing or duplicate player layout sweep in $Path."
      }
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.FitsVisualChooser' })).Count -ne 1)
      {
         throw "Missing or duplicate visual chooser test in $Path."
      }
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.ShowsAudioRecovery' })).Count -ne 1)
      {
         throw "Missing or duplicate audio recovery layout in $Path."
      }
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.RecoversPreferencesAfterLock' })).Count -ne 1)
      {
         throw "Missing or duplicate preferences recovery test in $Path."
      }
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.StopsPlaybackBeforeUpdateHandoff' })).Count -ne 1)
      {
         throw "Missing or duplicate update shutdown test in $Path."
      }
      foreach($sample in '320, percent: 100', '320, percent: 200', '340, percent: 125', '440, percent: 200', '460, percent: 150', '640, percent: 200', '1440, percent: 100', '2048, percent: 125')
      {
         $name = "Unda22.UiTests.LayoutTests.FitsPlayerText(width: $sample)"
         if(@($cases.Where({ $_.testName -ceq $name })).Count -ne 1)
         {
            throw "Missing or duplicate player layout $sample in $Path."
         }
      }
   }
   if($Composition)
   {
      $overlay = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LayoutTests.ShowsBrandedOverlays' and @outcome='Passed']"
      if($report.SelectNodes($overlay).Count -ne 1) { throw "Missing or duplicate composition overlay test in $Path." }
      $case = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LayoutTests.FitsComposedVisuals' and @outcome='Passed']"
      $receipts = $report.SelectNodes("$case/*[local-name()='Output']/*[local-name()='StdOut']")
      if($report.SelectNodes($case).Count -ne 1 -or $receipts.Count -ne 1)
      {
         throw "Missing or duplicate composition test in $Path."
      }
      $lines = $receipts[0].InnerText.Trim() -split '\r?\n'
      $index = 0
      $fullWindow = [ordered]@{
         surface   = '2000x843'
         vertical  = '1080x1920'
         uhd       = '3840x2160'
         ultrawide = '5120x2160'
      }
      foreach($place in @('player', 'portrait', 'compact', 'wide') + @($fullWindow.Keys))
      {
         foreach($style in 'spectrum', 'vu', 'eclipse')
         {
            if($index -ge $lines.Count -or $lines[$index] -cnotmatch "^$place-$style ([1-9]\d*)x([1-9]\d*) ([1-9]\d*)x([1-9]\d*) [1-9]\d*(\.\d+)?$")
            {
               throw "Missing composition results for $place-$style in $Path."
            }
            # A smaller window and a matching panel cannot stand in for a native-resolution capture.
            if($fullWindow.Contains($place) -and "$($Matches[1])x$($Matches[2])" -cne $fullWindow[$place])
            {
               throw "Unexpected composition size for $place-$style in $Path."
            }
            # Match the WinUI host's one-pixel rounding tolerance. Only full-window panels must fill the client.
            $widthGap = [int]$Matches[1] - [int]$Matches[3]
            $heightGap = [int]$Matches[2] - [int]$Matches[4]
            if($widthGap -lt -1 -or $heightGap -lt -1 -or
               ($fullWindow.Contains($place) -and ($widthGap -gt 1 -or $heightGap -gt 1)))
            {
               throw "Invalid composition bounds for $place-$style in $Path."
            }
            ++$index
         }
      }
      if($index -ne $lines.Count) { throw "Unexpected composition results in $Path." }
   }
   if($UpdateDialogs -or $OverlayReceipt)
   {
      $help = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LayoutTests.KeepsHelpAndUpdatesSeparate' and @outcome='Passed']"
      if($report.SelectNodes($help).Count -ne 1) { throw "Missing or duplicate help and update dialog test in $Path." }
   }
   if($UpdateDialogs)
   {
      $cases = $report.SelectNodes("//*[local-name()='UnitTestResult' and @outcome='Passed']")
      if(@($cases.Where({ $_.testName -ceq 'Unda22.UiTests.LayoutTests.FitsUpdateConsent' })).Count -ne 1)
      {
         throw "Missing or duplicate compact update consent test in $Path."
      }
      foreach($scenario in 'cancel', 'failure', 'unavailable', 'conflict', 'current', 'decline', 'interrupt', 'later', 'restart', 'readyRestart', 'readyLater', 'close', 'launchFailure', 'enable', 'disable', 'cancelOptions')
      {
         $name = 'Unda22.UiTests.UpdatePromptTests.RequiresEachExplicitDecision(scenario: "' + $scenario + '")'
         if(@($cases.Where({ $_.testName -ceq $name })).Count -ne 1)
         {
            throw "Missing or duplicate update dialog case $scenario in $Path."
         }
      }
   }
   if($OverlayReceipt)
   {
      $overlay = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LayoutTests.ShowsBrandedOverlays' and @outcome='Passed']"
      $recovery = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LayoutTests.ShowsAudioRecovery' and @outcome='Passed']"
      $receipts = $report.SelectNodes("$overlay/*[local-name()='Output']/*[local-name()='StdOut']")
      if($OverlayReceipt -cnotmatch '\AVersion (\S+)  \u00b7  Build [0-9a-f]{9} \| Published [0-9]{4}-[0-9]{2}-[0-9]{2}\z')
      {
         throw 'Invalid expected overlay receipt.'
      }
      $channel = (Get-UndaRelease -Tag "v$($Matches[1])").Channel.ToUpperInvariant()
      $expected = "Splash | $OverlayReceipt`nABOUT UNDA22  `u{00b7}  $channel | $OverlayReceipt"
      if($report.SelectNodes($overlay).Count -ne 1 -or $report.SelectNodes($recovery).Count -ne 1 -or
         $receipts.Count -ne 1 -or $receipts[0].InnerText.Trim().Replace("`r`n", "`n") -cne $expected)
      {
         throw "Missing or mismatched packaged identity or audio recovery in $Path."
      }
   }
   if($StagingReceipt)
   {
      if($StagingReceipt -cnotmatch '\AStaged (\S+ [0-9A-F]{64} [0-9A-F]{64})\z')
      {
         throw 'Invalid expected staging receipt.'
      }
      $expected = @{
         'UpdateFeedTests.StagesDevelopmentSetup'                     = $StagingReceipt
         'InstalledUpdatesTests.RetriesFailedHandoffWithFreshConsent' = "Retried $($Matches[1])"
      }
      foreach($test in $expected.Keys)
      {
         $case = "//*[local-name()='UnitTestResult' and @testName='Unda22.Core.Tests.$test' and @outcome='Passed']"
         $receipts = $report.SelectNodes("$case/*[local-name()='Output']/*[local-name()='StdOut']")
         if($report.SelectNodes($case).Count -ne 1 -or $receipts.Count -ne 1 -or $receipts[0].InnerText.Trim() -cne $expected[$test])
         {
            throw "Missing or incorrect staging receipt for $test in $Path."
         }
      }
   }
   if($Portable)
   {
      $launcher = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LaunchTests.StartsThroughPortableLauncher' and @outcome='Passed']"
      if($report.SelectNodes($launcher).Count -ne 1) { throw "Missing portable launcher result in $Path." }
      $repair = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LaunchTests.IncompleteInstallGivesRecoveryAdvice' and @outcome='Passed']"
      if($report.SelectNodes($repair).Count -ne 1) { throw "Missing portable recovery result in $Path." }
   }
   if($Live -or $Player)
   {
      Assert-GraphicsRecovery -Report $report -Live:$Live
      $pattern = "//*[local-name()='UnitTestResult' and @testName='Unda22.UiTests.LaunchTests.OpensOneQuietPlayer' and @outcome='Passed']/*[local-name()='Output']/*[local-name()='StdOut']"
      $receipts = $report.SelectNodes($pattern)
      $output = if($receipts.Count -eq 1) { $receipts[0] }
      if($Player -and (!$output -or $output.InnerText -cnotmatch '(?m)^Tray registration - present, removed, restored, released on Quit\r?$'))
      {
         throw "Missing tray registration and shutdown evidence in $Path."
      }
      if($Player)
      {
         $directory = Split-Path -LiteralPath $Player
         $files = 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll'
         $expected = foreach($file in $files)
         {
            $hash = (Get-FileHash -LiteralPath (Join-Path $directory $file) -Algorithm SHA256 -ErrorAction Stop).Hash
            "Player $file $hash"
         }
         $actual = $output.InnerText -split '\r?\n' -cmatch '^Player\b'
         if((Split-Path -Leaf $Player) -cne $files[0] -or ($actual -join "`n") -cne ($expected -join "`n"))
         {
            throw "Missing or mismatched player binary evidence in $Path."
         }
         $lines = $output.InnerText -split '\r?\n'
         $required = @{
            'Tray activation' = 'single opens mini, double restores foreground, one transport'
            'Restart'         = 'compact bounds and volume restored, ready without playback'
            'Activity log'    = 'two requests, one live window, released on Quit'
         }
         foreach($label in $required.Keys)
         {
            $entry = @($lines -cmatch "^$label\b")
            if($entry.Count -ne 1 -or $entry[0] -cne "$label - $($required[$label])")
            {
               throw "Missing or incorrect $label evidence in $Path."
            }
         }
         $saved = @($lines -cmatch '^Compact save\b')
         if($saved.Count -ne 1 -or $saved[0] -cnotmatch '^Compact save - ([1-9][0-9]*)x([1-9][0-9]*) pixels at ([1-9][0-9]*) DPI$' -or
            [Math]::Abs([double]$Matches[1] - 340 * [double]$Matches[3] / 96) -gt 1 -or
            [Math]::Abs([double]$Matches[2] - 360 * [double]$Matches[3] / 96) -gt 1)
         {
            throw "Missing or inconsistent compact window size in $Path."
         }
         $order = 'Transport Mute Volume Stay Move Visuals Settings Quit'
         $layouts = foreach($entry in [regex]::Matches($output.InnerText, "(?m)^Keyboard ([a-z]+) - $order\r?$"))
         {
            $entry.Groups[1].Value
         }
         if(($layouts -join ' ') -cne 'normal compact')
         {
            throw "Missing keyboard traversal in both player layouts in $Path."
         }
         Assert-UndaLaunchResult -Report $report -Path $Path -Name ReadsListeningGuideWithKeyboard -Description 'Listening guide keyboard'
         Assert-UndaLaunchResult -Report $report -Path $Path -Name RestoresOneQuietPlayerFromTray -Description 'tray player binary' -Expected $expected
         if($Live)
         {
            Assert-UndaLaunchResult -Report $report -Path $Path -Name KeepsListeningTimeThroughTrayPlayback -Description 'tray clock binaries' -Expected ($expected + $expected)
            Assert-UndaLaunchResult -Report $report -Path $Path -Name ReleasesFullScreenWindowAfterExit -Description 'full-screen exit binaries' -Expected $expected
         }
         Assert-UndaLaunchResult -Report $report -Path $Path -Name RestoresOneQuietPlayerFromTray -Description 'tray dismissal' -Expected @(
            'Tray callback - single opens mini, double restores original window, one transport'
            'Tray dismissal - Escape, Dismiss and Close reuse one mini player'
            'Tray exit - icon removed, volume saved, no playback'
         )
         Assert-UndaLaunchResult -Report $report -Path $Path -Name DismissesAboutAndRestoresFocus -Description 'About dismissal' -Expected @(
            'About eclipse - Escape and Close returned focus to Settings'
            'About fallback - Escape and Close returned focus to Settings'
         )
         Assert-UndaLaunchResult -Report $report -Path $Path -Name RestoresVisualsInPlayerOnStartup -Description 'visual startup' -Expected @(
            'Startup splash - Blue Hour'
            'Startup direct - Blue Hour'
            'Startup direct - Hi-Fi Spectrum'
            'Startup direct - Stereo VU'
            'Startup direct - Off'
         )
      }
   }
   if($Live)
   {
      Assert-UndaLaunchResult -Report $report -Path $Path -Name ReleasesFullScreenWindowAfterExit -Description 'full-screen exit' -Expected @(
         'Full screen - Blue Hour frame, original window, quiet exit'
      )
      Assert-UndaLaunchResult -Report $report -Path $Path -Name KeepsListeningTimeThroughTrayPlayback -Description 'tray clock' -Expected @(
         'Clock 48000 Hz - held, paused, interrupted, restored, resumed, no clock announcements'
         'Clock 96000 Hz - held, paused, interrupted, restored, resumed, no clock announcements'
      )
      $phases = if($output)
      {
         $minimumSeconds = 3.5
         foreach($line in ($output.InnerText -split '\r?\n' -cmatch '^Surface\b'))
         {
            Read-SurfacePhase -Line $line -MinimumSeconds $minimumSeconds
            $minimumSeconds = 1.2
         }
      }
      if(($phases -join ' ') -cne 'visible hidden visible covered visible off visible off visible off visible off tray off visible off visible off visible off visible paused off visible paused off')
      {
         throw "Missing or out-of-order desktop playback phases in $Path."
      }
      $expected = @(
         'Idle controls - hidden, keyboard focus, hidden'
         if($Pointer) { 'Pointer - revealed Exit on the test display' }
         'Visuals off - player dismissed the scene during playback'
         'Exit full screen - scene button returned to audio'
         'Escape - returned to audio from idle with original player bounds'
         'Live region - output check and Play after suspend'
         'Live region - output check and Play after automatic wake'
         'Live region - pause and output check'
         'Media keys - restored after Play, released after waking from pause'
      )
      $actual = $output.InnerText -split '\r?\n' -cmatch '^(?:Idle controls|Pointer|Visuals off|Exit full screen|Escape|Live region|Media keys) -'
      if(($actual -join "`n") -cne ($expected -join "`n"))
      {
         throw "Missing or out-of-order playback control results in $Path."
      }
      $recoveries = @($output.InnerText -split '\r?\n' -cmatch '^Recovery\b')
      $causes = 'suspend', 'automatic wake'
      if($recoveries.Count -ne $causes.Count) { throw "Missing or repeated playback recovery in $Path." }
      $previous = 0L
      for($index = 0; $index -lt $causes.Count; ++$index)
      {
         $cause = $causes[$index]
         if($recoveries[$index] -cnotmatch "\ARecovery after $cause paused at ([1-9][0-9]*), resumed through ([1-9][0-9]*)\z" -or
            [long]$Matches[1] -lt $previous -or [long]$Matches[2] -le [long]$Matches[1])
         {
            throw "Invalid playback recovery after $cause in $Path."
         }
         $previous = [long]$Matches[2]
      }
   }
   if($PassThru) { return $report }
}



<#
.SYNOPSIS
Read every CodeView path without loading or executing the assembly.
#>
function Get-UndaSymbolPath
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Path)

   $stream = [IO.File]::OpenRead((Convert-Path -LiteralPath $Path))
   try
   {
      $reader = [System.Reflection.PortableExecutable.PEReader]::new($stream)
      try
      {
         foreach($entry in $reader.ReadDebugDirectory())
         {
            if($entry.Type -eq 'CodeView') { $reader.ReadCodeViewDebugDirectoryData($entry).Path }
         }
      }
      finally { $reader.Dispose() }
   }
   finally { $stream.Dispose() }
}



<#
.SYNOPSIS
Read the two assembly attributes used by Splash and About without loading the player.
#>
function Get-UndaPlayerStamp
{
   [CmdletBinding()]
   [OutputType([pscustomobject])]
   param([Parameter(Mandatory)] [string]$Path)

   $stream = [IO.File]::OpenRead((Convert-Path -LiteralPath $Path))
   try
   {
      $reader = [Reflection.PortableExecutable.PEReader]::new($stream)
      try
      {
         $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($reader)
         $identity = $null
         $dates = [Collections.Generic.List[string]]::new()
         foreach($handle in $metadata.GetAssemblyDefinition().GetCustomAttributes())
         {
            $attribute = $metadata.GetCustomAttribute($handle)
            if($attribute.Constructor.Kind -ne 'MemberReference') { continue }
            $member = $metadata.GetMemberReference([Reflection.Metadata.MemberReferenceHandle]$attribute.Constructor)
            if($member.Parent.Kind -ne 'TypeReference') { continue }
            $type = $metadata.GetTypeReference([Reflection.Metadata.TypeReferenceHandle]$member.Parent)
            if($metadata.GetString($type.Namespace) -cne 'System.Reflection') { continue }
            $name = $metadata.GetString($type.Name)
            if($name -cnotin 'AssemblyInformationalVersionAttribute', 'AssemblyMetadataAttribute') { continue }

            # These attributes take only serialized string arguments and no named arguments.
            $blob = $metadata.GetBlobReader($attribute.Value)
            if($blob.ReadUInt16() -ne 1) { throw "Invalid $name header." }
            $value = $blob.ReadSerializedString()
            if($name -ceq 'AssemblyInformationalVersionAttribute')
            {
               if($null -ne $identity) { throw 'Duplicate player informational version.' }
               $identity = $value
            }
            else
            {
               $data = $blob.ReadSerializedString()
               if($value -ceq 'UndaPublishDate') { $dates.Add($data) }
            }
            if($blob.ReadUInt16() -ne 0 -or $blob.RemainingBytes) { throw "Invalid $name arguments." }
         }

         $day = [DateOnly]::MinValue
         if($dates.Count -ne 1 -or ![DateOnly]::TryParseExact($dates[0], 'yyyy-MM-dd',
               [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$day))
         {
            throw 'Expected a single ISO publish date in Unda22.dll.'
         }
         return [pscustomobject]@{ Identity = $identity; PublishDate = $dates[0] }
      }
      finally { $reader.Dispose() }
   }
   finally { $stream.Dispose() }
}



<#
.SYNOPSIS
Check the displayed version, revision, publish date and reproducible symbol paths in the managed application.
#>
function Assert-UndaVersion
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$PublishDirectory,
      [Parameter(Mandatory)] [string]$Version,
      [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [ValidateNotNullOrEmpty()] [string]$PublishDate,
      [switch]$PassThru
   )

   $manifest = Get-Content -LiteralPath "$PublishDirectory/Unda22.deps.json" -Raw | ConvertFrom-Json -AsHashtable
   foreach($project in 'Unda22', 'Unda22.Core', 'Unda22.Graphics')
   {
      $entries = @($manifest.libraries.Keys | Where-Object { $_.StartsWith("$project/", [StringComparison]::Ordinal) })
      if($entries.Count -ne 1 -or $entries[0] -cne "$project/$Version")
      {
         throw "Stale project version in the runtime manifest for $project."
      }
   }
   foreach($binary in 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll')
   {
      $identity = (Get-Item -LiteralPath "$PublishDirectory/$binary").VersionInfo.ProductVersion
      if($Revision -and $identity -cne "$Version+$Revision")
      {
         throw "Revision mismatch in $binary."
      }
      if($identity.Split('+')[0] -cne $Version)
      {
         throw "The version of $binary differs from the intended package."
      }
      if($binary -ceq 'Unda22.dll') { $playerVersion = $identity }
   }
   foreach($project in 'Unda22', 'Unda22.Core', 'Unda22.Graphics')
   {
      $configuration = $project -ceq 'Unda22' ? 'release_win-x64' : 'release'
      $expected = "/_/build/obj/$project/$configuration/$project.pdb"
      $paths = @(Get-UndaSymbolPath -Path (Join-Path $PublishDirectory "$project.dll"))
      if($paths.Count -ne 1 -or $paths[0] -cne $expected)
      {
         throw "Unexpected symbol path in $project.dll."
      }
   }
   $stamp = Get-UndaPlayerStamp -Path "$PublishDirectory/Unda22.dll"
   if($stamp.Identity -cne $playerVersion) { throw 'The player informational version differs from the file version.' }
   if($PublishDate -and $stamp.PublishDate -cne $PublishDate) { throw 'The player stamp differs from the requested publish date.' }
   if($PassThru) { return $stamp }
}



<#
.SYNOPSIS
Reconcile verified local hashes and freshly downloaded Gitea hashes without writing to the forge.
.DESCRIPTION
Use the resolved remote tag commit and verified results on the reviewed main revision.
A matching partial draft can receive missing names. Never replace bytes on a retry.
#>
function Get-UndaDraftStep
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Ref,
      [Parameter(Mandatory)] [string]$Revision,
      [Parameter(Mandatory)] [string]$MainRevision,
      [Parameter(Mandatory)] [hashtable]$Expected,
      [Parameter(Mandatory)] [hashtable]$Checks,
      [hashtable]$Remote
   )

   if(!$Ref.StartsWith('refs/tags/', [StringComparison]::Ordinal) -or $Revision -cnotmatch '\A[0-9a-f]{40}\z' -or
      $Revision -cne $MainRevision)
   {
      throw 'A release requires the tag on the verified main revision.'
   }
   $tag = $Ref.Substring(10)
   $release = Get-UndaRelease $tag
   foreach($gate in 'build', 'verify', 'signing')
   {
      if($Checks[$gate] -cne 'success') { throw "The release check $gate has not passed." }
   }
   if(!$Expected.Count -or $Checks.Values.Where({ $_ -cne 'success' }).Count)
   {
      throw 'A release requires complete evidence and a nonempty inventory.'
   }
   foreach($name in $Expected.Keys)
   {
      if($name -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9_.-]*\z' -or $Expected[$name] -notmatch '\A[0-9a-f]{64}\z')
      {
         throw 'Invalid release inventory.'
      }
   }
   $missing = @($Expected.Keys | Sort-Object)
   $action = 'CreateDraft'
   if($null -ne $Remote)
   {
      if($Remote.Tag -cne $tag -or $Remote.Revision -cne $Revision -or $Remote.Prerelease -isnot [bool] -or
         $Remote.Prerelease -ne ($release.Channel -cne 'stable') -or $Remote.Draft -isnot [bool] -or $Remote.Hashes -isnot [hashtable])
      {
         throw 'Conflicting release identity.'
      }
      foreach($name in $Remote.Hashes.Keys)
      {
         if($name -cnotin $Expected.Keys -or $Remote.Hashes[$name] -ne $Expected[$name])
         {
            throw 'Unexpected or changed release asset.'
         }
      }
      $missing = @($missing | Where-Object { $_ -cnotin $Remote.Hashes.Keys })
      if(!$Remote.Draft -and $missing.Count) { throw 'Never repair a published release in place.' }
      $action = if(!$Remote.Draft) { 'Complete' } elseif($missing.Count) { 'Resume' } else { 'Ready' }
   }
   [pscustomobject]@{ Action = $action; Missing = $missing; Channel = $release.Channel }
}



<#
.SYNOPSIS
Map an Unda22 release to the three fields Windows Installer actually compares.
.DESCRIPTION
Velopack writes four fields. Leave the ignored fourth at zero. Each dev patch
has three ordered blocks of 300 values. Within each block, .0.N comes before .N.
Stable has a separate UpgradeCode and needs no prerelease encoding.
#>
function Get-UndaMsiVersion
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [psobject]$Release)

   $core, $suffix = $Release.Version -split '-', 2
   $numeric = $null
   if(![version]::TryParse($core, [ref]$numeric) -or $numeric.Major -gt 255 -or $numeric.Minor -gt 255 -or $numeric.Build -gt 65535)
   {
      throw 'MSI version exceeds the Windows Installer limit of 255.255.65535.'
   }
   if($Release.Channel -ceq 'stable') { return "$core.0" }

   if($Release.Channel -ceq 'nightly')
   {
      $date = [datetime]::ParseExact($suffix.Substring(8), 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
      $day = ($date - [datetime]::new(2000, 1, 1)).Days
      if($day -lt 0 -or $day -gt 65535) { throw 'Invalid nightly MSI version.' }
      return "$($numeric.Major).$($numeric.Minor).$day.0"
   }

   if($numeric.Build -gt 64 -or $suffix -cnotmatch '\A(alpha|beta|rc)\.(?:(0)\.)?([1-9][0-9]{0,2})\z')
   {
      throw 'Unsupported dev MSI version. Use patch 0 through 64 and alpha, beta or rc with .0.N or .N.'
   }
   $offset = @{ alpha = 0; beta = 300; rc = 600 }[$Matches[1]]
   $preview = $Matches.ContainsKey(2)
   $number = [int]$Matches[3]
   if(($preview -and $number -gt 99) -or $number -gt 199)
   {
      throw 'Dev MSI version must use .0.1 through .0.99 or .1 through .199.'
   }
   $build = $numeric.Build * 1000 + $offset + ($preview ? 0 : 100) + $number
   return "$($numeric.Major).$($numeric.Minor).$build.0"
}



<#
.SYNOPSIS
Evaluate an installed update candidate without logging in, downloading or changing playback.
#>
function Test-UndaUpgrade
{
   [CmdletBinding()]
   [OutputType([bool])]
   param(
      [Parameter(Mandatory)] [string]$Current,
      [string]$Candidate,
      [switch]$Draft,
      [switch]$Portable
   )

   if(!$Candidate -or $Draft -or $Portable) { return $false }
   $installed = Get-UndaRelease $Current
   $next = Get-UndaRelease $Candidate
   if($next.Channel -cne $installed.Channel -or [semver]$next.Version -le [semver]$installed.Version) { return $false }
   return [version](Get-UndaMsiVersion $next) -gt [version](Get-UndaMsiVersion $installed)
}



<#
.SYNOPSIS
Compare a fresh download folder against a separate trusted SHA256SUMS file.
.DESCRIPTION
Verify exact names and hashes. Authenticode and channel authorization are separate checks.
#>
function Assert-UndaDownload
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [string]$ChecksumFile
   )

   $inventory = @{}
   $files = @(Get-ChildItem -LiteralPath $Directory -Force)
   foreach($line in Get-Content -LiteralPath $ChecksumFile)
   {
      if($line -cnotmatch '\A([A-Fa-f0-9]{64})  ([A-Za-z0-9][A-Za-z0-9_.-]*)\z' -or $inventory.ContainsKey($Matches[2]))
      {
         throw 'Invalid checksum entry.'
      }
      $name = $Matches[2]
      $inventory[$name] = $Matches[1]
      $file = @($files | Where-Object Name -CEQ $name)
      if($file.Count -ne 1 -or $file[0].PSIsContainer -or $file[0].LinkType)
      {
         throw "Missing regular download $name."
      }
      if((Get-FileHash -LiteralPath $file[0].FullName -Algorithm SHA256).Hash -ne $inventory[$name])
      {
         throw "Invalid checksum for $name."
      }
   }
   if(!$inventory.Count -or $inventory.Count -ne $files.Count) { throw 'Empty or unexpected download inventory.' }
}



<#
.SYNOPSIS
Bind the listener guide to one version and channel.
#>
function Get-UndaReleaseNote
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [psobject]$Release)

   $tag = "v$($Release.Version)"
   $identity = Get-UndaRelease -Tag $tag
   if($identity.Channel -cne $Release.Channel -or $identity.Id -cne $Release.Id -or $identity.Title -cne $Release.Title)
   {
      throw 'Release notes must match the product and channel.'
   }
   $guide = Get-Content -LiteralPath "$PSScriptRoot/../docs/Windows-player.md" -Raw
   $title = "# $($Release.Title) $($Release.Version) for Windows 11 x64"
   $changes = "$PSScriptRoot/../docs/releases/$tag.md"
   if(Test-Path -LiteralPath $changes -PathType Leaf)
   {
      $summary = Get-Content -LiteralPath $changes -Raw
      if([string]::IsNullOrWhiteSpace($summary)) { throw 'Empty release summary.' }
      return "$title`n`n$($summary.TrimEnd())`n`n$($guide.TrimEnd())"
   }
   return "$title`n`n$($guide.TrimEnd())"
}



<#
.SYNOPSIS
Collect the three artifact inventories, build record, notes and notices. Keep signing manifests and scratch data private.
#>
function Get-UndaEvidence
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [ValidatePattern('^[a-f0-9]{40}$')] [string]$Revision
   )

   $stem = "$($Release.Id)-$($Release.Version)"
   $names = @("$stem-setup.cdx.json", "$stem-portable.cdx.json", "$stem-full.cdx.json", "$stem-msi.cdx.json",
      "$stem.build.json", "$stem.md", 'THIRD-PARTY-NOTICES.txt')
   $files = @(Get-ChildItem -LiteralPath $Directory -Force)
   if($files.Count -ne $names.Count -or $files.Where({
            $_.Name -cnotin $names -or $_.PSIsContainer -or $_.LinkType -or !$_.Length
         }).Count)
   {
      throw 'Incomplete or unexpected evidence inventory.'
   }
   $notes = Get-Content -LiteralPath "$Directory/$stem.md" -Raw
   $build = Get-Content -LiteralPath "$Directory/$stem.build.json" -Raw | ConvertFrom-Json
   $root = (Get-Item -LiteralPath $Directory).Parent.FullName
   $stamp = Get-UndaPlayerStamp -Path "$root/app/Unda22.dll"
   if($stamp.Identity -cne "$($Release.Version)+$Revision" -or $build.publishDate -isnot [string] -or
      $build.publishDate -cne $stamp.PublishDate -or $notes.TrimEnd() -cne (Get-UndaReleaseNote $Release) -or
      $build.revision -cne $Revision -or
      $build.release.Id -cne $Release.Id -or $build.release.Version -cne $Release.Version -or
      $build.release.Channel -cne $Release.Channel -or (Split-Path -Leaf $Directory) -cne 'evidence')
   {
      throw 'Release evidence does not match the player, source, version or publish date.'
   }
   Import-Module "$PSScriptRoot/PackageInventory.psm1" -Scope Local
   $payload = @(Get-UndaPayload -Release $Release -Directory "$root/artifacts")
   Assert-UndaInventory -Run $root -Release $Release -Payload $payload
   foreach($file in $names) { Get-Item -LiteralPath "$Directory/$file" }
}



<#
.SYNOPSIS
Pin the unsigned NuGet payloads approved for redistribution with our signature.
These are the original 1.0.0 bytes. Review replacements before changing a digest.
#>
function Get-UndaSigningDependencyMap
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param()

   return @{
      'app/H.GeneratedIcons.System.Drawing.dll' = '062F717DA727DBD18E1EFC180918BD3913E34A80AF693AEBC140E33B9F10EC40'
      'app/H.NotifyIcon.dll'                    = '0027E443A6121AF8FB616C0200D3C63BF4ABB72E3C548E119FEE1EAE321A8368'
      'app/H.NotifyIcon.WinUI.dll'              = '5F9BEFC63A787908A95BC216DDF28F97E97CA06CFDCED829EDD70E706F6AC1D1'
      'app/KofTwentyTwo.AppKit.dll'             = '324C7933811D6189F2BB001DF1EE9FDEDF1E3181B2144CF2EBDE48FE016DE2D8'
      'app/KofTwentyTwo.AppKit.Updates.dll'     = 'D1D3B08648C774EB839F89CD0ED24807DC410196E5EF42870E258369A84E06E6'
      'app/KofTwentyTwo.AppKit.WinUI.dll'       = 'E49A1E3012A67F818D2AAD97661BE9419D53D1193CB218C12C6CCB15D979F7C7'
      'app/SharpGen.Runtime.COM.dll'            = '2686187B458ABA592E845D8C47F28C730EFCCA23EAE77E3950A5178A9846D9BA'
      'app/SharpGen.Runtime.dll'                = '0E6ACD59AB2173A6467626D69CF9F5B5B7651111FFEE6E30FB7818DE59335B4B'
      'app/Velopack.dll'                        = '969853E147E95B3F46192425CFEA7EAE8837AEA79F3E2B2C7CC0AA34B5703153'
      'app/Vortice.Direct3D11.dll'              = '64F27B64F36280851B87A6E65AC049165C45F36E942F416750055A93263DBFD3'
      'app/Vortice.DirectX.dll'                 = 'E4D202A7E56F5365C7C8A646B2D949431A656314008738ED1A53868EE8959CE2'
      'app/Vortice.DXGI.dll'                    = '7FBC745E749F1077B204E68ACF6DD54404D391EDCE4AD538C35AB0B23BECA1EF'
      'app/Vortice.Mathematics.dll'             = '7E4AAAB7D1E0911513CAF6C171F5CFD414FB0D28427E55C4843DED46A2FD6CF6'
   }
}



<#
.SYNOPSIS
Require embedded signatures for all shipped PE files, including resources and metadata.
#>
function Assert-UndaPayloadSignature
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [string]$SignTool
   )

   $binaries = [Collections.Generic.List[string]]::new()
   foreach($file in Get-ChildItem -LiteralPath $Directory -File -Force -Recurse)
   {
      $stream = $file.OpenRead()
      try { $binary = $stream.ReadByte() -eq 0x4D -and $stream.ReadByte() -eq 0x5A }
      finally { $stream.Dispose() }
      if($binary -or $file.Extension -in '.dll', '.exe') { $binaries.Add($file.FullName) }
   }
   if(!$binaries.Count) { throw 'No Windows binaries to verify.' }

   # Without /a, SignTool checks embedded signatures even when Windows also has a catalog.
   $PSNativeCommandUseErrorActionPreference = $false
   for($i = 0; $i -lt $binaries.Count; $i += 32)
   {
      $batch = $binaries[$i..[Math]::Min($i + 31, $binaries.Count - 1)]
      $result = & $SignTool verify /pa /all @batch 2>&1
      if($LASTEXITCODE -ne 0)
      {
         throw "Embedded signature verification failed: $($result -join [Environment]::NewLine)"
      }
   }
}



<#
.SYNOPSIS
Require complete catalog coverage, exact ownership and unchanged dependencies before signature checks.
#>
function Assert-UndaCatalog
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Run, [switch]$BeforeSigning)

   $root = (Get-Item -LiteralPath $Run).FullName
   $owned = @('app/Unda22.exe', 'app/Unda22.dll', 'app/Unda22.Core.dll', 'app/Unda22.Graphics.dll',
      'app/unda22_player.dll', 'app/unda22_engine.dll')
   $files = @(Get-ChildItem -LiteralPath "$root/app" -Force -Recurse -File | Where-Object Extension -In '.dll', '.exe')
   $remaining = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
   foreach($file in $files)
   {
      if($file.LinkType) { throw 'Unexpected link in the binary catalog.' }
      $name = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
      $remaining.Add($name, $file.FullName)
   }
   foreach($name in $owned)
   {
      if(!$remaining.ContainsKey($name)) { throw "Catalog lacks required binary $name." }
   }
   $pins = Get-UndaSigningDependencyMap
   $manifest = Get-Content -LiteralPath "$root/preserved.json" -Raw | ConvertFrom-Json
   foreach($entry in $manifest)
   {
      $name = $entry.relativePath
      $dependency = $pins.ContainsKey($name)
      if($dependency -and ($name -cnotin $pins.Keys -or $entry.sha256 -ne $pins[$name]))
      {
         throw "Signing catalog requires reviewed dependency bytes for $name."
      }
      if(!$remaining.ContainsKey($name) -or $entry.path -cne $remaining[$name] -or
         $entry.owned -isnot [bool] -or $entry.owned -ne ($name -cin $owned -or $dependency) -or
         $entry.sha256 -cnotmatch '\A[0-9A-Fa-f]{64}\z')
      {
         throw "Inconsistent binary catalog entry $name."
      }
      if(($BeforeSigning -or !$entry.owned) -and (Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256)
      {
         throw "Preserved catalog binary changed for $name."
      }
      $null = $remaining.Remove($name)
   }
   if($remaining.Count) { throw 'Incomplete binary catalog.' }
}



<#
.SYNOPSIS
Distinguish local rehearsals from a clean checkout of a specific Gitea tag run.
#>
function Get-UndaBuildOrigin
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [bool]$Dirty,
      [hashtable]$Workflow
   )

   $null = Get-UndaRelease $Tag
   $origin = @{
      build       = 'local unsigned rehearsal'
      revision    = $Revision
      dirty       = $Dirty
      workflowRun = $null
   }
   if($null -eq $Workflow) { return $origin }
   if($Dirty -or $Workflow.Repository -cne 'KofTwentyTwo/Unda22' -or $Workflow.Server -cne 'https://git.kof22.com' -or
      $Workflow.Event -cne 'push' -or $Workflow.Ref -cne "refs/tags/$Tag" -or $Workflow.Sha -cne $Revision -or
      $Workflow.RunId -cnotmatch '\A[1-9][0-9]{0,17}\z')
   {
      throw 'Release workflow does not match a clean checkout of the requested tag.'
   }
   $origin.build = 'Gitea Actions'
   $origin.workflowRun = [long]$Workflow.RunId
   return $origin
}

Export-ModuleMember -Function Get-UndaSigningDependencyMap, Assert-UndaPayloadSignature, Get-UndaTestFilter, Get-UndaDesktopFilter, Assert-UndaMix, Assert-UndaNativeCoverage, Get-UndaBuildOrigin, Assert-UndaCatalog, Get-UndaReleaseNote, Get-UndaEvidence, Get-UndaRelease, Get-UndaMsiVersion, Get-UndaPayload, Get-UndaSuiteMinimum, Assert-UndaTestRun, Assert-UndaVersion, Get-UndaDraftStep, Test-UndaUpgrade, Assert-UndaDownload
