# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/WindowsPackage.psm1"



<#
.SYNOPSIS
Bind the transfer to the attempt assigned at job start. A superseded job cannot adopt a newer attempt.
#>
function Get-UndaTransferIdentity
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [hashtable]$Origin,
      [Parameter(Mandatory)] [psobject]$Active,
      [Parameter(Mandatory)] [AllowEmptyString()] [string]$JobAttempt
   )

   if($JobAttempt -cnotmatch '\A[1-9][0-9]{0,17}\z' -or $Active.run_attempt -ne [long]$JobAttempt)
   {
      throw 'Missing or superseded release job attempt.'
   }
   if($Active.id -ne $Origin.workflowRun -or $Active.head_sha -cne $Origin.revision -or $Active.event -cne 'push' -or
      $Active.path -cne "release.yaml@refs/tags/$Tag" -or $Active.status -cne 'in_progress')
   {
      throw 'Unexpected workflow or inactive release.'
   }
   return @{ Gitea = $true; Tag = $Tag; WorkflowAttempt = [long]$JobAttempt }
}



<#
.SYNOPSIS
Validate a package against the checkout of the receiving job. Never trust paths from another host.
#>
function Assert-TransferOrigin
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [psobject]$Record,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [hashtable]$Origin,
      [long]$WorkflowAttempt
   )

   if($Record.tag -cne $Tag -or $Record.origin.revision -cne $Origin.revision -or
      $Record.origin.build -cne $Origin.build -or $Record.origin.dirty -isnot [bool] -or
      $Record.origin.dirty -ne $Origin.dirty -or $Record.origin.workflowRun -ne $Origin.workflowRun)
   {
      throw 'The package transfer does not match this checkout and workflow.'
   }
   if($Origin.workflowRun)
   {
      if($WorkflowAttempt -lt 1 -or $Record.workflowAttempt -isnot [long] -or $Record.workflowAttempt -ne $WorkflowAttempt)
      {
         throw 'The package transfer does not match this workflow attempt.'
      }
   }
   elseif($WorkflowAttempt) { throw 'A local rehearsal cannot claim a workflow attempt.' }
}



<#
.SYNOPSIS
Check local ownership and inventory on both sides of the handoff. Publication separately requires signatures.
#>
function Assert-TransferContent
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [string]$Revision,
      [switch]$Distribution
   )

   Assert-UndaVersion -PublishDirectory "$Run/app" -Version $Release.Version -Revision $Revision
   Assert-UndaCatalog -Run $Run -BeforeSigning:(!$Distribution)
   if($Distribution)
   {
      $setup, $portable, $full, $feed, $msi = Get-UndaPayload -Release $Release -Directory "$Run/artifacts"
      $null = Get-UndaEvidence -Release $Release -Directory "$Run/evidence" -Revision $Revision
      Assert-UndaHelperDigest -Run $Run -Release $Release -Installer $setup.FullName -Portable $portable.FullName -Full $full.FullName -Msi $msi.FullName
   }
}



<#
.SYNOPSIS
Limit the private hosted distribution to the public verification key and five expected Sigstore bundles.
#>
function Get-TransferProofLimit
{
   [CmdletBinding()]
   [OutputType([Collections.Generic.Dictionary[string, long]])]
   param([Parameter(Mandatory)] [psobject]$Release)

   $limits = [Collections.Generic.Dictionary[string, long]]::new([StringComparer]::Ordinal)
   $limits.Add('key.pub', 4096)
   foreach($kind in 'provenance', 'setup.cdx', 'portable.cdx', 'full.cdx', 'msi.cdx')
   {
      $limits.Add("attestations/$($Release.Id)-$($Release.Version)-$kind.sigstore.json", 8MB)
   }
   return $limits
}



