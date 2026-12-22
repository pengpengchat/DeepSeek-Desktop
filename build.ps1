<#
.SYNOPSIS
    Build, package, and verify DeepSeek Desktop for GitHub Releases.

.DESCRIPTION
    Non-interactive, agent-friendly build entry point. Locates MSBuild automatically,
    builds Release, assembles a portable zip with only runtime-required files,
    and emits SHA256SUMS.txt, release-manifest.json and VERSION.

.PARAMETER Version
    Semantic version, e.g. 1.1.0. Defaults to AssemblyInformationalVersion in AssemblyInfo.cs.
    When specified, AssemblyInfo.cs is temporarily updated for the build and restored afterwards.

.PARAMETER Configuration
    MSBuild configuration (default: Release).

.PARAMETER OutDir
    Output directory (default: <repo>\dist).

.PARAMETER FromExisting
    Skip MSBuild and package files from an existing build directory (useful for packaging prebuilt output).

.PARAMETER SkipBuild
    Skip MSBuild and use the default output directory WindowsFormsApp1\bin\<Configuration>.

.PARAMETER NoRestore
    Skip the MSBuild Restore target.

.EXAMPLE
    .\build.ps1 -Version 1.1.0

.EXAMPLE
    .\build.ps1 -FromExisting .\WindowsFormsApp1\bin\Debug -Version 1.1.0
