# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Windows workday report' {
   BeforeAll {
      $script:check = Join-Path $PSScriptRoot '../tools/Test-Workday.ps1'
      $script:files = 'Unda22.Graphics.Tests.dll', 'Unda22.Graphics.dll', 'Unda22.Core.dll', 'unda22_engine.dll', 'unda22_player.dll'
      $script:report = "$TestDrive/gpu.trx"
      $script:lowWindow = ',960,160,250.000'
      $script:trace = "$TestDrive/workday.csv"

      <#
      .SYNOPSIS
      Produce receipts for the exact test inputs, including altered measurements.
      #>
      function Write-WorkdayFixture
      {
         [CmdletBinding()]
         param([int]$Seconds = 60, [int]$SourceHz = 96000, [switch]$Legacy, [switch]$Buffer, [string]$From = 'unchanged', [string]$To = '')

         $rows = @(
            $header = 'elapsed,frames,mixHz,underruns,late,held,pending,phase,width,height,target,draws,observed'
            if(!$Legacy) { $header += ',sourceHz,changes,fallbackSeconds' }
            if($Buffer) { $header += ',minBufferedFrames,polls,maxGapMs' }
            $header.Replace($From, $To)
            for($second = 5; $second -le $Seconds; $second += 5)
            {
               $hold = ($second - 1) % 60 -lt 30
               $phase = 'off,0,0,0,0'
               $changes = 0
               $start = ($second - 1) % 600
               if($start -lt 60 -or (!$Legacy -and $start -lt 120))
               {
                  $size = $hold ? '3840,2160' : '5120,2160'
                  if($start -ge 60) { $size = $hold ? '810,350' : '512,1352' }
                  $phase = switch($second % 30)
                  {
                     5 { "starting,$size,60,265" }
                     10 { if($Legacy) { "drawing,$size,60,270" } else { $changes = 148; "spectrum,$size,60,270" } }
                     15 { if($Legacy) { "covered,$size,60,0" } else { $changes = 139; "vu,$size,60,270" } }
                     20 { if($Legacy) { "resumed,$size,60,270" } else { "covered,$size,60,0" } }
                     25 { if($Legacy) { $phase } else { "resumed,$size,60,270" } }
                     default { $phase }
                  }
               }
               $row = "$second.0000,$($second * $SourceHz),44100,0,0,$([int]$hold),0,$phase,4.5000"
               if(!$Legacy) { $row += ",$SourceHz,$changes,0.0000" }
               if($Buffer)
               {
                  $row += switch($true)
                  {
                     ($second -eq 15) { $script:lowWindow; break }
                     ($phase -like 'off,*') { ",$SourceHz,26,200.000"; break }
                     ($second % 30 -eq 5) { ",$SourceHz,201,25.000"; break }
                     default { ",$SourceHz,200,25.000" }
                  }
               }
               $row.Replace($From, $To)
            }
         )
         $rows | Set-Content -LiteralPath $script:trace
         $lines = @(
            "Workday $Seconds $((Get-FileHash -LiteralPath $script:trace).Hash)"
            foreach($file in $script:files)
            {
               $file | Set-Content -LiteralPath "$TestDrive/$file"
               "$file $((Get-FileHash -LiteralPath "$TestDrive/$file").Hash)"
            }
         )
         $time = [timespan]::FromSeconds($Seconds)
         $case = 'Unda22.Graphics.Tests.WorkdayTests.PlaysThroughSceneChanges(seed: 22)'
         @"
<TestRun><ResultSummary outcome='Completed'><Counters total='1' executed='1' passed='1'/></ResultSummary>
<Results><UnitTestResult outcome='Passed' testName='$case' duration='$time'>
<Output><StdOut>$($lines -join "`n")</StdOut></Output></UnitTestResult></Results></TestRun>
"@ | Set-Content -LiteralPath $script:report
      }
   }

   It 'accepts <Count> complete surface cycles in <Seconds> seconds' -ForEach @(
      @{ Seconds = 60; Count = 2 }
      @{ Seconds = 120; Count = 4 }
      @{ Seconds = 28800; Count = 192 }
   ) {
      Write-WorkdayFixture -Seconds $Seconds
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds $Seconds
      $result.Surfaces | Should -Be $Count
      $result.Samples | Should -Be ($Seconds / 5)
      $result.MinFps | Should -Be 60
      $result.LiveSwitches | Should -Be ($Count * 2)
   }

   It 'requires settling and measured refreshes beyond the command snapshot' {
      Write-WorkdayFixture -Buffer -From ',201,25.000' -To ',2,2600.000'
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Throw '*buffer sample at 5 seconds*'
   }

   It 'retains an early low reading throughout an eight-hour trace' {
      Write-WorkdayFixture -Buffer -Seconds 28800
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 28800 -RequireBufferSamples
      $result.MinBufferedWindowEnd | Should -Be 15
      $result.BelowBlockWindows | Should -Be 1
      $result.Samples | Should -Be 5760
   }

   It 'checks the measured <Rate> Hz clock and changing meter values' -ForEach @( @{ Rate = 48000 }, @{ Rate = 96000 } ) {
      Write-WorkdayFixture -SourceHz $Rate
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz $Rate
      $result.SourceHz | Should -Be $Rate
      $result.MixHz | Should -Be 44100
      $result.LiveSwitches | Should -Be 4
      $result.FallbackSamples | Should -Be 0
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz (144000 - $Rate) } | Should -Throw '*sample*'
   }

   It 'reports sampled reserve against the <Rate> Hz source independently of the mix and underruns' -ForEach @(
      @{ Rate = 48000; Milliseconds = 20 }
      @{ Rate = 96000; Milliseconds = 10 }
   ) {
      Write-WorkdayFixture -SourceHz $Rate -Buffer
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz $Rate -RequireBufferSamples
      $result.MinBufferedMs | Should -Be $Milliseconds
      $result.MinBufferedWindowEnd | Should -Be 15
      $result.MaxPollGapMs | Should -Be 250
      $result.BufferPolls | Should -Be 2014
      $result.BelowBlockWindows | Should -Be 1
   }

   It 'reports the first of two matching minima and counts both windows' {
      Write-WorkdayFixture -Buffer -From ',139,0.0000,96000,200,25.000' -To ",139,0.0000$script:lowWindow"
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60
      $result.MinBufferedWindowEnd | Should -Be 15
      $result.BelowBlockWindows | Should -Be 2
   }

   It 'preserves a sampled empty queue and distinguishes one full block' {
      Write-WorkdayFixture -Buffer -From $script:lowWindow -To ',0,160,250.000'
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60
      $result.MinBufferedMs | Should -BeExactly 0
      $result.BelowBlockWindows | Should -Be 1
      Write-WorkdayFixture -Buffer -From $script:lowWindow -To ',2048,160,250.000'
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60
      $result.MinBufferedMs | Should -Be 21.333
      $result.BelowBlockWindows | Should -Be 0
   }

   It 'keeps earlier receipts readable without inventing buffer evidence' {
      Write-WorkdayFixture
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz 96000
      foreach($field in 'MinBufferedMs', 'MinBufferedWindowEnd', 'MaxPollGapMs', 'BufferPolls', 'BelowBlockWindows')
      {
         $result.$field | Should -BeNullOrEmpty
      }
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -RequireBufferSamples } | Should -Throw '*buffer samples*'
   }

   It 'rejects <Fault> in a buffer trace with a matching receipt' -ForEach @(
      @{ Fault = 'queue beyond ring capacity'; To = ',262145,160,250.000' }
      @{ Fault = 'unreported depth'; To = ',,160,250.000' }
      @{ Fault = 'more changes than polls'; To = ',960,125,80.000' }
      @{ Fault = 'every poll counted as a meter change'; To = ',960,139,80.000' }
      @{ Fault = 'missing refresh'; To = ',960,0,80.000' }
      @{ Fault = 'missing settling interval'; To = ',960,1,5000.000' }
      @{ Fault = 'zero refresh gap'; To = ',960,160,0.000' }
      @{ Fault = 'gap shorter than the mean'; To = ',960,160,31.240' }
      @{ Fault = 'gap longer than the interval'; To = ',960,160,5001.000' }
      @{ Fault = 'truncated gap'; To = ',960,160,80' }
   ) {
      Write-WorkdayFixture -Buffer -From $script:lowWindow -To $To
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -RequireBufferSamples } | Should -Throw '*sample*'
   }

   It 'identifies earlier eclipse-only workdays without crediting live switches' {
      Write-WorkdayFixture -Legacy
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60
      $result.SourceHz | Should -Be 96000
      $result.LiveSwitches | Should -Be 0
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz 96000 } | Should -Throw '*header*'
   }

   It 'recognizes a measured 30 to 60 FPS recovery without accepting a stall' {
      $from = ',60,270,4.5000,96000,148,0.0000'
      $to = ',60,191,4.5033,96000,148,2.6333'
      Write-WorkdayFixture -From $from -To $to
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz 96000
      $result.FallbackSamples | Should -Be 2
      $result.FallbackSeconds | Should -Be 5.2666
      $result.MinFps | Should -BeLessThan 43
      foreach($bad in $to.Replace('191', '160'), $to.Replace('2.6333', '0.0000'), $to.Replace('2.6333', '5.0000'))
      {
         Write-WorkdayFixture -From $from -To $bad
         { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz 96000 } | Should -Throw '*graphics sample*'
      }
   }

   It 'reports fallback separately from full-rate drawing' {
      Write-WorkdayFixture -From ',60,270,4.5000,96000,148,0.0000' -To ',30,135,4.5000,96000,148,4.5000'
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 -SourceHz 96000
      $result.FallbackSamples | Should -Be 2
      $result.FallbackSeconds | Should -Be 9
      $result.MinFps | Should -Be 30
   }

   It 'rejects an in-player surface using the wrong scaled dimensions' {
      Write-WorkdayFixture -Seconds 120 -From '512,1352' -To '341,901'
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 120 -SourceHz 96000 } | Should -Throw '*graphics sample*'
   }

   It 'allows <Direction> to wait for its downbeat before acknowledgement' -ForEach @(
      @{ Direction = 'Hold'; From = ',1,0,spectrum'; To = ',0,1,spectrum' }
      @{ Direction = 'Move'; From = ',0,0,spectrum'; To = ',1,3,spectrum' }
   ) {
      Write-WorkdayFixture -From $From -To $To
      (Get-Content -LiteralPath $script:trace -Raw) | Should -Match $To
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Not -Throw
   }

   It 'distinguishes a short run, changed trace and different graphics library' {
      Write-WorkdayFixture
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 28800 } | Should -Throw '*short*'
      'extra' | Add-Content -LiteralPath $script:trace
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Throw '*receipt*'
      Write-WorkdayFixture
      'changed' | Add-Content -LiteralPath "$TestDrive/Unda22.Graphics.dll"
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Throw '*receipt*'
   }

   It 'rejects <Fault> even if the workday receipt matches' -ForEach @(
      @{ Fault = 'clock switched mid-session'; From = ',96000,139'; To = ',48000,139' }
      @{ Fault = 'missing observed rate'; From = ',96000,148'; To = ',,148' }
      @{ Fault = 'stale spectrum'; From = ',96000,148'; To = ',96000,0' }
      @{ Fault = 'frozen needles'; From = ',96000,139'; To = ',96000,1' }
      @{ Fault = 'missing live switch'; From = ',vu,'; To = ',spectrum,' }
      @{ Fault = 'unexpected analysis after hiding'; From = ',96000,0'; To = ',96000,148' }
      @{ Fault = 'wrong ultrawide size'; From = ',5120,'; To = ',3840,' }
      @{ Fault = 'drawing while covered'; From = 'covered,3840,2160,60,0'; To = 'covered,3840,2160,60,1' }
      @{ Fault = 'graphics after close'; From = 'off,0,0,0,0'; To = 'off,0,0,0,1' }
      @{ Fault = 'stalled music'; From = ',960000,'; To = ',480000,' }
      @{ Fault = 'underrun'; From = ',44100,0,'; To = ',44100,1,' }
      @{ Fault = 'missing hold'; From = ',0,1,0,off'; To = ',0,0,0,off' }
      @{ Fault = 'queued move'; From = ',0,0,0,off'; To = ',0,0,3,off' }
      @{ Fault = 'slow rendering'; From = ',60,270,'; To = ',60,180,' }
      @{ Fault = 'fallback while hidden'; From = ',96000,0,0.0000'; To = ',96000,0,1.5000' }
      @{ Fault = 'missing fallback time'; From = ',96000,148,0.0000'; To = ',96000,148,' }
      @{ Fault = 'negative fallback time'; From = ',96000,148,0.0000'; To = ',96000,148,-1.0000' }
      @{ Fault = 'brief observation'; From = ',4.5000'; To = ',0.0100' }
      @{ Fault = 'missing underrun count'; From = ',44100,0,0,'; To = ',44100,,0,' }
      @{ Fault = 'fractional underruns'; From = ',44100,0,0,'; To = ',44100,0.1,0,' }
      @{ Fault = 'missing late count'; From = ',44100,0,0,'; To = ',44100,0,,' }
      @{ Fault = 'missing covered frame count'; From = 'covered,3840,2160,60,0,'; To = 'covered,3840,2160,60,,' }
      @{ Fault = 'missing direction result'; From = ',0,0,0,off'; To = ',0,0,,off' }
      @{ Fault = 'impossible hold flag'; From = ',1,0,starting'; To = ',2,0,starting' }
      @{ Fault = 'unexpected release'; From = ',1,0,spectrum'; To = ',1,2,spectrum' }
      @{ Fault = 'move during a hold request'; From = ',1,0,spectrum'; To = ',1,3,spectrum' }
      @{ Fault = 'extra column'; From = ',4.5000'; To = ',4.5000,0' }
      @{ Fault = 'exchanged counters'; From = ',underruns,late,'; To = ',late,underruns,' }
   ) {
      Write-WorkdayFixture -From $From -To $To
      (Get-Content -LiteralPath $script:trace -Raw) | Should -Match ([regex]::Escape($To))
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Throw '*sample*'
   }
}
