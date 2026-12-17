# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Render a private Blue Hour study and verify its decoded 24-bit samples.
.DESCRIPTION
Use the local Release build and FFmpeg tools. Stage beside the destination so
the final move stays on one volume. Refuse to overwrite either existing file.
.EXAMPLE
./tools/Export-BlueHour.ps1 -Seed 22 -Seconds 1800 -OutputPath ./out/Blue-Hour.flac
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)][uint64]$Seed,
   [Parameter(Mandatory)][ValidateRange(1, 86400)][int]$Seconds,
   [Parameter(Mandatory)][string]$OutputPath,
   [string]$Player = (Join-Path $PSScriptRoot '../out/windows-x64/Release/unda22.exe'),
   [ValidateSet(48000, 96000)][int]$SourceHz = 48000
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$folder = [IO.Path]::GetDirectoryName($dest)
$manifest = [IO.Path]::ChangeExtension($dest, '.json')
if([IO.Path]::GetExtension($dest) -ne '.flac' -or ![IO.Directory]::Exists($folder))
{
   throw 'Choose a .flac path inside an existing directory.'
}
if((Test-Path -LiteralPath $dest) -or (Test-Path -LiteralPath $manifest))
{
   throw 'The requested FLAC or JSON path already exists.'
}
$program = (Get-Item -LiteralPath $Player).FullName
$library = Join-Path (Split-Path -Parent $program) 'unda22_engine.dll'
$encoder = (Get-Command ffmpeg.exe -CommandType Application | Select-Object -First 1).Source
$probe = (Get-Command ffprobe.exe -CommandType Application | Select-Object -First 1).Source
# The smoke probe always checks the default 48 kHz ABI. The PCM command selects the study rate.
$info = & $program --smoke | ConvertFrom-Json
if(!$info.passed -or $info.channels -ne 2 -or $info.sampleRate -ne 48000)
{
   throw 'The local render engine failed its audio contract.'
}
$frames = [long]$Seconds * $SourceHz
$bytes = $frames * 6
$drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($dest))
if($drive.AvailableFreeSpace -lt (2 * $bytes + 64MB))
{
   throw 'Insufficient free space for the PCM and FLAC verification files.'
}

$work = Join-Path $folder ('.unda22-' + [guid]::NewGuid().ToString('N'))
$raw = Join-Path $work 'source.pcm'
$audio = Join-Path $work 'study.flac'
$report = Join-Path $work 'meter.log'
$json = Join-Path $work 'study.json'
$placed = $false
$complete = $false
$null = New-Item -ItemType Directory -Path $work
try
{
   # PowerShell 7.4+ preserves native bytes when redirecting standard output.
   & $program --pcm $Seed $Seconds $SourceHz > $raw
   if((Get-Item -LiteralPath $raw).Length -ne $bytes)
   {
      throw 'The renderer did not write the exact requested number of stereo frames.'
   }
   $sourceHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $raw).Hash
   & $encoder -nostdin -v error -xerror -f s24le -ar $SourceHz -ac 2 -i $raw -c:a flac -sample_fmt s32 -bits_per_raw_sample 24 -metadata 'title=Blue Hour' -metadata 'artist=Unda22' $audio
   $stream = (& $probe -v error -select_streams a:0 -show_entries 'stream=sample_rate,channels,duration_ts,bits_per_raw_sample' -of json $audio | ConvertFrom-Json).streams[0]
   if($stream.duration_ts -ne $frames -or $stream.bits_per_raw_sample -ne '24' -or $stream.sample_rate -ne [string]$SourceHz -or $stream.channels -ne 2)
   {
      throw 'Encoded sample count or audio format differs from the engine.'
   }
   $decoded = & $encoder -nostdin -v error -xerror -i $audio -c:a pcm_s24le -f hash -hash SHA256 -
   if($decoded -ne "SHA256=$sourceHash")
   {
      throw 'The decoded FLAC differs from the quantized source.'
   }
   & $encoder -nostdin -hide_banner -nostats -xerror -i $audio -af ebur128=peak=true -f null - 2> $report
   $summary = (Get-Content -LiteralPath $report -Tail 24) -join [Environment]::NewLine
   if($summary -notmatch '(?s)Integrated loudness:\s+I:\s+(-?[\d.]+) LUFS.*?LRA:\s+([\d.]+) LU.*?True peak:\s+Peak:\s+(-?[\d.]+) dBFS')
   {
      throw 'Missing EBU R128 measurements. Check the FFmpeg build.'
   }
   $measurements = $Matches
   $version = & $encoder -version
   $probeVersion = & $probe -version
   $result = [ordered]@{
      title           = 'Blue Hour'
      seed            = $Seed.ToString([Globalization.CultureInfo]::InvariantCulture)
      seconds         = $Seconds
      abi             = $info.abi
      engine          = $info.engine
      content         = $info.content
      engineSHA256    = (Get-FileHash -LiteralPath $library).Hash
      cliSHA256       = (Get-FileHash -LiteralPath $program).Hash
      sampleRate      = $SourceHz
      channels        = $info.channels
      bitsPerSample   = 24
      frames          = $frames
      integratedLUFS  = [double]$measurements[1]
      loudnessRangeLU = [double]$measurements[2]
      truePeakDBTP    = [double]$measurements[3]
      pcmSHA256       = $sourceHash
      decodedSHA256   = ($decoded -split '=')[1].ToUpperInvariant()
      flacSHA256      = (Get-FileHash -LiteralPath $audio).Hash
      byteLength      = (Get-Item -LiteralPath $audio).Length
      encoder         = $version[0]
      probe           = $probeVersion[0]
      ffmpegSHA256    = (Get-FileHash -LiteralPath $encoder).Hash
      ffprobeSHA256   = (Get-FileHash -LiteralPath $probe).Hash
   }
   $result | ConvertTo-Json | Set-Content -LiteralPath $json -Encoding utf8NoBOM
   [IO.File]::Move($json, $manifest)
   $placed = $true
   [IO.File]::Move($audio, $dest)
   $complete = $true
   [pscustomobject]$result
}
finally
{
   if($placed -and !$complete)
   {
      [IO.File]::Delete($manifest)
   }
   foreach($item in $raw, $audio, $report, $json)
   {
      [IO.File]::Delete($item)
   }
   [IO.Directory]::Delete($work)
}
