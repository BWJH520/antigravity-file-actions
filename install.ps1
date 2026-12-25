$ErrorActionPreference = 'Stop'

$repo = 'BWJH520/antigravity-file-actions'
$apiUrl = "https://api.github.com/repos/$repo/releases/latest"
$dstDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\file-actions'
$tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('file-actions-install-' + [Guid]::NewGuid().ToString('N'))

try {
    Write-Host "[1/4] Checking latest release for $repo ..." -ForegroundColor Cyan
    $release = Invoke-RestMethod -Uri $apiUrl -Headers @{ 'User-Agent' = 'Antigravity-FileActions-Installer' } -TimeoutSec 20
    $asset = $release.assets | Where-Object { $_.name -like '*.zip' } | Select-Object -First 1
    if (-not $asset) {
        throw "No release zip asset found in $($release.tag_name)."
    }

    New-Item -ItemType Directory -Force -Path $tmpRoot | Out-Null
    $zipPath = Join-Path $tmpRoot $asset.name
    $extractDir = Join-Path $tmpRoot 'unpacked'

    Write-Host "[2/4] Downloading $($asset.name) ($($release.tag_name)) ..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zipPath -UseBasicParsing -TimeoutSec 60

    Write-Host "[3/4] Extracting archive ..." -ForegroundColor Cyan
    Expand-Archive -Path $zipPath -DestinationPath $extractDir -Force

    $srcPlugin = Join-Path $extractDir 'file-actions'
    if (-not (Test-Path (Join-Path $srcPlugin 'plugin.json'))) {
        throw 'Archive layout invalid: file-actions/plugin.json not found.'
    }

    Write-Host "[4/4] Installing to $dstDir ..." -ForegroundColor Cyan
    Get-Process file-actions-server -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 250

    if (Test-Path $dstDir) {
        Remove-Item -Path $dstDir -Recurse -Force
    }
    $pluginsParent = Split-Path -Parent $dstDir
    if (-not (Test-Path $pluginsParent)) {
        New-Item -ItemType Directory -Force -Path $pluginsParent | Out-Null
    }
    Copy-Item -Path $srcPlugin -Destination $dstDir -Recurse -Force

    Write-Host ""
    Write-Host "Done! Antigravity File Actions $($release.tag_name) installed to:" -ForegroundColor Green
    Write-Host "  $dstDir"
    Write-Host "Restart Antigravity (or start a new conversation) to activate."
} finally {
    if (Test-Path $tmpRoot) {
        Remove-Item -Path $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
