# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Set-StrictMode -Version Latest
   $ErrorActionPreference = 'Stop'
   $script:verifyStudy = Join-Path $PSScriptRoot '../tools/Test-BlueHour.ps1'
   $script:audio = Join-Path $TestDrive 'study.flac'
   $script:take = & (Join-Path $PSScriptRoot '../tools/Export-BlueHour.ps1') -Seed 22 -Seconds 8 -OutputPath $script:audio
}

Describe 'Blue Hour versioned reference' {
   It 'can reproduce the reference and its opening meter readings' {
      $proof = & $script:verifyStudy -Path $script:audio
      $proof.pcmSHA256 | Should -BeExactly $script:take.pcmSHA256
      $proof.windows.Count | Should -Be 1
      $proof.windows[0].truePeakDBTP | Should -BeLessThan -1
   }

   It 'rejects <reason> in a real encoded signal' -ForEach @(
      @{ reason = 'sample drift'; filter = 'adelay=1S:all=1,atrim=end_sample=384000,asetnsamples=n=4608:p=0'; expected = '*sample identity*' }
      @{ reason = 'master clipping'; filter = 'volume=12dB'; expected = '*peak ceiling*' }
      @{ reason = 'a truncated performance'; filter = 'atrim=end_sample=383999'; expected = '*frame count*' }
   ) {
      $broken = Join-Path $TestDrive "$reason.flac"
      & ffmpeg.exe -nostdin -v error -xerror -i $script:audio -af $filter -c:a flac -sample_fmt s32 -bits_per_raw_sample 24 $broken
      $LASTEXITCODE | Should -Be 0
      { & $script:verifyStudy -Path $broken } | Should -Throw $expected
   }

   It 'rejects a broken FLAC stream even if its header is intact' {
      $broken = Join-Path $TestDrive 'broken.flac'
      $bytes = [IO.File]::ReadAllBytes($script:audio)
      $bytes[$bytes.Length - 256] = $bytes[$bytes.Length - 256] -bxor 255
      [IO.File]::WriteAllBytes($broken, $bytes)
      { & $script:verifyStudy -Path $broken } | Should -Throw '*decode*'
   }
}