<#
.SYNOPSIS
Allow only ordinary Windows filenames and the exact directories needed by this job.
#>
function Assert-TransferEntry
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Name,
      [switch]$Distribution,
      [Collections.Generic.Dictionary[string, long]]$Proofs,
      [long]$Length
   )

   if($Name -ceq 'catalog.json') { return }
   if($Name -ceq 'key.pub' -or $Name.StartsWith('attestations/', [StringComparison]::Ordinal))
   {
      if(!$Proofs -or !$Proofs.ContainsKey($Name) -or $Length -lt 1 -or $Length -gt $Proofs[$Name])
      {
         throw "Unexpected or invalid release proof entry $Name."
      }
      return
   }
   if(!$Name.StartsWith('app/', [StringComparison]::Ordinal) -and
      !($Distribution -and $Name -cmatch '\A(?:hooks|evidence|artifacts)/[^/]+\z'))
   {
      throw "Unexpected package transfer entry $Name."
   }
   foreach($part in $Name.Split('/'))
   {
      if($part -cnotmatch '\A[A-Za-z0-9_+-][A-Za-z0-9_+. -]*\z' -or $part -match '[. ]$' -or
         $part -match '^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)')
      {
         throw "Invalid Windows package entry $Name."
      }
   }
}



<#
.SYNOPSIS
Write one private job artifact without transferring absolute paths, scratch files or signing configuration.
.DESCRIPTION
Use StageHash for an application build. Use Distribution only after packaging.
Pass the returned SHA-256 to the next job separately from the ZIP.
#>
function Export-UndaTransfer
{
   [CmdletBinding(DefaultParameterSetName = 'Build')]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory, ParameterSetName = 'Build')] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$StageHash,
      [Parameter(Mandatory, ParameterSetName = 'Packed')] [switch]$Distribution,
      [long]$WorkflowAttempt,
      [switch]$Gitea
   )

   $root = (Get-Item -LiteralPath $Run).FullName
   $product = Get-UndaRelease -Tag $Tag
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   if(!$Distribution -and (Get-UndaStageDigest $root) -ne $StageHash) { throw 'The application stage changed.' }
   $stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
   Assert-TransferOrigin -Record $stage -Tag $Tag -Origin $origin -WorkflowAttempt $WorkflowAttempt
   Assert-TransferContent -Run $root -Release $product -Revision $origin.revision -Distribution:$Distribution
   $catalog = Get-Content -LiteralPath "$root/preserved.json" -Raw | ConvertFrom-Json
   $record = [ordered]@{
      tag          = $Tag
      origin       = $origin
      native       = Get-UndaNativeRecord -Probe $stage.native
      distribution = [bool]$Distribution
      files        = @($catalog | Select-Object relativePath, owned, sha256)
   }
   if($Gitea) { $record.workflowAttempt = $WorkflowAttempt }
   $proofs = if($Gitea -and $Distribution) { Get-TransferProofLimit $product }
   $folders = @('app')
   if($Distribution) { $folders += 'hooks', 'artifacts', 'evidence' }
   $files = foreach($folder in $folders)
   {
      $base = Get-Item -LiteralPath "$root/$folder"
      if($base.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked transfer folder.' }
      foreach($item in Get-ChildItem -LiteralPath $base.FullName -Recurse -Force)
      {
         if($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked transfer input.' }
         if(!$item.PSIsContainer) { $item }
      }
   }
   if($proofs)
   {
      if((Get-Item -LiteralPath "$root/attestations").Attributes -band [IO.FileAttributes]::ReparsePoint)
      {
         throw 'Linked transfer proof folder.'
      }
      # Pick individual public files. Never enumerate the signing workspace for keys.
      $proofFiles = foreach($name in $proofs.Keys)
      {
         $file = Get-Item -LiteralPath "$root/$name" -Force
         if($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid transfer proof.' }
         $file
      }
      $files = @($files) + @($proofFiles)
   }
   $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Archive)
   $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
   try
   {
      $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
      try
      {
         $writer = [IO.StreamWriter]::new($zip.CreateEntry('catalog.json').Open())
         try { $writer.Write(($record | ConvertTo-Json -Depth 5 -Compress)) }
         finally { $writer.Dispose() }
         foreach($item in $files)
         {
            $name = [IO.Path]::GetRelativePath($root, $item.FullName).Replace('\', '/')
            Assert-TransferEntry -Name $name -Distribution:$Distribution -Proofs $proofs -Length $item.Length
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $item.FullName, $name, [IO.Compression.CompressionLevel]::Fastest)
         }
      }
      finally { $zip.Dispose() }
      if(!$Distribution -and (Get-UndaStageDigest $root) -ne $StageHash) { throw 'The application stage changed during transfer.' }
      $stream.Position = 0
      return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
   }
   finally { $stream.Dispose() }
}



<#
.SYNOPSIS
Rebuild runner-local catalog paths from the extracted inventory. The signing decision stays with the verifier.
#>
function Write-LocalCatalog
{
   [CmdletBinding()]
   param([Parameter(Mandatory)] [string]$Root, [Parameter(Mandatory)] [psobject]$Record)

   $files = foreach($item in $Record.files)
   {
      $name = $item.relativePath
      Assert-TransferEntry -Name $name
      if($name -cnotmatch '\Aapp/.+\.(?i:dll|exe)\z') { throw 'Invalid binary catalog entry.' }
      [ordered]@{
         path         = [IO.Path]::GetFullPath("$Root/$name")
         relativePath = $name
         owned        = $item.owned
         sha256       = $item.sha256
      }
   }
   $files | ConvertTo-Json -AsArray | Set-Content -LiteralPath "$Root/preserved.json"
   $files | Where-Object { $_.owned } | ForEach-Object { $_.relativePath.Replace('/', '\') } | Set-Content -LiteralPath "$Root/owned.txt"
   $stage = [ordered]@{ tag = $Record.tag; origin = $Record.origin; native = Get-UndaNativeRecord -Probe $Record.native }
   if($Record.origin.workflowRun) { $stage.workflowAttempt = $Record.workflowAttempt }
   $stage | ConvertTo-Json | Set-Content -LiteralPath "$Root/stage.json"
}



<#
.SYNOPSIS
Restore a private artifact in a new workspace only after verifying its digest on the same open handle.
.DESCRIPTION
The expected digest comes from a trusted job output, never from the downloaded artifact.
Return a local StageHash and the catalog library hashes only for pre-signing packages. Distribution still requires signature verification.
#>
function Import-UndaTransfer
{
   [CmdletBinding()]
   [OutputType([pscustomobject])]
   param(
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$Digest,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Destination,
      [switch]$Distribution,
      [long]$WorkflowAttempt,
      [switch]$Gitea
   )

   $product = Get-UndaRelease -Tag $Tag
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   $stream = [IO.File]::OpenRead((Get-Item -LiteralPath $Archive).FullName)
   try
   {
      if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $Digest)
      {
         throw 'Package transfer digest mismatch.'
      }
      $stream.Position = 0
      $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
      try
      {
         $index = $zip.GetEntry('catalog.json')
         if(!$index -or $index.Length -gt 4MB) { throw 'Missing or oversized package catalog.' }
         $reader = [IO.StreamReader]::new($index.Open())
         try { $record = $reader.ReadToEnd() | ConvertFrom-Json }
         finally { $reader.Dispose() }
         if($record.distribution -isnot [bool] -or $record.distribution -ne [bool]$Distribution) { throw 'Incorrect transfer phase.' }
         Assert-TransferOrigin -Record $record -Tag $Tag -Origin $origin -WorkflowAttempt $WorkflowAttempt
         $proofs = if($Gitea -and $Distribution) { Get-TransferProofLimit $product }
         $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
         $size = 0L
         foreach($entry in $zip.Entries)
         {
            Assert-TransferEntry -Name $entry.FullName -Distribution:$Distribution -Proofs $proofs -Length $entry.Length
            $size += $entry.Length
            if(!$seen.Add($entry.FullName) -or $size -gt 2GB -or $seen.Count -gt 4096)
            {
               throw 'Duplicate or oversized transfer entry.'
            }
         }
         if($proofs)
         {
            foreach($name in $proofs.Keys)
            {
               if(!$seen.Contains($name)) { throw "Missing release proof $name." }
            }
         }
         $root = (New-Item -ItemType Directory -Path $Destination -ErrorAction Stop).FullName
         foreach($entry in $zip.Entries)
         {
            if($entry.FullName -ceq 'catalog.json') { continue }
            $path = Join-Path $root $entry.FullName
            $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $false)
         }
      }
      finally { $zip.Dispose() }
   }
   finally { $stream.Dispose() }

   Write-LocalCatalog -Root $root -Record $record
   Assert-TransferContent -Run $root -Release $product -Revision $origin.revision -Distribution:$Distribution
   if($Distribution) { return [pscustomobject]@{ Run = $root } }
   # Retain the verified pre-signing digests independently of the writable extraction.
   $hashes = @{}
   foreach($item in $record.files)
   {
      if($item.owned -and $item.relativePath.EndsWith('.dll', [StringComparison]::Ordinal))
      {
         $hashes[[IO.Path]::GetFileName($item.relativePath)] = $item.sha256.ToUpperInvariant()
      }
   }
   return [pscustomobject]@{ Run = $root; StageHash = Get-UndaStageDigest -Run $root; LibraryHashes = $hashes }
}



<#
.SYNOPSIS
Require unique passed results and the ordered file hashes emitted by the test process.
#>
function Assert-StagedResult
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Report,
      [Parameter(Mandatory)] [ValidateSet('Core', 'Graphics')] [string]$Suite,
      [Parameter(Mandatory)] [Collections.IDictionary]$Hashes,
      [Parameter(Mandatory)] [string[]]$Discovered,
      [string]$StagingReceipt
   )

   $required = Get-UndaSuiteMinimum
   if($Suite -eq 'Core')
   {
      $minimum = $required.Core
      $fixture = 'DistributionTests'
   }
   else
   {
      $minimum = $required.Warp
      $fixture = 'SceneTests'
   }
   $document = Assert-UndaTestRun -Path $Report -Minimum $minimum -StagingReceipt $StagingReceipt -PassThru
   $cases = $document.SelectNodes("//*[local-name()='UnitTestResult']")
   $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
   $receipt = @()
   foreach($case in $cases)
   {
      $inSuite = $case.testName.StartsWith("Unda22.$Suite.Tests.", [StringComparison]::Ordinal)
      if($case.outcome -cne 'Passed' -or !$inSuite -or !$names.Add($case.testName))
      {
         throw "Invalid staged $Suite test result."
      }
      if($case.testName -ceq "Unda22.$Suite.Tests.$fixture.ReportsLoadedLibraries")
      {
         $receipt = $case.SelectNodes("./*[local-name()='Output']/*[local-name()='StdOut']")
      }
   }
   if($names.Count -ne [int]$document.TestRun.ResultSummary.Counters.total)
   {
      throw "Invalid staged $Suite test count."
   }
   $expected = ($Hashes.Keys | ForEach-Object { "$_ $($Hashes[$_])" }) -join "`n"
   if($receipt.Count -ne 1 -or $receipt[0].InnerText.Trim().ReplaceLineEndings("`n") -cne $expected)
   {
      throw "Invalid staged $Suite library evidence."
   }
   if($names.Count -ne $Discovered.Count -or !$names.SetEquals($Discovered))
   {
      throw "Staged $Suite results do not match test discovery."
   }
}



