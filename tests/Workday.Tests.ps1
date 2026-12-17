# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Windows workday report' {
   BeforeAll {
      $script:check = Join-Path $PSScriptRoot '../tools/Test-Workday.ps1'
      $script:files = 'Unda22.Graphics.Tests.dll', 'Unda22.Graphics.dll', 'Unda22.Core.dll', 'unda22_engine.dll', 'unda22_player.dll'
      $script:report = "$TestDrive/gpu.trx"
      $script:trace = "$TestDrive/workday.csv"

      <#
      .SYNOPSIS
      Produce receipts for the exact test inputs, including altered measurements.
      #>
      function Write-WorkdayFixture
      {
         [CmdletBinding()]
         param([int]$Seconds = 60, [string]$From = 'unchanged', [string]$To = '')

         $rows = @(
            'elapsed,frames,mixHz,underruns,late,held,pending,phase,width,height,target,draws,observed'.Replace($From, $To)
            for($second = 5; $second -le $Seconds; $second += 5)
            {
               $hold = ($second - 1) % 60 -lt 30
               $phase = 'off,0,0,0,0'
               if(($second - 1) % 600 -lt 60)
               {
                  $width = $hold ? 3840 : 5120
                  $phase = switch($second % 30)
                  {
                     5 { "starting,$width,2160,60,265" }
                     10 { "drawing,$width,2160,60,270" }
                     15 { "covered,$width,2160,60,0" }
                     20 { "resumed,$width,2160,60,270" }
                     default { $phase }
                  }
               }
               "$second.0000,$($second * 48000),44100,0,0,$([int]$hold),0,$phase,4.5000".Replace($From, $To)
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
      @{ Seconds = 28800; Count = 96 }
   ) {
      Write-WorkdayFixture -Seconds $Seconds
      $result = & $script:check -Report $script:report -Binaries $TestDrive -Seconds $Seconds
      $result.Surfaces | Should -Be $Count
      $result.Samples | Should -Be ($Seconds / 5)
      $result.MinFps | Should -Be 60
   }

   It 'allows <Direction> to wait for its downbeat before acknowledgement' -ForEach @(
      @{ Direction = 'Hold'; From = ',1,0,drawing'; To = ',0,1,drawing' }
      @{ Direction = 'Move'; From = ',0,0,drawing'; To = ',1,3,drawing' }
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
      @{ Fault = 'wrong ultrawide size'; From = ',5120,'; To = ',3840,' }
      @{ Fault = 'drawing while covered'; From = 'covered,3840,2160,60,0'; To = 'covered,3840,2160,60,1' }
      @{ Fault = 'graphics after close'; From = 'off,0,0,0,0'; To = 'off,0,0,0,1' }
      @{ Fault = 'stalled music'; From = ',480000,'; To = ',240000,' }
      @{ Fault = 'underrun'; From = ',44100,0,'; To = ',44100,1,' }
      @{ Fault = 'missing hold'; From = ',0,1,0,off'; To = ',0,0,0,off' }
      @{ Fault = 'queued move'; From = ',0,0,0,off'; To = ',0,0,3,off' }
      @{ Fault = 'slow rendering'; From = ',60,270,'; To = ',60,180,' }
      @{ Fault = 'brief observation'; From = ',4.5000'; To = ',0.0100' }
      @{ Fault = 'missing underrun count'; From = ',44100,0,0,'; To = ',44100,,0,' }
      @{ Fault = 'fractional underruns'; From = ',44100,0,0,'; To = ',44100,0.1,0,' }
      @{ Fault = 'missing late count'; From = ',44100,0,0,'; To = ',44100,0,,' }
      @{ Fault = 'missing covered frame count'; From = 'covered,3840,2160,60,0,'; To = 'covered,3840,2160,60,,' }
      @{ Fault = 'missing direction result'; From = ',0,0,0,off'; To = ',0,0,,off' }
      @{ Fault = 'impossible hold flag'; From = ',1,0,starting'; To = ',2,0,starting' }
      @{ Fault = 'unexpected release'; From = ',1,0,drawing'; To = ',1,2,drawing' }
      @{ Fault = 'move during a hold request'; From = ',1,0,drawing'; To = ',1,3,drawing' }
      @{ Fault = 'extra column'; From = ',4.5000'; To = ',4.5000,0' }
      @{ Fault = 'exchanged counters'; From = ',underruns,late,'; To = ',late,underruns,' }
   ) {
      Write-WorkdayFixture -From $From -To $To
      (Get-Content -LiteralPath $script:trace -Raw) | Should -Match ([regex]::Escape($To))
      { & $script:check -Report $script:report -Binaries $TestDrive -Seconds 60 } | Should -Throw '*sample*'
   }
}
