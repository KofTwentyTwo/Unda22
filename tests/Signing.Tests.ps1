# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
}

Describe 'Signing catalog scope' {
   BeforeEach {
      $script:run = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      $null = New-Item -ItemType Directory -Path "$script:run/app"
      $names = 'Unda22.exe', 'Unda22.dll', 'Unda22.Core.dll', 'Unda22.Graphics.dll', 'unda22_player.dll', 'unda22_engine.dll', 'Runtime.dll'
      $script:entries = foreach($name in $names)
      {
         $path = Join-Path $script:run "app/$name"
         Set-Content -LiteralPath $path -Value 'test'
         @{
            path         = [IO.Path]::GetFullPath($path)
            relativePath = "app/$name"
            owned        = $name -ne 'Runtime.dll'
            sha256       = (Get-FileHash -LiteralPath $path).Hash
         }
      }
   }

   It 'requires all six owned binaries and preserves the entire third-party set' {
      $script:entries | ConvertTo-Json | Set-Content -LiteralPath "$script:run/preserved.json"
      { Assert-UndaCatalog $script:run } | Should -Not -Throw
   }

   It 'requires an exact digest before allowing an unsigned dependency to be signed' {
      $item = $script:entries[-1]
      $item.owned = $true
      $item.relativePath = 'app/Velopack.dll'
      $path = Join-Path $script:run $item.relativePath
      Move-Item -LiteralPath $item.path -Destination $path
      $item.path = $path
      $script:entries | ConvertTo-Json | Set-Content -LiteralPath "$script:run/preserved.json"
      { Assert-UndaCatalog $script:run -BeforeSigning } | Should -Throw '*reviewed dependency*'
      Mock Get-UndaSigningDependencyMap -ModuleName Delivery { @{ 'app/Velopack.dll' = (Get-FileHash $path).Hash } }
      { Assert-UndaCatalog $script:run -BeforeSigning } | Should -Not -Throw
      $item.owned = $false
      $script:entries | ConvertTo-Json | Set-Content -LiteralPath "$script:run/preserved.json"
      { Assert-UndaCatalog $script:run -BeforeSigning } | Should -Throw '*catalog*'
   }

   It 'detects a replacement owned file before signing' {
      $script:entries | ConvertTo-Json | Set-Content -LiteralPath "$script:run/preserved.json"
      Assert-UndaCatalog -Run $script:run -BeforeSigning
      Set-Content -LiteralPath $script:entries[1].path -Value 'swapped'
      { Assert-UndaCatalog -Run $script:run -BeforeSigning } | Should -Throw '*catalog*'
   }

   It 'rejects <Fault>' -ForEach @(
      @{ Fault = 'skipped owned DLL'; Modify = { $script:entries[1].owned = $false } }
      @{ Fault = 'signing a dependency'; Modify = { $script:entries[-1].owned = $true } }
      @{ Fault = 'path outside the run'; Modify = { $script:entries[1].path = Join-Path $script:run 'other.dll' } }
      @{ Fault = 'relative alias'; Modify = { $script:entries[0].relativePath = 'app/../app/Unda22.exe' } }
      @{ Fault = 'tampered dependency'; Modify = { Set-Content -LiteralPath "$script:run/app/Runtime.dll" -Value 'changed' } }
      @{ Fault = 'duplicate catalog entry'; Modify = { $script:entries[0] = $script:entries[1] } }
      @{ Fault = 'new unmanaged binary'; Modify = { Set-Content -LiteralPath "$script:run/app/new.exe" -Value 'changed' } }
      @{
         Fault  = 'incomplete source and manifest'
         Modify = {
            Remove-Item -LiteralPath $script:entries[2].path
            $script:entries = $script:entries[0, 1, 3, 4, 5, 6]
         }
      }
   ) {
      & $Modify
      $script:entries | ConvertTo-Json | Set-Content -LiteralPath "$script:run/preserved.json"
      { Assert-UndaCatalog $script:run } | Should -Throw '*catalog*' -ExceptionType ([System.Management.Automation.RuntimeException])
   }
}


Describe 'Windows Store signature coverage' -Skip:(!$IsWindows) {
   It 'checks embedded signatures even on PE files without a DLL or EXE suffix' {
      $folder = New-Item -ItemType Directory -Path "$TestDrive/payload"
      Set-Content -LiteralPath "$folder/notice.txt" -Value 'license'
      Set-Content -LiteralPath "$folder/resource.mui" -Value 'MZ'
      $tool = Join-Path $TestDrive 'check.cmd'
      Set-Content -LiteralPath $tool -Value @(
         '@echo off'
         'if not "%1 %2 %3"=="verify /pa /all" exit /b 1'
         'if not "%~nx4"=="resource.mui" exit /b 1'
         'if not "%5"=="" exit /b 1'
         'exit /b 0'
      )
      { Assert-UndaPayloadSignature $folder $tool } | Should -Not -Throw
      Set-Content -LiteralPath $tool -Value '@exit /b 1'
      { Assert-UndaPayloadSignature $folder $tool } | Should -Throw '*signature verification failed*'
   }
}
