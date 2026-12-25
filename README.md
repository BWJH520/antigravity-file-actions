<div align="center">

<img src="plugin-template/assets/logo.svg" width="96" height="96" alt="Antigravity File Actions Logo" />

# Antigravity File Actions

**把 Codex 式文件右键菜单带进 Google Antigravity —— 零依赖 · 图片缩略图 · 批量复制 · 原生 Win11 悬浮菜单**

<p>
  <strong>简体中文</strong> &nbsp;|&nbsp; <a href="README_EN.md">English</a>
</p>

<p>
  <a href="https://github.com/BWJH520/antigravity-file-actions/releases/latest"><img src="https://img.shields.io/github/v/release/BWJH520/antigravity-file-actions?style=flat-square&label=Release&color=2563eb" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?style=flat-square&logo=windows&logoColor=white" alt="Platform: Windows 10/11" />
  <img src="https://img.shields.io/badge/Protocol-MCP%20App-7c3aed?style=flat-square" alt="MCP App" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-64748b?style=flat-square" alt="License: MIT" /></a>
</p>

<p>
  <a href="https://github.com/BWJH520/antigravity-file-actions/releases/latest"><strong>下载最新版 v1.2.0</strong></a>
  &nbsp;·&nbsp;
  <a href="CHANGELOG.md">迭代优化记录</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/BWJH520/antigravity-file-actions/issues">问题反馈</a>
</p>

</div>

---

<div align="center">
  <img src="docs/hero-preview.png" alt="Antigravity File Actions v1.2.0 Full Preview" width="920" />
  <br />
  <sub>v1.2.0 效果示意：卡片内图片真实缩略图 + 「复制全部 / 目录 / 刷新」工具栏 + Win11 原生 DWM 圆角悬浮右键菜单（下方文字 0 像素顶动）</sub>
</div>

---

## 为什么做这个插件？

在 Google Antigravity 中生成 `.xlsx` / `.docx` / `.pptx` / `.pdf` / `.png` / `.exe` 等本地文件后，对话里的 `file://` 链接**无法一键用系统默认软件打开**，右键也只有一个基础的 `Copy`。

而如果用纯网页（HTML/CSS）在隔离 `<iframe>` 里做右键菜单，展开时会**把下方聊天正文往下顶开**。

**Antigravity File Actions** 通过「MCP App 内联卡片 + Windows 原生 Win32/DWM 悬浮菜单」彻底解决这些痛点，并在 `v1.2.0` 补齐了打工人高频效率能力：

- **🖼 图片真实缩略图**：`.png` / `.jpg` / `.bmp` / `.gif` 自动生成离线圆角小缩略图（不锁文件、不联网），一眼区分多张配图。
- **📦 一键「复制全部」发微信/QQ**：多文件卡片顶栏提供批量复制按钮，一次把所有文件对象放进剪贴板，切到微信 / QQ / 文件夹按一下 `Ctrl+V` 全发出去。
- **📂 侧边栏「最近文件历史」面板**：右侧边栏 `+` 菜单内置 **`File Actions 历史`** 入口，随时搜索、重开或右键操作之前聊过的文件。
- **💻 原生 Win11 DWM 圆角悬浮右键菜单**：顶部只读文件头（防误点）+ 8 项完整操作（新增 **`在终端中打开目录`**），0 像素顶动下方正文，滚轮/点空白/`Esc` 秒关。
- **⚡ 极致轻量零依赖**：后端基于 Windows 自带 `.NET Framework 4.8` 编译，**不需要 Node.js 或 Python**。

---

## 方案对比

| 能力 | Antigravity 原生链接 | 纯 HTML 卡片菜单 (`v1.0.0`) | **File Actions (`v1.2.0`)** |
| :--- | :---: | :---: | :---: |
| 一键默认程序打开 (Excel/WPS/PDF/EXE) | ❌ | ✅ | **✅** |
| 图片真实缩略图预览 | ❌ | ❌ | **✅** |
| 多文件一键「复制全部」（一次 `Ctrl+V` 全发） | ❌ | ❌ | **✅** |
| 侧边栏「最近文件历史」搜索面板 | ❌ | ❌ | **✅** |
| 完整右键菜单（含另存为/打开方式/终端打开） | ❌ | 部分 | **✅ 8 项全齐** |
| 展开菜单是否顶动下方聊天文字 | — | 会顶开 | **0 像素，绝不顶动** |
| 深/浅主题与 4K/1080P 混合多屏对齐 | — | 仅限框内 | **原生 DWM 圆角 + 像素级对齐** |

