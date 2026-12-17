# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'



<#
.SYNOPSIS
Use the same pinned Windows x64 verifier on the rehearsal and publication hosts.
#>
function Get-UndaCosign
{
   [CmdletBinding()]
   [OutputType([string])]
   param()

   $folder = Join-Path $PSScriptRoot '../out/tools/cosign-3.1.6'
   $tool = Join-Path $folder 'cosign.exe'
   if(!(Test-Path -LiteralPath $tool))
   {
      $null = New-Item -ItemType Directory -Path $folder -Force
      Invoke-WebRequest 'https://github.com/sigstore/cosign/releases/download/v3.1.6/cosign-windows-amd64.exe' -OutFile $tool -TimeoutSec 180
   }
   if((Get-FileHash -LiteralPath $tool).Hash -ne '0a5abb35f16b18266d6f3991cb69f8933c4449c1eafb475ae57bde554b273ddf')
   {
      throw 'Cosign executable checksum mismatch.'
   }
   return (Get-Item -LiteralPath $tool).FullName
}



<#
.SYNOPSIS
Reconstruct the exact in-toto inputs for the shared signer and the independent publisher.
.DESCRIPTION
Supply the same validated ten files in both jobs. The publisher gets its builder identity
from protected configuration. Only the local rehearsal uses a zero run ID.
#>
function Get-UndaAttestationPlan
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [IO.FileInfo[]]$Assets,
      [Parameter(Mandatory)] [psobject]$Release,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-f]{40}\z')] [string]$Revision,
      [Parameter(Mandatory)] [long]$WorkflowRun,
      [Parameter(Mandatory)] [string]$Builder
   )

   $repository = 'https://git.kof22.com/KofTwentyTwo/Unda22'
   $stem = "$($Release.Id)-$($Release.Version)"
   $tag = "refs/tags/v$($Release.Version)"
   if($WorkflowRun -eq 0)
   {
      if($Builder -cne 'urn:unda22:local-rehearsal' -or $Release.Channel -cne 'dev') { throw 'Invalid local builder.' }
      $invocation = 'urn:unda22:unsigned'
   }
   else
   {
      if($WorkflowRun -lt 1 -or $Builder -cnotmatch '\Ahttps://git\.kof22\.com/KofTwentyTwo/ci-workflows/src/commit/[0-9a-f]{40}/\.gitea/workflows/[A-Za-z0-9_-]+\.ya?ml\z')
      {
         throw 'A pinned shared Gitea builder is required.'
      }
      $invocation = "$repository/actions/runs/$WorkflowRun"
   }
   if($Assets.Count -ne 12) { throw 'Expected twelve primary release files.' }
   $byName = [Collections.Generic.Dictionary[string, IO.FileInfo]]::new([StringComparer]::Ordinal)
   foreach($asset in $Assets) { $byName.Add($asset.Name, $asset) }
   [string[]]$names = $byName.Keys
   [array]::Sort($names, [StringComparer]::Ordinal)
   $subjects = [ordered]@{}
   foreach($name in $names)
   {
      $digest = (Get-FileHash -LiteralPath $byName[$name].FullName).Hash.ToLowerInvariant()
      $subjects[$name] = [ordered]@{ name = $name; digest = @{ sha256 = $digest } }
   }

   $statement = [ordered]@{
      _type         = 'https://in-toto.io/Statement/v1'
      subject       = @($subjects.Values)
      predicateType = 'https://slsa.dev/provenance/v1'
      predicate     = [ordered]@{
         buildDefinition = [ordered]@{
            buildType            = "$repository/src/commit/$Revision/docs/Windows-release-review.md#signing-and-publication"
            externalParameters   = [ordered]@{ repository = $repository; ref = $tag }
            resolvedDependencies = @([ordered]@{ uri = "git+$repository@$tag"; digest = @{ gitCommit = $Revision } })
         }
         runDetails      = [ordered]@{ builder = @{ id = $Builder }; metadata = @{ invocationId = $invocation } }
      }
   }
   @{
      Name    = "$stem-provenance.sigstore.json"
      Type    = $statement.predicateType
      Content = $statement | ConvertTo-Json -Depth 12 -Compress
      Subject = $byName[$names[0]]
   }

   $downloads = [ordered]@{
      setup    = "$($Release.Id)-$($Release.Channel)-Setup.exe"
      portable = "$($Release.Id)-$($Release.Channel)-Portable.zip"
      full     = "$stem-$($Release.Channel)-full.nupkg"
      msi      = "$($Release.Id)-$($Release.Channel).msi"
   }
   foreach($kind in $downloads.Keys)
   {
      $name = $downloads[$kind]
      $document = "$stem-$kind.cdx.json"
      if(!$byName.ContainsKey($name) -or !$byName.ContainsKey($document)) { throw "Missing attestation input for $kind." }
      $statement.subject = @($subjects[$name])
      $statement.predicateType = 'https://cyclonedx.org/bom'
      # Embed the exact JSON so timestamps, number formats and arbitrary properties survive.
      $statement.Remove('predicate')
      $header = $statement | ConvertTo-Json -Depth 6 -Compress
      $json = Get-Content -LiteralPath $byName[$document].FullName -Raw
      @{
         Name    = "$stem-$kind.cdx.sigstore.json"
         Type    = $statement.predicateType
         Content = $header.Substring(0, $header.Length - 1) + ',"predicate":' + $json.TrimEnd() + '}'
         Subject = $byName[$name]
      }
   }
}



