# Builds the Borderless Computing release: one setup.exe (the app's MSI, the Secure Desktop MSI and the game-device
# prerequisites, all inside it) and its checksum. From v0.5.4 there is no separate MSI or portable zip (user's call);
# the inner MSIs are kept in artifacts\installer for local testing.
# Usage: pwsh ./build-release.ps1        Output: artifacts\release\
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$label = '0.5.6-beta'
$publish = Join-Path $PSScriptRoot 'artifacts\publish\BorderlessComputing'
$release = Join-Path $PSScriptRoot 'artifacts\release'

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force $release | Out-Null
# Only this version's files belong in the release folder (and its checksums).
Get-ChildItem $release -File | Remove-Item -Force

# Fourth version part = commit count, so every commit's files are newer than the last build's. Windows Installer
# keeps an installed file whose version is the same, so rebuilt setups with an unchanged version used to keep old files.
$revision = (git rev-list --count HEAD).Trim()
$fileVersion = "$($label.Split('-')[0]).$revision"
$common = @('-c', 'Release', "-p:FileVersion=$fileVersion", '-r', 'win-x64', '--self-contained', 'true', '-p:Platform=x64',
            '-p:DebugType=none', '-p:SatelliteResourceLanguages=en', '-o', $publish)
dotnet publish src/BorderlessComputing/BorderlessComputing.csproj @common
if ($LASTEXITCODE) { throw 'publish (app) failed' }
dotnet publish src/BorderlessComputing.Helper/BorderlessComputing.Helper.csproj @common
if ($LASTEXITCODE) { throw 'publish (helper) failed' }

# Rebuild: WiX sees no change when only the version differs, and would put an older package in the setup.
dotnet build installer/BorderlessComputing.Installer.wixproj -t:Rebuild -c Release -p:PublishDir=$publish -p:ProductVersionLabel=$label -p:ProductVersion=$fileVersion
if ($LASTEXITCODE) { throw 'installer build failed' }
dotnet build installer/User/BorderlessComputing.User.Installer.wixproj -t:Rebuild -c Release -p:ProductVersionLabel=$label -p:ProductVersion=$fileVersion
if ($LASTEXITCODE) { throw 'per-user installer build failed' }

# Game-device prerequisites for the setup bundle: official signed installers, pinned by SHA-256.
$prereqs = Join-Path $PSScriptRoot 'installer\prereqs'
New-Item -ItemType Directory -Force $prereqs | Out-Null
$pinned = @(
    @{ Repo = 'nefarius/ViGEmBus'; Tag = 'v1.22.0';   File = 'ViGEmBus_1.22.0_x64_x86_arm64.exe'; Sha = '89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a' },
    @{ Repo = 'nefarius/HidHide';  Tag = 'v1.5.230.0'; File = 'HidHide_1.5.230_x64.exe';           Sha = 'f4bbbcb82e6258641b887c74bc81c4c5f66e4aa811808dfc304347687b7605f6' },
    @{ Repo = 'Ryochan7/FakerInput'; Tag = 'v0.1.1';  File = 'FakerInput_Setup_0.1.1_x64.msi';    Sha = '4c0aefb7340051a91d606776243298b5cd1143ef5508bbae6800c474f9ed0840' }
)
$sha = [System.Security.Cryptography.SHA256]::Create()
function Get-Sha256($path) {
    $stream = [System.IO.File]::OpenRead($path)
    try { ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLower() } finally { $stream.Dispose() }
}
foreach ($p in $pinned) {
    $path = Join-Path $prereqs $p.File
    if (-not (Test-Path $path)) {
        gh release download $p.Tag --repo $p.Repo --pattern $p.File --dir $prereqs
        if ($LASTEXITCODE) { throw "download of $($p.File) failed" }
    }
    if ((Get-Sha256 $path) -ne $p.Sha) { Remove-Item $path -Force; throw "$($p.File) does not match its pinned SHA-256" }
}

# Secure Desktop service: one self-contained, single-file exe in Program Files, installed by its own per-machine MSI.
$sdPublish = Join-Path $PSScriptRoot 'artifacts\publish\SecureDesktop'
if (Test-Path $sdPublish) { Remove-Item $sdPublish -Recurse -Force }
dotnet publish src/BorderlessComputing.SecureDesktop/BorderlessComputing.SecureDesktop.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 "-p:FileVersion=$fileVersion" -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:SatelliteResourceLanguages=en -o $sdPublish
if ($LASTEXITCODE) { throw 'publish (secure desktop) failed' }
dotnet build installer/SecureDesktop/BorderlessComputing.SecureDesktop.Installer.wixproj -t:Rebuild -c Release -p:PublishDir=$sdPublish -p:ProductVersionLabel=$label -p:ProductVersion=$fileVersion
if ($LASTEXITCODE) { throw 'secure desktop installer build failed' }

dotnet build installer/Bundle/BorderlessComputing.Bundle.wixproj -t:Rebuild -c Release -p:ProductVersionLabel=$label -p:ProductVersion=$fileVersion
if ($LASTEXITCODE) { throw 'setup bundle build failed' }

# Only setup.exe is released. Keep the inner MSIs (and build symbols) out of the release folder.
$parts = Join-Path $PSScriptRoot 'artifacts\installer'
New-Item -ItemType Directory -Force $parts | Out-Null
Get-ChildItem $release -File | Where-Object { $_.Extension -in '.msi', '.wixpdb', '.zip' } | Move-Item -Destination $parts -Force

Get-ChildItem $release -File | Where-Object { $_.Extension -eq '.exe' } | ForEach-Object {
    "$(Get-Sha256 $_.FullName)  $($_.Name)"
} | Set-Content (Join-Path $release 'SHA256SUMS.txt')
Get-ChildItem $release -File | Format-Table Name, @{n='MB';e={[math]::Round($_.Length / 1MB, 1)}}
