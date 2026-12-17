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
./tools/Test-Workday.ps1 -Report out/workday/gpu.trx -Seconds 28800 -Binaries out/workday/bin
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [string]$Report,
   [Parameter(Mandatory)] [ValidateSet(60, 28800)] [int]$Seconds,
   [Parameter(Mandatory)] [string]$Binaries
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"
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
$sample = '^[0-9]+\.[0-9]{4},(?:[0-9]+,){4}[01],[013],(?:starting|drawing|covered|resumed|off),(?:[0-9]+,){4}[0-9]+\.[0-9]{4}$'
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
$phases = 'starting', 'drawing', 'covered', 'resumed', 'off', 'off'
for($index = 0; $index -lt $rows.Count; ++$index)
{
   $row = $rows[$index]
   $end = ($index + 1) * 5
   $hold = $index % 12 -lt 6
   $request = $hold ? 1 : 3
   $phase = $index % 120 -lt 12 ? $phases[$index % 6] : 'off'
   $width = $phase -eq 'off' ? 0 : ($hold ? 3840 : 5120)
   $height = $width ? 2160 : 0
   $elapsed = [double]$row.elapsed
   $observed = [double]$row.observed
   $frames = [long]$row.frames
   $target = [int]$row.target
   $draws = [int]$row.draws
   if(![double]::IsFinite($elapsed) -or ![double]::IsFinite($observed) -or
      $elapsed -lt $end -or $elapsed -gt $end + 0.25 -or $observed -lt 4.25 -or $observed -gt 4.75 -or
      $row.phase -cne $phase -or [int]$row.width -ne $width -or [int]$row.height -ne $height -or
      ($width -and $target -notin 30, 60) -or (!$width -and $target) -or
      ($phase -in 'covered', 'off' -and $draws) -or ($phase -eq 'starting' -and $draws -le 0) -or
      ($phase -in 'drawing', 'resumed' -and [math]::Abs($draws / $observed - $target) -gt $target * 0.1))
   {
      throw "Invalid graphics sample at $end seconds."
   }
   if($mix -le 0 -or [int]$row.mixHz -ne $mix -or [long]$row.underruns -or [long]$row.late -lt $late -or
      $frames -le $last -or [math]::Abs(($frames - $last) / 96000.0 - ($elapsed - $previous)) -gt 0.25 -or
      ([int]$row.pending -and [int]$row.pending -ne $request) -or
      ($index % 6 -ge 4 -and ([int]$row.held -ne [int]$hold -or [int]$row.pending)))
   {
      throw "Invalid playback sample at $end seconds."
   }
   $previous = $elapsed
   $last = $frames
   $late = [long]$row.late
}
$active = @($rows.Where({ $_.phase -in 'drawing', 'resumed' }))
$surfaces = @($rows.Where({ $_.phase -eq 'starting' }))
if($surfaces.Count -ne 2 * [math]::Ceiling($Seconds / 600) -or $active.Count -ne 2 * $surfaces.Count)
{
   throw 'Missing workday surface samples.'
}
$rates = $active | ForEach-Object { [int]$_.draws / [double]$_.observed } | Measure-Object -Minimum -Maximum
[pscustomobject]@{
   Seconds  = $Seconds
   SourceHz = 96000
   Samples  = $rows.Count
   Surfaces = $surfaces.Count
   MinFps   = $rates.Minimum
   MaxFps   = $rates.Maximum
   MixHz    = [int]$rows[0].mixHz
   Late     = [long]$rows[-1].late
}
