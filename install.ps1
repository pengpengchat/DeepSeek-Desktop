<#
.SYNOPSIS
    Install, update, or uninstall DeepSeek Desktop on Windows (no admin rights required).

.DESCRIPTION
    Designed for both end users and AI agents:
      - Downloads a verified GitHub Release zip (or accepts a local zip via -FromLocal).
      - Verifies SHA256 against SHA256SUMS.txt / release-manifest.json.
      - Installs to %LOCALAPPDATA%\Programs\DeepSeekDesktop by default with atomic swap.
      - Ensures Microsoft Edge WebView2 Runtime is present.
      - Creates Start Menu shortcut and optionally Desktop shortcut / startup entry.
      - Writes install.json for machine-readable state.

.PARAMETER Repo
    GitHub repository in 'owner/name' form. Defaults to the 'repo' field in deploy.json.

.PARAMETER Version
    Release version without leading 'v', e.g. 1.1.0. Defaults to latest release.

.PARAMETER FromLocal
    Path to a local release zip (skips network download).

.PARAMETER InstallDir
    Target directory. Default: %LOCALAPPDATA%\Programs\DeepSeekDesktop.

.PARAMETER Silent
    Suppress interactive prompts (uses non-interactive WebView2 bootstrap).

.PARAMETER NoLaunch
    Do not launch the app after installation.

.PARAMETER NoWebView2Check
    Skip WebView2 Runtime detection/installation.

.PARAMETER AddDesktopShortcut
    Also create a Desktop shortcut.

.PARAMETER AddStartup
    Add DeepSeek Desktop to user startup (HKCU Run).

.PARAMETER Uninstall
    Remove the installed application and shortcuts (user chat data kept unless -PurgeData).

.PARAMETER PurgeData
    With -Uninstall, also remove %LOCALAPPDATA%\DeepSeekDesktop (WebView2 profile & settings).

.PARAMETER SkipHashCheck
    Skip SHA256 verification (not recommended; for offline test zips only).

.PARAMETER ResultJson
    Write a structured JSON result to this path (useful for agents).

.EXAMPLE
    irm https://raw.githubusercontent.com/OWNER/DeepSeek-Desktop/main/install.ps1 | iex

.EXAMPLE
    .\install.ps1 -Repo OWNER/DeepSeek-Desktop -Version 1.1.0 -Silent -AddDesktopShortcut

.EXAMPLE
    .\install.ps1 -FromLocal .\dist\DeepSeekDesktop-1.1.0-win.zip -InstallDir "$env:TEMP\dsd-test" -Silent -NoLaunch

.EXAMPLE
    .\install.ps1 -Uninstall -Silent
