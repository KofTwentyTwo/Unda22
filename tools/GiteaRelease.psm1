# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Delivery.psm1')
Import-Module (Join-Path $PSScriptRoot 'ReleaseAttestation.psm1') -Scope Local
$script:origin = 'https://git.kof22.com'
$script:repository = "$script:origin/api/v1/repos/KofTwentyTwo/Unda22"



<#
.SYNOPSIS
Stream to disk and report the HTTP result without buffering a second copy of the installer.
#>
function Invoke-ReleaseDownload
{
   [CmdletBinding()]
   [OutputType([int])]
   param([Parameter(Mandatory)] [hashtable]$Request)

   $status = 0
   Invoke-RestMethod @Request -StatusCodeVariable status
   return $status
}



<#
.SYNOPSIS
Use a fixed Gitea origin for API operations. Never follow an asset URL supplied by a release.
#>
function Invoke-ReleaseRequest
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory, Position = 0, ParameterSetName = 'Authenticated')] [securestring]$Token,
      [Parameter(Position = 1)] [string]$Route = '',
      [ValidateSet('GET', 'POST', 'PATCH')] [string]$Method = 'GET',
      [hashtable]$Json,
      [IO.FileInfo]$Upload,
      [guid]$Attachment,
      [string]$OutputFile,
      [switch]$ReleasePage,
      [Parameter(Mandatory, ParameterSetName = 'Public')] [switch]$Anonymous
   )

   $options = @{
      Uri                      = "$script:repository$Route"
      Method                   = $Method
      MaximumRedirection       = 0
      MaximumRetryCount        = 0
      ConnectionTimeoutSeconds = 30
      OperationTimeoutSeconds  = 300
      ErrorAction              = 'Stop'
      ProgressAction           = 'SilentlyContinue'
   }
   if($PSCmdlet.ParameterSetName -eq 'Authenticated')
   {
      $options.Authentication = 'Bearer'
      $options.Token = $Token
   }
   elseif(!$Anonymous -or $Method -ne 'GET' -or $Json -or $Upload -or !($ReleasePage -or $OutputFile))
   {
      throw 'Only release pages and attachments may be read anonymously.'
   }
   if($Json)
   {
      $options.ContentType = 'application/json; charset=utf-8'
      $options.Body = [Text.Encoding]::UTF8.GetBytes(($Json | ConvertTo-Json -Depth 6 -Compress))
   }
   if($Upload) { $options.Form = @{ attachment = $Upload } }
   if($OutputFile)
   {
      if(!$Attachment -or $Attachment -eq [guid]::Empty) { throw 'Missing release attachment identifier.' }
      $options.Uri = "$script:origin/attachments/$($Attachment.ToString('D'))"
      $options.OutFile = $OutputFile
      if((Invoke-ReleaseDownload -Request $options) -ne 200) { throw 'Unexpected release attachment response.' }
      return
   }
   if($ReleasePage)
   {
      $response = Invoke-WebRequest @options
      $count = @($response.Headers['X-Total-Count'])
      # Match the release count limit in the Windows update reader.
      if($response.StatusCode -ne 200 -or $count.Count -ne 1 -or $count[0] -cnotmatch '\A[0-9]{1,4}\z' -or [int]$count[0] -gt 1000)
      {
         throw 'Missing or invalid release page count.'
      }
      if($Anonymous -and [Text.Encoding]::UTF8.GetByteCount($response.Content) -gt 1MB)
      {
         throw 'Oversized public release page.'
      }
      $items = ConvertFrom-Json -InputObject $response.Content -NoEnumerate
      $limit = $Anonymous ? 20 : 50
      if($items -isnot [array] -or $items.Count -gt $limit) { throw 'Invalid release page.' }
      return [pscustomobject]@{ Items = $items; Total = [int]$count[0] }
   }
   Invoke-RestMethod @options
}



