$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$webDir = Join-Path $root 'web'
$serverCs = @(
    (Join-Path $root 'server\FileActionsServer.cs'),
    (Join-Path $root 'server\NativeFileMenu.cs')
)
$templateDir = Join-Path $root 'plugin-template'
$builtUi = Join-Path $root 'ui\app.html'
$builtBinDir = Join-Path $root 'bin'
$builtExe = Join-Path $builtBinDir 'file-actions-server.exe'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$webExtDll = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll'

if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
if (-not (Test-Path $webExtDll)) { throw "System.Web.Extensions.dll not found: $webExtDll" }

Write-Output "=== 1. Build MCP App UI ==="
if (-not (Test-Path (Join-Path $webDir 'node_modules\@modelcontextprotocol\ext-apps'))) {
    Push-Location $webDir
    try {
        npm install --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw "npm install failed with exit code $LASTEXITCODE" }
    } finally {
        Pop-Location
    }
}

Push-Location $webDir
try {
    node build-ui.mjs
    if ($LASTEXITCODE -ne 0) { throw "build-ui.mjs failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}

if (-not (Test-Path $builtUi)) { throw "Built UI missing: $builtUi" }

Write-Output "=== 2. Compile Native C# MCP Server ==="
New-Item -ItemType Directory -Force -Path $builtBinDir | Out-Null
Get-Process file-actions-server -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 200

$cscArgs = @(
    '/nologo',
    '/target:exe',
    '/optimize+',
    '/platform:anycpu',
    '/codepage:65001',
    '/utf8output',
    "/out:$builtExe",
    '/reference:System.dll',
    "/reference:$webExtDll",
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll'
) + $serverCs

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc compilation failed with exit code $LASTEXITCODE" }

$exeInfo = Get-Item $builtExe
$uiInfo = Get-Item $builtUi
Write-Output ("Server exe: {0} ({1:F1} KB)" -f $exeInfo.FullName, ($exeInfo.Length / 1024.0))
Write-Output ("UI html:    {0} ({1:F1} KB)" -f $uiInfo.FullName, ($uiInfo.Length / 1024.0))

function Stage-Plugin([string]$destDir) {
    if (Test-Path $destDir) {
        Remove-Item -Path $destDir -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $destDir | Out-Null
    Copy-Item -Path (Join-Path $templateDir '*') -Destination $destDir -Recurse -Force
    New-Item -ItemType Directory -Force -Path (Join-Path $destDir 'bin') | Out-Null
    New-Item -ItemType Directory -Force -Path (Join-Path $destDir 'ui') | Out-Null
    Copy-Item -Path $builtExe -Destination (Join-Path $destDir 'bin\file-actions-server.exe') -Force
    Copy-Item -Path $builtUi -Destination (Join-Path $destDir 'ui\app.html') -Force
}

Write-Output "=== 3. Install to Local Antigravity Plugins Dir ==="
$localInstall = Join-Path $env:USERPROFILE '.gemini\config\plugins\file-actions'
Stage-Plugin $localInstall
Write-Output "Installed: $localInstall"

Write-Output "=== 4. Create Shareable ZIP Bundle ==="
$pkgName = 'FileActionsPlugin-v1.1.1'
$distRoot = Join-Path $root 'dist'
$stageRoot = Join-Path $distRoot $pkgName
$stagePluginDir = Join-Path $stageRoot 'file-actions'
$zipPath = Join-Path $distRoot "$pkgName.zip"

if (Test-Path $stageRoot) { Remove-Item -Path $stageRoot -Recurse -Force }
if (Test-Path $zipPath) { Remove-Item -Path $zipPath -Force }
Stage-Plugin $stagePluginDir

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$installBat = @"
@echo off
chcp 65001 >nul
setlocal
set "SRC=%~dp0file-actions"
set "DST=%USERPROFILE%\.gemini\config\plugins\file-actions"

if not exist "%SRC%\plugin.json" (
    echo [错误] 未找到插件目录 file-actions，请先完整解压压缩包后再运行。
    pause
    exit /b 1
)

taskkill /F /IM file-actions-server.exe >nul 2>&1
if exist "%DST%" (
    rmdir /S /Q "%DST%"
)
if not exist "%USERPROFILE%\.gemini\config\plugins" (
    mkdir "%USERPROFILE%\.gemini\config\plugins"
)
xcopy "%SRC%" "%DST%\" /E /I /Q /Y >nul
if errorlevel 1 (
    echo [错误] 安装失败，请检查目录权限。
    pause
    exit /b 1
)

echo.
echo [完成] File Actions 插件已安装到：
echo   %DST%
echo.
echo 请重启 Antigravity（或在新对话中直接让它展示文件操作卡片）即可使用！
pause
"@
[System.IO.File]::WriteAllText((Join-Path $stageRoot '一键安装.bat'), $installBat.Replace("`n", "`r`n"), $utf8NoBom)

$uninstallBat = @"
@echo off
chcp 65001 >nul
setlocal
set "DST=%USERPROFILE%\.gemini\config\plugins\file-actions"

taskkill /F /IM file-actions-server.exe >nul 2>&1
if exist "%DST%" (
    rmdir /S /Q "%DST%"
    echo [完成] 已卸载 File Actions 插件。
) else (
    echo [提示] 未检测到已安装的 File Actions 插件。
)
pause
"@
[System.IO.File]::WriteAllText((Join-Path $stageRoot '卸载.bat'), $uninstallBat.Replace("`n", "`r`n"), $utf8NoBom)

$readmeTxt = @"
File Actions v1.1.1 — Antigravity 对话文件操作卡片插件 (Windows 10/11)

特点：
- 零依赖：无需安装 Node.js / Python，使用系统自带 .NET Framework 4.8 运行
- 类 Codex 体验：左键直接用默认程序打开，右键或点「...」弹出 Windows 11 原生圆角悬浮菜单（浮在窗口最顶层，绝不顶动下方文字！）：
  打开文件 / 内置预览 / 打开方式 / 另存为 / 复制路径 / 复制文件内容(或文件对象) / 在资源管理器中打开

安装方法：
1. 先把本压缩包完整解压到一个文件夹
2. 双击运行「一键安装.bat」
3. 重启一次 Antigravity 即可在 Plugins 里看到 File Actions 并自动生效

卸载方法：
- 双击运行「卸载.bat」即可彻底移除

提示：
- 因为程序未购买付费代码签名，若杀软提示拦截，选择允许/信任 file-actions-server.exe 即可。
"@
[System.IO.File]::WriteAllText((Join-Path $stageRoot '使用说明.txt'), $readmeTxt.Replace("`n", "`r`n"), $utf8NoBom)

Compress-Archive -Path "$stageRoot\*" -DestinationPath $zipPath -CompressionLevel Optimal -Force
$zipInfo = Get-Item $zipPath
Write-Output ("Shareable zip: {0} ({1:F1} KB)" -f $zipInfo.FullName, ($zipInfo.Length / 1024.0))
