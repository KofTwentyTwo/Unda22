# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Describe 'Protected Windows release' {
   BeforeAll {
      $script:tools = (Get-Item -LiteralPath "$PSScriptRoot/../tools").FullName
   }

   It 'keeps the desktop DXGI tests on interactive hosts and shader tests in session zero' {
      Import-Module "$tools/Delivery.psm1" -Force
      Get-UndaTestFilter -SessionId 0 | Should -BeExactly 'Category!=Hardware&Category!=Desktop'
      Get-UndaTestFilter -SessionId 1 | Should -BeExactly 'Category!=Hardware'
   }

   It 'uses the same pinned builder for release execution and provenance' {
      $caller = Get-Content -LiteralPath "$PSScriptRoot/../.gitea/workflows/release.yaml" -Raw
      $caller | Should -Match "(?m)^    tags: \['v\*'\]$"
      $caller | Should -Not -Match 'pull_request|workflow_dispatch|schedule:'
      $pin = [regex]::Match($caller, 'release-windows\.yaml@([a-f0-9]{40})').Groups[1].Value
      $pin | Should -Not -BeNullOrEmpty
      Get-Content -LiteralPath "$tools/Invoke-Release.ps1" -Raw | Should -Match $pin
   }

   It 'binds each mandatory signing parameter and pins the actual client bytes' {
      $source = Get-Content -LiteralPath "$tools/Invoke-HostedPackage.ps1" -Raw
      $source | Should -Match (Get-FileHash -LiteralPath "$tools/Request-Signature.ps1").Hash
      $ast = [scriptblock]::Create($source).Ast
      $arguments = $ast.Find({ param($node)
            $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$arguments'
         }, $true)
      $map = $arguments.Find({ param($node) $node -is [Management.Automation.Language.HashtableAst] }, $true)
      $names = @($map.KeyValuePairs | ForEach-Object { $_.Item1.Value })
      $broker = Get-Command -Name "$tools/Invoke-SignatureBroker.ps1"
      $required = @($broker.ParameterSets[0].Parameters | Where-Object IsMandatory | ForEach-Object Name)
      Compare-Object -ReferenceObject $required -DifferenceObject $names | Should -BeNullOrEmpty
   }

   It 'rejects mutated application bytes before launching a signing process' {
      $file = Join-Path $TestDrive 'Unda22 Dev.exe'
      Set-Content -LiteralPath $file -Value 'changed'
      @(@{ owned = $true; path = $file; sha256 = '0' * 64 }) | ConvertTo-Json | Set-Content -LiteralPath "$TestDrive/preserved.json"
      $original = $env:UNDA_PIPE
      $env:UNDA_PIPE = 'unda22-' + [guid]::NewGuid().ToString('N')
      $cancel = [Threading.CancellationTokenSource]::new(10000)
      $server = [PowerShell]::Create()
      try
      {
         $parameters = @{
            Name = $env:UNDA_PIPE; Run = $TestDrive; Product = @{}; SigningKey = [securestring]::new()
            SignTool = 'missing.exe'; Client = 'missing.dll'; Metadata = 'missing.json'; Cancellation = $cancel.Token
         }
         $null = $server.AddCommand("$tools/Invoke-SignatureBroker.ps1").AddParameters($parameters)
         $operation = $server.BeginInvoke()
         { & "$tools/Request-Signature.ps1" -FilePath $file } | Should -Throw
         { $server.EndInvoke($operation) } | Should -Throw '*Application bytes changed*'
      }
      finally
      {
         $cancel.Cancel()
         $server.Dispose()
         $cancel.Dispose()
         $env:UNDA_PIPE = $original
      }
   }
}
