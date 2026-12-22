# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Set-StrictMode -Version Latest
   $ErrorActionPreference = 'Stop'
   $script:verifyStudy = Join-Path $PSScriptRoot '../tools/Test-BlueHour.ps1'
   $script:audio = (& $script:verifyStudy).path
   $script:take = Get-Content -LiteralPath ([IO.Path]::ChangeExtension($script:audio, '.json')) -Raw | ConvertFrom-Json
}

Describe 'Blue Hour versioned reference' {
   It 'can reproduce the reference and its opening meter readings' {
      $proof = & $script:verifyStudy -Path $script:audio
      $proof.pcmSHA256 | Should -BeExactly $script:take.pcmSHA256
      $proof.windows.Count | Should -Be 1
      $proof.windows[0].truePeakDBTP | Should -BeLessThan -1
   }

   It 'does not accept a previous render in place of a requested staged engine' {
      { & $script:verifyStudy -Path $script:audio -Player 'unused.exe' } | Should -Throw -ExceptionType ([Management.Automation.ParameterBindingException])
   }

   It 'checks an existing study without writing evidence beside it' {
      $file = Join-Path $TestDrive 'private.flac'
      Copy-Item -LiteralPath $script:audio -Destination $file
      $report = Join-Path $TestDrive 'measurements.json'
      Set-Content -LiteralPath $report -Value 'previous review' -NoNewline
      $null = & $script:verifyStudy -Path $file
      Get-Content -LiteralPath $report -Raw | Should -BeExactly 'previous review'
      (Get-FileHash -LiteralPath $file).Hash | Should -BeExactly $script:take.flacSHA256
      (Join-Path $TestDrive 'private.json') | Should -Not -Exist
   }

   It 'keeps the rendered opening and the measurements from the same run' {
      $run = Split-Path -Parent $script:audio
      $saved = Get-Content -LiteralPath "$run/measurements.json" -Raw | ConvertFrom-Json
      $saved.status | Should -BeExactly 'passed'
      $saved.pcmSHA256 | Should -BeExactly $script:take.decodedSHA256
      $saved.expectedSHA256 | Should -BeExactly $script:take.pcmSHA256
      $saved.windows.Count | Should -Be 1
      $saved.windows[0].name | Should -BeExactly 'opening'
      $saved.windows[0].integratedLUFS | Should -Be $script:take.integratedLUFS
      $script:take.encoder | Should -Match '^ffmpeg version '
      $script:take.probe | Should -Match '^ffprobe version '
      (Get-FileHash -LiteralPath $script:audio).Hash | Should -BeExactly $script:take.flacSHA256
   }

   It 'retains the render and diagnostics after a <fault> failure' -ForEach @(
      @{ fault = 'meter'; stage = 'opening'; expected = '*meter readings*' }
      @{ fault = 'sample'; stage = 'identity'; expected = '*sample identity*' }
      @{ fault = 'content'; stage = 'content'; expected = '*content version*' }
   ) {
      # Exercise both real scripts with an isolated, intentionally wrong baseline.
      $root = Join-Path $TestDrive $fault
      $bin = Join-Path $root 'out/windows-x64/Release'
      $null = New-Item -ItemType Directory -Path "$root/tools", "$root/tests/references", $bin
      Copy-Item -LiteralPath $script:verifyStudy, "$PSScriptRoot/../tools/Export-BlueHour.ps1" -Destination "$root/tools"
      foreach($name in 'unda22.exe', 'unda22_engine.dll')
      {
         Copy-Item -LiteralPath "$PSScriptRoot/../out/windows-x64/Release/$name" -Destination $bin
      }
      $reference = Get-Content -LiteralPath "$PSScriptRoot/references/blue-hour-v3.json" -Raw | ConvertFrom-Json
      switch($fault)
      {
         'meter' { $reference.windows[0].lufs -= 2 }
         'sample' { $reference.short = '0' * 64 }
         'content' { $reference.content++ }
      }
      $reference | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$root/tests/references/blue-hour-v3.json"
      { & "$root/tools/Test-BlueHour.ps1" } | Should -Throw $expected
      $run = (Get-ChildItem -LiteralPath "$root/out/regression" -Directory).FullName
      $saved = Get-Content -LiteralPath "$run/measurements.json" -Raw | ConvertFrom-Json
      $saved.status | Should -BeExactly 'failed'
      $saved.stage | Should -BeExactly $stage
      $saved.failure | Should -BeLike $expected
      $saved.seed | Should -BeExactly '22'
      $saved.expectedSHA256 | Should -BeExactly $reference.short
      $saved.content | Should -Be $reference.content
      $saved.actualContent | Should -Be $script:take.content
      $take = Get-Content -LiteralPath "$run/Blue-Hour.json" -Raw | ConvertFrom-Json
      (Get-FileHash -LiteralPath "$run/Blue-Hour.flac").Hash | Should -BeExactly $take.flacSHA256
      $take.content | Should -Be $script:take.content
      $take.ffmpegSHA256 | Should -BeExactly $script:take.ffmpegSHA256
      if($fault -eq 'meter')
      {
         $saved.windows[0].start | Should -Be 0
         $saved.windows[0].seconds | Should -Be 8
         $saved.windows[0].integratedLUFS | Should -Be $take.integratedLUFS
         $saved.windows[0].expectedLUFS | Should -Be $reference.windows[0].lufs
      }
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
