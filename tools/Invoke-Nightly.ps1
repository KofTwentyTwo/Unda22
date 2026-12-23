# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Push a protected nightly tag or the exact preview authorized in the signed main tree.
.DESCRIPTION
Runs under the maintainer's Windows account with Git Credential Manager and
the pinned Forge signing key. The bare mirror never checks out product code.
Gitea builds, verifies, signs and publishes the tag through release.yaml.
Run -WhatIf from a checkout containing the latest protected main commit.
.EXAMPLE
pwsh -NoProfile -File ./tools/Invoke-Nightly.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess)]
param([ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+-(alpha|beta|rc)\.[0-9]+$')] [string]$Preview)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$remote = 'https://git.kof22.com/KofTwentyTwo/Unda22.git'
$api = 'https://git.kof22.com/api/v1/repos/KofTwentyTwo/Unda22'
$day = [DateTime]::UtcNow.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
$tag = $Preview ? $Preview : "v1.0.0-nightly.$day"
$homeDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'KofTwentyTwo/ReleaseTools/Unda22'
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



<#
.SYNOPSIS
Describe a failure without recording response bodies, URLs or credentials.
#>
function Get-NightlyFailure
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [Exception]$Failure)

   if($Failure -is [Net.Http.HttpRequestException])
   {
      if($Failure.StatusCode) { return "HTTP $([int]$Failure.StatusCode)" }
      return $Failure.HttpRequestError.ToString()
   }
   return $Failure.GetType().Name
}



<#
.SYNOPSIS
Retry a read-only tag listing only when Git reports a temporary transport failure.
#>
function Get-RemoteTag
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [string]$Pattern)

   # Handle the exit code locally. Never send raw Git diagnostics to the task log.
   $PSNativeCommandUseErrorActionPreference = $false
   for($attempt = 1; $attempt -le 3; $attempt++)
   {
      $lines = @(git ls-remote --tags $remote $Pattern 2>&1)
      if($LASTEXITCODE -eq 0)
      {
         return $lines | Where-Object { $_ -is [string] }
      }
      $detail = $lines -join "`n"
      $connection = $detail -match 'Could not resolve host:|Failed to connect to |Connection reset by peer'
      $temporaryHttp = $detail -match 'The requested URL returned error: (408|502|503|504)\b'
      $permanent = $detail -match 'authentication failed|certificate problem|requested URL returned error: (401|403)\b'
      if($permanent -or !($connection -or $temporaryHttp) -or $attempt -eq 3)
      {
         Write-NightlyStatus "Tag lookup stopped on attempt $attempt (exit $LASTEXITCODE)." | Write-Verbose
         throw "Tag lookup failed on attempt $attempt (exit $LASTEXITCODE)."
      }
      Write-NightlyStatus "Temporary tag lookup failure on attempt $attempt. Retrying." | Write-Verbose
      Start-Sleep -Seconds (2 * $attempt)
   }
}



<#
.SYNOPSIS
Retry only temporary failures reading the main tip, before approval or any write.
#>
function Get-MainRevision
{
   [CmdletBinding()]
   [OutputType([string])]
   param([Parameter(Mandatory)] [hashtable]$Request)

   for($attempt = 1; $attempt -le 3; $attempt++)
   {
      try
      {
         $tip = (Invoke-RestMethod -Uri "$api/branches/main" @Request -OperationTimeoutSeconds 30).commit.id
         if($tip -isnot [string] -or $tip -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid main revision.' }
         return $tip
      }
      catch [Net.Http.HttpRequestException]
      {
         $failure = $_.Exception
         $temporaryHttp = [int]$failure.StatusCode -in 408, 502, 503, 504
         $interrupted = !$failure.StatusCode -and $failure.HttpRequestError -in 'ConnectionError', 'NameResolutionError', 'ResponseEnded'
         if($attempt -eq 3 -or !($temporaryHttp -or $interrupted)) { throw }
         $reason = Get-NightlyFailure -Failure $failure
         Write-NightlyStatus "Main lookup attempt $attempt failed ($reason). Retrying." | Write-Verbose
         Start-Sleep -Seconds (2 * $attempt)
      }
   }
}



<#
.SYNOPSIS
Check every release attempt, including retries buried behind more recent pushes.
#>
function Assert-ReleaseIdle
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Request)

   $seen = [Collections.Generic.HashSet[long]]::new()
   $page = 1
   do
   {
      $uri = "$api/actions/workflows/release.yaml/runs?limit=50&page=$page"
      $listing = Invoke-RestMethod -Uri $uri @Request -OperationTimeoutSeconds 30
      if($page -eq 1) { $total = $listing.total_count }
      if(($listing.total_count -isnot [long] -and $listing.total_count -isnot [int]) -or
         $listing.total_count -ne $total -or $listing.workflow_runs -isnot [array] -or
         $seen.Count + $listing.workflow_runs.Count -gt $total -or (!$listing.workflow_runs.Count -and $total))
      {
         throw 'Incomplete or changing release listing.'
      }
      foreach($run in $listing.workflow_runs)
      {
         if($run.path -cnotmatch '\Arelease\.yaml@refs/tags/v[^/]+\z' -or
            $run.id -cnotmatch '\A[1-9][0-9]*\z' -or !$seen.Add($run.id))
         {
            throw 'Unexpected or duplicate run in release listing.'
         }
         if($run.status -cne 'completed') { throw 'A protected release is in progress.' }
      }
      $page++
   } while($seen.Count -lt $total)
}



