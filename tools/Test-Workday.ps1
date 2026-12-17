# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Verify one completed muted graphics workload against the actual test and player binaries.
.DESCRIPTION
The hardware test writes its receipt after the final observation. A partial trace,
a different duration or a rebuild must not substitute for a completed workday.
.EXAMPLE
./tools/Test-Workday.ps1 -Report out/workday/gpu.trx -Seconds 28800 -SourceHz 96000 -Binaries out/workday/bin -RequireBufferSamples
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Report,
   [Parameter(Mandatory)] [ValidateSet(60, 120, 28800)] [int]$Seconds,
   [Parameter(Mandatory)] [string]$Binaries,
   [ValidateSet(48000, 96000)] [int]$SourceHz = 96000,
   [switch]$RequireBufferSamples
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"



<#
.SYNOPSIS
Validate refresh timing and report the smallest observed reserve in source time.
#>
function Measure-WorkdayBuffer
{
   [CmdletBinding()]
   [OutputType([System.Collections.Specialized.OrderedDictionary])]
   param([object[]]$Samples, [int]$Rate)

   $minFrames = [int]::MaxValue
   $minWindow = $null
   $maxGapMs = 0.0
   $bufferPolls = 0L
   $belowBlock = 0
   $previous = 0.0
   # Playback::capacity is fixed. The producer doubles its block size at 96 kHz.
   $capacity = 262144
   $block = 1024 * ($Rate / 48000)
   for($index = 0; $index -lt $Samples.Count; ++$index)
   {
      $row = $Samples[$index]
      $end = ($index + 1) * 5
      $reserve = [int]$row.minBufferedFrames
      $polls = [int]$row.polls
      $gap = [double]$row.maxGapMs
      # The command refresh precedes settling every 30 seconds. Only later polls can count as meter changes.
      $settling = $index % 6 -eq 0 ? 2 : 1
      $invalidCount = $polls -lt $settling + 1 -or [int]$row.changes -gt $polls - $settling
      # The longest gap includes the handoff. Timestamps round to 0.1 ms and gaps to 0.001 ms.
      $intervalMs = ([double]$row.elapsed - $previous) * 1000
      $invalidGap = ![double]::IsFinite($gap) -or $gap -le 0 -or $gap -gt $intervalMs + 0.101
      if($reserve -gt $capacity -or $invalidCount -or $invalidGap -or ($gap + 0.0005) * $polls + 0.101 -lt $intervalMs)
      {
         throw "Invalid buffer sample at $end seconds."
      }
      if($reserve -lt $minFrames)
      {
         $minFrames = $reserve
         $minWindow = $end
      }
      $maxGapMs = [math]::Max($maxGapMs, $gap)
      $bufferPolls += $polls
      if($reserve -lt $block) { ++$belowBlock }
      $previous = [double]$row.elapsed
   }
   [ordered]@{
      MinBufferedMs        = $Samples.Count ? [math]::Round(1000.0 * $minFrames / $Rate, 3) : $null
      MinBufferedWindowEnd = $minWindow
      BufferPolls          = $Samples.Count ? $bufferPolls : $null
      MaxPollGapMs         = $Samples.Count ? $maxGapMs : $null
      BelowBlockWindows    = $Samples.Count ? $belowBlock : $null
   }
}



# Check the trace against the exact workday test output.
Assert-UndaTestRun -Path $Report -Minimum 1
[xml]$doc = Get-Content -LiteralPath $Report -Raw
$test = "//*[local-name()='UnitTestResult' and @outcome='Passed' and @testName='Unda22.Graphics.Tests.WorkdayTests.PlaysThroughSceneChanges(seed: 22)']"
$results = $doc.SelectNodes($test)
if($results.Count -ne 1 -or [timespan]::Parse($results[0].duration, [cultureinfo]::InvariantCulture).TotalSeconds -lt $Seconds)
{
   throw 'Missing or short workday test.'
}

