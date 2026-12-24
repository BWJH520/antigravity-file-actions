# Changelog

所有重要迭代、架构演进与踩坑修复记录。

## [v1.1.1] - 2026-12-24

### 修复
- **修复多屏高 DPI 下菜单图标与文字重叠/不对齐**：在 150% DPI（4K）环境下，WinForms `ContextMenuStrip` 默认未缩放的 `ImageScalingSize` 分配的左侧图标槽过窄，导致自绘矢量图标与首字发生重叠。现已关闭默认 `ShowImageMargin`，按目标显示器实际 DPI（`GetDpiForWindow`）锁定 `GraphicsUnit.Pixel` 字号，并为每行与分隔线显式计算统一尺寸（图标固定 `12..25.5 × dpi`，文字固定 `34 × dpi` 起绘），实现 100% / 125% / 150% / 200% DPI 像素级对齐。
- **修复点空白处无法关闭原生菜单**：后台 MCP stdio 子进程受 Windows 前台焦点锁限制，单独调用 `SetForegroundWindow` 会被系统忽略，导致点击 Antigravity 空白处不触发失焦收起。现改为双保险机制：
  1. 菜单弹出时使用 `AttachThreadInput` + `SetForegroundWindow` 正常接管前台焦点；
  2. 菜单展开期间启用 `30ms` 轻量检测定时器（待触发点击松开并经过 `80ms` 宽限期后激活），点击菜单外任意区域或按 `Esc` 立即收起。

## [v1.1.0] - 2026-12-24

### 架构升级
- **突破 `<iframe>` 沙盒：升级为 Windows 11 原生 DWM 圆角悬浮右键菜单**：初版网页内联弹出菜单在展开时不得不动态撑高 `<iframe>`，从而把下方聊天正文往下顶开。`v1.1.0` 新增 `NativeFileMenu.cs`，右键文件行或点击 `⋯` 时由本地原生 `.exe` 直接在鼠标坐标弹出最顶层 DWM 硬件圆角菜单（`DWMWA_WINDOW_CORNER_PREFERENCE` + `DWMWA_USE_IMMERSIVE_DARK_MODE`），**卡片高度 0 像素变化，绝不顶动下方文字**。
- **自动跟随主题与自绘矢量图标**：前端实时同步 Antigravity 当前深色/浅色主题给后端，菜单内 7 项操作均配备抗锯齿线性矢量图标，并在多屏环境下自动贴合当前屏幕工作区防溢出。
- **非阻塞并发处理**：`app_show_context_menu` 与 `app_save_as` 改为 `ThreadPool` 异步派发，并给 `Console.Out` 写入加互斥锁，确保菜单或保存对话框打开期间不会阻塞 MCP `ping` 等其他请求。
- **内联状态提示**：将底部悬浮 toast 移入卡片标题栏右侧短暂显示 2.4 秒，不再遮挡列表内容，也不会引起高度跳动。

## [v1.0.0] - 2026-12-24

### 新增
- **首个零依赖 Windows MCP App 插件发布**：
  - 后端使用系统自带 `.NET Framework 4.8` 编译为单个轻量原生 EXE（基于原生 `stdio` JSON-RPC 2.0 协议，**无需安装 Node.js 或 Python**）。
  - 前端基于 `@modelcontextprotocol/ext-apps` + `esbuild` 打包为单个完全离线自包含的 `ui/app.html`（无外链脚本/样式，符合严格 CSP）。
  - 支持完整类 Codex 文件操作：**左键默认程序打开、侧边栏内置预览（`com.google.antigravity/toggle-aux-pane`）、打开方式、另存为、复制路径、智能复制内容/文件对象（文本 ≤ 2 MB 复制正文，Excel/Word/图片等二进制文件复制文件对象可直接 `Ctrl+V` 粘贴到微信/QQ/文件夹）、在资源管理器中选中定位**。
  - 内置全局常驻规则 `rules/AGENTS.md`：此后所有对话生成、修改或交付本地文件时自动弹出卡片，无需每次手动口令声明。
  - 附带一键安装 / 卸载批处理脚本（`一键安装.bat` / `卸载.bat`），方便分享给朋友开箱即用。

### 初版联调踩坑与修复
1. **`${PLUGIN_ROOT}` 展开兼容性**：Windows 下 Antigravity 插件加载器不会展开 `mcp_config.json` 中 `command` 字段的 `${PLUGIN_ROOT}`，但会正常展开 `args` / `env`。改为 `"command": "cmd.exe"` + `"args": ["/d", "/c", "${PLUGIN_ROOT}\\bin\\file-actions-server.exe"]` 后完美加载。
2. **`OpenAs_RunDLL` 引号坑**：调用 `rundll32.exe shell32.dll,OpenAs_RunDLL <path>` 时不能给 `<path>` 加外层双引号，否则含空格路径会解析失败。
3. **内联 `<iframe>` 自动增高引发菜单闪退**：初版 HTML 菜单撑高 `document.body.style.minHeight` 时会触发 `window.resize`，被原有的 `window.addEventListener('resize', closeMenu)` 瞬间关闭；改为仅在 `innerWidth` 变化时关闭（随后在 `v1.1.0` 彻底升级为原生悬浮菜单）。
