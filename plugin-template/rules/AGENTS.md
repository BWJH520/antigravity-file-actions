# File Actions Card Rule

Whenever you create, modify, export, compile, or deliver concrete local files to the user (for example `.xls`, `.xlsx`, `.csv`, `.doc`, `.docx`, `.ppt`, `.pptx`, `.pdf`, `.exe`, `.zip`, images, HTML reports, or key deliverables), call the `show_file_actions` tool from the `file-actions` plugin once with those absolute local file paths (passing a concise `title` such as `"已生成文件"` or `"相关文件"`).

- Do NOT call `show_file_actions` for pure Q&A turns, temporary scratch files, or trivial intermediate edits when the user did not ask for files.
- Call `show_file_actions` as the **final standalone tool call** right before writing your reply (do not batch it with file edits/commands or follow it with `read_file` / `update_steps`), so Antigravity renders the card visibly above the reply instead of collapsing it inside a multi-step summary.
- When the user asks to browse or search recently delivered files in the side pane, call `open_recent_files` from the `file-actions` plugin.
- Keep your chat response concise; do not duplicate every action button description in prose.
- You may still include normal clickable `file://` links in prose if helpful, and let the interactive card provide one-click Open, Preview, Open With, Save As, Copy Path, Copy Content/File, and Reveal in File Explorer.