<#
.SYNOPSIS
Read the declaration from the exact commit approved by the Forge signature.
#>
function Assert-ReleaseDeclaration
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Repository,
      [Parameter(Mandatory)] [string]$Revision
   )

   git -C $Repository -c "gpg.ssh.allowedSignersFile=$PSScriptRoot/forge-signers" verify-commit $Revision
   $approval = git -C $Repository show "$($Revision):tools/ReleaseChannels.json" | ConvertFrom-Json
   $expected = $Preview ? $approval.preview : "$($approval.nightly).$day"
   if($tag -cne $expected) { throw 'The signed release declaration does not approve this tag.' }
}



try
{
   $env:GIT_TERMINAL_PROMPT = '0'
   $env:GCM_INTERACTIVE = 'Never'
   $pattern = $Preview ? "refs/tags/$tag" : 'refs/tags/v1.0.0-nightly.*'
   $tags = @(Get-RemoteTag -Pattern $pattern)
   if($tags -cmatch "\srefs/tags/$([regex]::Escape($tag))$")
   {
      Write-NightlyStatus 'Already tagged.'
      return
   }
   Import-Module "$PSScriptRoot/GiteaRelease.psm1"
   $token = Get-MaintainerToken
   $options = @{ Authentication = 'Bearer'; Token = $token; MaximumRedirection = 0; ConnectionTimeoutSeconds = 20 }
   $main = Get-MainRevision -Request $options
   $policy = Get-UndaReleasePolicy -Revision $main -Token $token
   if($policy.RequiredChecks -ne 12) { throw 'Unexpected release policy.' }
   foreach($record in $tags)
   {
      if($record -cmatch "^$main\srefs/tags/(v1\.0\.0-nightly\.[0-9]{8})(?:\^\{\})?$")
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
   Assert-ReleaseIdle -Request $options
   if($previousPreference)
   {
      # Verify the remote tip using local objects without creating or fetching into the scheduled mirror.
      Assert-ReleaseDeclaration -Repository "$PSScriptRoot/.." -Revision $main
   }
   if(!$PSCmdlet.ShouldProcess("$tag at $main", 'Push the approved protected release tag')) { return }
   if(!(Test-Path -LiteralPath $mirror)) { git init --bare --quiet $mirror }
   git -C $mirror fetch --no-tags --quiet --depth=1 $remote refs/heads/main
   if((git -C $mirror rev-parse FETCH_HEAD) -cne $main) { throw 'Protected main moved during preflight.' }
   Assert-ReleaseDeclaration -Repository $mirror -Revision $main
   git -C $mirror push $remote "$($main):refs/tags/$tag"
   Write-NightlyStatus "Triggered the release workflow for $main."
}
catch
{
   if(!$previousPreference -and (Test-Path -LiteralPath $homeDir))
   {
      $reason = Get-NightlyFailure -Failure $_.Exception
      Write-NightlyStatus "Stopped at line $($_.InvocationInfo.ScriptLineNumber) ($reason). See Task Scheduler for the result."
   }
   throw
}
finally
{
   $env:GIT_TERMINAL_PROMPT = $previousPrompt
   $env:GCM_INTERACTIVE = $previousManager
}