<#
.SYNOPSIS
Check a signed statement against the trusted local reconstruction before accepting any bundle.
#>
function Assert-UndaStatement
{
   [CmdletBinding()]
   param(
      [Parameter(Mandatory)] [hashtable]$Expected,
      [Parameter(Mandatory)] [string]$Path
   )

   $bundle = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable
   $envelope = $bundle.dsseEnvelope
   $payload = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Expected.Content))
   if($bundle.mediaType -cne 'application/vnd.dev.sigstore.bundle.v0.3+json' -or
      $envelope.payloadType -cne 'application/vnd.in-toto+json' -or $envelope.signatures.Count -ne 1 -or
      $envelope.payload -isnot [string] -or ![StringComparer]::Ordinal.Equals($envelope.payload, $payload))
   {
      throw "Unexpected attestation statement for $($Expected.Name)."
   }
}



<#
.SYNOPSIS
Require five Cosign verifications against an independently supplied public key.
#>
function Get-UndaVerifiedAttestation
{
   [CmdletBinding()]
   [OutputType([hashtable])]
   param(
      [Parameter(Mandatory)] [hashtable]$Inputs,
      [Parameter(Mandatory)] [string]$Directory,
      [Parameter(Mandatory)] [string]$PublicKey,
      [Parameter(Mandatory)] [ValidatePattern('\A[0-9a-fA-F]{64}\z')] [string]$KeyHash
   )

   $PSNativeCommandUseErrorActionPreference = $true
   $key = Get-Item -LiteralPath $PublicKey
   if($key.LinkType -or $key.Length -gt 4096 -or (Get-FileHash -LiteralPath $key.FullName).Hash -ne $KeyHash)
   {
      throw 'The release verification key differs from the protected fingerprint.'
   }
   $pem = (Get-Content -LiteralPath $key.FullName -Raw).Trim()
   if($pem -cnotmatch '\A-----BEGIN PUBLIC KEY-----\r?\n[A-Za-z0-9+/=\r\n]+\r?\n-----END PUBLIC KEY-----\z')
   {
      throw 'Expected a PEM public verification key.'
   }
   $proofs = @(Get-UndaAttestationPlan @Inputs)
   $files = @(Get-ChildItem -LiteralPath $Directory -Force)
   if((Get-Item -LiteralPath $Directory).LinkType -or $files.Count -ne $proofs.Count -or $files.Where({
            $_.Name -cnotin $proofs.Name -or $_.PSIsContainer -or $_.LinkType -or !$_.Length -or $_.Length -gt 8MB
         }).Count)
   {
      throw 'Incomplete or unexpected release attestations.'
   }

   $tool = Get-UndaCosign
   $hashes = @{}
   foreach($item in ($proofs[0].Content | ConvertFrom-Json).subject) { $hashes.Add($item.name, $item.digest.sha256) }
   $root = [IO.Path]::GetTempFileName()
   $locks = [Collections.Generic.List[IO.FileStream]]::new()
   try
   {
      # Prevent replacement while Cosign reopens the key and the signed envelopes.
      $locks.Add([IO.File]::OpenRead($key.FullName))
      if((Get-FileHash -LiteralPath $key.FullName).Hash -ne $KeyHash) { throw 'The verification key changed.' }
      foreach($file in $files)
      {
         $locks.Add([IO.File]::OpenRead($file.FullName))
         $hashes.Add($file.Name, (Get-FileHash -LiteralPath $file.FullName).Hash)
      }
      # No public transparency service for private releases. Pin the public key externally.
      '{"mediaType":"application/vnd.dev.sigstore.trustedroot+json;version=0.1"}' | Set-Content -LiteralPath $root -Encoding utf8NoBOM
      foreach($proof in $proofs)
      {
         $path = Join-Path $Directory $proof.Name
         Assert-UndaStatement -Expected $proof -Path $path
         $PSNativeCommandUseErrorActionPreference = $false
         $null = & $tool verify-blob-attestation --key $key.FullName --trusted-root $root --insecure-ignore-tlog --type $proof.Type --bundle $path $proof.Subject.FullName 2>&1
         if($LASTEXITCODE -ne 0) { throw "Invalid Cosign signature for $($proof.Name)." }
      }
   }
   finally
   {
      foreach($stream in $locks) { $stream.Dispose() }
      Remove-Item -LiteralPath $root -Force
   }
   return @{ Files = $files; Key = $pem; Hashes = $hashes }
}

Export-ModuleMember -Function Get-UndaCosign, Get-UndaAttestationPlan, Get-UndaVerifiedAttestation
