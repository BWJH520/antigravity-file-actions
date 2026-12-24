import {
  App,
  applyDocumentTheme,
  applyHostStyleVariables,
} from '@modelcontextprotocol/ext-apps';
import { z } from 'zod';

interface FileEntry {
  path: string;
  name: string;
  directory: string;
  label?: string;
  description?: string;
  extension: string;
  fileType: string;
  sizeBytes: number;
  sizeText: string;
  exists: boolean;
  isDirectory: boolean;
  isTextCopyable: boolean;
  fileUri: string;
  modifiedText?: string;
}

interface CardPayload {
  title?: string;
  files?: FileEntry[];
}

interface ActionResultData {
  ok?: boolean;
  cancelled?: boolean;
  action?: string;
  message?: string;
}

const DEFAULT_HINT = '左键打开 · 右键更多';
const ToggleAuxPaneResponse = z.object({ isError: z.boolean().optional() }).passthrough();

const titleEl = document.getElementById('fa-title') as HTMLElement;
const statusEl = document.getElementById('fa-status') as HTMLElement;
const listEl = document.getElementById('fa-list') as HTMLElement;

let currentFiles: FileEntry[] = [];
let currentTheme: 'dark' | 'light' =
  window.matchMedia && window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
let statusTimer: number | undefined;

const ICONS = {
  open: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/><polyline points="15 3 21 3 21 9"/><line x1="10" y1="14" x2="21" y2="3"/></svg>',
  explorer: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z"/></svg>',
  more: '<svg viewBox="0 0 24 24" fill="currentColor"><circle cx="5" cy="12" r="2"/><circle cx="12" cy="12" r="2"/><circle cx="19" cy="12" r="2"/></svg>',
  fileDoc: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/></svg>',
  fileSheet: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="2"/><line x1="3" y1="9" x2="21" y2="9"/><line x1="3" y1="15" x2="21" y2="15"/><line x1="9" y1="3" x2="9" y2="21"/></svg>',
  fileImg: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="2"/><circle cx="8.5" cy="8.5" r="1.5"/><polyline points="21 15 16 10 5 21"/></svg>',
  fileZip: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 8v13H3V8"/><path d="M1 3h22v5H1z"/><line x1="10" y1="12" x2="14" y2="12"/></svg>',
  fileCode: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="16 18 22 12 16 6"/><polyline points="8 6 2 12 8 18"/></svg>',
  fileExe: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/></svg>',
};

function getFileIcon(fileType: string): string {
  switch (fileType) {
    case 'excel':
      return ICONS.fileSheet;
    case 'image':
      return ICONS.fileImg;
    case 'archive':
      return ICONS.fileZip;
    case 'folder':
      return ICONS.explorer;
    case 'code':
      return ICONS.fileCode;
    case 'exe':
      return ICONS.fileExe;
    default:
      return ICONS.fileDoc;
  }
}

function showStatus(message: string, isError = false): void {
  if (!message) return;
  if (statusTimer !== undefined) {
    window.clearTimeout(statusTimer);
  }
  statusEl.textContent = isError ? message : `✓ ${message}`;
  statusEl.className = `fa-hint ${isError ? 'status-err' : 'status-ok'}`;
  statusTimer = window.setTimeout(() => {
    statusEl.textContent = DEFAULT_HINT;
    statusEl.className = 'fa-hint';
  }, 2400);
}

const app = new App({ name: 'File Actions', version: '1.1.0' }, {});

async function invokeServerAction(toolName: string, filePath: string): Promise<void> {
  try {
    const res = await app.callServerTool({
      name: toolName,
      arguments: { path: filePath },
    });
    const sc = (res.structuredContent || {}) as ActionResultData;
    const textFallback =
      Array.isArray(res.content) && res.content[0] && 'text' in res.content[0]
        ? String((res.content[0] as { text?: string }).text || '')
        : '';
    const msg = sc.message || textFallback || (res.isError ? '操作失败' : '已完成');
    if (sc.cancelled) {
      if (msg) showStatus(msg, false);
      return;
    }
    showStatus(msg, Boolean(res.isError || sc.ok === false));
  } catch (err) {
    const detail = err instanceof Error ? err.message : String(err);
    showStatus(`操作失败：${detail}`, true);
  }
}

async function openInSidePane(file: FileEntry): Promise<void> {
  if (file.isDirectory) {
    await invokeServerAction('app_reveal_in_explorer', file.path);
    return;
  }
  try {
    const result = await app.request(
      {
        method: 'com.google.antigravity/toggle-aux-pane',
        params: { tabType: 'fileView', uri: file.fileUri },
      },
      ToggleAuxPaneResponse,
    );
    if (result && result.isError) {
      showStatus('当前视图不支持侧栏预览，请点「打开」', true);
    } else {
      showStatus('已在侧边栏打开预览', false);
    }
  } catch {
    showStatus('当前视图不支持侧栏预览，请用默认应用打开', true);
  }
}

