# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest

<#
.SYNOPSIS
Intersect the added side of zero-context Git hunks with Microsoft Cobertura sequence points.
.DESCRIPTION
The native and managed collectors report absolute paths. Multiple classes and test
processes can execute the same source line. Count that line once, with any hit winning.
#>
function Measure-UndaChangeCoverage
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Root,
      [Parameter(Mandatory)] [AllowEmptyCollection()] [AllowEmptyString()] [string[]]$Diff,
      [Parameter(Mandatory)] [string[]]$Reports
   )

   $changes = [ordered]@{}
   $file = $null
   foreach($entry in $Diff)
   {
      if($entry.StartsWith('+++ ', [StringComparison]::Ordinal))
      {
         $file = if($entry -cmatch '^\+\+\+ b/(src/.+\.(?:cs|cpp|hpp|c|h))$') { $Matches[1] }
      }
      elseif($file -and $entry -cmatch '^@@ -[0-9,]+ \+([0-9]+)(?:,([0-9]+))? @@')
      {
         $start = [int]$Matches[1]
         $count = if($Matches.ContainsKey(2)) { [int]$Matches[2] } else { 1 }
         if(!$count) { continue }
         if(!$changes.Contains($file)) { $changes[$file] = @{} }
         for($i = $start; $i -lt $start + $count; $i++) { $changes[$file][$i] = $null }
      }
   }

   foreach($path in $Reports)
   {
      [xml]$document = Get-Content -LiteralPath $path -Raw -ErrorAction Stop
      $classes = $document.SelectNodes('/coverage/packages/package/classes/class')
      if(!$classes.Count) { throw "Invalid coverage report $path." }
      foreach($class in $classes)
      {
         $name = $class.GetAttribute('filename')
         if(![IO.Path]::IsPathFullyQualified($name)) { continue }
         $relative = [IO.Path]::GetRelativePath($Root, $name).Replace('\', '/')
         if(!$changes.Contains($relative)) { continue }
         $lines = $changes[$relative]
         foreach($item in $class.SelectNodes('lines/line'))
         {
            if($item.GetAttribute('number') -notmatch '^[1-9][0-9]*$' -or $item.GetAttribute('hits') -notmatch '^[0-9]+$')
            {
               throw "Invalid coverage row for $relative in $path."
            }
            $number = [int]$item.number
            if($lines.ContainsKey($number)) { $lines[$number] = $lines[$number] -or [long]$item.hits -gt 0 }
         }
      }
   }

   $measured = 0
   $covered = 0
   $files = foreach($name in $changes.Keys)
   {
      $lines = $changes[$name]
      $points = @($lines.Keys | Where-Object { $null -ne $lines[$_] })
      $missing = @($points | Where-Object { !$lines[$_] } | Sort-Object)
      $measured += $points.Count
      $covered += $points.Count - $missing.Count
      [pscustomobject]@{ Path = $name; Added = $lines.Count; Measured = $points.Count; Missing = $missing }
   }
   [pscustomobject]@{
      Covered  = $covered
      Measured = $measured
      Percent  = if($measured) { [Math]::Round(100.0 * $covered / $measured, 2) }
      Files    = @($files)
   }
}



<#
.SYNOPSIS
Require the K22-TEST-10 threshold without rounding or treating missing observations as passes.
#>
function Assert-UndaChangeCoverage
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [pscustomobject]$Result)

   if(!$Result.Measured -and $Result.Files.Count) { throw 'Changed production sources have no measured lines.' }
   if(5L * $Result.Covered -lt 4L * $Result.Measured) { throw 'Changed production line coverage is below 80%.' }
}

Export-ModuleMember -Function Measure-UndaChangeCoverage, Assert-UndaChangeCoverage
