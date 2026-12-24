<div align="center">

<img src="plugin-template/assets/logo.svg" width="96" height="96" alt="Antigravity File Actions Logo" />

# Antigravity File Actions

**把 Codex 式文件右键菜单带进 Google Antigravity —— 零依赖 · 原生 Win11 悬浮菜单 · 不顶动聊天文字**

<p>
  <a href="https://github.com/BWJH520/antigravity-file-actions/releases/latest"><img src="https://img.shields.io/github/v/release/BWJH520/antigravity-file-actions?style=flat-square&label=Release&color=2563eb" alt="Latest Release" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?style=flat-square&logo=windows&logoColor=white" alt="Platform: Windows 10/11" />
  <img src="https://img.shields.io/badge/Server-45.5%20KB%20Native%20EXE-059669?style=flat-square" alt="Zero Dependency EXE" />
  <img src="https://img.shields.io/badge/Protocol-MCP%20App-7c3aed?style=flat-square" alt="MCP App" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-64748b?style=flat-square" alt="License: MIT" /></a>
</p>

<p>
  <a href="https://github.com/BWJH520/antigravity-file-actions/releases/latest"><strong>下载最新版 v1.1.1</strong></a>
  &nbsp;·&nbsp;
  <a href="CHANGELOG.md">迭代优化记录</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/BWJH520/antigravity-file-actions/issues">问题反馈</a>
</p>

</div>

---

## 为什么做这个插件？

在 Google Antigravity 中生成 `.xlsx` / `.docx` / `.pptx` / `.pdf` / `.exe` / `.zip` 等本地文件后，对话里的 `file://` 链接目前**无法一键用系统默认软件打开**，右键也只有一个基础的 `Copy`。

而如果用纯网页（HTML/CSS）在 MCP App 的隔离 `<iframe>` 里做右键菜单，菜单一展开就会**把下方聊天正文往下顶开**，体验很割裂。

**Antigravity File Actions** 通过「MCP App 内联卡片 + Windows 原生 Win32/DWM 悬浮菜单」双层架构彻底解决这两个痛点：

- **默认自动出现**：内置全局规则 `rules/AGENTS.md`，之后任意对话生成或交付文件时自动弹出操作卡片，无需每次口令声明。
- **突破 `<iframe>` 限制**：右键整行或点击 `⋯` 时，直接在鼠标位置弹出 **Windows 11 原生 DWM 圆角悬浮菜单**，浮在 Antigravity 最顶层，**下方文字 1 像素都不动**。
- **极致轻量零依赖**：后端仅 **45.5 KB**（基于 Windows 自带 `.NET Framework 4.8` 编译），**不需要安装 Node.js 或 Python**，解压双击就能用。

---

## 效果预览

<div align="center">
  <img src="docs/menu-preview.png" alt="Native Win11 Context Menu Preview across 150% and 100% DPI" width="880" />
  <br />
  <sub>真实 WinForms 渲染预览：深色 / 浅色自动跟随 Antigravity 主题，Per-Monitor DPI v2 感知（150% 4K 与 100% 1080P 像素级对齐）</sub>
</div>

---

## 方案对比

| 能力 | Antigravity 原生链接 | 纯 HTML 卡片菜单 (`v1.0.0`) | **File Actions 原生悬浮菜单 (`v1.1.1`)** |
| :--- | :---: | :---: | :---: |
| 一键默认程序打开 (Excel/WPS/PDF/EXE) | ❌ | ✅ | **✅** |
| 内置侧边栏预览 (`toggle-aux-pane`) | 部分 | ✅ | **✅** |
| 调用系统原生「打开方式...」 | ❌ | ✅ | **✅** |
| 系统「另存为...」对话框 | ❌ | ✅ | **✅** |
| 智能复制（文本正文 / 二进制文件对象可直粘微信） | ❌ | ✅ | **✅** |
| 资源管理器高亮定位 (`/select`) | ❌ | ✅ | **✅** |
| 展开菜单是否顶动下方聊天文字 | — | 会顶开 | **0 像素，绝不顶动** |
| 深/浅主题与 4K/1080P 混合多屏对齐 | — | 仅限框内 | **原生 DWM 圆角 + 像素级对齐** |

---

## 3 步极速安装（开箱即用）