<div align="center">
  <img src="docs/menu-preview.png" alt="Native Win11 Context Menu Preview across 150% and 100% DPI" width="840" />
  <br />
  <sub>真实 WinForms 渲染核验：深浅双主题自动跟随，Per-Monitor DPI v2 感知（150% 4K 与 100% 1080P 像素级对齐）</sub>
</div>

---

## 极速安装（Windows 10/11 零依赖）

### 方式一：一行 PowerShell 命令（推荐开发者）

```powershell
irm https://raw.githubusercontent.com/BWJH520/antigravity-file-actions/main/install.ps1 | iex
```

### 方式二：下载压缩包双击安装

1. 前往 **[GitHub Releases](https://github.com/BWJH520/antigravity-file-actions/releases/latest)** 下载 `FileActionsPlugin-v1.2.0.zip`。
2. 完整解压到一个文件夹。
3. 双击运行 **`一键安装.bat`**（自动复制到 `%USERPROFILE%\.gemini\config\plugins\file-actions\`）。
4. 回到 Antigravity 开启新对话（或重启一次以刷新插件列表）即可自动生效。

> 如需卸载，双击压缩包内的 **`卸载.bat`** 即可无残留移除。

---

## 架构原理

```mermaid
flowchart LR
    A["Antigravity Agent"] -->|"show_file_actions"| B["MCP App 卡片 (隔离 iframe)"]
    A -.->|"aux_pane 入口"| H["侧边栏历史搜索面板"]
    B -->|"左键 / 复制全部 / 目录 / 刷新 / 右键 ···"| C["file-actions-server.exe (原生 stdio)"]
    H --> C
    C -->|"DWM 圆角 + AttachThreadInput"| D["Win11 原生悬浮右键菜单"]
    C -->|"Shell / SaveFileDialog / Clipboard / Terminal"| E["Windows 系统与应用"]
    B -.->|"toggle-aux-pane (内置预览)"| A
```

---

## 迭代优化记录

完整版本历史与踩坑实录见 **[CHANGELOG.md](CHANGELOG.md)**：

- **`v1.2.0`**：新增图片真实缩略图、多文件一键「复制全部」、顶栏「目录/刷新」、侧边栏「File Actions 历史」搜索面板、原生菜单只读文件头 +「在终端中打开目录」+ 滚轮自动收起，同时补齐英文 README、`install.ps1` 一行安装与 GitHub Actions 自动构建发布。
- **`v1.1.1`**：修复 4K 150% DPI 默认图标槽重叠问题；用 `AttachThreadInput` + `30ms` 外部点击监听解决后台子进程点空白无法关闭菜单。
- **`v1.1.0`**：突破 `<iframe>` 沙盒重构为 **Win11 原生 DWM 圆角悬浮右键菜单**（下方文字 0 像素顶动），后台异步派发不阻塞 MCP。
- **`v1.0.0`**：首个零依赖 MCP App 插件上线，攻克 `${PLUGIN_ROOT}` 展开、`OpenAs_RunDLL` 路径引号、`window.resize` 闪退。

---

## 从源码构建与可信发布

环境要求：Windows 10/11（自带 `.NET Framework 4.8` `csc.exe`）、Node.js 18+（仅构建单文件前端 HTML 时需要；运行时零依赖）。

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1"
```

仓库内置透明的 [`.github/workflows/release.yml`](.github/workflows/release.yml)，推送 `v*` 标签即可由 GitHub Actions 自动云端编译并附带 `SHA256SUMS.txt` 校验文件。

---

## 隐私与安全

- **100% 本地离线运行**：零遥测、零联网、不上传任何文件路径或内容。
- **MIT 开源透明**：所有源码可直接审计或通过 GitHub Actions / `build.ps1` 自行构建。

觉得有用的话欢迎点个 **Star ⭐** 支持一下！
