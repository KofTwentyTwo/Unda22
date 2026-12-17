# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT
#Requires -Version 7.4

BeforeAll {
   Import-Module (Join-Path $PSScriptRoot '../tools/Delivery.psm1') -Force
   Import-Module (Join-Path $PSScriptRoot '../tools/ReleaseAttestation.psm1') -Force
}

Describe 'Windows release attestations' {
   BeforeEach {
      $script:root = (New-Item -ItemType Directory -Path (Join-Path $TestDrive ([guid]::NewGuid().ToString('N')))).FullName
      $script:release = Get-UndaRelease 'v1.0.0'
      $script:builder = "https://git.kof22.com/KofTwentyTwo/ci-workflows/src/commit/$('a' * 40)/.gitea/workflows/release.yaml"
      $script:files = foreach($name in @(
            'Unda22-stable-Setup.exe', 'Unda22-stable-Portable.zip', 'Unda22-1.0.0-stable-full.nupkg', 'releases.stable.json',
            'Unda22-1.0.0-setup.cdx.json', 'Unda22-1.0.0-portable.cdx.json', 'Unda22-1.0.0-full.cdx.json',
            'Unda22-1.0.0.build.json', 'Unda22-1.0.0.md', 'THIRD-PARTY-NOTICES.txt',
            'Unda22-stable.msi', 'Unda22-1.0.0-msi.cdx.json'
         ))
      {
         @{ name = $name; timestamp = '2026-12-17T05:00:00.000Z' } | ConvertTo-Json | Set-Content -LiteralPath "$root/$name"
         Get-Item -LiteralPath "$root/$name"
      }
      $script:inputs = @{ Assets = $files; Release = $release; Revision = 'b' * 40; WorkflowRun = 403; Builder = $builder }
      $script:plan = @(Get-UndaAttestationPlan @inputs)
      $script:directory = (New-Item -ItemType Directory -Path "$root/attestations").FullName
      $script:key = Join-Path $root 'fixture.pub'
      "-----BEGIN PUBLIC KEY-----|AA==|-----END PUBLIC KEY-----".Replace('|', [Environment]::NewLine) | Set-Content $key
      $script:params = @{ Inputs = $inputs; Directory = $directory; PublicKey = $key; KeyHash = (Get-FileHash $key).Hash }
      # Exercise statement reconstruction offline. Test-Package performs real Cosign checks.
      foreach($proof in $plan)
      {
         $bundle = @{
            mediaType    = 'application/vnd.dev.sigstore.bundle.v0.3+json'
            dsseEnvelope = @{
               payloadType = 'application/vnd.in-toto+json'
               signatures  = @(@{ sig = 'AA==' })
               payload     = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($proof.Content))
            }
         }
         $bundle | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$directory/$($proof.Name)"
      }
   }

   It 'binds all twelve primary downloads to one commit, tag and pinned builder regardless of input order' {
      $plan.Count | Should -Be 5
      $statement = $plan[0].Content | ConvertFrom-Json
      $statement._type | Should -BeExactly 'https://in-toto.io/Statement/v1'
      $statement.predicateType | Should -BeExactly 'https://slsa.dev/provenance/v1'
      $statement.predicate.runDetails.builder.id | Should -BeExactly $builder
      $statement.predicate.runDetails.metadata.invocationId | Should -BeExactly 'https://git.kof22.com/KofTwentyTwo/Unda22/actions/runs/403'
      $definition = $statement.predicate.buildDefinition
      $definition.externalParameters.ref | Should -BeExactly 'refs/tags/v1.0.0'
      $definition.resolvedDependencies[0].digest.gitCommit | Should -BeExactly $inputs.Revision
      $statement.subject.Count | Should -Be 12
      foreach($file in $files)
      {
         $subject = $statement.subject.Where({ $_.name -ceq $file.Name })
         $subject.Count | Should -Be 1
         $subject[0].digest.sha256 | Should -Be (Get-FileHash $file.FullName).Hash
      }
      [array]::Reverse($files)
      @(Get-UndaAttestationPlan @inputs)[0].Content | Should -BeExactly $plan[0].Content
   }

   It 'uses each inventory as the predicate for exactly its compiled artifact' {
      foreach($proof in $plan[1..4])
      {
         $statement = $proof.Content | ConvertFrom-Json
         $statement.predicateType | Should -BeExactly 'https://cyclonedx.org/bom'
         $statement.subject.Count | Should -Be 1
         $statement.subject[0].name | Should -BeExactly $proof.Subject.Name
         $statement.subject[0].digest.sha256 | Should -Be (Get-FileHash $proof.Subject.FullName).Hash
         $statement.predicate.name | Should -BeExactly $proof.Name.Replace('.sigstore', '')
      }
   }

   It 'refuses a changed <_> in the signed statement' -ForEach @('revision', 'workflow', 'builder', 'package', 'inventory') {
      $index = 0
      switch($_)
      {
         'revision' { $inputs.Revision = 'c' * 40 }
         'workflow' { $inputs.WorkflowRun = 405 }
         'builder' { $inputs.Builder = $builder.Replace('release.yaml', 'different.yaml') }
         'package' { Add-Content $files[0].FullName 'changed'; $index = 1 }
         'inventory' { Add-Content $files[4].FullName 'changed'; $index = 1 }
      }
      $module = Get-Module ReleaseAttestation
      $expected = @(Get-UndaAttestationPlan @inputs)[$index]
      $path = "$directory/$($expected.Name)"
      { & $module { param($Proof, $File) Assert-UndaStatement $Proof $File } $expected $path } | Should -Throw '*Unexpected attestation statement*'
   }

   It 'rejects <_> before invoking any verifier' -ForEach @('an unpinned builder', 'another host', 'a local stable signature', 'a local hosted builder', 'a short manifest') {
      $errorText = $_ -eq 'a short manifest' ? '*twelve primary*' : '*builder*'
      switch($_)
      {
         'an unpinned builder' { $inputs.Builder = $builder.Replace(('a' * 40), 'main') }
         'another host' { $inputs.Builder = $builder.Replace('git.kof22.com', 'outside.example') }
         'a local stable signature' { $inputs.WorkflowRun = 0; $inputs.Builder = 'urn:unda22:local-rehearsal' }
         'a local hosted builder' { $inputs.Builder = 'urn:unda22:local-rehearsal' }
         'a short manifest' { $inputs.Assets = $files[0..8] }
      }
      { Get-UndaAttestationPlan @inputs } | Should -Throw $errorText
   }

   It 'rejects the wrong key fingerprint' {
      $params.KeyHash = '0' * 64
      { Get-UndaVerifiedAttestation @params } | Should -Throw '*protected fingerprint*'
   }

   It 'requires the <_> bundle' -ForEach @('provenance', 'setup.cdx', 'portable.cdx', 'full.cdx', 'msi.cdx') {
      Remove-Item -LiteralPath "$directory/Unda22-1.0.0-$_.sigstore.json"
      { Get-UndaVerifiedAttestation @params } | Should -Throw '*unexpected release attestations*'
   }

   It 'does not accept a verification key in the attachment directory' {
      Copy-Item -LiteralPath $key -Destination $directory
      { Get-UndaVerifiedAttestation @params } | Should -Throw '*unexpected release attestations*'
   }
}
