# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Require complete CodeQL reports and block high or critical findings.
.DESCRIPTION
Read the native and managed reports produced by the pinned security-extended
suites. Compare file identities using the extractor's own baseline.
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string]$Directory)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

<#
.SYNOPSIS
Collect the exact file identities from one kind of extractor notification.
#>
function Get-ExtractionSet
{
   [CmdletBinding()]
   [OutputType([Collections.Generic.HashSet[string]])]
   param([array]$Notes, [string]$Descriptor)

   $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   foreach($note in $Notes)
   {
      if(!$note['descriptor'] -or $note.descriptor['id'] -cne $Descriptor) { continue }
      # The C# extractor also emits a summary with no file. It contributes no coverage.
      if($Descriptor -ceq 'cs/diagnostics/successfully-extracted-files' -and !$note['locations'] -and $note['level'] -ceq 'none') { continue }
      foreach($location in $note.locations)
      {
         $uri = $location.physicalLocation.artifactLocation.uri
         if(!$uri) { throw "Missing extraction path in $Descriptor." }
         $null = $files.Add($uri)
      }
   }
   $PSCmdlet.WriteObject($files, $false)
}



<#
.SYNOPSIS
Fail closed on incomplete reports and use the numeric severity even for warning-level results.
#>
function Test-AnalysisReport
{
   [CmdletBinding()]
   [OutputType([string])]
   param([string]$Path, [string]$Prefix)

   $report = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable -Depth 100
   $run = $report.runs[0]
   if($report.version -cne '2.1.0' -or $report.runs.Count -ne 1 -or $run.tool.driver.name -cne 'CodeQL' -or
      $run.invocations.Count -ne 1 -or $run.invocations[0].executionSuccessful -isnot [bool] -or
      !$run.invocations[0].executionSuccessful -or $run.results -isnot [array])
   {
      throw "Invalid or incomplete CodeQL report $Path."
   }
   $notes = $run.invocations[0].toolExecutionNotifications
   $expected = Get-ExtractionSet -Notes $notes -Descriptor "$Prefix/baseline/expected-extracted-files"
   $actual = Get-ExtractionSet -Notes $notes -Descriptor "$Prefix/diagnostics/successfully-extracted-files"
   if(!$expected.Count) { throw "Missing CodeQL extraction baseline for $Prefix." }
   if(!$expected.IsSubsetOf($actual))
   {
      $expected.ExceptWith($actual)
      $missing = ConvertTo-Json -InputObject @($expected | Sort-Object -CaseSensitive) -Compress
      throw "Incomplete CodeQL extraction for $Prefix. Missing files $missing."
   }
   $rules = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
   foreach($rule in $run.tool.driver.rules) { $rules.Add($rule.id, $rule) }
   if(!$rules.Count) { throw "Empty CodeQL rule set for $Prefix." }
   foreach($result in $run.results)
   {
      if(!$rules.ContainsKey($result.ruleId)) { throw "Unknown rule in $Path." }
      $rule = $rules[$result.ruleId]
      $blocked = $result['level'] -eq 'error' -or ($rule['defaultConfiguration'] -and $rule.defaultConfiguration['level'] -eq 'error')
      if($rule['properties'] -and $rule.properties.Contains('security-severity'))
      {
         $score = $rule.properties['security-severity']
         if("$score" -notmatch '^(?:[0-9](?:\.[0-9]+)?|10(?:\.0+)?)$') { throw "Invalid severity for $($rule.id)." }
         $blocked = [double]$score -ge 7
      }
      if($blocked) { throw "Blocking CodeQL result $($rule.id) in $Path." }
   }
   Write-Output "Checked $($expected.Count) files and $($rules.Count) rules for $Prefix."
}

Test-AnalysisReport -Path (Join-Path $Directory 'cpp.sarif') -Prefix 'cpp'
Test-AnalysisReport -Path (Join-Path $Directory 'csharp.sarif') -Prefix 'cs'