1. 前往 **[GitHub Releases](https://github.com/BWJH520/antigravity-file-actions/releases/latest)** 下载 `FileActionsPlugin-v1.1.1.zip`（约 107 KB）。
2. 将压缩包**完整解压**到一个文件夹。
3. 双击运行 **`一键安装.bat`**（自动复制到 `%USERPROFILE%\.gemini\config\plugins\file-actions\`）。
4. 回到 Antigravity 开启新对话（或重启一次 Antigravity 以便插件页刷新显示）即可生效。

> 如需卸载，双击压缩包内的 **`卸载.bat`** 即可彻底移除，无任何注册表残留。

### 日常使用
- 正常使用 Antigravity 让它帮你生成表格、文档、报告或可执行文件时，结尾会自动出现文件操作卡片。
- **左键整行 / 点「打开」**：直接用系统默认程序打开。
- **点「定位」**：打开资源管理器并高亮选中该文件。
- **右键整行 / 点 `⋯`**：弹出原生 Win11 圆角菜单，支持全部 7 项操作；点击菜单外空白处或按 `Esc` 立即关闭。
- 如果某段时间不想自动出卡片，直接到 Antigravity **Plugins → File Actions** 关闭开关即可随时启停。

---

## 架构原理

```mermaid
flowchart LR
    A["Antigravity Agent"] -->|"show_file_actions"| B["MCP App 卡片 (隔离 iframe)"]
    B -->|"左键 / 定位 / 右键 ···"| C["file-actions-server.exe (45.5 KB 原生 stdio)"]
    C -->|"DWM 圆角 + AttachThreadInput"| D["Win11 原生悬浮右键菜单"]
    C -->|"UseShellExecute / OpenAs / SaveFileDialog / Clipboard"| E["Windows Shell & 默认应用"]
    B -.->|"toggle-aux-pane (内置预览)"| A
```

- **`server/FileActionsServer.cs`**：零依赖原生 C# 5.0 stdio MCP 服务器，实现 `initialize` / `resources/*` / `tools/*`、`ThreadPool` 非阻塞派发与 STA 线程剪贴板/对话框封装。
- **`server/NativeFileMenu.cs`**：Per-Monitor DPI v2 自绘菜单与矢量图标渲染器，集成 DWM 圆角与沉浸深色边框，采用 `AttachThreadInput` + 轻量 `30ms` 外部点击监听解决后台子进程焦点锁。
- **`web/`**：基于官方 `@modelcontextprotocol/ext-apps` + `esbuild` 打包为单个离线自包含 `ui/app.html`，自动同步宿主深浅色主题变量，零外部网络请求。
- **`plugin-template/rules/AGENTS.md`**：全局常驻规则，驱动文件交付后自动渲染卡片。

---

## 迭代优化与踩坑实录

本项目从 `v1.0.0` 到 `v1.1.1` 持续围绕真实使用痛点打磨，完整细节见 **[CHANGELOG.md](CHANGELOG.md)**：

- **`v1.0.0`**：完成首个零依赖 MCP App 卡片插件，攻克 Windows 下 `mcp_config.json` 的 `${PLUGIN_ROOT}` 展开兼容、`rundll32 OpenAs_RunDLL` 路径引号陷阱以及 `<iframe>` 自动增高引发 `window.resize` 菜单闪退。
- **`v1.1.0`**：为了彻底消除 HTML 菜单顶开下方正文的问题，重构为 **Windows 11 原生 DWM 圆角悬浮右键菜单**，并改为后台线程非阻塞派发 + 标题栏内联状态提示。
- **`v1.1.1`**：修复 150% DPI（4K）环境下默认图标槽未缩放导致的**图标与文字重叠**，并解决后台子进程受 Windows 前台锁限制导致的**点空白处无法关闭菜单**。

---

## 从源码构建

环境要求：Windows 10/11（自带 `.NET Framework 4.8` `csc.exe`）、Node.js 18+（仅构建前端单文件 HTML 时需要；运行产物完全不需要 Node.js）。

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1"
```

脚本会自动打包 `ui/app.html`、编译 `bin/file-actions-server.exe`、安装到本机 `%USERPROFILE%\.gemini\config\plugins\file-actions\`，并在 `dist/` 下生成带一键安装/卸载脚本的可分享 `.zip`。

---

## 隐私与安全

- **100% 本地离线运行**：零遥测、零联网、不上传任何文件路径或内容。
- **完全开源透明**：所有代码均遵循 [MIT License](LICENSE)，可直接审计或自行用 `build.ps1` 编译。
- **杀软提示说明**：由于未购买付费代码签名证书，部分杀软首次运行时可能提示未知发布者，选择允许/信任 `file-actions-server.exe`（或自行从源码编译）即可。

---

如果这个小插件改善了你的 Antigravity 日常体验，欢迎点一个 **Star** 支持一下！有更好的想法或遇到了兼容性问题，也欢迎提 Issue 一起完善。
