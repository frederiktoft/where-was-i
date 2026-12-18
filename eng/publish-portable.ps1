<#
.SYNOPSIS
    Builds the portable version of Where was I?: a zip with the desktop app and the CLI as self-contained
    single-file executables, so it runs on a machine without .NET.

.DESCRIPTION
    Publishes WhereWasI.GUI.exe (desktop) and wherewasi.exe (CLI) into one folder, adds the README, the LICENSE, the
    third-party notices and a "portable" marker file that keeps the settings next to the executables, then zips the folder and writes its SHA-256.
    Used by the release workflow and for local builds.

    Only English resources are included (the app is English; .NET's own messages in 13 other languages are left
    out), and the CLI is trimmed.

    WPF's native libraries and its mixed-mode DirectWriteForwarder.dll are published next to the desktop exe rather
    than inside it: they cannot be loaded from the bundle, and extracting them at startup would write about 140 MB
    to %TEMP% and slow the first start to several seconds.

.PARAMETER Version
    The version stamped into both executables (e.g. 1.2.0); also part of the zip's name.

.PARAMETER Runtime
    The .NET runtime identifier to build for. The desktop app is WPF, so this must be a Windows runtime.

.PARAMETER OutputDirectory
    Where the folder, zip and checksum go. Defaults to artifacts/portable in the repository.

.EXAMPLE
    ./eng/publish-portable.ps1 -Version 0.1.0
#>
[CmdletBinding()]
param(
    [string] $Version = '0.0.0-local',
    [ValidateSet('win-x64', 'win-arm64')]
    [string] $Runtime = 'win-x64',
    [string] $OutputDirectory = [IO.Path]::Combine($PSScriptRoot, '..', 'artifacts', 'portable')
)

$ErrorActionPreference = 'Stop'

$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$name = "WhereWasI-$Version-$Runtime"
$staging = Join-Path $OutputDirectory $name
$zip = "$staging.zip"

if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Path $staging -Force | Out-Null

# The CLI is trimmed (unused .NET code removed), which shrinks it from about 39 MB to 12 MB. The desktop app is not:
# WPF does not support trimming, because XAML and data binding use code that the trimmer cannot see being used.
$projects = [ordered]@{
    'src/WhereWasI.Desktop' = @()
    'src/WhereWasI.Cli'     = @('-p:PublishTrimmed=true')
}

foreach ($project in $projects.Keys) {
    $extra = $projects[$project]
    dotnet publish (Join-Path $repository $project) `
        --configuration Release `
        --runtime $Runtime `
        --self-contained `
        --output $staging `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:PublishDocumentationFile=false `
        -p:PublishReferencesDocumentationFiles=false `
        -p:SatelliteResourceLanguages=en `
        -p:Version=$Version `
        @extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish $project failed with exit code $LASTEXITCODE." }
}

Copy-Item (Join-Path $repository 'README.md') $staging
Copy-Item (Join-Path $repository 'LICENSE') $staging
Copy-Item (Join-Path $repository 'THIRD-PARTY-NOTICES.txt') $staging
Set-Content -Path (Join-Path $staging 'portable') -Encoding utf8 -Value @(
    'This file makes Where was I? keep its settings (settings.json) in this folder.'
    'To use %APPDATA%\WhereWasI\settings.json instead, delete this file and settings.json.'
)

Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$zip.sha256" -Encoding ascii -NoNewline -Value "$hash  $name.zip"

Get-ChildItem $staging | ForEach-Object { Write-Host ('{0,-28} {1,7:N1} MB' -f $_.Name, ($_.Length / 1MB)) }
Write-Host "Portable zip: $zip"
Write-Host "SHA-256: $hash"