<#
.SYNOPSIS
Require one completed job per expected name on the specified attempt and commit.
#>
function Get-VerifiedJobResult
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [securestring]$Token,
      [Parameter(Mandatory)] [string]$Revision,
      [Parameter(Mandatory)] [long]$RunId,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$Attempt,
      [Parameter(Mandatory)] [hashtable]$Expected
   )

   $results = Invoke-ReleaseRequest $Token "/actions/runs/$RunId/attempts/$Attempt/jobs?limit=50"
   if($results.total_count -ne $results.jobs.Count) { throw 'Incomplete release job list.' }
   $checks = @{}
   foreach($name in $Expected.Keys)
   {
      $row = @($results.jobs | Where-Object name -CEQ $name)
      if($row.Count -ne 1 -or $row[0].run_id -ne $RunId -or $row[0].run_attempt -ne $Attempt -or
         $row[0].head_sha -cne $Revision -or $row[0].status -cne 'completed' -or $row[0].conclusion -cne 'success' -or
         ($Expected[$name] -and $row[0].id -ne $Expected[$name]))
      {
         throw "Missing or unsuccessful release job $name."
      }
      $checks[$name] = $row[0].conclusion
   }
   return $checks
}



<#
.SYNOPSIS
Match the twelve required main statuses to jobs from their actual Gitea push runs.
#>
function Get-VerifiedPushRun
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [securestring]$Token,
      [Parameter(Mandatory)] [string]$Revision,
      [Parameter(Mandatory)] [string[]]$Required
   )

   $workflows = @{
      checks   = @('checks / gates', 'checks / docs', 'lint / lint', 'pr-gates / dco', 'pr-gates / assurance',
         'pr-gates / binaries', 'pr-gates / conventional-commits')
      security = @('security / security', 'security / workflows', 'security / malware', 'security / secrets', 'security / sca')
   }
   $summary = Invoke-ReleaseRequest $Token "/commits/$Revision/status?limit=50"
   if($summary.sha -cne $Revision -or $summary.total_count -ne $summary.statuses.Count)
   {
      throw 'Incomplete release protection checks.'
   }
   # A tag push writes empty 'skipped' parent statuses over the main parents.
   # The child URLs still identify both exact runs. Resolve every missing parent
   # by its job name on that same successful main attempt, never by the tag run.
   $parents = @('checks / gates (push)', 'checks / docs (push)', 'security / security (push)')
   $verified = @{}
   foreach($name in $Required)
   {
      $status = @($summary.statuses | Where-Object context -CEQ $name)
      $shadowed = $status.Count -eq 1 -and $name -cin $parents -and $status[0].status -ceq 'skipped' -and !$status[0].target_url
      if($status.Count -ne 1 -or (!$shadowed -and $status[0].status -cne 'success') -or $verified.ContainsKey($name))
      {
         throw "Required release check failed for $name."
      }
      $verified.Add($name, $status[0])
   }

   $runs = @{}
   foreach($workflow in $workflows.Keys)
   {
      $jobs = @{}
      $runId = 0L
      foreach($context in $workflows[$workflow])
      {
         $name = "$context (push)"
         if($name -cin $Required -and $verified[$name].status -ceq 'skipped')
         {
            $jobs.Add(($context -split ' / ')[1], 0)
            continue
         }
         if($name -cnotin $Required -or
            $verified[$name].target_url -cnotmatch '\A/KofTwentyTwo/Unda22/actions/runs/([1-9][0-9]{0,17})/jobs/([1-9][0-9]{0,17})\z')
         {
            throw "Missing or incorrect release check for $name."
         }
         if($runId -and $runId -ne [long]$Matches[1]) { throw 'Mixed attempts in release checks.' }
         $runId = [long]$Matches[1]
         $jobs.Add(($context -split ' / ')[1], [long]$Matches[2])
      }
      # Verify the prerequisites on the same main attempts even if workflow dependencies change.
      if($workflow -ceq 'checks') { $jobs.Add('parsers', 0) }
      if($workflow -ceq 'security') { $jobs.Add('codeql', 0) }
      $run = Invoke-ReleaseRequest $Token "/actions/runs/$runId"
      if($run.id -ne $runId -or $run.event -cne 'push' -or $run.head_sha -cne $Revision -or
         $run.path -cne "$workflow.yaml@refs/heads/main" -or [long]$run.run_attempt -lt 1 -or
         $run.status -cne 'completed' -or $run.conclusion -cne 'success')
      {
         throw 'Incorrect release workflow, result, event or revision.'
      }
      $null = Get-VerifiedJobResult -Token $Token -Revision $Revision -RunId $runId -Attempt $run.run_attempt -Expected $jobs
      $runs.Add($workflow, $runId)
   }
   return $runs
}



