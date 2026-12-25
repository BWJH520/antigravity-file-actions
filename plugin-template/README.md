# File Actions — Antigravity 文件操作卡片插件（Windows）

在 Antigravity 对话中直接渲染类似 Codex 的交互式文件操作卡片，零外部依赖（无需 Node.js 或 Python，基于 Windows 10/11 自带 `.NET Framework 4.8`）。

## 功能一览

- **图片真实缩略图预览**：`.png` / `.jpg` / `.jpeg` / `.bmp` / `.gif`（≤ 15 MB）在内存中生成圆角小缩略图（不锁文件、离线展示）
- **顶栏效率按钮**：多文件一键 **`复制全部`**（一次 `Ctrl+V` 全发微信/QQ/文件夹）、同目录一键打开 **`目录`**、实时 **`刷新`** 状态与大小
- **左键点击整行 / 「打开」按钮**：直接使用系统默认程序打开（Excel / WPS / Word / PDF / 图片 / EXE 等）
- **「定位」按钮**：在 Windows 资源管理器中打开所在文件夹并高亮选中文件
- **右键整行 / 点击 `⋯`**：弹出 **Windows 11 原生 DWM 圆角悬浮菜单**（0 像素顶动下方文字，滚轮滚动自动收起）：
  - 顶部只读文件信息头（`文件名 · 大小`）
  - 打开文件（默认程序）
  - 内置预览（Antigravity 侧边栏）
  - 打开方式...（调用系统原生选择程序对话框）
  - 另存为...（系统保存对话框）
  - 复制路径
  - 复制文件内容（文本文件 ≤ 2 MB 复制正文；Excel/Word/图片等二进制文件复制**文件对象**，可直接 `Ctrl+V` 粘贴进微信或文件夹）
  - 在资源管理器中打开
  - 在终端中打开目录（优先 Windows Terminal，回退 PowerShell）
- **侧边栏「File Actions 历史」面板**：在 Antigravity 右侧边栏 **`+`** → **`File Actions 历史`**（或调用 `open_recent_files`），检索、刷新、清空最近 60 个交付文件

## 安装与卸载（分享给朋友）

1. 解压压缩包后，双击运行 **`一键安装.bat`**。
2. 插件会自动复制到 `%USERPROFILE%\.gemini\config\plugins\file-actions\`。
3. 回到 Antigravity 开启新对话即可生效（若插件管理页暂未显示，重启一次 Antigravity）。
4. 如需移除，双击 **`卸载.bat`** 并在插件页刷新或重启 Antigravity。
