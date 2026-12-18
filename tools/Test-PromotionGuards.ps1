# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Prove that the Windows package and test commands reject a broken shader and a failing Core test.
.DESCRIPTION
Exercise the committed source in a private local clone. Build the native Release targets first.
Keep the four command logs and Core results under out. No release tag or signing credentials are used.
.EXAMPLE
./tools/Test-PromotionGuards.ps1
#>
[CmdletBinding()]
param(
   [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if($env:AZURE_CLIENT_SECRET) { throw 'Keep signing credentials out of the rehearsal.' }
$module = (Get-Item -LiteralPath $SigningModule).FullName
$root = (Get-Item -LiteralPath "$PSScriptRoot/..").FullName
$revision = git -C $root rev-parse HEAD
$run = (New-Item -ItemType Directory -Path "$root/out/guards/$([guid]::NewGuid().ToString('N'))").FullName
$source = Join-Path $run 'source'
Write-Output "Checking $revision in $run"
Set-Content -LiteralPath "$run/revision.txt" -Value $revision

<#
.SYNOPSIS
Require a nonzero exit and the specific injected fault, or a successful clean control.
#>
function Invoke-GuardProbe
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string[]]$Command,
      [Parameter(Mandatory)] [string]$Log,
      [string]$Fault
   )

   $PSNativeCommandUseErrorActionPreference = $false
   pwsh -NoProfile -NonInteractive -File @Command *> $Log
   $code = $LASTEXITCODE
   if($Fault ? ($code -eq 0 -or !(Select-String -LiteralPath $Log -SimpleMatch $Fault -Quiet)) : ($code -ne 0))
   {
      Get-Content -LiteralPath $Log -Tail 18 | Out-Host
      throw "Unexpected result from $($Command[0]) (exit $code). See $Log."
   }
   Write-Output "$Log exit $code"
}



git clone --quiet --local --shared --no-checkout $root $source
git -C $source checkout --quiet --detach $revision
$native = (New-Item -ItemType Directory -Path "$source/out/windows-x64/Release").FullName
foreach($name in 'unda22_engine.dll', 'unda22_player.dll', 'unda22.exe')
{
   Copy-Item -LiteralPath "$root/out/windows-x64/Release/$name" -Destination $native
}

Push-Location $source
try
{
   $build = @('./tools/New-PackageStage.ps1', '-Tag', 'v1.0.0-alpha.1', '-SigningModule', $module)
   $shader = 'src/Unda22.Graphics/BlueHour.hlsl'
   Add-Content -LiteralPath $shader -Value "`n#error Unda22_invalid_shader"
   Invoke-GuardProbe -Command $build -Log "$run/shader.log" -Fault 'Unda22_invalid_shader'
   if(Get-ChildItem -LiteralPath 'out/packages' -Recurse -Filter stage.json) { throw 'A broken shader produced a stage.' }
   git restore -- $shader
   Invoke-GuardProbe -Command $build -Log "$run/build.log"
   if(!(Get-ChildItem -LiteralPath 'out/packages' -Recurse -Filter stage.json)) { throw 'Missing clean stage.' }

   $verify = @('./tools/Test-Desktop.ps1')
   $test = New-Item -ItemType File -Path 'tests/Unda22.Core.Tests/PromotionProbe.cs' -Value @'
namespace Unda22.Core.Tests;

public sealed class PromotionProbe
{
   [Fact]
   public void RejectCandidate() => Assert.Fail("Unda22 failing Core probe");
}
'@
   Invoke-GuardProbe -Command $verify -Log "$run/core.log" -Fault 'Unda22 failing Core probe'
   $results = @(Get-ChildItem -LiteralPath 'out/desktop-tests' -Recurse -Filter core.trx)
   if($results.Count -ne 1) { throw 'Expected a single Core report.' }
   Copy-Item -LiteralPath $results[0].FullName -Destination "$run/rejected.trx"
   [xml]$report = Get-Content -LiteralPath "$run/rejected.trx" -Raw
   $failed = @($report.TestRun.Results.UnitTestResult | Where-Object outcome -NE 'Passed')
   if($failed.Count -ne 1 -or $failed[0].outcome -cne 'Failed' -or
      $failed[0].testName -cne 'Unda22.Core.Tests.PromotionProbe.RejectCandidate')
   {
      throw 'Only the deliberate Core assertion should fail.'
   }
   Remove-Item -LiteralPath $test.FullName
   if(git status --porcelain) { throw 'The control requires clean sources.' }
   Invoke-GuardProbe -Command $verify -Log "$run/verify.log"
   foreach($suite in 'core', 'warp')
   {
      $clean = @(Get-ChildItem -LiteralPath 'out/desktop-tests' -Recurse -Filter "$suite.trx" |
            Where-Object DirectoryName -NE $results[0].DirectoryName)
      if($clean.Count -ne 1) { throw "Missing or duplicate clean $suite report." }
      Copy-Item -LiteralPath $clean[0].FullName -Destination "$run/$suite.trx"
   }
}
finally
{
   Pop-Location
}

# Delete only the private clone on success. Preserve failed fixtures for diagnosis.
$target = Get-Item -LiteralPath $source -Force
if($target.Parent.FullName -cne $run -or $target.Name -cne 'source' -or $target.LinkType)
{
   throw 'Unexpected clone path.'
}
Remove-Item -LiteralPath $target.FullName -Recurse -Force
Write-Output "Both faults blocked the release steps and both clean controls passed at $revision."
