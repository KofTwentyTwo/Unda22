# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Create at most one nightly tag per UTC day from the maintainer's signed main.
.DESCRIPTION
Runs under the maintainer's Windows account with Git Credential Manager and
the configured SSH signing agent. The bare mirror never checks out product code.
Gitea builds, verifies, signs and publishes the tag through release.yaml.
.EXAMPLE
pwsh -NoProfile -File ./tools/Invoke-Nightly.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$remote = 'https://git.kof22.com/KofTwentyTwo/Unda22.git'
$api = 'https://git.kof22.com/api/v1/repos/KofTwentyTwo/Unda22'
$day = [DateTime]::UtcNow.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
$tag = "v1.0.0-nightly.$day"
$homeDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Unda22/Nightly'
$mirror = Join-Path $homeDir 'mirror.git'
$log = Join-Path $homeDir 'trigger.log'
$previousPrompt = $env:GIT_TERMINAL_PROMPT
$previousManager = $env:GCM_INTERACTIVE
$previousPreference = $WhatIfPreference

<#
.SYNOPSIS
Use only the existing credential for the fixed Gitea origin.
#>
function Get-MaintainerToken
{
   [CmdletBinding()]
   [OutputType([securestring])]
   param()

   $fields = "protocol=https`nhost=git.kof22.com`n`n" | git credential fill
   $password = ($fields | Where-Object { $_.StartsWith('password=', [StringComparison]::Ordinal) }) -replace '^password=', ''
   if(!$password) { throw 'Git Credential Manager did not provide the maintainer credential.' }
   return [Net.NetworkCredential]::new('', $password).SecurePassword
}



<#
.SYNOPSIS
Record only the tag, time and public status in the local activity log.
#>
function Write-NightlyStatus
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Message)

   $entry = "$([DateTimeOffset]::UtcNow.ToString('u'))  $tag  $Message"
   Write-Output $entry
   if(!$previousPreference) { Add-Content -LiteralPath $log -Value $entry }
}



try
{
   $env:GIT_TERMINAL_PROMPT = '0'
   $env:GCM_INTERACTIVE = 'Never'
   Import-Module "$PSScriptRoot/GiteaRelease.psm1"
   $token = Get-MaintainerToken
   $options = @{ Authentication = 'Bearer'; Token = $token; MaximumRedirection = 0; ConnectionTimeoutSeconds = 20 }
   $main = (Invoke-RestMethod -Uri "$api/branches/main" @options).commit.id
   $policy = Get-UndaReleasePolicy -Revision $main -Token $token
   if($policy.RequiredChecks -ne 12) { throw 'Unexpected release policy.' }
   $tags = @(git ls-remote --tags $remote 'refs/tags/v1.0.0-nightly.*')
   if($tags -cmatch "\srefs/tags/$([regex]::Escape($tag))$")
   {
      Write-NightlyStatus 'Already tagged.'
      return
   }
   foreach($record in $tags)
   {
      if($record -cmatch "^$main\srefs/tags/(v1\.0\.0-nightly\.[0-9]{8})\^\{\}$")
      {
         $previous = $Matches[1]
         $check = Invoke-WebRequest -Uri "$api/releases/tags/$previous" @options -SkipHttpErrorCheck
         if($check.StatusCode -eq 404) { continue }
         if($check.StatusCode -ne 200) { throw 'Could not verify the previous nightly.' }
         $published = $check.Content | ConvertFrom-Json
         if(!$published.draft -and $published.prerelease -and $published.tag_name -ceq $previous)
         {
            Write-NightlyStatus "Already published from $main."
            return
         }
      }
   }
   $runs = (Invoke-RestMethod -Uri "$api/actions/runs?limit=50" @options).workflow_runs
   if(!$previousPreference -and $runs.Where({ $_.path.StartsWith('release.yaml@refs/tags/') -and $_.status -ne 'completed' }).Count)
   {
      throw 'A protected release is in progress.'
   }
   if(!$PSCmdlet.ShouldProcess("$tag at $main", 'Sign and push the Unda22 nightly tag')) { return }
   if(!(Test-Path -LiteralPath $mirror)) { git init --bare --quiet $mirror }
   git -C $mirror fetch --no-tags --quiet --depth=1 $remote refs/heads/main
   if((git -C $mirror rev-parse FETCH_HEAD) -cne $main) { throw 'Protected main moved during preflight.' }
   if(!(git -C $mirror tag --list $tag))
   {
      git -C $mirror tag -s -m "Unda22 $tag on protected main" $tag $main
   }
   git -C $mirror -c "gpg.ssh.allowedSignersFile=$PSScriptRoot/release-signers" verify-tag $tag
   if((git -C $mirror rev-parse "$tag^{commit}") -cne $main) { throw 'Local tag targets a different commit.' }
   git -C $mirror push $remote "refs/tags/$tag"
   Write-NightlyStatus "Triggered the release workflow for $main."
}
catch
{
   if(Test-Path -LiteralPath $homeDir) { Write-NightlyStatus "Stopped at line $($_.InvocationInfo.ScriptLineNumber). See Task Scheduler for the result." }
   throw
}
finally
{
   $env:GIT_TERMINAL_PROMPT = $previousPrompt
   $env:GCM_INTERACTIVE = $previousManager
}
