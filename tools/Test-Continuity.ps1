# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Verify one complete muted endpoint trace and report its resource peaks.
.DESCRIPTION
Check CTest JUnit output or an isolated run directory containing the original
binary hashes, CSV and process exit receipt. A live run cannot pass.
.EXAMPLE
./tools/Test-Continuity.ps1 -Report continuity.xml -Duration 65 -MixHz 44100
#>
[CmdletBinding(DefaultParameterSetName = 'CTest')]
param(
   [Parameter(Mandatory, ParameterSetName = 'CTest')] [string]$Report,
   [Parameter(Mandatory, ParameterSetName = 'Isolated')] [string]$Directory,
   [Parameter(Mandatory)] [ValidateSet(65, 28800, 86400)] [int]$Duration,
   [ValidateRange(1, 768000)] [int]$MixHz
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

<#
.SYNOPSIS
Bind a complete run to one process, the measured engine and its output.
#>
function Read-IsolatedTrace
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Path, [Parameter(Mandatory)] [int]$Seconds)

   $start = Get-Content -LiteralPath "$Path/start.json" -Raw | ConvertFrom-Json
   $exit = Get-Content -LiteralPath "$Path/exit.json" -Raw | ConvertFrom-Json
   $csv = Join-Path $Path 'trace.csv'
   if($start.duration -ne $Seconds -or $start.seed -ne 22 -or $exit.exitCode -ne 0 -or
      $start.pid -le 0 -or $exit.pid -ne $start.pid -or $start.start -ne $exit.start -or
      ([datetimeoffset]$exit.end - [datetimeoffset]$start.start).TotalSeconds -lt $Seconds -or
      (Get-Item -LiteralPath "$Path/error.log").Length -or $exit.trace -ne (Get-FileHash -LiteralPath $csv).Hash)
   {
      throw 'Incomplete or mismatched process result.'
   }
   foreach($name in 'continuity_tests.exe', 'unda22_player.dll', 'unda22_engine.dll')
   {
      if((Get-FileHash -LiteralPath "$Path/$name").Hash -ne $start.hashes.$name)
      {
         throw "Changed test binary $name."
      }
   }
   Get-Content -Raw -LiteralPath $csv
}

<#
.SYNOPSIS
Refuse skipped, failed, mismatched and duplicate CTest results.
#>
function Read-CTestTrace
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Path, [Parameter(Mandatory)] [int]$Seconds)

   [xml]$data = Get-Content -LiteralPath $Path -Raw
   $node = $data.SelectSingleNode("/testsuite[@tests='1' and @failures='0' and @skipped='0' and count(testcase)=1]/testcase[@status='run' and @name='continuity.$Seconds' and not(failure or error or skipped)]/system-out")
   if(!$node) { throw 'Missing successful continuity result for the selected duration.' }
   $node.InnerText
}

<#
.SYNOPSIS
Check CPU, memory and handle bounds, including gradual changes after warm-up.
#>
function Measure-ResourceTrend
{
   [CmdletBinding()]
   [OutputType([System.Collections.Specialized.OrderedDictionary])]
   param([Parameter(Mandatory)] [object[]]$Samples)

   $warm = $Samples[11]
   $peakMemory = 0L
   $peakHandles = 0
   $peakCpu = 0.0
   [long[]]$bytes = @(0) * 4
   [long[]]$counts = @(0) * 4
   $size = ($Samples.Count - 12) / 4
   for($i = 0; $i -lt $Samples.Count; ++$i)
   {
      $memory = [long]$Samples[$i].privateBytes
      $handles = [int]$Samples[$i].handles
      $cpu = [double]$Samples[$i].cpuPercent
      if($cpu -ge 2 -or $memory -ge 512MB -or !$memory -or !$handles) { throw "Resource limit at sample $i." }
      $peakMemory = [Math]::Max($peakMemory, $memory)
      $peakHandles = [Math]::Max($peakHandles, $handles)
      $peakCpu = [Math]::Max($peakCpu, $cpu)
      if($i -lt 12) { continue }
      if($memory -gt ([long]$warm.privateBytes + 16MB) -or $handles -gt ([int]$warm.handles + 8))
      {
         throw "Resource growth after warm-up at sample $i."
      }
      $quarter = [int][Math]::Floor(($i - 12) / $size)
      $bytes[$quarter] += $memory
      $counts[$quarter] += $handles
   }
   if($size -ge 1)
   {
      # Compare equal, contiguous quarters after warm-up. Ignore one-time steps.
      foreach($series in @($bytes, $counts))
      {
         $threshold = if([object]::ReferenceEquals($series, $bytes)) { 1MB } else { 2 }
         if(($series[3] - $series[0]) -ge $threshold * $size -and $series[0] -lt $series[1] -and
            $series[1] -lt $series[2] -and $series[2] -lt $series[3])
         {
            throw 'Review sustained resource growth across all four quarters.'
         }
      }
   }
   [ordered]@{ PeakBytes = $peakMemory; PeakHandles = $peakHandles; PeakCpuPercent = $peakCpu }
}

