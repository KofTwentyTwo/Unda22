# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Check a release or short render against the reviewed Blue Hour performance.
.DESCRIPTION
Decode the actual file independently of any manifest. Compare precisely timed
24-bit samples and allow small differences in meter rounding. On a new run,
keep the render and its evidence directory even when a regression is detected.
.EXAMPLE
./tools/Test-BlueHour.ps1 -Full
.EXAMPLE
./tools/Test-BlueHour.ps1 -Path ./out/study.flac
#>
[CmdletBinding(DefaultParameterSetName = 'Render')]
param(
   [Parameter(ParameterSetName = 'Existing')] [string]$Path,
   [Parameter(ParameterSetName = 'Render')] [string]$Player,
   [switch]$Full
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$reference = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../tests/references/blue-hour-v2.json') -Raw | ConvertFrom-Json
$duration = if($Full) { 1800 } else { 8 }
$expected = if($Full) { $reference.full } else { $reference.short }
$run = $null
$proof = [ordered]@{
   content        = $reference.content
   actualContent  = $null
   seed           = $reference.seed
   path           = $null
   expectedSHA256 = $expected
   pcmSHA256      = $null
   windows        = @()
   status         = 'incomplete'
   stage          = 'render'
   failure        = $null
}
try
{
   if(!$Path)
   {
      $folder = Join-Path $PSScriptRoot "../out/regression/$([guid]::NewGuid().ToString('N'))"
      $run = (New-Item -ItemType Directory -Path $folder).FullName
      $Path = Join-Path $run 'Blue-Hour.flac'
      Write-Information "Audio evidence $run" -InformationAction Continue
      $proof.path = $Path
      $options = @{}
      if($Player) { $options.Player = $Player }
      $take = & (Join-Path $PSScriptRoot 'Export-BlueHour.ps1') -OutputPath $Path -Seed $reference.seed -Seconds $duration @options
      $proof.stage = 'content'
      $proof.actualContent = $take.content
      if($take.content -ne $reference.content)
      {
         throw 'The content version needs a new listening decision.'
      }
   }
   $proof.stage = 'format'
   $file = (Get-Item -LiteralPath $Path).FullName
   $proof.path = $file
   $probe = & ffprobe.exe -v error -show_entries 'stream=codec_name,sample_rate,channels,duration_ts,bits_per_raw_sample' -of json $file | ConvertFrom-Json
   if($probe.streams.Count -ne 1)
   {
      throw 'Expected a single stereo stream.'
   }
   $stream = $probe.streams[0]
   if($stream.codec_name -ne 'flac' -or $stream.sample_rate -ne '48000' -or $stream.channels -ne 2 -or $stream.bits_per_raw_sample -ne '24' -or $stream.duration_ts -ne $duration * 48000)
   {
      throw 'Wrong audio format or frame count.'
   }
   $proof.stage = 'decode'
   try
   {
      $hash = & ffmpeg.exe -nostdin -v error -xerror -err_detect crccheck+explode -i $file -c:a pcm_s24le -f hash -hash SHA256 - 2>$null
   }
   catch
   {
      throw 'Could not decode the full FLAC stream.'
   }
   $proof.pcmSHA256 = ($hash -split '=')[1].ToUpperInvariant()
   foreach($window in $reference.windows)
   {
      if($window.start + $window.seconds -gt $duration)
      {
         continue
      }
      $proof.stage = $window.name
      $reading = [ordered]@{
         name           = $window.name
         start          = $window.start
         seconds        = $window.seconds
         expectedLUFS   = $window.lufs
         expectedDBTP   = $window.dbtp
         integratedLUFS = $null
         truePeakDBTP   = $null
      }
      $proof.windows += $reading
      $summary = (& ffmpeg.exe -nostdin -hide_banner -nostats -xerror -ss $window.start -t $window.seconds -i $file -af ebur128=peak=true -f null - 2>&1 | Select-Object -Last 18) -join [Environment]::NewLine
      if($summary -notmatch '(?s)Integrated loudness:\s+I:\s+(-?[\d.]+) LUFS.*?True peak:\s+Peak:\s+(-?[\d.]+) dBFS')
      {
         throw "Missing or silent meter window $($window.name)."
      }
      $loudness = [double]$Matches[1]
      $peak = [double]$Matches[2]
      $reading.integratedLUFS = $loudness
      $reading.truePeakDBTP = $peak
      if($peak -gt $reference.ceilingDBTP)
      {
         throw "Exceeded true peak ceiling in $($window.name)."
      }
      if([Math]::Abs($peak - $window.dbtp) -gt $reference.peakToleranceDB -or [Math]::Abs($loudness - $window.lufs) -gt $reference.loudnessToleranceLU)
      {
         throw "Unexpected meter readings in $($window.name)."
      }
   }
   $proof.stage = 'identity'
   if($expected -ne $proof.pcmSHA256)
   {
      throw 'Blue Hour sample identity changed. Review timing and listen before changing the fixture.'
   }
   $proof.stage = 'complete'
   $proof.status = 'passed'
}
catch
{
   $proof.status = 'failed'
   $proof.failure = $_.Exception.Message
   throw
}
finally
{
   if($run)
   {
      $proof | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'measurements.json') -Encoding utf8NoBOM
   }
}
[pscustomobject]$proof