#>
[CmdletBinding()]
param(
    [string]$Version = '',
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [string]$OutDir = '',
    [string]$FromExisting = '',
    [switch]$SkipBuild,
    [switch]$NoRestore
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = $PSScriptRoot
$Csproj = Join-Path $Root 'WindowsFormsApp1\WindowsFormsApp1.csproj'
$AssemblyInfo = Join-Path $Root 'WindowsFormsApp1\Properties\AssemblyInfo.cs'
$DefaultBin = Join-Path $Root ("WindowsFormsApp1\bin\" + $Configuration)

if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $Root 'dist' }

function Write-Step([string]$msg) { Write-Host "[BUILD] $msg" -ForegroundColor Cyan }
function Write-Ok([string]$msg)   { Write-Host "[BUILD] OK  $msg" -ForegroundColor Green }
function Write-Fail([string]$msg) { Write-Host "[BUILD] ERR $msg" -ForegroundColor Red; throw $msg }

function Get-CurrentVersion {
    if (-not (Test-Path $AssemblyInfo)) { return '1.0.0' }
    $content = Get-Content -LiteralPath $AssemblyInfo -Raw -Encoding UTF8
    $m = [regex]::Match($content, 'AssemblyInformationalVersion\("([^"]+)"\)')
    if ($m.Success) { return $m.Groups[1].Value }
    return '1.0.0'
}

function Set-AssemblyVersion([string]$file, [string]$ver) {
    $content = Get-Content -LiteralPath $file -Raw -Encoding UTF8
    $four = "$ver.0"
    if ($ver -match '^\d+\.\d+\.\d+-') { $four = ($ver -split '-')[0] + '.0' }
    $content = [regex]::Replace($content, 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$four`")")
    $content = [regex]::Replace($content, 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$four`")")
    $content = [regex]::Replace($content, 'AssemblyInformationalVersion\("[^"]+"\)', "AssemblyInformationalVersion(`"$ver`")")
    [System.IO.File]::WriteAllText($file, $content, (New-Object System.Text.UTF8Encoding($true)))
}

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null
        if ($found) { return @($found)[0].Trim() }
    }
    $candidates = @(
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\amd64\MSBuild.exe')
    )
    foreach ($p in $candidates) { if (Test-Path $p) { return $p } }
    return $null
}

# ---- Resolve version ----
if ([string]::IsNullOrWhiteSpace($Version)) { $Version = Get-CurrentVersion }
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') {
    Write-Fail "Invalid semantic version: '$Version'"
}
Write-Step "Version: $Version | Configuration: $Configuration"

# ---- Resolve source build directory ----
$SourceBin = $DefaultBin
if (-not [string]::IsNullOrWhiteSpace($FromExisting)) {
    $SourceBin = (Resolve-Path -LiteralPath $FromExisting).Path
    $SkipBuild = $true
}

# ---- Build ----
if (-not $SkipBuild) {
    $msbuild = Find-MSBuild
    if (-not $msbuild) {
        Write-Fail 'MSBuild not found. Install Visual Studio 2022 / Build Tools, or use -FromExisting <dir>.'
    }
    Write-Step "MSBuild: $msbuild"

    $origAssemblyInfo = $null
    if ($Version -ne (Get-CurrentVersion)) {
        $origAssemblyInfo = [System.IO.File]::ReadAllText($AssemblyInfo, [System.Text.Encoding]::UTF8)
        Set-AssemblyVersion $AssemblyInfo $Version
        Write-Step "Temporarily stamped AssemblyInfo.cs to $Version"
    }

    try {
        # Restore and Build must be separate MSBuild invocations: NuGet-generated targets
        # (e.g. WebView2's runtimes\win-*\native\WebView2Loader.dll copy rules) are only
        # imported when the project is evaluated after obj\*.nuget.g.targets exists.
        if (-not $NoRestore) {
            & $msbuild $Csproj '/t:Restore' "/p:Configuration=$Configuration" '/p:Platform=AnyCPU' '/v:m' '/nologo'
            if ($LASTEXITCODE -ne 0) { Write-Fail "MSBuild Restore failed with exit code $LASTEXITCODE" }
        }
        & $msbuild $Csproj '/t:Build' "/p:Configuration=$Configuration" '/p:Platform=AnyCPU' '/v:m' '/nologo'
        if ($LASTEXITCODE -ne 0) { Write-Fail "MSBuild Build failed with exit code $LASTEXITCODE" }
    }
    finally {
        if ($origAssemblyInfo -ne $null) {
            [System.IO.File]::WriteAllText($AssemblyInfo, $origAssemblyInfo, (New-Object System.Text.UTF8Encoding($true)))
            Write-Step 'Restored AssemblyInfo.cs'
        }
    }
}

# ---- Collect runtime files ----
$exePath = Join-Path $SourceBin 'DeepSeekDesktop.exe'
if (-not (Test-Path $exePath)) { Write-Fail "Missing $exePath" }

$required = @(
    'DeepSeekDesktop.exe',
    'DeepSeekDesktop.exe.config',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'DeepSeek.ico',
    'deepseek-logo.png'
)
$files = @()
foreach ($name in $required) {
    $p = Join-Path $SourceBin $name
    if (-not (Test-Path $p)) { Write-Fail "Required runtime file missing: $name (in $SourceBin)" }
    $files += [pscustomobject]@{ Source = $p; Relative = $name }
}

# WebView2 native loader (runtimes/win-*/native/WebView2Loader.dll)
$runtimesDir = Join-Path $SourceBin 'runtimes'
if (Test-Path $runtimesDir) {
    Get-ChildItem -LiteralPath $runtimesDir -Recurse -File | ForEach-Object {
        $rel = 'runtimes\' + $_.FullName.Substring($runtimesDir.Length + 1)
        $files += [pscustomobject]@{ Source = $_.FullName; Relative = $rel }
    }
}
else {
    Write-Fail "Missing WebView2Loader runtime folder: $runtimesDir"
}

# ---- Stage package ----
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Force -Path $OutDir | Out-Null }

$pkgName = "DeepSeekDesktop-$Version-win"
$stageDir = Join-Path $OutDir $pkgName
if (Test-Path $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

foreach ($f in $files) {
    $dest = Join-Path $stageDir $f.Relative
    $destDir = Split-Path $dest -Parent
    if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Force -Path $destDir | Out-Null }
    Copy-Item -LiteralPath $f.Source -Destination $dest -Force
}

# Bundled metadata
Copy-Item -LiteralPath (Join-Path $Root 'LICENSE') -Destination (Join-Path $stageDir 'LICENSE.txt') -Force
Set-Content -LiteralPath (Join-Path $stageDir 'VERSION') -Value $Version -Encoding ASCII
@"
DeepSeek Desktop $Version (unofficial Windows wrapper for chat.deepseek.com)

Quick start:
  1. Extract all files to a folder (keep runtimes\ next to the exe).
  2. Run DeepSeekDesktop.exe, or use install.ps1 for shortcuts and auto-updates.
  3. Press Alt+Space to summon/hide the chat window.

Requires Microsoft Edge WebView2 Runtime (Evergreen):
  https://go.microsoft.com/fwlink/p/?LinkId=2124703

This software is MIT licensed and is not affiliated with DeepSeek.
"@ | Set-Content -LiteralPath (Join-Path $stageDir 'README.txt') -Encoding UTF8

# ---- Zip ----
$zipPath = Join-Path $OutDir ($pkgName + '.zip')
if (Test-Path $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipSize = (Get-Item -LiteralPath $zipPath).Length

# ---- Checksums & manifest ----
$sumLines = @("$zipHash  $pkgName.zip")
foreach ($f in $files) {
    $h = (Get-FileHash -LiteralPath (Join-Path $stageDir $f.Relative) -Algorithm SHA256).Hash.ToLowerInvariant()
    $sumLines += "$h  $($f.Relative.Replace('\', '/'))"
}
$sumsPath = Join-Path $OutDir 'SHA256SUMS.txt'
Set-Content -LiteralPath $sumsPath -Value ($sumLines -join "`n") -Encoding ASCII

$manifest = [ordered]@{
    name          = 'DeepSeek Desktop'
    version       = $Version
    configuration = $Configuration
    built_at      = (Get-Date).ToUniversalTime().ToString('o')
    artifact      = "$pkgName.zip"
    sha256        = $zipHash
    size_bytes    = $zipSize
    entry_point   = 'DeepSeekDesktop.exe'
    install_dir_default = '%LOCALAPPDATA%\Programs\DeepSeekDesktop'
    requirements  = @{
        os                 = 'Windows 10 1809+ / Windows 11'
        dotnet_framework   = '4.8 (pre-installed on Windows 10/11)'
        webview2_runtime   = 'Microsoft Edge WebView2 Runtime (Evergreen)'
        webview2_bootstrapper = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703'
    }
    files         = @($files | ForEach-Object { $_.Relative.Replace('\', '/') })
}
$manifestPath = Join-Path $OutDir 'release-manifest.json'
[System.IO.File]::WriteAllText(
    $manifestPath,
    ($manifest | ConvertTo-Json -Depth 5),
    (New-Object System.Text.UTF8Encoding($false))
)
Set-Content -LiteralPath (Join-Path $OutDir 'VERSION') -Value $Version -Encoding ASCII

Write-Ok "Package:     $zipPath ($zipSize bytes)"
Write-Ok "SHA256:      $zipHash"
Write-Ok "Checksums:   $sumsPath"
Write-Ok "Manifest:    $manifestPath"
Write-Host ($manifest | ConvertTo-Json -Depth 5) -ForegroundColor DarkGray
