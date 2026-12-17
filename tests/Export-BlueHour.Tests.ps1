# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Set-StrictMode -Version Latest
   $ErrorActionPreference = 'Stop'
   $script:exportBlueHour = Join-Path $PSScriptRoot '../tools/Export-BlueHour.ps1'
}

Describe 'Blue Hour lossless study' {
   It 'checks the quantized samples and preserves an existing take' {
      $file = Join-Path $TestDrive 'test take.flac'
      $take = & $script:exportBlueHour -Seed 22 -Seconds 2 -OutputPath $file
      $take.frames | Should -Be 96000
      $take.bitsPerSample | Should -Be 24
      $take.channels | Should -Be 2
      $take.sampleRate | Should -Be 48000
      $take.pcmSHA256 | Should -BeExactly '64F02605A2096CA1D77D24D5CF3AD0F3C92BB85E3BE4E5FC01A1BD8402BBA52D'
      $take.pcmSHA256 | Should -BeExactly $take.decodedSHA256
      $take.truePeakDBTP | Should -BeLessThan -1
      $copy = Get-Content -LiteralPath (Join-Path $TestDrive 'test take.json') -Raw | ConvertFrom-Json
      $copy.seed | Should -BeExactly '22'
      $copy.flacSHA256 | Should -BeExactly (Get-FileHash -LiteralPath $file).Hash
      { & $script:exportBlueHour -Seed 23 -Seconds 1 -OutputPath $file } | Should -Throw '*already exists*'
      (Get-FileHash -LiteralPath $file).Hash | Should -BeExactly $take.flacSHA256
   }

   # Both two-second hashes come from the player DLL rendered independently in 997-frame blocks.
   It 'reproduces the native 96 kHz player samples in a lossless export' {
      $file = Join-Path $TestDrive 'player.flac'
      $take = & $script:exportBlueHour -Seed 22 -Seconds 2 -SourceHz 96000 -OutputPath $file
      $take.frames | Should -Be 192000
      $take.sampleRate | Should -Be 96000
      $take.decodedSHA256 | Should -BeExactly '8B045D6B41FD3377F315F52BBC95729607B578FCB089A4FE048778183CE7C996'
      $take.pcmSHA256 | Should -BeExactly $take.decodedSHA256
   }

   It 'rejects unsupported device mix rates as engine rates' {
      { & $script:exportBlueHour -Seed 22 -Seconds 1 -SourceHz 44100 -OutputPath (Join-Path $TestDrive 'mix.flac') } | Should -Throw
   }

   It 'rejects a missing directory, invalid format or empty duration before rendering' {
      { & $script:exportBlueHour -Seed 22 -Seconds 1 -OutputPath (Join-Path $TestDrive 'missing/take.flac') } | Should -Throw '*existing directory*'
      { & $script:exportBlueHour -Seed 22 -Seconds 1 -OutputPath (Join-Path $TestDrive 'take.wav') } | Should -Throw '*flac*'
      { & $script:exportBlueHour -Seed 22 -Seconds 0 -OutputPath (Join-Path $TestDrive 'take.flac') } | Should -Throw
   }

   It 'preserves an existing manifest even if the FLAC is absent' {
      $meta = Join-Path $TestDrive 'old.json'
      Set-Content -LiteralPath $meta -Value 'original' -NoNewline
      { & $script:exportBlueHour -Seed 22 -Seconds 1 -OutputPath (Join-Path $TestDrive 'old.flac') } | Should -Throw '*already exists*'
      Get-Content -LiteralPath $meta -Raw | Should -BeExactly 'original'
   }

   It 'fails cleanly when the PCM destination stops accepting bytes' {
      $child = [Diagnostics.Process]::new()
      try
      {
         $child.StartInfo.FileName = (Resolve-Path (Join-Path $PSScriptRoot '../out/windows-x64/Release/unda22.exe')).Path
         $child.StartInfo.Arguments = '--pcm 22 15'
         $child.StartInfo.UseShellExecute = $false
         $child.StartInfo.CreateNoWindow = $true
         $child.StartInfo.RedirectStandardOutput = $true
         $child.Start() | Should -BeTrue
         $child.StandardOutput.BaseStream.ReadByte() | Should -BeGreaterThan -1
         $child.StandardOutput.Close()
         $child.WaitForExit(5000) | Should -BeTrue
         $child.ExitCode | Should -Be 1
      }
      finally
      {
         $child.Dispose()
      }
   }

   It 'cancels an in-flight pipeline without leaving temporary or final files' {
      $file = Join-Path $TestDrive 'cancel.flac'
      $pipeline = [PowerShell]::Create()
      try
      {
         $null = $pipeline.AddCommand($script:exportBlueHour).AddParameter('Seed', 22).AddParameter('Seconds', 1800).AddParameter('OutputPath', $file)
         $task = $pipeline.BeginInvoke()
         $limit = [DateTime]::UtcNow.AddSeconds(10)
         do
         {
            Start-Sleep -Milliseconds 50
            $working = @(Get-ChildItem -LiteralPath $TestDrive -Force -Filter '.unda22-*')
         }
         until($working.Count -gt 0 -or $task.IsCompleted -or [DateTime]::UtcNow -ge $limit)
         $working.Count | Should -Be 1
         $pipeline.Stop()
      }
      finally
      {
         $pipeline.Dispose()
      }
      $file | Should -Not -Exist
      (Join-Path $TestDrive 'cancel.json') | Should -Not -Exist
      @(Get-ChildItem -LiteralPath $TestDrive -Force -Filter '.unda22-*').Count | Should -Be 0
   }
}