<#
.SYNOPSIS
Require the authenticated maintainer push and a release declaration in the signed main tree.
.DESCRIPTION
Only the named preview and the UTC nightly for this run may use the scheduled
path. Stable releases require the maintainer's individually signed tag.
#>
function Assert-ForgeApproval
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Revision,
      [Parameter(Mandatory)] [psobject]$Run,
      [Parameter(Mandatory)] [psobject]$Approval
   )

   # Gitea returns repository_id = 0 on workflow runs. The nested repository carries the real identity.
   if($Run.repository.id -ne 204 -or $Run.repository.full_name -cne 'KofTwentyTwo/Unda22' -or
      $Run.event -cne 'push' -or $Run.head_sha -cne $Revision -or
      $Run.path -cne "release.yaml@refs/tags/$Tag" -or $Run.status -cne 'in_progress' -or
      $Run.actor.id -ne 6 -or $Run.actor.login -cne 'james.maes' -or
      $Run.trigger_actor.id -ne 6 -or $Run.trigger_actor.login -cne 'james.maes')
   {
      throw 'The protected release must be initiated and run by the maintainer.'
   }
   $day = ([DateTimeOffset]$Run.created_at).UtcDateTime.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
   $product = Get-UndaRelease $Tag
   if(($product.Channel -ceq 'dev' -and $Tag -ceq $Approval.preview -and $Tag -cmatch '-(alpha|beta|rc)\.[1-9][0-9]{0,2}$') -or
      ($product.Channel -ceq 'nightly' -and $Tag -ceq "$($Approval.nightly).$day"))
   {
      return
   }
   throw 'Release is outside the signed preview and nightly approval.'
}



<#
.SYNOPSIS
Verify the exact tag object independently of the runner's checkout and git config.
.DESCRIPTION
Gitea can hide tag rules and the branch rule name from Actions. Regardless
of rule visibility, each tag run must prove a signed maintainer tag or a
Forge-signed preview approval and the authenticated maintainer event on
that exact revision.
#>
function Assert-MaintainerTag
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Revision,
      [Parameter(Mandatory)] [securestring]$Token
   )

   $PSNativeCommandUseErrorActionPreference = $true
   $null = Get-UndaRelease $Tag
   if($env:GITHUB_REF -cne "refs/tags/$Tag" -or $env:GITHUB_EVENT_NAME -cne 'push' -or
      $env:GITHUB_REPOSITORY -cne 'KofTwentyTwo/Unda22' -or $env:GITHUB_SHA -cne $Revision)
   {
      throw 'Expected the protected tag push in Unda22.'
   }
   $ref = "refs/tags/$Tag"
   git fetch --quiet --no-tags --depth=1 https://git.kof22.com/KofTwentyTwo/Unda22.git $ref
   $object = git rev-parse FETCH_HEAD
   if($object -ceq $Revision)
   {
      if($env:GITHUB_RUN_ID -cnotmatch '^[1-9][0-9]{0,17}$') { throw 'Missing release run.' }
      $signers = Join-Path $PSScriptRoot 'forge-signers'
      git -c "gpg.ssh.allowedSignersFile=$signers" verify-commit $Revision
      if($LASTEXITCODE) { throw 'Invalid Forge approval signature.' }
      $approval = git show "$($Revision):tools/ReleaseChannels.json" | ConvertFrom-Json
      $run = Invoke-ReleaseRequest $Token "/actions/runs/$env:GITHUB_RUN_ID"
      Assert-ForgeApproval -Tag $Tag -Revision $Revision -Run $run -Approval $approval
      return
   }
   $identity = "Unda22 $Tag on protected main"
   if($object -cnotmatch '^[0-9a-f]{40}$' -or (git cat-file -t $object) -cne 'tag')
   {
      throw 'A signed annotated release tag is required.'
   }
   $record = @(git cat-file tag $object)
   if($record[0] -cne "object $Revision" -or $record[1] -cne 'type commit' -or $record[2] -cne "tag $Tag" -or
      $record[5] -cne $identity -or $record[6] -cne '-----BEGIN SSH SIGNATURE-----')
   {
      throw 'Unexpected signed tag identity.'
   }
   $signers = Join-Path $PSScriptRoot 'release-signers'
   git -c "gpg.ssh.allowedSignersFile=$signers" verify-tag $object
   if($LASTEXITCODE) { throw 'Invalid maintainer signature.' }
}



