# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Analyze every repository script in an isolated command discovery environment.
.DESCRIPTION
Use only the selected analyzer, Pester and PowerShell built-in modules. Restore
the caller's module path and fail on any finding or incomplete invocation.
.EXAMPLE
pwsh -NoProfile -NonInteractive -File ./tools/Test-Script.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$settings = Join-Path $PSScriptRoot 'PSScriptAnalyzerSettings.psd1'
$original = $env:PSModulePath
try
{
   $modules = foreach($spec in @(
         @{ ModuleName = 'PSScriptAnalyzer'; RequiredVersion = '1.25.0' }
         @{ ModuleName = 'Pester'; RequiredVersion = '5.7.1' }
      ))
   {
      $module = Get-Module -ListAvailable -FullyQualifiedName $spec | Select-Object -First 1
      if(!$module) { throw "Missing required module $($spec.ModuleName) $($spec.RequiredVersion)." }
      (Get-Item -LiteralPath $module.ModuleBase).Parent.Parent.FullName
   }
   $env:PSModulePath = (@($modules) + @("$PSHOME/Modules") | Select-Object -Unique) -join [IO.Path]::PathSeparator
   Import-Module PSScriptAnalyzer -RequiredVersion 1.25.0
   $sources = @(Get-ChildItem -LiteralPath $PSScriptRoot, "$PSScriptRoot/../tests" -File -Recurse | Where-Object FullName -NotMatch '[/\\](bin|obj)[/\\]' | Where-Object Extension -In '.ps1', '.psm1', '.psd1')
   # Keep every loaded rule. Rules that inspect lazy command metadata get their own
   # invocations to avoid racing on the analyzer's shared command cache.
   $options = Import-PowerShellDataFile -LiteralPath $settings
   $isolated = @('PSUseCorrectCasing', 'PSShouldProcess', 'PSUseCmdletCorrectly', 'PSAvoidUsingPositionalParameters', 'PSAvoidUsingCmdletAliases')
   $available = (Get-ScriptAnalyzerRule).RuleName
   $passes = @($options.Clone())
   $passes[0].IncludeRules = [string[]]@($available | Where-Object { $_ -notin $isolated })
   foreach($name in $isolated)
   {
      if($name -notin $available) { throw "Missing analyzer rule $name." }
      $pass = $options.Clone()
      $pass.IncludeRules = [string[]]@($name)
      $passes += $pass
   }
   foreach($pass in $passes)
   {
      foreach($source in $sources)
      {
         $findings = @(Invoke-ScriptAnalyzer -Path $source.FullName -Settings $pass -ErrorAction Stop)
         if($findings.Count)
         {
            $findings | Format-Table ScriptName, Line, RuleName, Message | Out-String | Write-Output
            throw "PowerShell quality checks failed for $($source.Name)."
         }
      }
   }
   Write-Output "PowerShell analysis passed on $($sources.Count) files."
}
finally
{
   $env:PSModulePath = $original
}
