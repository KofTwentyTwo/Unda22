# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

<#
.SYNOPSIS
Sign one verified application in the protected job using Microsoft Artifact Signing.
.DESCRIPTION
Run after the credential-free preparation step. The server runs in this process.
Packaging helpers inherit neither a secret nor an authenticated Gitea token.
#>
[CmdletBinding()]
param(
   [Parameter(Mandatory)] [psobject]$Stage,
   [Parameter(Mandatory)] [string]$Tag,
   [Parameter(Mandatory)] [string]$SigningModule,
   [Parameter(Mandatory)] [long]$Attempt,
   [Parameter(Mandatory)] [securestring]$Token,
   [Parameter(Mandatory)] [securestring]$SigningKey
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/Delivery.psm1"
Import-Module "$PSScriptRoot/WindowsPackage.psm1"
Import-Module (Get-UndaSigningModule $SigningModule) -Scope Local
$work = (Get-Item -LiteralPath "$PSScriptRoot/../out/release").FullName
$client = "$work/client/bin/x64/Azure.CodeSigning.Dlib.dll"
$signTool = Get-WindowsSignTool
foreach($binary in $signTool, $client)
{
   $signature = Get-AuthenticodeSignature -LiteralPath $binary
   if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation,')
   {
      throw 'Invalid Microsoft signing tool.'
   }
}
if(!$SigningKey.Length -or !$env:AZURE_CLIENT_ID -or !$env:AZURE_TENANT_ID -or !$env:ARTIFACT_SIGNING_PROFILE -or
   !$env:ARTIFACT_SIGNING_ACCOUNT -or $env:ARTIFACT_SIGNING_ENDPOINT -notmatch '\Ahttps://[a-z0-9-]+\.codesigning\.azure\.net/?\z')
{
   throw 'Missing or invalid Microsoft Artifact Signing configuration.'
}
$metadata = "$work/metadata.json"
@{
   Endpoint               = $env:ARTIFACT_SIGNING_ENDPOINT
   CodeSigningAccountName = $env:ARTIFACT_SIGNING_ACCOUNT
   CertificateProfileName = $env:ARTIFACT_SIGNING_PROFILE
   ExcludeCredentials     = @(
      'WorkloadIdentityCredential', 'ManagedIdentityCredential', 'SharedTokenCacheCredential',
      'VisualStudioCredential', 'VisualStudioCodeCredential', 'AzurePowerShellCredential',
      'AzureCliCredential', 'AzureDeveloperCliCredential', 'InteractiveBrowserCredential'
   )
} | ConvertTo-Json | Set-Content -LiteralPath $metadata -Encoding utf8NoBOM

$env:UNDA_PIPE = 'unda22-' + [guid]::NewGuid().ToString('N')
$cancel = [Threading.CancellationTokenSource]::new()
$server = [PowerShell]::Create()
try
{
   $arguments = @{
      Name = $env:UNDA_PIPE; Run = $Stage.Run; Product = (Get-UndaRelease $Tag); Credential = $SigningKey
      SignTool = $signTool; Client = $client; Metadata = $metadata; Cancellation = $cancel.Token
   }
   $null = $server.AddCommand("$PSScriptRoot/Invoke-SignatureBroker.ps1").AddParameters($arguments)
   $operation = $server.BeginInvoke()
   try
   {
      & "$PSScriptRoot/Complete-Package.ps1" -Gitea -Tag $Tag -Run $Stage.Run -StageHash $Stage.StageHash `
         -BuildDirectory "$work/restore" -SigningModule $SigningModule -Token $Token -WorkflowAttempt $Attempt `
         -ExpectedSubject $env:ARTIFACT_SIGNING_SUBJECT -Signer "$PSScriptRoot/Request-Signature.ps1" `
         -SignerHash '024EDC040DE961E9B970332D5702C88729C67D432547EA3669A296AF4295E56B'
   }
   finally
   {
      $cancel.Cancel()
      $null = $server.EndInvoke($operation)
      if($server.HadErrors) { throw $server.Streams.Error[0] }
   }
}
finally
{
   $env:UNDA_PIPE = $null
   $server.Dispose()
   $cancel.Dispose()
}