<#
.SYNOPSIS
Check the extracted application and private test copies against the original transfer.
#>
function Assert-StagedFileHash
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string[]]$Directories,
      [Parameter(Mandatory)] [Collections.IDictionary]$Hashes
   )

   foreach($root in $Directories)
   {
      foreach($name in $Hashes.Keys)
      {
         if((Get-FileHash -LiteralPath "$root/$name" -Algorithm SHA256).Hash -cne $Hashes[$name])
         {
            throw "Changed staged binary $name in $root."
         }
      }
   }
}



<#
.SYNOPSIS
Run the Core and software graphics suites against private copies of the application libraries.
.DESCRIPTION
Pass the pre-signing transfer hashes and a fresh results directory. Discover tests from the
original test build before running the same harness with the transferred or portable DLLs.
#>
function Test-UndaStagedLibrary
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Application,
      [Parameter(Mandatory)] [hashtable]$LibraryHashes,
      [Parameter(Mandatory)] [string]$CoreTests,
      [Parameter(Mandatory)] [string]$GraphicsTests,
      [Parameter(Mandatory)] [string]$Results,
      [string]$StagingReceipt
   )

   $PSNativeCommandUseErrorActionPreference = $true
   $folder = (Get-Item -LiteralPath $Results).FullName
   $coreReport = $StagingReceipt ? 'update.trx' : 'Core.trx'
   $shared = @('Unda22.Core.dll', 'unda22_player.dll', 'unda22_engine.dll')
   $suites = @(
      @{ Name = 'Core'; Directory = $CoreTests; Report = $coreReport; Receipt = $StagingReceipt; Files = $shared }
      @{ Name = 'Graphics'; Directory = $GraphicsTests; Report = 'Graphics.trx'; Receipt = ''; Files = $shared + 'Unda22.Graphics.dll' }
   )
   $capture = $env:UNDA22_CAPTURE_DIR
   $package = $env:UNDA22_TEST_PACKAGE
   try
   {
      $env:UNDA22_CAPTURE_DIR = $null
      foreach($suite in $suites)
      {
         $name = $suite.Name
         $bin = Join-Path $folder "$name-tests"
         $report = Join-Path $folder $suite.Report
         $listing = Join-Path $folder "$name.list"
         if((Test-Path -LiteralPath $bin) -or (Test-Path -LiteralPath $report) -or (Test-Path -LiteralPath $listing))
         {
            throw 'Staged tests require a fresh workspace.'
         }
         Copy-Item -LiteralPath $suite.Directory -Destination $bin -Recurse
         $expected = [ordered]@{}
         foreach($file in $suite.Files)
         {
            $expected[$file] = $LibraryHashes[$file]
            Copy-Item -LiteralPath "$Application/$file" -Destination "$bin/$file" -Force
         }
         Assert-StagedFileHash -Directories $Application, $bin -Hashes $expected

         $env:UNDA22_TEST_PACKAGE = $suite.Receipt ? $package : $null
         $assembly = "Unda22.$name.Tests.dll"
         $filter = $name -ceq 'Graphics' ? (Get-UndaTestFilter) : 'Category!=Hardware'
         # PowerShell 7.4 preserves native stdout bytes on redirection. VSTest emits UTF-8
         # even when the runner's console code page cannot represent musical symbols.
         dotnet test "$($suite.Directory)/$assembly" --filter $filter --list-tests > $listing
         $listed = [IO.File]::ReadAllLines($listing, [Text.UTF8Encoding]::new($false, $true))
         $discovered = @($listed.Trim() | Where-Object { $_.StartsWith("Unda22.$name.Tests.", [StringComparison]::Ordinal) })
         dotnet test "$bin/$assembly" --filter $filter --logger "trx;LogFileName=$($suite.Report)" --results-directory $folder | Out-Host
         Assert-StagedResult -Report $report -Suite $name -Hashes $expected -Discovered $discovered -StagingReceipt $suite.Receipt
         Assert-StagedFileHash -Directories $Application, $bin -Hashes $expected
         Write-Information "Verified $($discovered.Count) $name tests and $($expected.Count) loaded libraries." -InformationAction Continue
      }
   }
   finally
   {
      $env:UNDA22_CAPTURE_DIR = $capture
      $env:UNDA22_TEST_PACKAGE = $package
   }
}