<#
.SYNOPSIS
Read the protected revision and verify its main workflows without requiring a tag or a release token.
#>
function Get-UndaReleasePolicy
{
   [CmdletBinding()]
   [OutputType([pscustomobject])]
   param(
      [Parameter(Mandatory)] [securestring]$Token,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [string]$Tag,
      [switch]$MainOnly
   )

   $repo = Invoke-ReleaseRequest $Token
   $main = Invoke-ReleaseRequest $Token '/branches/main'
   if($repo.full_name -cne 'KofTwentyTwo/Unda22' -or $repo.private -isnot [bool] -or $repo.private -or $repo.default_branch -cne 'main' -or
      $main.protected -ne $true -or $main.user_can_push -ne $false -or
      $main.enable_status_check -ne $true -or $main.commit.id -cne $Revision -or $main.commit.verification.verified -ne $true)
   {
      throw 'Release requires a public repository and a verified signed commit on protected main.'
   }
   # Always inspect the rules during preflight. A tag job can only inspect rules visible to its token.
   if(!$MainOnly -and (!$Tag -or $main.effective_branch_protection_name))
   {
      if($main.effective_branch_protection_name -cne 'main') { throw 'Expected the main branch protection rule.' }
      $response = Invoke-ReleaseRequest $Token '/tag_protections?limit=50'
      $rules = @($response)
      if(!$response -or $rules.Count -ne 1 -or $rules[0].name_pattern -cne 'v*' -or $rules[0].whitelist_teams.Count -or
         $rules[0].whitelist_usernames.Count -ne 1 -or $rules[0].whitelist_usernames[0] -cne 'james.maes')
      {
         throw 'Unexpected release tag protection or maintainer list.'
      }
   }
   if($Tag)
   {
      Assert-MaintainerTag -Tag $Tag -Revision $Revision -Token $Token
   }
   $runs = Get-VerifiedPushRun -Token $Token -Revision $Revision -Required $main.status_check_contexts
   [pscustomobject]@{ Revision = $Revision; RequiredChecks = $main.status_check_contexts.Count; PushRuns = $runs }
}



<#
.SYNOPSIS
Reject a stopped or superseded tag run even when its prerequisite jobs succeeded.
#>
function Assert-ReleaseAttempt
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Context)

   $run = Invoke-ReleaseRequest $Context.Token "/actions/runs/$($Context.WorkflowRun)"
   # Gitea omits the conclusion field while the workflow is running.
   if($run.id -ne $Context.WorkflowRun -or $run.run_attempt -ne $Context.WorkflowAttempt -or
      $run.event -cne 'push' -or $run.head_sha -cne $Context.Revision -or
      $run.path -cne "release.yaml@refs/tags/$($Context.Tag)" -or $run.status -cne 'in_progress' -or
      ('conclusion' -cin $run.PSObject.Properties.Name -and $run.conclusion))
   {
      throw 'The release workflow is no longer active on the expected tag, commit and attempt.'
   }
}



