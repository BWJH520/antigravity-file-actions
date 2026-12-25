<div align="center">

<img src="plugin-template/assets/logo.svg" width="96" height="96" alt="Antigravity File Actions Logo" />

# Antigravity File Actions

**Codex-style file action cards & native Windows 11 floating right-click menu for Google Antigravity.**

Zero runtime dependencies · 60 KB native EXE · Image thumbnails · Batch Copy All · Side-pane history · 0px layout shift

<p>
  <a href="README.md">简体中文</a> &nbsp;|&nbsp; <strong>English</strong>
</p>

<p>
  <a href="https://github.com/BWJH520/antigravity-file-actions/releases/latest"><img src="https://img.shields.io/github/v/release/BWJH520/antigravity-file-actions?style=flat-square&label=Release&color=2563eb" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?style=flat-square&logo=windows&logoColor=white" alt="Platform: Windows 10/11" />
  <img src="https://img.shields.io/badge/Protocol-MCP%20App-7c3aed?style=flat-square" alt="MCP App" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-64748b?style=flat-square" alt="License: MIT" /></a>
</p>

</div>

---

<div align="center">
  <img src="docs/hero-preview.png" alt="Antigravity File Actions v1.2.0 Preview" width="920" />
</div>

## Why?

When Google Antigravity creates `.xlsx`, `.docx`, `.pptx`, `.pdf`, `.png`, or `.exe` files, chat `file://` links only offer a plain `Copy` right-click option with no one-click external launch. Meanwhile, HTML popup menus rendered inside an isolated MCP App `<iframe>` have to grow the frame height and push chat text down.

**Antigravity File Actions** combines an inline MCP App card with a **native Win32/DWM floating context menu** so menus float cleanly above Antigravity with **0px layout shift**.

## Key Features (v1.2.0)

- **Automatic inline cards**: Built-in always-on rule (`rules/AGENTS.md`) renders cards whenever deliverables are created or modified.
- **Image thumbnails**: Local `.png` / `.jpg` / `.bmp` / `.gif` files render crisp 32×32 rounded previews (offline base64 data URLs, zero file locks).
- **One-click `Copy All`**: Copy every file in a multi-file card as a Windows clipboard drop list and paste them all at once (`Ctrl+V`) into WeChat, QQ, or File Explorer.
- **Card toolbar**: Quick `Open Folder` (when files share a directory) and `Refresh` actions.
- **Side-pane History (`File Actions 历史`)**: Search, open, or right-click previously delivered files from the side pane `+` menu (`open_recent_files`, persisted in `${PLUGIN_DATA}/history.json`).
- **Native Win11 DWM right-click menu**:
  - Read-only file header pill (`filename · size`)
  - Open in Default App / Built-in Side-Pane Preview / Open With... / Save As...
  - Copy Path / Smart Copy (text contents ≤ 2 MB, or binary file object for `Ctrl+V`)
  - Reveal in Explorer / **Open in Terminal** (Windows Terminal or PowerShell)
  - Syncs dark/light theme, Per-Monitor DPI v2 aligned (4K 150% & 1080p 100%), dismisses instantly on outside click, `Esc`, or wheel scroll.

## Quick Install

### Option 1: PowerShell One-Liner (Windows 10/11)

```powershell
irm https://raw.githubusercontent.com/BWJH520/antigravity-file-actions/main/install.ps1 | iex
```

### Option 2: Portable ZIP

1. Download `FileActionsPlugin-v1.2.0.zip` from **[Releases](https://github.com/BWJH520/antigravity-file-actions/releases/latest)**.
2. Extract the archive and double-click **`一键安装.bat`**.
3. Restart Antigravity or start a new conversation.

To uninstall, double-click **`卸载.bat`** or remove `%USERPROFILE%\.gemini\config\plugins\file-actions\`.

## Build from Source

Requires Windows 10/11 (built-in `.NET Framework 4.8` `csc.exe`) and Node.js 18+ (build-time only; the shipped EXE has zero runtime dependencies).

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1"
```

Reproducible cloud builds and `SHA256SUMS.txt` generation are configured in [`.github/workflows/release.yml`](.github/workflows/release.yml).

## Privacy & License

100% local and offline. Zero telemetry, zero network calls. Released under the [MIT License](LICENSE). See [CHANGELOG.md](CHANGELOG.md) for the full iteration history.