#>
[CmdletBinding()]
param(
    [string]$Repo = '',
    [string]$Version = '',
    [string]$FromLocal = '',
    [string]$InstallDir = '',
    [switch]$Silent,
    [switch]$NoLaunch,
    [switch]$NoWebView2Check,
    [switch]$AddDesktopShortcut,
    [switch]$AddStartup,
    [switch]$Uninstall,
    [switch]$PurgeData,
    [switch]$SkipHashCheck,
    [string]$ResultJson = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = $PSScriptRoot
function Write-Step([string]$msg) { Write-Host "[INSTALL] $msg" -ForegroundColor Cyan }
function Write-Ok([string]$msg)   { Write-Host "[INSTALL] OK  $msg" -ForegroundColor Green }
function Write-Warn([string]$msg) { Write-Host "[INSTALL] WARN $msg" -ForegroundColor Yellow }
function Write-Fail([string]$msg) { Write-Host "[INSTALL] ERR $msg" -ForegroundColor Red; throw $msg }

function New-Result([string]$status, [string]$message) {
    return [ordered]@{
        status      = $status
        message     = $message
        version     = $Version
        install_dir = $InstallDir
        repo        = $Repo
        timestamp   = (Get-Date).ToUniversalTime().ToString('o')
    }
}

function Emit-Result($result) {
    if (-not [string]::IsNullOrWhiteSpace($ResultJson)) {
        $json = $result | ConvertTo-Json -Depth 5
        [System.IO.File]::WriteAllText($ResultJson, $json, (New-Object System.Text.UTF8Encoding($false)))
    }
}

# ---- Read deploy.json defaults ----
$Deploy = $null
$DeployPath = Join-Path $Root 'deploy.json'
if (Test-Path $DeployPath) {
    try { $Deploy = Get-Content -LiteralPath $DeployPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
}
if ([string]::IsNullOrWhiteSpace($Repo) -and $Deploy -and $Deploy.repo) { $Repo = $Deploy.repo }
if (-not [string]::IsNullOrWhiteSpace($Version)) { $Version = $Version.TrimStart('v', 'V') }

# ---- Validate install dir ----
if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    if ($Deploy -and $Deploy.install_dir_default) {
        $InstallDir = $Deploy.install_dir_default.Replace('%LOCALAPPDATA%', $env:LOCALAPPDATA)
    }
    else {
        $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\DeepSeekDesktop'
    }
}
$InstallDir = [System.IO.Path]::GetFullPath($InstallDir)
$safeRoot = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs'))
$lowerDir = $InstallDir.TrimEnd('\').ToLowerInvariant()
if ($lowerDir -eq 'c:\' -or $lowerDir -eq $env:USERPROFILE.ToLowerInvariant() -or
    $lowerDir -eq $env:SystemRoot.ToLowerInvariant() -or
    $lowerDir -eq $safeRoot.ToLowerInvariant()) {
    Write-Fail "Refusing to use a dangerous install directory: $InstallDir"
}

function Stop-RunningApp([string]$targetDir) {
    try {
        $target = $targetDir.TrimEnd('\').ToLowerInvariant()
        $procs = Get-CimInstance Win32_Process -Filter "Name='DeepSeekDesktop.exe'" -ErrorAction SilentlyContinue
        foreach ($p in $procs) {
            $exe = $p.ExecutablePath
            if ($exe -and $exe.ToLowerInvariant().StartsWith($target)) {
                Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
                Write-Step "Stopped running instance (PID $($p.ProcessId))"
            }
        }
    }
    catch { }
}

# ---- Uninstall ----
if ($Uninstall) {
    Write-Step "Uninstalling from $InstallDir"
    Stop-RunningApp $InstallDir
    if (Test-Path $InstallDir) { Remove-Item -LiteralPath $InstallDir -Recurse -Force }
    $lnkStart = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\DeepSeek Desktop.lnk'
    $lnkDesk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'DeepSeek Desktop.lnk'
    foreach ($lnk in @($lnkStart, $lnkDesk)) { if (Test-Path $lnk) { Remove-Item -LiteralPath $lnk -Force } }
    Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'DeepSeekDesktop' -ErrorAction SilentlyContinue

    $dataDir = Join-Path $env:LOCALAPPDATA 'DeepSeekDesktop'
    if ($PurgeData -and (Test-Path $dataDir)) {
        Remove-Item -LiteralPath $dataDir -Recurse -Force
        Write-Step 'Removed local WebView2 profile & settings'
    }
    $res = New-Result 'uninstalled' 'DeepSeek Desktop removed'
    Write-Ok 'Uninstall complete'
    Emit-Result $res
    return
}

function Test-WebView2Runtime {
    $keys = @(
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
        'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
    )
    foreach ($k in $keys) {
        try {
            $item = Get-ItemProperty -Path $k -ErrorAction Stop
            if ($item.pv) { return $item.pv }
        }
        catch { }
    }
    return $null
}

function Install-WebView2Runtime {
    $url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703'
    $boot = Join-Path $env:TEMP 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
    Write-Step 'WebView2 Runtime not detected; downloading official bootstrapper...'
    try {
        Invoke-WebRequest -Uri $url -OutFile $boot -UseBasicParsing
        Write-Step 'Installing WebView2 Runtime silently...'
        $p = Start-Process -FilePath $boot -ArgumentList '/silent /install' -Wait -PassThru -NoNewWindow
        if ($p.ExitCode -ne 0) { Write-Warn "WebView2 bootstrap returned $($p.ExitCode); continuing anyway" }
        Remove-Item -LiteralPath $boot -Force -ErrorAction SilentlyContinue
    }
    catch {
        Write-Warn "Automatic WebView2 install failed: $($_.Exception.Message)"
        Write-Warn "Install manually: $url"
    }
}

function Set-Shortcut([string]$path, [string]$target, [string]$description) {
    try {
        $ws = New-Object -ComObject WScript.Shell
        $sc = $ws.CreateShortcut($path)
        $sc.TargetPath = $target
        $sc.WorkingDirectory = Split-Path $target -Parent
        $sc.Description = $description
        $sc.IconLocation = $target
        $sc.Save()
        Write-Ok "Shortcut: $path"
    }
    catch { Write-Warn "Could not create shortcut $path : $($_.Exception.Message)" }
}

# ---- Resolve download source ----
$zipPath = ''
$expectedHash = ''
$manifest = $null

if (-not [string]::IsNullOrWhiteSpace($FromLocal)) {
    if (-not (Test-Path -LiteralPath $FromLocal)) { Write-Fail "Local zip not found: $FromLocal" }
    $zipPath = (Resolve-Path -LiteralPath $FromLocal).Path
    $localSums = Join-Path (Split-Path $zipPath -Parent) 'SHA256SUMS.txt'
    if (Test-Path $localSums) {
        $line = Select-String -LiteralPath $localSums -Pattern ([regex]::Escape([System.IO.Path]::GetFileName($zipPath)) + '$') | Select-Object -First 1
        if ($line) { $expectedHash = ($line.Line -split '\s+')[0].ToLowerInvariant() }
    }
    $localManifest = Join-Path (Split-Path $zipPath -Parent) 'release-manifest.json'
    if (Test-Path $localManifest) {
        try { $manifest = Get-Content -LiteralPath $localManifest -Raw -Encoding UTF8 | ConvertFrom-Json } catch { }
        if ($manifest -and $manifest.sha256 -and -not $expectedHash) { $expectedHash = $manifest.sha256.ToLowerInvariant() }
    }
}
else {
    if ([string]::IsNullOrWhiteSpace($Repo) -or $Repo -eq 'OWNER/DeepSeek-Desktop') {
        Write-Fail 'Set -Repo owner/name or edit deploy.json before downloading from GitHub.'
    }
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        $asset = "DeepSeekDesktop-$Version-win.zip"
        $base = "https://github.com/$Repo/releases/download/v$Version"
    }
    else {
        $api = "https://api.github.com/repos/$Repo/releases/latest"
        Write-Step "Resolving latest release from $api"
        $headers = @{ 'User-Agent' = 'DeepSeekDesktop-Installer' }
        $release = Invoke-RestMethod -Uri $api -Headers $headers
        $Version = $release.tag_name.TrimStart('v', 'V')
        $asset = ($release.assets | Where-Object { $_.name -like '*-win.zip' } | Select-Object -First 1).name
        if (-not $asset) { Write-Fail "No -win.zip asset in release $($release.tag_name)" }
        $base = "https://github.com/$Repo/releases/download/$($release.tag_name)"
    }

    $zipPath = Join-Path $env:TEMP $asset
    $sumsPath = Join-Path $env:TEMP ("$($asset).SHA256SUMS.txt")
    $manifestPath = Join-Path $env:TEMP 'DeepSeekDesktop-release-manifest.json'

    Write-Step "Downloading $base/$asset"
    Invoke-WebRequest -Uri "$base/$asset" -OutFile $zipPath -UseBasicParsing
    try {
        Invoke-WebRequest -Uri "$base/SHA256SUMS.txt" -OutFile $sumsPath -UseBasicParsing
        $line = Select-String -LiteralPath $sumsPath -Pattern ([regex]::Escape($asset) + '$') | Select-Object -First 1
        if ($line) { $expectedHash = ($line.Line -split '\s+')[0].ToLowerInvariant() }
    }
    catch { Write-Warn 'SHA256SUMS.txt not available on this release' }
    try {
        Invoke-WebRequest -Uri "$base/release-manifest.json" -OutFile $manifestPath -UseBasicParsing
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($manifest.sha256 -and -not $expectedHash) { $expectedHash = $manifest.sha256.ToLowerInvariant() }
    }
    catch { }
}

# ---- Verify hash ----
$actualHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
if (-not $SkipHashCheck) {
    if ([string]::IsNullOrWhiteSpace($expectedHash)) {
        Write-Fail 'No SHA256 checksum available. Pass -SkipHashCheck only if you trust this local zip.'
    }
    if ($actualHash -ne $expectedHash) {
        Write-Fail "SHA256 mismatch! expected=$expectedHash actual=$actualHash"
    }
    Write-Ok "SHA256 verified: $actualHash"
}
else { Write-Warn 'SHA256 verification skipped' }

# ---- Stage & atomic swap ----
# Staging lives beside the install dir (not inside it) so moving the old install
# away never takes the staged payload with it.
$installParent = Split-Path $InstallDir -Parent
if (-not (Test-Path $installParent)) { New-Item -ItemType Directory -Force -Path $installParent | Out-Null }
$stageDir = Join-Path $installParent ('.staging-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
$wasInstalled = Test-Path $InstallDir
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $stageDir)
    $exe = Join-Path $stageDir 'DeepSeekDesktop.exe'
    if (-not (Test-Path $exe)) { Write-Fail 'Zip does not contain DeepSeekDesktop.exe' }
    if (-not (Test-Path (Join-Path $stageDir 'runtimes'))) { Write-Warn 'Zip has no runtimes folder; WebView2Loader may be missing' }

    Stop-RunningApp $InstallDir
    $backupDir = $null
    if ($wasInstalled) {
        $backupDir = Join-Path $installParent ('.backup-' + [Guid]::NewGuid().ToString('N'))
        Move-Item -LiteralPath $InstallDir -Destination $backupDir
    }
    try {
        Move-Item -LiteralPath $stageDir -Destination $InstallDir
        if ($backupDir) { Remove-Item -LiteralPath $backupDir -Recurse -Force -ErrorAction SilentlyContinue }
    }
    catch {
        if ($backupDir -and (Test-Path $backupDir)) { Move-Item -LiteralPath $backupDir -Destination $InstallDir }
        throw
    }
}
finally {
    if (Test-Path $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force -ErrorAction SilentlyContinue }
}

# ---- Resolve version for local installs ----
if ([string]::IsNullOrWhiteSpace($Version)) {
    if ($manifest -and $manifest.version) { $Version = [string]$manifest.version }
    elseif ([System.IO.Path]::GetFileName($zipPath) -match 'DeepSeekDesktop-(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)-win\.zip') {
        $Version = $Matches[1]
    }
    $verFile = Join-Path $InstallDir 'VERSION'
    if ([string]::IsNullOrWhiteSpace($Version) -and (Test-Path $verFile)) {
        $Version = (Get-Content -LiteralPath $verFile -Raw).Trim()
    }
}

# ---- Record install state ----
$installExe = Join-Path $InstallDir 'DeepSeekDesktop.exe'
$installState = [ordered]@{
    version     = $Version
    installed_at = (Get-Date).ToUniversalTime().ToString('o')
    sha256      = $actualHash
    repo        = $Repo
    install_dir = $InstallDir
}
[System.IO.File]::WriteAllText(
    (Join-Path $InstallDir 'install.json'),
    ($installState | ConvertTo-Json -Depth 4),
    (New-Object System.Text.UTF8Encoding($false))
)

# ---- Shortcuts & startup ----
$lnkStart = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\DeepSeek Desktop.lnk'
New-Item -ItemType Directory -Force -Path (Split-Path $lnkStart -Parent) | Out-Null
Set-Shortcut $lnkStart $installExe 'DeepSeek Desktop - chat.deepseek.com wrapper'
if ($AddDesktopShortcut) {
    Set-Shortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) 'DeepSeek Desktop.lnk') $installExe 'DeepSeek Desktop'
}
if ($AddStartup) {
    New-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'DeepSeekDesktop' `
        -Value "`"$installExe`"" -PropertyType String -Force | Out-Null
    Write-Ok 'Startup entry added'
}

# ---- WebView2 ----
if (-not $NoWebView2Check) {
    $wv2 = Test-WebView2Runtime
    if ($wv2) { Write-Ok "WebView2 Runtime: $wv2" }
    else { Install-WebView2Runtime }
}
else { Write-Step 'WebView2 check skipped' }

# ---- Refresh shell icon cache (non-disruptive) ----
try { & ie4uinit.exe -show 2>$null } catch { }

$res = New-Result 'installed' "DeepSeek Desktop $Version installed"
$res.sha256 = $actualHash
$res.exe = $installExe
Write-Ok "Installed DeepSeek Desktop $Version to $InstallDir"

if (-not $NoLaunch) {
    Start-Process -FilePath $installExe -WorkingDirectory $InstallDir
    Write-Ok 'Launched'
}
Emit-Result $res