<#
.SYNOPSIS
Confirm the protected commit, tag and completed prerequisites of the active release workflow.
#>
function Get-ReleaseAuthority
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param([Parameter(Mandatory)] [hashtable]$Context, [switch]$BeforeSigning)

   $null = Get-UndaReleasePolicy -Token $Context.Token -Revision $Context.Revision -Tag $Context.Tag
   $tag = $Context.Tag
   $remote = Invoke-ReleaseRequest $Context.Token "/tags/$tag"
   if($remote.name -cne $tag -or $remote.commit.sha -cne $Context.Revision) { throw 'Release tag does not resolve to main.' }
   $inputs = @{
      Token    = $Context.Token
      Revision = $Context.Revision
      Attempt  = $Context.WorkflowAttempt
      RunId    = $Context.WorkflowRun
      Expected = @{ build = 0; verify = 0 }
   }
   if(!$BeforeSigning) { $inputs.Expected.signing = 0 }
   $checks = Get-VerifiedJobResult @inputs
   Assert-ReleaseAttempt $Context
   return $checks
}



<#
.SYNOPSIS
Check the existing protected tag and the completed prerequisites before any file is sent for signing.
#>
function Assert-UndaSigningRun
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [securestring]$Token,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowAttempt,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowRun
   )

   $null = Get-UndaRelease $Tag
   $context = @{ Token = $Token; Revision = $Revision; Tag = $Tag; WorkflowRun = $WorkflowRun; WorkflowAttempt = $WorkflowAttempt }
   $null = Get-ReleaseAuthority -Context $context -BeforeSigning
}



<#
.SYNOPSIS
Require a clean signed Windows package and its versioned evidence.
#>
function Get-SignedPayload
{
   [CmdletBinding()]
   [OutputType([IO.FileInfo])]
   param(
      [Parameter(Mandatory)] [hashtable]$Context,
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [string]$ExpectedSubject,
      [Parameter(Mandatory)] [string]$SigningModule
   )

   $product = $Context.Product
   $root = (Get-Item -LiteralPath $Run).FullName
   Assert-UndaVersion "$root/app" $product.Version -Revision $Context.Revision
   $evidence = @(Get-UndaEvidence $product "$root/evidence" $Context.Revision)
   $record = $evidence | Where-Object Name -CLike '*.build.json'
   $build = Get-Content -Raw -LiteralPath $record.FullName | ConvertFrom-Json
   if($build.dirty -isnot [bool] -or $build.dirty -or $build.build -cne 'Gitea Actions' -or
      $build.workflowRun -ne $Context.WorkflowRun -or
      $build.nativeHash -ne (Get-FileHash -LiteralPath "$root/app/unda22_engine.dll").Hash -or
      $build.adapterHash -ne (Get-FileHash -LiteralPath "$root/app/unda22_player.dll").Hash)
   {
      throw 'Release build evidence does not identify this clean signed run.'
   }
   $null = & "$PSScriptRoot/Test-SignedPackage.ps1" -Run $root -Tag $Context.Tag `
      -ExpectedSubject $ExpectedSubject -SigningModule $SigningModule
   return @(Get-UndaPayload $product "$root/artifacts") + $evidence
}



<#
.SYNOPSIS
Reconstruct the signed statements, verify all proofs and seal the final download list.
#>
function Get-VerifiedAsset
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [hashtable]$Context,
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [string]$ExpectedSubject,
      [Parameter(Mandatory)] [string]$SigningModule
   )

   $root = (Get-Item -LiteralPath $Run).FullName
   $assets = @(Get-SignedPayload @PSBoundParameters)
   $inputs = @{
      Assets      = $assets
      Release     = $Context.Product
      Revision    = $Context.Revision
      WorkflowRun = $Context.WorkflowRun
      Builder     = $Context.Trust.Builder
   }
   $verified = Get-UndaVerifiedAttestation -Inputs $inputs -Directory "$root/attestations" `
      -PublicKey $Context.Trust.PublicKey -KeyHash $Context.Trust.KeyHash
   $files = @{}
   $expected = @{}
   $lines = foreach($asset in ($assets + $verified.Files) | Sort-Object Name)
   {
      if($asset.Length -le 0 -or $asset.Length -gt 512MB)
      {
         throw 'The Windows update reader cannot accept this asset size.'
      }
      $files.Add($asset.Name, $asset)
      $hash = (Get-FileHash -LiteralPath $asset.FullName).Hash
      if($hash -ne $verified.Hashes[$asset.Name]) { throw 'A release file changed after attestation.' }
      $expected.Add($asset.Name, $hash)
      "$($expected[$asset.Name])  $($asset.Name)"
   }
   $path = Join-Path $root 'SHA256SUMS'
   $content = ($lines -join "`n") + "`n"
   if([Text.Encoding]::ASCII.GetByteCount($content) -gt 4KB)
   {
      throw 'The checksum list exceeds the Windows update reader limit.'
   }
   if(!(Test-Path -LiteralPath $path))
   {
      $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
      try { $stream.Write([Text.Encoding]::ASCII.GetBytes($content)) }
      finally { $stream.Dispose() }
   }
   $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($content)))
   if((Get-Item -LiteralPath $path).LinkType -or (Get-FileHash -LiteralPath $path).Hash -cne $digest)
   {
      throw 'The release inventory changed since this run was sealed.'
   }
   $files.Add('SHA256SUMS', (Get-Item -LiteralPath $path))
   $expected.Add('SHA256SUMS', $digest)
   return @{ Files = $files; Expected = $expected; Key = $verified.Key }
}

