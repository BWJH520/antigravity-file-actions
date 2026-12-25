---
name: file-actions
description: Render an inline Codex-style interactive file-action card in chat for local Windows files and folders (image thumbnails, Copy All, Open Folder, Refresh, Open in Default App, Built-in Side-Pane Preview, Open With, Save As, Copy Path, Copy File/Content, Reveal in Explorer, Open in Terminal, and native Win11 floating right-click menu), plus a side-pane recent files history panel. Use when creating, delivering, or presenting local files for the user to open or manage.
---

# File Actions

Call `show_file_actions` (from MCP server `file-actions_file_actions`) to display a sleek interactive inline card for one or more local Windows files or folders. Call `open_recent_files` when the user wants to browse or search recently delivered files in the side pane.

## Parameters

- `title` (optional string): Short header shown on the card, e.g. `"已生成文件"` or `"输出产物"`.
- `files` (array): Items with:
  - `path` (required string): Absolute Windows path or `file:///` URI.
  - `label` (optional string): Short display name override.
  - `description` (optional string): Concise subtitle note.

## When to Use

- After creating, editing, exporting, or building deliverables (`.xlsx`/`.xls`/`.docx`/`.pptx`/`.pdf`/`.exe`/`.zip`/images/reports).
- Whenever the user asks to open, locate, inspect, or get quick actions for local files.

## Notes

- Call `show_file_actions` as the **final standalone tool call** right before your reply (do not batch it with edits/commands or follow it with other tools such as `read_file` or `update_steps`), so the inline card renders visibly above the reply instead of being collapsed into a step group.
- All actions (Default App open, Open With, Save As, Copy Path, Copy Content/File, Copy All, Reveal in Explorer, Open in Terminal) run natively on Windows with zero external runtime dependencies.
- Images (`.png` / `.jpg` / `.jpeg` / `.bmp` / `.gif`, ≤ 15 MB) render inline rounded thumbnails via in-memory base64 without locking the files.
- Text files (`<= 2 MB`) copy their text contents; binary files copy the file object itself so the user can press `Ctrl+V` directly in WeChat, QQ, or File Explorer. The header **`复制全部`** button copies multiple file objects at once.