<#
.SYNOPSIS
Match the observed endpoint frames to the elapsed clock and scheduled phrase acknowledgements.
#>
function Assert-PlaybackTrace
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [object[]]$Samples, [int]$ExpectedRate)

   $mix = [int]$Samples[0].mixHz
   if(!$mix -or ($ExpectedRate -and $mix -ne $ExpectedRate)) { throw 'Unexpected mix rate.' }
   $frames = 0L
   $late = 0L
   $previous = 0.0
   $second = 0
   foreach($row in $Samples)
   {
      $second += 5
      $elapsed = [double]$row.elapsed
      $drift = [double]$row.driftSeconds
      $position = [long]$row.frames
      $origin = $position - ($elapsed + $drift) * 96000
      if($second -eq 5) { $first = $origin }
      if([Math]::Abs($elapsed - $second) -gt 0.25 -or $position -le $frames -or
         [Math]::Abs($drift) -ge (0.25 + $elapsed * 0.0005) -or [Math]::Abs($origin - $first) -gt 108 -or
         [int]$row.mixHz -ne $mix -or [long]$row.underruns -or [long]$row.late -lt $late)
      {
         throw "Discontinuous playback or timing at $second seconds."
      }
      # An all-day drift allowance can hide a short stall. Compare adjacent clocks as well.
      $interval = $elapsed - $previous
      $advanced = ($position - $frames) / 96000.0
      if($second -gt 5 -and [Math]::Abs($advanced - $interval) -ge (0.25 + $interval * 0.0005))
      {
         throw "Discontinuous playback interval at $second seconds."
      }
      $previous = $elapsed
      $phase = $second % 60
      if($phase -in 25, 55 -and ([int]$row.pending -or [int]$row.held -ne [int]($phase -eq 25)))
      {
         throw "Missing phrase acknowledgement at $second seconds."
      }
      $frames = $position
      $late = [long]$row.late
   }
}

$trace = if($PSCmdlet.ParameterSetName -eq 'CTest')
{
   Read-CTestTrace -Path $Report -Seconds $Duration
}
else
{
   Read-IsolatedTrace -Path $Directory -Seconds $Duration
}
$lines = $trace.TrimEnd() -split '\r?\n'
if($lines[0] -cne 'elapsed,frames,mixHz,underruns,late,held,pending,privateBytes,handles,cpuPercent,driftSeconds' -or
   $lines.Count -ne (1 + $Duration / 5) -or
   ($lines[1..($lines.Count - 1)] -cnotmatch '^[0-9]+\.[0-9]{3},([0-9]+,){4}[01],[013],([0-9]+,){2}[0-9]+\.[0-9]{4},-?[0-9]+\.[0-9]{4}$'))
{
   throw 'Incomplete or invalid continuity trace.'
}
$rows = @($lines | ConvertFrom-Csv)
Assert-PlaybackTrace -Samples $rows -ExpectedRate $MixHz
$result = Measure-ResourceTrend -Samples $rows
$result.Samples = $rows.Count
$result.SourceHz = 96000
$result.MixHz = [int]$rows[0].mixHz
$result.Frames = [long]$rows[-1].frames
$result.Late = [long]$rows[-1].late
[pscustomobject]$result