<#
.SYNOPSIS
Compare every attachment against its local digest, even on a retry of a published release.
#>
function Get-RemoteInventory
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param([Parameter(Mandatory)] [hashtable]$Context, [Parameter(Mandatory)] [object]$Release)

   $access = $Release.draft ? @{ Token = $Context.Token } : @{ Anonymous = $true }
   $hashes = @{}
   $ids = [Collections.Generic.HashSet[guid]]::new()
   foreach($asset in $Release.assets)
   {
      $name = $asset.name
      if($name -cnotin $Context.Files.Keys -or $hashes.ContainsKey($name) -or !$ids.Add([guid]$asset.uuid) -or
         [long]$asset.size -ne $Context.Files[$name].Length)
      {
         throw 'Unexpected, duplicated or changed release asset.'
      }
      $file = [IO.Path]::GetTempFileName()
      try
      {
         $null = Invoke-ReleaseRequest @access -Attachment $asset.uuid -OutputFile $file
         $hashes[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
      }
      finally { Remove-Item -LiteralPath $file -Force }
   }
   return $hashes
}



<#
.SYNOPSIS
Scan the listener feed or both authenticated listings to completion. Gitea tag_filter also matches longer tags.
#>
function Find-ExactRelease
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Context, [switch]$Anonymous)

   $ids = [Collections.Generic.HashSet[long]]::new()
   $match = $null
   $filters = $Anonymous ? @('false') : @('false', 'true')
   foreach($filter in $filters)
   {
      $total = $null
      $seen = 0
      for($number = 1; ; ++$number)
      {
         if($Anonymous)
         {
            $page = Invoke-ReleaseRequest -Anonymous -Route "/releases?draft=false&limit=20&page=$number" -ReleasePage
         }
         else
         {
            $route = "/releases?tag_filter=$($Context.Tag)&limit=50&draft=$filter&page=$number"
            $page = Invoke-ReleaseRequest $Context.Token $route -ReleasePage
         }
         $total ??= $page.Total
         $seen += $page.Items.Count
         if($total -ne $page.Total -or $seen -gt $total -or (!$page.Items.Count -and $seen -lt $total))
         {
            throw 'Incomplete or changing release listing.'
         }
         foreach($item in $page.Items)
         {
            if($item.id -isnot [long] -or $item.id -le 0 -or !$ids.Add($item.id) -or
               $item.draft -isnot [bool] -or $item.draft -ne ($filter -ceq 'true') -or
               $item.tag_name -isnot [string] -or
               (!$Anonymous -and !$item.tag_name.Contains($Context.Tag, [StringComparison]::OrdinalIgnoreCase)))
            {
               throw 'Invalid or repeated release in filtered response.'
            }
            if(!$item.tag_name.Equals($Context.Tag, [StringComparison]::Ordinal)) { continue }
            if($match) { throw 'Ambiguous release list.' }
            $match = $item
         }
         if($seen -eq $total) { break }
      }
   }
   return $match
}



