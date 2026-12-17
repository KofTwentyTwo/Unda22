# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   $script:makeStudy = Join-Path $PSScriptRoot '../tools/New-ListeningSet.ps1'
}

Describe 'Blind listening packet' {
   BeforeEach {
      $script:folder = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $null = New-Item -ItemType Directory -Path $script:folder
      foreach($i in 1..3)
      {
         $file = Join-Path $script:folder "take-$i.flac"
         Set-Content -LiteralPath $file -Value "fixture $i"
         $hash = (Get-FileHash -LiteralPath $file).Hash
         @{
            frames         = 172800000
            sampleRate     = 48000
            channels       = 2
            seconds        = 3600
            bitsPerSample  = 24
            content        = 2
            byteLength     = (Get-Item -LiteralPath $file).Length
            engineSHA256   = 'A' * 64
            cliSHA256      = 'B' * 64
            seed           = "$i"
            integratedLUFS = -15.1
            truePeakDBTP   = -4
            pcmSHA256      = $hash
            decodedSHA256  = $hash
            flacSHA256     = $hash
         } | ConvertTo-Json | Set-Content -LiteralPath "$script:folder/take-$i.json"
      }
   }

   It 'exports three neutral names and keeps identities outside the packet' {
      & $script:makeStudy -Directory $script:folder
      (Get-ChildItem -LiteralPath "$script:folder/listen" -File).Name | Sort-Object | Should -Be @('A.flac', 'B.flac', 'C.flac', 'Sessions.md')
      $key = Get-Content -LiteralPath "$script:folder/order.json" -Raw | ConvertFrom-Json
      ($key.seed | Sort-Object -Unique).Count | Should -Be 3
      { & $script:makeStudy -Directory $script:folder } | Should -Throw '*already exists*'
   }

   It 'rejects identical invalid source and decoded digests' {
      $path = Join-Path $script:folder 'take-2.json'
      $item = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
      $item.pcmSHA256 = $item.decodedSHA256 = 'broken'
      $item | ConvertTo-Json | Set-Content -LiteralPath $path
      { & $script:makeStudy -Directory $script:folder } | Should -Throw '*listening set*'
      Test-Path -LiteralPath "$script:folder/listen" | Should -BeFalse
   }

   It 'accepts the seed bounds and exactly 0.2 LU of variation' {
      $seeds = '0', '9223372036854775808', '18446744073709551615'
      foreach($i in 1..3)
      {
         $path = Join-Path $script:folder "take-$i.json"
         $item = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
         $item.integratedLUFS = @(-16.1, -16, -15.9)[$i - 1]
         $item.seed = $seeds[$i - 1]
         $item | ConvertTo-Json | Set-Content -LiteralPath $path
      }
      & $script:makeStudy -Directory $script:folder
      $key = Get-Content -LiteralPath "$script:folder/order.json" -Raw | ConvertFrom-Json
      $key.seed | Sort-Object | Should -Be ($seeds | Sort-Object)
   }

   It 'rejects <Property> with invalid value [<Value>]' -ForEach @(
      @{ Property = 'seed'; Value = '1' }
      @{ Property = 'integratedLUFS'; Value = -15.7 }
      @{ Property = 'truePeakDBTP'; Value = 0 }
      @{ Property = 'seconds'; Value = 3599 }
      @{ Property = 'frames'; Value = 172799999 }
      @{ Property = 'engineSHA256'; Value = 'C' * 64 }
      @{ Property = 'cliSHA256'; Value = 'D' * 64 }
      @{ Property = 'byteLength'; Value = 1 }
      @{ Property = 'seed'; Value = '01' }
      @{ Property = 'seed'; Value = '18446744073709551616' }
      @{ Property = 'seed'; Value = 'abc' }
      @{ Property = 'truePeakDBTP'; Value = $null }
      @{ Property = 'integratedLUFS'; Value = $null }
      @{ Property = 'frames'; Value = @() }
      @{ Property = 'flacSHA256'; Value = @() }
      @{ Property = 'decodedSHA256'; Value = 'different' }
      @{ Property = 'flacSHA256'; Value = 'different' }
   ) {
      $path = Join-Path $script:folder 'take-2.json'
      $item = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
      $item.$Property = $Value
      $item | ConvertTo-Json | Set-Content -LiteralPath $path
      { & $script:makeStudy -Directory $script:folder } | Should -Throw '*listening set*'
      Test-Path -LiteralPath "$script:folder/listen" | Should -BeFalse
   }
}
