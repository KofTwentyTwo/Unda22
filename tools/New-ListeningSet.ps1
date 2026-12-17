# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Shuffle three verified one-hour Blue Hour exports without changing the mastered audio.
.DESCRIPTION
Use a private folder containing exactly three take-*.flac files with matching JSON
reports from Export-BlueHour at one source rate. Keep order.json outside the listening packet.
.EXAMPLE
./tools/New-ListeningSet.ps1 -Directory out/listening-28
#>
[CmdletBinding(SupportsShouldProcess)]
param([Parameter(Mandatory)] [string]$Directory)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $Directory).FullName
$listener = Join-Path $root 'listen'
$key = Join-Path $root 'order.json'
if((Test-Path -LiteralPath $listener) -or (Test-Path -LiteralPath $key))
{
   throw 'The listening set already exists. Choose a fresh folder.'
}
$reports = @(Get-ChildItem -LiteralPath $root -File -Filter 'take-*.json')
if($reports.Count -ne 3) { throw 'A listening set needs exactly three reports.' }
$takes = foreach($report in $reports)
{
   $file = [IO.Path]::ChangeExtension($report.FullName, '.flac')
   $take = Get-Content -LiteralPath $report.FullName -Raw | ConvertFrom-Json -NoEnumerate
   # Reject missing or non-scalar fields before PowerShell can apply collection comparisons.
   foreach($field in 'engineSHA256', 'cliSHA256', 'pcmSHA256', 'decodedSHA256', 'flacSHA256')
   {
      if($take.$field -isnot [string] -or $take.$field -cnotmatch '\A[0-9A-Fa-f]{64}\z')
      {
         throw "Invalid listening set digest for $field."
      }
   }
   foreach($field in 'integratedLUFS', 'truePeakDBTP', 'byteLength', 'frames', 'seconds', 'bitsPerSample', 'channels', 'sampleRate', 'content')
   {
      $value = $take.$field
      if($value -isnot [long] -and ($value -isnot [double] -or ![double]::IsFinite($value)))
      {
         throw "Invalid listening set measurement for $field."
      }
   }
   if($take.seed -isnot [string] -or $take.seed -notmatch '\A(0|[1-9][0-9]{0,19})\z' -or
      ![uint64]::TryParse($take.seed, [ref]$null) -or $take.byteLength -ne (Get-Item -LiteralPath $file).Length -or
      $take.sampleRate -notin 48000, 96000 -or $take.seconds -ne 3600 -or $take.frames -ne (3600 * $take.sampleRate) -or
      $take.bitsPerSample -ne 24 -or $take.channels -ne 2 -or $take.truePeakDBTP -gt -1 -or
      $take.pcmSHA256 -ne $take.decodedSHA256 -or $take.flacSHA256 -ne (Get-FileHash -LiteralPath $file).Hash)
   {
      throw 'Invalid listening set. Check seed, build, duration, format, meters, lossless decode and FLAC bytes.'
   }
   [pscustomobject]@{ Audio = $file; Report = $take }
}
$measurements = $takes.Report
$levels = $measurements.integratedLUFS | Measure-Object -Maximum -Minimum
# Meter readings are decimal LU. Binary arithmetic can put an exact 0.2 LU spread over the limit.
if(([decimal]$levels.Maximum - [decimal]$levels.Minimum) -gt 0.2D -or @($measurements.engineSHA256 | Sort-Object -Unique).Count -ne 1 -or
   @($measurements.sampleRate | Sort-Object -Unique).Count -ne 1 -or
   @($measurements.cliSHA256 | Sort-Object -Unique).Count -ne 1 -or
   @($measurements.content | Sort-Object -Unique).Count -ne 1 -or @($measurements.seed | Sort-Object -Unique).Count -ne 3 -or
   @($measurements.pcmSHA256 | Sort-Object -Unique).Count -ne 3)
{
   throw 'Use three distinct performances from the same build and source rate within 0.2 LU for the listening set.'
}
if(!$PSCmdlet.ShouldProcess($listener, 'Copy the recordings in a blind order')) { return }
$null = New-Item -ItemType Directory -Path $listener
$order = $takes | Get-SecureRandom -Shuffle
$map = foreach($i in 0..2)
{
   $label = 'ABC'[$i].ToString()
   $path = Join-Path $listener "$label.flac"
   [IO.File]::Copy($order[$i].Audio, $path, $false)
   $item = $order[$i].Report
   if((Get-FileHash -LiteralPath $path).Hash -ne $item.flacSHA256) { throw 'Listening set copy mismatch.' }
   [pscustomobject]@{ label = $label; seed = $item.seed; sha256 = $item.flacSHA256 }
}
$map | ConvertTo-Json | Set-Content -LiteralPath $key -Encoding utf8NoBOM
@'
# Listening sessions

Keep the visualizer off and use the same headphones and comfortable volume across sessions.
Try one uninterrupted hour per recording. Use comparable blocks of implementation and difficult reading or debugging.
Add a familiar mix at a matched level and a quiet block when possible. Leave the key sealed until the next morning.

| Session | Work completed | Rework | Distraction times and transitions | Repetition and bass comfort | Volume or track changes | Focus 1-5 | Replay tomorrow? |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A | | | | | | | |
| B | | | | | | | |
| C | | | | | | | |
| Familiar mix | | | | | | | |
| Quiet | | | | | | | |

Record what you chose the next morning before opening the key. Mark any session that needs another pass.

After the blind comparison, try similar coding tasks in the live player with DJ notes on and off.
Record when a note helped you follow the music or distracted you. Which setting would you keep?
'@ | Set-Content -LiteralPath (Join-Path $listener 'Sessions.md') -Encoding utf8NoBOM
Write-Output "Three level-matched performances in $listener"