<#
.SYNOPSIS
Require listeners to see the same published record and attachment identities as the publisher.
#>
function Assert-PublicRelease
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Context, [Parameter(Mandatory)] [object]$Release)

   $public = Find-ExactRelease -Context $Context -Anonymous
   if(!$public -or $public.id -ne $Release.id -or $public.name -cne $Release.name -or
      $public.target_commitish -cne $Release.target_commitish -or $public.prerelease -isnot [bool] -or
      $public.prerelease -ne $Release.prerelease -or $public.published_at -isnot [datetime] -or
      $public.published_at.ToUniversalTime() -ne $Release.published_at.ToUniversalTime() -or
      $public.body.Replace("`r`n", "`n") -cne $Release.body.Replace("`r`n", "`n"))
   {
      throw 'The public release is missing or differs from the published record.'
   }

   $assets = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
   foreach($asset in $Release.assets) { $assets.Add($asset.name, $asset) }
   foreach($asset in $public.assets)
   {
      $expected = $assets[$asset.name]
      if(!$expected -or $asset.uuid -cne $expected.uuid -or $asset.size -isnot [long] -or $asset.size -ne $expected.size)
      {
         throw 'The public release contains an unexpected or changed attachment.'
      }
      $null = $assets.Remove($asset.name)
   }
   if($assets.Count) { throw 'The public release is missing attachments.' }
}



<#
.SYNOPSIS
Re-read the release instead of assuming that the preceding write succeeded.
#>
function Get-ReleaseState
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Context)

   $spec = $Context.Spec
   $item = Find-ExactRelease $Context
   $remote = $null
   $id = 0L
   if($item)
   {
      # The listener only considers published releases with an ISO timestamp.
      if(!$item.draft -and (!$item.PSObject.Properties['published_at'] -or $item.published_at -isnot [datetime]))
      {
         throw 'Missing or invalid release publication time.'
      }
      $id = [long]$item.id
      if($item.target_commitish -cne $spec.target_commitish -or $item.name -cne $spec.name -or
         $item.body.Replace("`r`n", "`n") -cne $spec.body.Replace("`r`n", "`n"))
      {
         throw 'Conflicting release metadata or revision.'
      }
      if(!$item.draft) { Assert-PublicRelease $Context $item }
      $remote = @{
         Tag        = $item.tag_name
         Revision   = $item.target_commitish
         Prerelease = $item.prerelease
         Draft      = $item.draft
         Hashes     = Get-RemoteInventory $Context $item
      }
   }
   $inputs = $Context.Inputs
   $step = Get-UndaDraftStep @inputs -Remote $remote
   [pscustomobject]@{ Id = $id; Action = $step.Action; Missing = $step.Missing; Channel = $step.Channel }
}