<#
.SYNOPSIS
Launch the transferred player and render the candidate with its exact engine in an isolated CLI folder.
#>
function Invoke-StageSuite
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [string]$Run,
      [Parameter(Mandatory)] [hashtable]$LibraryHashes,
      [switch]$Headless
   )

   $PSNativeCommandUseErrorActionPreference = $true
   $options = if($Headless) { @() } else { @('-Desktop', '-Player', (Join-Path $Run 'app/Unda22.exe')) }
   pwsh -NoProfile -NonInteractive -File "$PSScriptRoot/Test-Windows.ps1" @options | Out-Host
   $tests = (New-Item -ItemType Directory -Path "$Run/tests").FullName
   Test-UndaStagedLibrary -Application "$Run/app" -LibraryHashes $LibraryHashes -Results $tests `
      -CoreTests "$PSScriptRoot/../tests/Unda22.Core.Tests/bin/Release/net10.0" `
      -GraphicsTests "$PSScriptRoot/../tests/Unda22.Graphics.Tests/bin/Release/net10.0-windows"

   # Never copy the CLI into the app or replace the DLLs used by the source tests.
   $render = (New-Item -ItemType Directory -Path "$Run/render").FullName
   Copy-Item -LiteralPath "$PSScriptRoot/../out/windows-x64/Release/unda22.exe", "$Run/app/unda22_engine.dll" -Destination $render
   $proof = & "$PSScriptRoot/Test-BlueHour.ps1" -Full -Player "$render/unda22.exe"
   $report = [IO.Path]::ChangeExtension($proof.path, '.json')
   $take = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
   if($proof.status -cne 'passed' -or $proof.pcmSHA256 -cne $take.decodedSHA256 -or $take.seconds -ne 1800)
   {
      throw 'The staged application did not pass the full audio reference.'
   }
   return $take
}



