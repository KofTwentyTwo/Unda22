#Requires -Version 7.4
# Copyright (c) 2026 James Maes
# SPDX-License-Identifier: MIT

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

BeforeAll `
{
   $script:ProductXml = '<package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd"><metadata><id>Unda22</id><version>1.0.0</version><channel>stable</channel><rid>win-x64</rid><mainExe>Unda22.exe</mainExe></metadata></package>'
   $script:PackageByteGate = Join-Path $PSScriptRoot '../tools/Assert-PackageBytes.ps1'
   $script:BrandSource = Join-Path $PSScriptRoot '../src/Unda22/Assets/Brand'
   # Framework-dependent PowerShell uses the shared .NET runtime outside PSHOME.
   $script:RuntimeAssembly = [Reflection.Assembly]::Load('System.Runtime').Location
}

Describe 'Final package byte preservation' `
{
   BeforeEach `
   {
      $script:ByteFixture = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
      New-Item -ItemType Directory -Path "$script:ByteFixture/source", "$script:ByteFixture/portable/current", "$script:ByteFixture/full/lib/app" | Out-Null
      foreach($directory in @('source', 'portable/current', 'full/lib/app'))
      {
         $null = New-Item -ItemType Directory -Path "$script:ByteFixture/$directory/Assets"
         Copy-Item -LiteralPath $script:BrandSource -Destination "$script:ByteFixture/$directory/Assets/Brand" -Recurse
         Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../LICENSE') -Destination "$script:ByteFixture/$directory/LICENSE.txt"
         Copy-Item -LiteralPath $script:RuntimeAssembly -Destination "$script:ByteFixture/$directory/Runtime.dll"
      }
      $null = New-Item -ItemType Directory -Path "$script:ByteFixture/full/_rels"
      $null = New-Item -ItemType File -Path "$script:ByteFixture/portable/.portable"
      foreach($fixtureName in 'portable/Unda22.exe', 'portable/Update.exe', 'full/lib/app/Squirrel.exe', 'full/lib/app/Unda22_ExecutionStub.exe')
      {
         Copy-Item -LiteralPath $script:RuntimeAssembly -Destination "$script:ByteFixture/$fixtureName"
      }
      Copy-Item -LiteralPath "$script:BrandSource/app.ico" -Destination "$script:ByteFixture/full/setup.ico"
      foreach($fixtureName in 'full/[Content_Types].xml', 'full/_rels/.rels')
      {
         Set-Content -LiteralPath "$script:ByteFixture/$fixtureName" -Value 'fixture'
      }
      foreach($fixtureName in 'portable/current/sq.version', 'full/lib/app/sq.version', 'full/Unda22.nuspec')
      {
         Set-Content -LiteralPath "$script:ByteFixture/$fixtureName" -Value $script:ProductXml
      }
   }

   It 'rejects <Reason> repository license even if every archive agrees with the published folder' -ForEach @(
      @{ Reason = 'an omitted'; Omit = $true }
      @{ Reason = 'a changed'; Omit = $false }
   ) {
      foreach($directory in 'source', 'portable/current', 'full/lib/app')
      {
         $path = Join-Path $script:ByteFixture "$directory/LICENSE.txt"
         if($Omit) { Remove-Item -LiteralPath $path }
         else { Set-Content -LiteralPath $path -Value 'unrelated terms' }
      }
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*repository license*'
   }

   It 'rejects a stale <File> even if the runtime archives agree' -ForEach @(
      @{ File = 'app.ico' }
      @{ File = 'app-icon.svg' }
      @{ File = 'setup.ico' }
   ) {
      if($File -ceq 'setup.ico')
      {
         Set-Content -LiteralPath "$script:ByteFixture/full/setup.ico" -Value 'stale'
      }
      else
      {
         foreach($directory in 'source', 'portable/current', 'full/lib/app')
         {
            Set-Content -LiteralPath "$script:ByteFixture/$directory/Assets/Brand/$File" -Value 'stale'
         }
      }
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw "*brand*$File*"
   }

   It 'rejects generated unlisted archive names before any extraction' {
      $random = [Random]::new(22)
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      foreach($prefix in '../', 'current/../', '/root/', 'current//', 'CURRENT/', 'current/./', 'lib/app/', 'current\')
      {
         $portable = Join-Path $script:ByteFixture "$($random.Next()).zip"
         [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", $portable)
         $zip = [IO.Compression.ZipFile]::Open($portable, [IO.Compression.ZipArchiveMode]::Update)
         try { $null = $zip.CreateEntry("$prefix$($random.Next()).dll") }
         finally { $zip.Dispose() }
         { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive $portable -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*unexpected package entry*'
      }
   }

   It 'rejects identical but incorrect <Field> metadata in all three locations' -ForEach @(
      @{ Field = 'identity'; Old = '<id>Unda22</id>'; New = '<id>Unda22.dev</id>' }
      @{ Field = 'version'; Old = '1.0.0'; New = '0.9.0' }
      @{ Field = 'channel'; Old = 'stable'; New = 'dev' }
      @{ Field = 'architecture'; Old = 'win-x64'; New = 'win-arm64' }
      @{ Field = 'entry point'; Old = 'Unda22.exe'; New = 'Other.exe' }
      @{ Field = 'duplicate entry'; Old = '</metadata>'; New = '<channel>stable</channel></metadata>' }
   ) {
      foreach($fixtureName in 'portable/current/sq.version', 'full/lib/app/sq.version', 'full/Unda22.nuspec')
      {
         Set-Content -LiteralPath "$script:ByteFixture/$fixtureName" -Value $script:ProductXml.Replace($Old, $New)
      }
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*product metadata*'
   }

   It 'accepts exact source bytes with the actual Velopack archive prefixes' `
   {
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" | Should -BeLike 'Verified 4 published files*'
   }

   It 'requires generated helper <File>' -ForEach @(
      @{ File = 'portable/.portable' }
      @{ File = 'portable/Unda22.exe' }
      @{ File = 'portable/Update.exe' }
      @{ File = 'full/lib/app/Squirrel.exe' }
      @{ File = 'full/lib/app/Unda22_ExecutionStub.exe' }
      @{ File = 'full/Unda22.nuspec' }
   ) {
      # PowerShell treats the .portable fixture as hidden on Unix.
      Remove-Item -LiteralPath "$script:ByteFixture/$File" -Force
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*missing package entry*'
   }

   It 'rejects an empty updater' {
      Clear-Content -LiteralPath "$script:ByteFixture/portable/Update.exe"
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*empty package entry*'
   }

   It 'rejects divergent product metadata in <File>' -ForEach @(
      @{ File = 'full/Unda22.nuspec' }
      @{ File = 'full/lib/app/sq.version' }
      @{ File = 'portable/current/sq.version' }
   ) {
      Set-Content -LiteralPath "$script:ByteFixture/$File" -Value 'different'
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*metadata*'
   }

   It 'rejects changed framework bytes even when file length is unchanged' `
   {
      $changed = [IO.File]::ReadAllBytes("$script:ByteFixture/portable/current/Runtime.dll")
      $changed[0] = 0
      [IO.File]::WriteAllBytes("$script:ByteFixture/portable/current/Runtime.dll", $changed)
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*changed published bytes*Runtime.dll*'
   }

   It 'rejects a full package that omits a dependency' `
   {
      Remove-Item -LiteralPath "$script:ByteFixture/full/lib/app/Runtime.dll"
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*omits published file*Runtime.dll*'
   }

   It 'rejects unlisted runtime files added during packaging' `
   {
      Set-Content -LiteralPath "$script:ByteFixture/portable/current/extra.dll" -Value 'unexpected'
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*Unexpected package entry*extra.dll*'
   }

   It 'rejects a corrupt published executable header before comparing archives' `
   {
      $changed = [IO.File]::ReadAllBytes("$script:ByteFixture/source/Runtime.dll")
      $changed[0] = 0
      [IO.File]::WriteAllBytes("$script:ByteFixture/source/Runtime.dll", $changed)
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/portable", "$script:ByteFixture/portable.zip")
      [IO.Compression.ZipFile]::CreateFromDirectory("$script:ByteFixture/full", "$script:ByteFixture/full.nupkg")
      { & $script:PackageByteGate -Version '1.0.0' -PublishDirectory "$script:ByteFixture/source" -PortableArchive "$script:ByteFixture/portable.zip" -FullPackage "$script:ByteFixture/full.nupkg" } | Should -Throw '*Invalid published PE binary: Runtime.dll*'
   }
}
