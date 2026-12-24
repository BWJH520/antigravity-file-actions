---
name: file-actions
description: Render an inline Codex-style interactive file-action card in chat for local Windows files and folders (Open in Default App, Built-in Side-Pane Preview, Open With, Save As, Copy Path, Copy File/Content, Reveal in File Explorer, and right-click context menu). Use when creating, delivering, or presenting local files for the user to open or manage.
---

# File Actions

Call `show_file_actions` (from MCP server `file-actions_file_actions`) to display a sleek interactive inline card for one or more local Windows files or folders.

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

- All actions (Default App open, Open With, Save As, Copy Path, Copy Content/File, Reveal in Explorer) run natively on Windows with zero external runtime dependencies.
- Text files (`<= 2 MB`) copy their text contents; binary files copy the file object itself so the user can press `Ctrl+V` directly in WeChat, QQ, or File Explorer.