<#
.SYNOPSIS
Return the original transfer digest only after the source, staged library and full audio checks pass.
.DESCRIPTION
Run on the verification host with a fresh destination. Keep the separate job output and
original archive for signing. Verification neither signs nor republishes the player.
#>
function Test-UndaTransfer
{
   [CmdletBinding()]
   [OutputType([string])]
   param(
      [Parameter(Mandatory)] [string]$Archive,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9A-Fa-f]{64}\z')] [string]$Digest,
      [Parameter(Mandatory)] [string]$Tag,
      [Parameter(Mandatory)] [string]$Destination,
      [long]$WorkflowAttempt,
      [switch]$Gitea
   )

   if($env:AZURE_CLIENT_SECRET) { throw 'Keep signing credentials out of verification.' }
   if(!$Gitea -and (Get-UndaRelease $Tag).Channel -cne 'dev') { throw 'Local verification requires a prerelease tag.' }
   $check = Import-UndaTransfer -Archive $Archive -Digest $Digest -Tag $Tag -Destination $Destination -Gitea:$Gitea -WorkflowAttempt $WorkflowAttempt
   $root = $check.Run
   $stage = Get-Content -LiteralPath "$root/stage.json" -Raw | ConvertFrom-Json
   $take = Invoke-StageSuite -Run $root -LibraryHashes $check.LibraryHashes -Headless:($Gitea -and (Get-Process -Id $PID).SessionId -eq 0)
   if((Get-UndaStageDigest -Run $root) -cne $check.StageHash) { throw 'The application stage changed during verification.' }
   if((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $Digest) { throw 'The archive changed during verification.' }
   if($take.engineSHA256 -cne (Get-FileHash -LiteralPath "$root/app/unda22_engine.dll").Hash -or
      $take.engine -ne $stage.native.engine -or $take.content -ne $stage.native.content)
   {
      throw 'The candidate render does not match the staged engine or content.'
   }
   $origin = Get-UndaPackageOrigin -Tag $Tag -Gitea:$Gitea
   Assert-TransferOrigin -Record $stage -Tag $Tag -Origin $origin -WorkflowAttempt $WorkflowAttempt
   return $Digest
}

Export-ModuleMember -Function Get-UndaTransferIdentity, Export-UndaTransfer, Import-UndaTransfer, Test-UndaTransfer, Test-UndaStagedLibrary