<#
.SYNOPSIS
Create a draft or resume a matching one. Never replace or delete any asset.
#>
function Invoke-DraftUpload
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [hashtable]$Context)

   $token = $Context.Token
   $state = Get-ReleaseState $Context
   if($state.Action -ceq 'Complete') { return $state }
   if($state.Action -ceq 'CreateDraft')
   {
      Assert-ReleaseAttempt $Context
      $new = Invoke-ReleaseRequest $token '/releases' -Method POST -Json $Context.Spec
      $state = Get-ReleaseState $Context
      if(!$new.draft -or $state.Id -ne $new.id -or $state.Action -cne 'Resume')
      {
         throw 'Could not confirm the new private release draft.'
      }
   }
   $id = $state.Id
   foreach($name in $state.Missing)
   {
      $file = Get-Item -LiteralPath $Context.Files[$name].FullName
      if($file.LinkType -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $Context.Inputs.Expected[$name])
      {
         throw 'A verified release asset changed before upload.'
      }
      Assert-ReleaseAttempt $Context
      $null = Invoke-ReleaseRequest $token "/releases/$id/assets?name=$name" -Method POST -Upload $file
   }
   $verified = Get-ReleaseState $Context
   if($verified.Id -ne $id -or $verified.Action -cne 'Ready') { throw 'Release draft remains incomplete.' }
   $null = Get-ReleaseAuthority $Context
   $null = Invoke-ReleaseRequest $token "/releases/$id" -Method PATCH -Json @{ draft = $false }
   $final = Get-ReleaseState $Context
   if($final.Id -ne $id -or $final.Action -cne 'Complete') { throw 'Publication could not be verified.' }
   return $final
}



<#
.SYNOPSIS
Publish one verified Windows build to the public repository from a trusted tag workflow.
.DESCRIPTION
Use a release-job-only secure token. Serialize each channel on the Windows publisher.
A failure after upload requires retrying with the identical staging directory and tag.
#>
function Publish-UndaRelease
{
   [CmdletBinding(SupportsShouldProcess)]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [string]$Ref,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowAttempt,
      [Parameter(Mandatory)] [ValidateRange(1, [long]::MaxValue)] [long]$WorkflowRun,
      [Parameter(Mandatory)] [securestring]$Token,
      [Parameter(Mandatory)] [string]$ExpectedSubject,
      [Parameter(Mandatory)] [hashtable]$Trust,
      [string]$SigningModule = (Join-Path $PSScriptRoot '../../standards/tools/WindowsSigning.psm1')
   )

   if(!$Ref.StartsWith('refs/tags/', [StringComparison]::Ordinal)) { throw 'Unknown release ref.' }
   $tag = $Ref.Substring(10)
   $product = Get-UndaRelease $tag
   $context = @{
      Tag             = $tag
      Token           = $Token
      Product         = $product
      Trust           = $Trust
      Revision        = $Revision
      WorkflowRun     = $WorkflowRun
      WorkflowAttempt = $WorkflowAttempt
   }
   $lock = [Threading.Mutex]::new($false, "Global\Unda22-release-$($product.Channel)")
   $held = $false
   try
   {
      try { $held = $lock.WaitOne(0) }
      catch [Threading.AbandonedMutexException] { $held = $true }
      if(!$held) { throw 'Another release is using this channel.' }
      $checks = Get-ReleaseAuthority $context
      if(!$PSCmdlet.ShouldProcess("KofTwentyTwo/Unda22 $tag", 'Verify, stage and publish release')) { return }
      $sealed = Get-VerifiedAsset -Context $context -Run $Run -ExpectedSubject $ExpectedSubject -SigningModule $SigningModule
      $context.Files = $sealed.Files
      $expected = $sealed.Expected
      $context.Inputs = @{ Ref = $Ref; Revision = $Revision; MainRevision = $Revision; Checks = $checks; Expected = $expected }
      $context.Spec = @{
         name             = "$($product.Title) $($product.Version)"
         body             = "$(Get-UndaReleaseNote $product)`n`nCosign public key`n`n$($sealed.Key)`n`nCommit ``$Revision`` / SHA256SUMS ``$($expected.SHA256SUMS)``"
         tag_name         = $tag
         target_commitish = $Revision
         prerelease       = $product.Channel -cne 'stable'
         draft            = $true
      }
      Invoke-DraftUpload $context
   }
   finally
   {
      if($held) { $lock.ReleaseMutex() }
      $lock.Dispose()
   }
}

Export-ModuleMember -Function Get-UndaReleasePolicy, Assert-UndaSigningRun, Publish-UndaRelease
