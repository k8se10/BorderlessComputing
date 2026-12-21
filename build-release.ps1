# Builds the Borderless Computing release: self-contained app, MSI installer, portable zip and checksums.
# Usage: pwsh ./build-release.ps1        Output: artifacts\release\
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$label = '0.5.1-beta'
$publish = Join-Path $PSScriptRoot 'artifacts\publish\BorderlessComputing'
$release = Join-Path $PSScriptRoot 'artifacts\release'

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force $release | Out-Null
# Only this version's files belong in the release folder (and its checksums).
Get-ChildItem $release -File | Remove-Item -Force

$common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:Platform=x64',
            '-p:DebugType=none', '-p:SatelliteResourceLanguages=en', '-o', $publish)
dotnet publish src/BorderlessComputing/BorderlessComputing.csproj @common
if ($LASTEXITCODE) { throw 'publish (app) failed' }
dotnet publish src/BorderlessComputing.Helper/BorderlessComputing.Helper.csproj @common
if ($LASTEXITCODE) { throw 'publish (helper) failed' }

dotnet build installer/BorderlessComputing.Installer.wixproj -c Release -p:PublishDir=$publish -p:ProductVersionLabel=$label
if ($LASTEXITCODE) { throw 'installer build failed' }

$zip = Join-Path $release "BorderlessComputing-$label-x64-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $zip

$sha = [System.Security.Cryptography.SHA256]::Create()
Get-ChildItem $release -File | Where-Object { $_.Extension -in '.msi', '.zip' } | ForEach-Object {
    $stream = [System.IO.File]::OpenRead($_.FullName)
    try { $hash = ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLower() } finally { $stream.Dispose() }
    "$hash  $($_.Name)"
} | Set-Content (Join-Path $release 'SHA256SUMS.txt')
Get-ChildItem $release -File | Format-Table Name, @{n='MB';e={[math]::Round($_.Length / 1MB, 1)}}
