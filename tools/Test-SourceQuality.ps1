# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Check source headers and tracked work before expensive platform builds.
.DESCRIPTION
Use the syntax trees shipped with PowerShell for managed code and scripts.
Native checks recognize the Allman declarations used in this repository.
Review still determines whether each explanation is accurate and useful.
#>
[CmdletBinding()]
param([string]$Root = (Split-Path -Parent $PSScriptRoot))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

<#
.SYNOPSIS
Check declarations including private members and attribute-decorated interop methods.
#>
function Test-ManagedHeader
{
   [CmdletBinding()]
   [OutputType([string])]
   param([string]$Source)

   $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source)
   foreach($node in $tree.GetRoot().DescendantNodes())
   {
      $local = $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalFunctionStatementSyntax]
      if(!$local -and ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax]))
      {
         continue
      }
      $trivia = $node.GetLeadingTrivia().ToFullString()
      if(!$local -and $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and
         $node.SpanStart -ne $node.Parent.Members[0].SpanStart -and $trivia -notmatch '^\n{3}[^\n]')
      {
         "line $($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1) needs three blank lines between members"
      }
      $header = $trivia.TrimEnd()
      $valid = if($local)
      {
         $header -match '(?m)^\s*//\s+\w'
      }
      else
      {
         $header -match '(?s)///\s*<(?:summary>\s*[^<\s].*?</summary>|inheritdoc\s*/>)'
      }
      if(!$valid -or $trivia -match '\n[ \t]*\n[ \t]*$')
      {
         "line $($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1) needs a declaration header"
      }
   }
}



<#
.SYNOPSIS
Keep native definition headers attached to their templates and signatures.
#>
function Test-NativeHeader
{
   [CmdletBinding()]
   [OutputType([string])]
   param([string[]]$Lines)

   for($index = 0; $index -lt $Lines.Count; $index++)
   {
      if($Lines[$index] -match '^(?:UNDA22_(?:PLAYER_)?API |typedef struct )')
      {
         if(!$index -or $Lines[$index - 1] -notmatch '^ \*{78}/$') { "line $($index + 1) needs an ABI header" }
         continue
      }
      if(!$index -or $Lines[$index].Trim() -ne '{') { continue }
      $start = $index - 1
      while($start -gt 0 -and $Lines[$start] -match '^\s+[:,]') { $start-- }
      $signature = $Lines[$start].Trim()
      if($signature -match '^(if|for|while|catch|switch|else|return|namespace|do)\b') { continue }
      if($signature -notmatch '^(?:(?:class|struct|enum|union|cbuffer)\s+\w+|(?:[\w:&*<>~,]+\s+)*[\w:~]+\s*\()') { continue }
      if($start -and $Lines[$start - 1] -match '^\s*template') { $start-- }
      if($start -lt 3 -or $Lines[$start - 1] -notmatch '^ +\*{78}/$' -or $Lines[$start - 2] -notmatch '^ +\*\* \S') { "line $($start + 1) needs a native header" }
   }
}



<#
.SYNOPSIS
Use the PowerShell parser so nested functions and help inside a body count too.
#>
function Test-ScriptHeader
{
   [CmdletBinding()]
   [OutputType([string])]
   param([string]$Source)

   $errorsFound = $null
   $tree = [System.Management.Automation.Language.Parser]::ParseInput($Source, [ref]$null, [ref]$errorsFound)
   foreach($problem in $errorsFound) { $problem.Message }
   foreach($command in $tree.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true))
   {
      $help = $command.GetHelpContent()
      if(!$help -or !$help.Synopsis) { "line $($command.Extent.StartLineNumber) needs function help for $($command.Name)" }
   }
}



<#
.SYNOPSIS
Report the source location of each failure without including source text in CI logs.
#>
function Test-SourceFile
{
   [CmdletBinding()]
   [OutputType([string])]
   param([System.IO.FileInfo]$File)

   $source = [IO.File]::ReadAllText($File.FullName, [Text.UTF8Encoding]::new($false, $true))
   if(!$source.EndsWith([char]10) -or $source -match '\r|(?m)[ \t]+$') { 'expected LF, final newline and no trailing whitespace' }
   if($source -match '(?m)(?://|/\*|#|^\s*\*)\s*(?:TODO|FIXME)\b(?!\(#[1-9]\d*\))') { 'work marker needs an issue number' }
   switch -Regex ($File.Extension)
   {
      '^\.cs$' { Test-ManagedHeader -Source $source }
      '^\.ps(m)?1$' { Test-ScriptHeader -Source $source }
      '^\.(c|h|cpp|hpp|hlsl)$' { Test-NativeHeader -Lines ($source -split "\n") }
   }
}

$failures = 0
$count = 0
foreach($folder in 'src', 'include', 'tests', 'tools')
{
   $path = Join-Path $Root $folder
   $files = Get-ChildItem -LiteralPath $path -File -Recurse -Force | Where-Object {
      $_.FullName -notmatch '[/\\](bin|obj)[/\\]' -and $_.Extension -in '.cs', '.c', '.h', '.cpp', '.hpp', '.hlsl', '.ps1', '.psm1', '.psd1', '.xaml'
   }
   foreach($file in $files)
   {
      $count++
      foreach($finding in Test-SourceFile -File $file)
      {
         Write-Output "$($file.FullName) $finding"
         $failures++
      }
   }
}
if(!$count -or $failures) { throw "Source quality failed on $count files with $failures findings." }
Write-Output "Source quality passed on $count files."
