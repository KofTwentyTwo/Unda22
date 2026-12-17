# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   $script:check = Join-Path $PSScriptRoot '../tools/Test-Continuity.ps1'
   $script:header = 'elapsed,frames,mixHz,underruns,late,held,pending,privateBytes,handles,cpuPercent,driftSeconds'

   <#
   .SYNOPSIS
   Generate deterministic samples with an exact source clock and two acknowledged requests per minute.
   #>
   function Get-TestTrace
   {
      [CmdletBinding()]
      [OutputType([string])]
      param([int]$Duration = 65, [int]$Growth = 0, [int]$Ppm = 0)

      $script:header
      for($time = 5; $time -le $Duration; $time += 5)
      {
         $held = [int](($time % 60) -lt 30 -and ($time % 60) -gt 0)
         $offset = $time * $Ppm / 1000000.0
         $drift = $offset.ToString('F4', [Globalization.CultureInfo]::InvariantCulture)
         $position = [long](($time + $offset) * 96000)
         "$time.000,$position,44100,0,0,$held,0,$(4MB + $time * $Growth),150,0.0350,$drift"
      }
   }
}

Describe 'Endpoint continuity evidence' {
   BeforeEach {
      $script:report = Join-Path $TestDrive 'report.xml'
      $script:trace = (Get-TestTrace) -join "`n"
      $script:xml = "<testsuite tests='1' failures='0' skipped='0'><testcase name='continuity.65' status='run'><system-out>$script:trace</system-out></testcase></testsuite>"
      Set-Content -LiteralPath $script:report -Value $script:xml
   }

   It 'summarizes all five-second observations and both phrase commands' {
      $result = & $script:check -Report $script:report -Duration 65 -MixHz 44100
      $result.Samples | Should -Be 13
      $result.PeakBytes | Should -Be 4MB
      $result.PeakHandles | Should -Be 150
      $result.SourceHz | Should -Be 96000
      $result.Frames | Should -Be 6240000
      $result.MixHz | Should -Be 44100
   }

   It 'rejects a smoke test as workday or stability evidence' {
      foreach($duration in 28800, 86400)
      {
         { & $script:check -Report $script:report -Duration $duration } | Should -Throw '*result*'
      }
   }

   It 'checks the requested route independently of the source clock' {
      { & $script:check -Report $script:report -Duration 65 -MixHz 48000 } | Should -Throw '*mix*'
   }

   It 'rejects <Fault>' -ForEach @(
      @{ Fault = 'failure on exit'; From = "failures='0'"; To = "failures='1'" }
      @{ Fault = 'omitted case'; From = "status='run'"; To = "status='skipped'" }
      @{ Fault = 'lost row'; From = '60.000,5760000,44100,0,0,0,0,4194304,150,0.0350,0.0000'; To = '' }
      @{ Fault = 'missing column'; From = 'cpuPercent,'; To = '' }
      @{ Fault = 'repeated timestamp'; From = '15.000'; To = '10.000' }
      @{ Fault = 'stalled audio'; From = ',1440000,'; To = ',960000,' }
      @{ Fault = 'inconsistent clocks'; From = ',1440000,'; To = ',1528000,' }
      @{ Fault = 'route change'; From = '480000,44100'; To = '480000,48000' }
      @{ Fault = 'underruns'; From = '44100,0,'; To = '44100,1,' }
      @{ Fault = 'unacknowledged hold'; From = '2400000,44100,0,0,1,0'; To = '2400000,44100,0,0,0,1' }
      @{ Fault = 'unacknowledged move'; From = '5280000,44100,0,0,0,0'; To = '5280000,44100,0,0,1,0' }
      @{ Fault = 'bad number'; From = '0.0350'; To = 'NaN' }
      @{ Fault = 'cpu limit'; From = '0.0350'; To = '2.0000' }
      @{ Fault = 'memory limit'; From = '4194304'; To = '536870912' }
      @{ Fault = 'clock drift'; From = ',0.0000'; To = ',0.3000' }
      @{ Fault = 'growing handles'; From = '65.000,6240000,44100,0,0,1,0,4194304,150'; To = '65.000,6240000,44100,0,0,1,0,4194304,159' }
   ) {
      $altered = $script:xml.Replace($From, $To)
      $altered | Should -Not -BeExactly $script:xml
      Set-Content -LiteralPath $script:report -Value $altered
      { & $script:check -Report $script:report -Duration 65 } | Should -Throw
   }

   It 'checks process identity, exit, duration, test binaries and exact trace bytes' {
      $path = Join-Path $TestDrive 'isolated'
      $null = New-Item -ItemType Directory -Path $path
      $hashes = @{}
      foreach($file in 'continuity_tests.exe', 'unda22_player.dll', 'unda22_engine.dll')
      {
         Set-Content -LiteralPath "$path/$file" -Value $file
         $hashes[$file] = (Get-FileHash -LiteralPath "$path/$file").Hash
      }
      $null = New-Item -ItemType File -Path "$path/error.log"
      Set-Content -LiteralPath "$path/trace.csv" -Value $script:trace
      $start = '2026-12-01T00:00:00Z'
      $run = @{ pid = 22; start = $start; duration = 65; seed = 22; hashes = $hashes }
      $run | ConvertTo-Json | Set-Content -LiteralPath "$path/start.json"
      { & $script:check -Directory $path -Duration 65 } | Should -Throw '*exit.json*'
      $receipt = @{
         pid      = 22
         start    = $start
         end      = '2026-12-01T00:01:05Z'
         exitCode = 0
         trace    = (Get-FileHash -LiteralPath "$path/trace.csv").Hash
      }
      foreach($change in @(@{ pid = 23 }, @{ exitCode = 1 }, @{ end = $start }, @{ trace = 'changed' }))
      {
         $copy = $receipt.Clone()
         foreach($key in $change.Keys) { $copy[$key] = $change[$key] }
         $copy | ConvertTo-Json | Set-Content -LiteralPath "$path/exit.json"
         { & $script:check -Directory $path -Duration 65 } | Should -Throw '*mismatched*'
      }
      $receipt | ConvertTo-Json | Set-Content -LiteralPath "$path/exit.json"
      (& $script:check -Directory $path -Duration 65).Samples | Should -Be 13
      Set-Content -LiteralPath "$path/unda22_player.dll" -Value 'changed'
      { & $script:check -Directory $path -Duration 65 } | Should -Throw '*binary*'
   }

   It 'rejects a one-second <Fault> late in a workday even when the cumulative clocks agree' -ForEach @(
      @{ Fault = 'stall'; Frames = 2764704000; Drift = '-1.0000' }
      @{ Fault = 'jump'; Frames = 2764896000; Drift = '1.0000' }
   ) {
      $long = (Get-TestTrace -Duration 28800) -join "`n"
      $altered = $long.Replace('28800.000,2764800000,44100,0,0,0,0,4194304,150,0.0350,0.0000',
         "28800.000,$Frames,44100,0,0,0,0,4194304,150,0.0350,$Drift")
      $altered | Should -Not -BeExactly $long
      Set-Content -LiteralPath $script:report -Value $script:xml.Replace($script:trace, $altered).Replace('continuity.65', 'continuity.28800')
      { & $script:check -Report $script:report -Duration 28800 } | Should -Throw '*interval at 28800 seconds*'
   }

   It 'allows observation jitter when the source clock advances by the actual elapsed interval' {
      $jitter = $script:xml.Replace('10.000,960000', '10.240,983040').Replace('15.000,1440000', '14.760,1416960')
      Set-Content -LiteralPath $script:report -Value $jitter
      (& $script:check -Report $script:report -Duration 65).Samples | Should -Be 13
   }

   It 'checks a complete day of steadily drifting audio beyond the signed 32-bit frame boundary' {
      $long = (Get-TestTrace -Duration 86400 -Ppm 100) -join "`n"
      Set-Content -LiteralPath $script:report -Value $script:xml.Replace($script:trace, $long).Replace('continuity.65', 'continuity.86400')
      $day = & $script:check -Report $script:report -Duration 86400 -MixHz 44100
      $day.Samples | Should -Be 17280
      $day.Frames | Should -Be 8295229440L
   }

   It 'detects slow growth below the one-minute allowance' {
      $long = (Get-TestTrace -Duration 28800 -Growth 128) -join "`n"
      Set-Content -LiteralPath $script:report -Value $script:xml.Replace($script:trace, $long).Replace('continuity.65', 'continuity.28800')
      { & $script:check -Report $script:report -Duration 28800 } | Should -Throw '*sustained*'
   }
}
