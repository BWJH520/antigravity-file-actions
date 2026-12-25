# Changelog

所有重要迭代、架构演进与踩坑修复记录。

## [v1.2.0] - 2026-12-25

### 新增
- **图片真实缩略图预览**：`.png` / `.jpg` / `.jpeg` / `.bmp` / `.gif`（≤ 15 MB）在内存流中安全生成 `56×56` 居中裁剪 JPEG 缩略图（不锁文件、离线 base64），卡片内以 `32×32` 圆角展示。
- **多文件一键「复制全部」**：当卡片内有 2 个及以上有效文件时，顶栏显示 **`复制全部`** 按钮，一次将所有文件对象写入剪贴板，切到微信 / QQ / 文件夹按 `Ctrl+V` 即可全部发送。
- **顶栏「目录」与「刷新」按钮**：当卡片内文件位于同一目录时显示一键 **`目录`** 按钮；点 **`刷新`** 可实时重读文件大小与存在状态。
- **侧边栏「File Actions 历史」面板**：新增 `open_recent_files` 入口（注册到右侧边栏 `+` 菜单），自动持久化最近 60 个交付文件（`${PLUGIN_DATA}/history.json`），支持实时关键字检索、刷新与一键清空。
- **原生菜单细节增强**：
  - 顶部新增只读文件信息头（`文件名 · 大小`），避免右键盲点误操作；
  - 新增 **`在终端中打开目录`**（优先调用 Windows Terminal `wt.exe`，未安装则自动回退 PowerShell）；
  - 在卡片/历史列表内滚动滚轮时自动通知后端收起原生菜单（`app_close_context_menu`，零全局钩子、杀软友好）。
- **开源工程与信任度升级**：新增英文版 [`README_EN.md`](README_EN.md)、一行 PowerShell 安装脚本 [`install.ps1`](install.ps1)、GitHub Actions 自动构建与 `SHA256SUMS.txt` 发布工作流 [`.github/workflows/release.yml`](.github/workflows/release.yml) 以及完整效果头图 `docs/hero-preview.png`。
- **防折叠规则优化**：在 `rules/AGENTS.md` 与 `SKILL.md` 中明确要求将 `show_file_actions` 作为回复前的最后一次独立工具调用，避免卡片被折叠进多步工作分组里。

## [v1.1.1] - 2026-12-24

### 修复
- **修复多屏高 DPI 下菜单图标与文字重叠/不对齐**：关闭默认未缩放的图标槽，按目标显示器实际 DPI（`GetDpiForWindow`）锁定 `GraphicsUnit.Pixel` 字号与统一行宽/行高，实现 100% / 125% / 150% / 200% DPI 像素级对齐。
- **修复点空白处无法关闭原生菜单**：使用 `AttachThreadInput` + `SetForegroundWindow` 配合 `30ms` 轻量外部点击与 `Esc` 监听，点击菜单外任意区域或按 `Esc` 立即收起。

## [v1.1.0] - 2026-12-24

### 架构升级
- **突破 `<iframe>` 沙盒：升级为 Windows 11 原生 DWM 圆角悬浮右键菜单**：右键文件行或点击 `⋯` 时由本地原生 `.exe` 直接在鼠标坐标弹出最顶层 DWM 硬件圆角菜单，**卡片高度 0 像素变化，绝不顶动下方文字**。
- **自动跟随主题与自绘矢量图标**：自动匹配深/浅主题并配备抗锯齿线性矢量图标；`app_show_context_menu` / `app_save_as` 改为后台线程派发 + 线程安全 `stdout` 锁；状态提示内联移至标题栏右侧。

## [v1.0.0] - 2026-12-24

### 新增
- 首个零依赖单文件后端（`.NET Framework 4.8` C# 原生 stdio MCP 服务器）+ `@modelcontextprotocol/ext-apps` 单文件自包含前端卡片，支持默认打开、侧栏预览、打开方式、另存为、复制路径、智能复制内容/文件对象、资源管理器高亮定位。
- 内置全局常驻规则 `rules/AGENTS.md` 与一键安装/卸载脚本。
- 攻克 `${PLUGIN_ROOT}` 展开兼容、`OpenAs_RunDLL` 路径引号陷阱及内联 `<iframe>` 自动增高引发 `window.resize` 闪退。