$path = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Report)) 'workday.csv'
$expected = @(
   "Workday $Seconds $((Get-FileHash -LiteralPath $path).Hash)"
   foreach($file in 'Unda22.Graphics.Tests.dll', 'Unda22.Graphics.dll', 'Unda22.Core.dll', 'unda22_engine.dll', 'unda22_player.dll')
   {
      "$file $((Get-FileHash -LiteralPath (Join-Path $Binaries $file)).Hash)"
   }
)
$actual = $results[0].Output.StdOut.Trim() -split '\r?\n'
if(($expected -join "`n") -cne ($actual -join "`n")) { throw 'Incorrect workday receipt or changed files.' }
# Check the exact fields before ConvertFrom-Csv can drop extras or a cast can round a missing counter to zero.
$lines = @(Get-Content -LiteralPath $path)
if($lines.Count -ne (1 + $Seconds / 5)) { throw 'Incomplete workday trace.' }
$header = 'elapsed,frames,mixHz,underruns,late,held,pending,phase,width,height,target,draws,observed'
$sample = '^[0-9]+\.[0-9]{4},(?:[0-9]+,){4}[01],[013],(?:starting|drawing|spectrum|vu|covered|resumed|off),(?:[0-9]+,){4}[0-9]+\.[0-9]{4}$'
# Earlier 96 kHz receipts cover the eclipse only. A caller requesting live comparisons must supply the measured rate.
$legacy = $Seconds -ne 120 -and !$PSBoundParameters.ContainsKey('SourceHz') -and $lines[0] -ceq $header
$buffered = $false
$timed = $false
if(!$legacy)
{
   $header += ',sourceHz,changes'
   $sample = $sample.TrimEnd('$') + ",$SourceHz,[0-9]+$"
   $timedHeader = "$header,fallbackSeconds"
   $bufferFields = ',minBufferedFrames,polls,maxGapMs'
   $buffered = $lines[0] -ceq "$timedHeader$bufferFields"
   $timed = $buffered -or $lines[0] -ceq $timedHeader
   if($timed)
   {
      $header = $timedHeader
      $sample = $sample.TrimEnd('$') + ',[0-9]+\.[0-9]{4}$'
   }
   if($buffered)
   {
      $header += $bufferFields
      $sample = $sample.TrimEnd('$') + ',[0-9]+,[0-9]+,[0-9]+\.[0-9]{3}$'
   }
}
if($RequireBufferSamples -and !$buffered) { throw 'Missing workday buffer samples.' }
if($lines[0] -cne $header) { throw 'Invalid workday sample header.' }
for($line = 1; $line -lt $lines.Count; ++$line)
{
   if($lines[$line] -cnotmatch $sample) { throw "Invalid workday sample format at $($line * 5) seconds." }
}
$rows = @($lines | ConvertFrom-Csv)
$previous = 0.0
$last = 0L
$late = 0L
$mix = [int]$rows[0].mixHz
$fallbackSamples = 0
$fallbackSeconds = 0.0
$phases = $legacy ? @('starting', 'drawing', 'covered', 'resumed', 'off', 'off') : @('starting', 'spectrum', 'vu', 'covered', 'resumed', 'off')
$measured = 'spectrum', 'vu', 'drawing', 'resumed'
$perCycle = $legacy -or $Seconds -eq 60 ? 2 : 4
$widths = 3840, 5120, 810, 512
$heights = 2160, 2160, 350, 1352
for($index = 0; $index -lt $rows.Count; ++$index)
{
   $row = $rows[$index]
   $end = ($index + 1) * 5
   $hold = $index % 12 -lt 6
   $request = $hold ? 1 : 3
   $surface = [int][math]::Floor(($index % 120) / 6)
   $phase = $surface -lt $perCycle ? $phases[$index % 6] : 'off'
   $width = $phase -eq 'off' ? 0 : $widths[$surface]
   $height = $phase -eq 'off' ? 0 : $heights[$surface]
   $elapsed = [double]$row.elapsed
   $observed = [double]$row.observed
   $frames = [long]$row.frames
   $target = [int]$row.target
   $draws = [int]$row.draws
   if(!$legacy)
   {
      $changes = [int]$row.changes
      $meter = $phase -in 'spectrum', 'vu'
      if(($meter -and $changes -lt 2) -or (!$meter -and $changes))
      {
         throw "Invalid visual activity sample at $end seconds."
      }
   }
   # Earlier receipts have only the final target. Never infer a transition from the observed FPS.
   $fallback = $timed ? [double]$row.fallbackSeconds : 0.0
   $expectedDraws = $target * $observed
   if($timed)
   {
      if(![double]::IsFinite($fallback) -or $fallback -gt $observed -or ($phase -notin $measured -and $fallback))
      {
         throw "Invalid graphics sample at $end seconds."
      }
      $expectedDraws = 30 * $fallback + 60 * ($observed - $fallback)
   }
   if($phase -in $measured -and ($fallback -gt 0 -or $target -eq 30))
   {
      ++$fallbackSamples
      $fallbackSeconds += $fallback
   }
   if(![double]::IsFinite($elapsed) -or ![double]::IsFinite($observed) -or
      $elapsed -lt $end -or $elapsed -gt $end + 0.25 -or $observed -lt 4.25 -or $observed -gt 4.75 -or
      $row.phase -cne $phase -or [int]$row.width -ne $width -or [int]$row.height -ne $height -or
      ($width -and $target -notin 30, 60) -or (!$width -and $target) -or
      ($phase -in 'covered', 'off' -and $draws) -or ($phase -eq 'starting' -and $draws -le 0) -or
      ($phase -in $measured -and [math]::Abs($draws - $expectedDraws) -gt $expectedDraws * 0.1))
   {
      throw "Invalid graphics sample at $end seconds."
   }
   if($mix -le 0 -or [int]$row.mixHz -ne $mix -or [long]$row.underruns -or [long]$row.late -lt $late -or
      $frames -le $last -or [math]::Abs(($frames - $last) / $SourceHz - ($elapsed - $previous)) -gt 0.25 -or
      ([int]$row.pending -and [int]$row.pending -ne $request) -or
      ($index % 6 -ge 4 -and ([int]$row.held -ne [int]$hold -or [int]$row.pending)))
   {
      throw "Invalid playback sample at $end seconds."
   }
   $previous = $elapsed
   $last = $frames
   $late = [long]$row.late
}
$active = @($rows.Where({ $_.phase -in $measured }))
$surfaces = @($rows.Where({ $_.phase -eq 'starting' }))
if($surfaces.Count -ne $perCycle * [math]::Ceiling($Seconds / 600) -or $active.Count -ne ($legacy ? 2 : 3) * $surfaces.Count)
{
   throw 'Missing workday surface samples.'
}
$rates = $active | ForEach-Object { [int]$_.draws / [double]$_.observed } | Measure-Object -Minimum -Maximum
$summary = [ordered]@{
   Seconds         = $Seconds
   SourceHz        = $SourceHz
   Samples         = $rows.Count
   Surfaces        = $surfaces.Count
   LiveSwitches    = @($rows.Where({ $_.phase -in 'spectrum', 'vu' })).Count
   FallbackSamples = $fallbackSamples
   FallbackSeconds = $timed ? [math]::Round($fallbackSeconds, 4) : $null
   MinFps          = $rates.Minimum
   MaxFps          = $rates.Maximum
   MixHz           = [int]$rows[0].mixHz
   Late            = [long]$rows[-1].late
}
$bufferRows = @()
if($buffered) { $bufferRows = $rows }
[pscustomobject]($summary + (Measure-WorkdayBuffer -Samples $bufferRows -Rate $SourceHz))