async function showNativeMenu(file: FileEntry, rowEl: HTMLElement): Promise<void> {
  rowEl.classList.add('active');
  try {
    const res = await app.callServerTool({
      name: 'app_show_context_menu',
      arguments: { path: file.path, theme: currentTheme },
    });
    const sc = (res.structuredContent || {}) as ActionResultData;
    if (sc.cancelled) return;
    if (sc.action === 'preview') {
      await openInSidePane(file);
      return;
    }
    if (sc.message) {
      showStatus(sc.message, Boolean(res.isError || sc.ok === false));
    }
  } catch (err) {
    const detail = err instanceof Error ? err.message : String(err);
    showStatus(`菜单调用失败：${detail}`, true);
  } finally {
    rowEl.classList.remove('active');
  }
}

function renderCard(payload?: CardPayload): void {
  const files = payload && Array.isArray(payload.files) ? payload.files : [];
  currentFiles = files;

  titleEl.textContent =
    (payload && payload.title) || (files.length > 1 ? `文件操作 (${files.length})` : '文件操作');

  listEl.innerHTML = '';

  if (files.length === 0) {
    const empty = document.createElement('div');
    empty.className = 'fa-empty';
    empty.textContent = '暂无可操作文件';
    listEl.appendChild(empty);
    return;
  }

  for (const file of files) {
    const row = document.createElement('div');
    row.className = `fa-row${file.exists ? '' : ' missing'}`;
    row.title = `${file.path}\n左键：默认程序打开 · 右键：原生悬浮菜单`;

    const iconWrap = document.createElement('div');
    iconWrap.className = `fa-icon type-${file.fileType || 'file'}`;
    iconWrap.innerHTML = getFileIcon(file.fileType);
    row.appendChild(iconWrap);

    const info = document.createElement('div');
    info.className = 'fa-info';

    const nameLine = document.createElement('div');
    nameLine.className = 'fa-name-line';

    const nameSpan = document.createElement('span');
    nameSpan.className = 'fa-name';
    nameSpan.textContent = file.label || file.name;
    nameLine.appendChild(nameSpan);

    const sizeSpan = document.createElement('span');
    sizeSpan.className = `fa-size${file.exists ? '' : ' missing-tag'}`;
    sizeSpan.textContent = file.sizeText || (file.exists ? '' : '不存在');
    nameLine.appendChild(sizeSpan);

    const sub = document.createElement('div');
    sub.className = 'fa-sub';
    sub.textContent = file.description || file.directory || file.path;

    info.appendChild(nameLine);
    info.appendChild(sub);
    row.appendChild(info);

    const actions = document.createElement('div');
    actions.className = 'fa-actions';

    const openBtn = document.createElement('button');
    openBtn.type = 'button';
    openBtn.className = 'fa-btn primary';
    openBtn.disabled = !file.exists;
    openBtn.title = file.isDirectory ? '打开文件夹' : '用系统默认程序打开';
    openBtn.innerHTML = `${ICONS.open}<span>打开</span>`;
    openBtn.addEventListener('click', (ev) => {
      ev.stopPropagation();
      void invokeServerAction('app_open_default', file.path);
    });
    actions.appendChild(openBtn);

    const locBtn = document.createElement('button');
    locBtn.type = 'button';
    locBtn.className = 'fa-btn';
    locBtn.disabled = !file.exists;
    locBtn.title = '在资源管理器中选中定位';
    locBtn.innerHTML = `${ICONS.explorer}<span>定位</span>`;
    locBtn.addEventListener('click', (ev) => {
      ev.stopPropagation();
      void invokeServerAction('app_reveal_in_explorer', file.path);
    });
    actions.appendChild(locBtn);

    const moreBtn = document.createElement('button');
    moreBtn.type = 'button';
    moreBtn.className = 'fa-btn icon-only';
    moreBtn.title = '更多操作（也可直接右键整行）';
    moreBtn.innerHTML = ICONS.more;
    moreBtn.addEventListener('click', (ev) => {
      ev.stopPropagation();
      void showNativeMenu(file, row);
    });
    actions.appendChild(moreBtn);

    row.appendChild(actions);

    row.addEventListener('click', () => {
      if (!file.exists) {
        showStatus('文件不存在，无法打开', true);
        return;
      }
      void invokeServerAction('app_open_default', file.path);
    });

    row.addEventListener('contextmenu', (ev) => {
      ev.preventDefault();
      ev.stopPropagation();
      void showNativeMenu(file, row);
    });

    listEl.appendChild(row);
  }
}

function syncTheme(theme?: string): void {
  if (theme === 'light' || theme === 'dark') {
    currentTheme = theme;
    applyDocumentTheme(theme);
  }
}

// Register handlers BEFORE connect() so no notification is missed.
app.ontoolinput = () => {
  if (currentFiles.length === 0) {
    listEl.innerHTML = '<div class="fa-empty">正在读取文件状态...</div>';
  }
};

app.ontoolresult = (result) => {
  renderCard((result.structuredContent || {}) as CardPayload);
};

app.onhostcontextchanged = (ctx) => {
  syncTheme(ctx.theme);
  if (ctx.styles?.variables) applyHostStyleVariables(ctx.styles.variables);
};

async function init(): Promise<void> {
  try {
    await app.connect();
    const ctx = app.getHostContext();
    syncTheme(ctx?.theme);
    if (ctx?.styles?.variables) applyHostStyleVariables(ctx.styles.variables);
  } catch (err) {
    const detail = err instanceof Error ? err.message : String(err);
    listEl.innerHTML = `<div class="fa-empty">初始化失败：${detail}</div>`;
  }
}

void init();
