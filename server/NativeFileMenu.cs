using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FileActionsServer
{
    internal static class NativeFileMenu
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_ROUND = 2;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        private const int VK_LBUTTON = 0x01;
        private const int VK_RBUTTON = 0x02;
        private const int VK_MBUTTON = 0x04;
        private const int VK_ESCAPE = 0x1B;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

        private static readonly object MenuLock = new object();
        private static Form _activeOwner;
        private static bool _visualStylesEnabled;

        public static void CloseActiveMenu()
        {
            Form prev = null;
            lock (MenuLock)
            {
                prev = _activeOwner;
            }
            if (prev != null && !prev.IsDisposed && prev.IsHandleCreated)
            {
                try
                {
                    prev.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (!prev.IsDisposed) prev.Close();
                        }
                        catch
                        {
                        }
                    }));
                }
                catch
                {
                }
            }
        }

        public static bool ApplyModernFrame(IntPtr hwnd, bool isDark)
        {
            if (hwnd == IntPtr.Zero) return false;
            bool roundedOk = false;
            try
            {
                int darkFlag = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkFlag, sizeof(int));

                int cornerPref = DWMWCP_ROUND;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
                roundedOk = (hr == 0);

                Color border = isDark ? Color.FromArgb(62, 71, 90) : Color.FromArgb(208, 217, 230);
                int colorRef = border.R | (border.G << 8) | (border.B << 16);
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
            catch
            {
                roundedOk = false;
            }
            return roundedOk;
        }

        private static float GetMonitorDpiScale(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi >= 72 && dpi <= 480)
                    {
                        return dpi / 96.0f;
                    }
                }
            }
            catch
            {
            }

            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    return Math.Max(1.0f, g.DpiX / 96.0f);
                }
            }
            catch
            {
                return 1.0f;
            }
        }

        private static void ForceForeground(IntPtr targetHwnd)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                uint dummyPid;
                uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out dummyPid) : 0;
                uint curThread = GetCurrentThreadId();
                bool attached = false;
                if (fgThread != 0 && fgThread != curThread)
                {
                    attached = AttachThreadInput(curThread, fgThread, true);
                }
                try
                {
                    SetForegroundWindow(targetHwnd);
                }
                finally
                {
                    if (attached)
                    {
                        AttachThreadInput(curThread, fgThread, false);
                    }
                }
            }
            catch
            {
                try { SetForegroundWindow(targetHwnd); } catch { }
            }
        }

        private static void MoveWindowNoResize(IntPtr hwnd, int x, int y)
        {
            if (hwnd == IntPtr.Zero) return;
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        private static bool IsAnyMouseButtonDown()
        {
            return ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0) ||
                   ((GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0) ||
                   ((GetAsyncKeyState(VK_MBUTTON) & 0x8000) != 0);
        }

        public static string ShowMenu(bool isDark, bool isDirectory, bool exists, bool isTextCopyable, string headerText)
        {
            CloseActiveMenu();

            string selectedAction = null;
            Point clickCursor = Cursor.Position;

            Thread t = new Thread(new ThreadStart(delegate
            {
                lock (MenuLock)
                {
                    if (!_visualStylesEnabled)
                    {
                        try
                        {
                            Application.EnableVisualStyles();
                            Application.SetCompatibleTextRenderingDefault(false);
                        }
                        catch
                        {
                        }
                        _visualStylesEnabled = true;
                    }
                }

                using (Form owner = new Form())
                {
                    owner.ShowInTaskbar = false;
                    owner.FormBorderStyle = FormBorderStyle.None;
                    owner.StartPosition = FormStartPosition.Manual;
                    owner.Location = clickCursor;
                    owner.Size = new Size(1, 1);
                    owner.Opacity = 0;
                    owner.TopMost = true;

                    owner.CreateControl();
                    IntPtr dummy = owner.Handle;
                    float dpi = GetMonitorDpiScale(dummy);

                    int padX = (int)Math.Round(4f * dpi);
                    int padY = (int)Math.Round(5f * dpi);
                    int headerH = (int)Math.Round(28f * dpi);
                    int itemH = (int)Math.Round(32f * dpi);
                    int sepH = (int)Math.Round(9f * dpi);
                    int textLeft = (int)Math.Round(34f * dpi);
                    int rightPad = (int)Math.Round(16f * dpi);
                    int minItemW = (int)Math.Round(216f * dpi);
                    int maxItemW = (int)Math.Round(300f * dpi);

                    using (Font menuFont = new Font("Microsoft YaHei UI", 12.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (Font headerFont = new Font("Microsoft YaHei UI", 11.2f * dpi, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (ContextMenuStrip menu = new ContextMenuStrip())
                    using (System.Windows.Forms.Timer watchTimer = new System.Windows.Forms.Timer())
                    {
                        NativeFileMenuRenderer renderer = new NativeFileMenuRenderer(isDark, dpi, textLeft, rightPad);

                        menu.Renderer = renderer;
                        menu.Font = menuFont;
                        menu.BackColor = renderer.BackgroundColor;
                        menu.LayoutStyle = ToolStripLayoutStyle.VerticalStackWithOverflow;
                        menu.Padding = new Padding(padX, padY, padX, padY);
                        menu.ShowImageMargin = false;
                        menu.ShowCheckMargin = false;
                        menu.DropShadowEnabled = true;
                        menu.AutoClose = true;

                        EventHandler onClick = delegate(object sender, EventArgs e)
                        {
                            ToolStripItem it = sender as ToolStripItem;
                            if (it != null && it.Tag is string)
                            {
                                selectedAction = (string)it.Tag;
                            }
                        };

                        List<ToolStripMenuItem> actionItems = new List<ToolStripMenuItem>();
                        List<ToolStripSeparator> seps = new List<ToolStripSeparator>();
                        ToolStripMenuItem headerItem = null;

                        if (!string.IsNullOrEmpty(headerText))
                        {
                            headerItem = MakeItem(headerText, "Header", false, headerFont, null);
                            menu.Items.Add(headerItem);

                            ToolStripSeparator hSep = new ToolStripSeparator();
                            hSep.AutoSize = false;
                            hSep.Margin = Padding.Empty;
                            seps.Add(hSep);
                            menu.Items.Add(hSep);
                        }

                        actionItems.Add(MakeItem(
                            isDirectory ? "打开文件夹" : "打开文件（默认程序）",
                            "open_default",
                            exists,
                            menuFont,
                            onClick));
                        menu.Items.Add(actionItems[actionItems.Count - 1]);

                        if (!isDirectory)
                        {
                            actionItems.Add(MakeItem("内置预览（侧边栏）", "preview", exists, menuFont, onClick));
                            menu.Items.Add(actionItems[actionItems.Count - 1]);
                            actionItems.Add(MakeItem("打开方式...", "open_with", exists, menuFont, onClick));
                            menu.Items.Add(actionItems[actionItems.Count - 1]);
                        }

                        ToolStripSeparator sep = new ToolStripSeparator();
                        sep.AutoSize = false;
                        sep.Margin = Padding.Empty;
                        seps.Add(sep);
                        menu.Items.Add(sep);

                        if (!isDirectory)
                        {
                            actionItems.Add(MakeItem("另存为...", "save_as", exists, menuFont, onClick));
                            menu.Items.Add(actionItems[actionItems.Count - 1]);
                        }

                        actionItems.Add(MakeItem("复制路径", "copy_path", true, menuFont, onClick));
                        menu.Items.Add(actionItems[actionItems.Count - 1]);
                        actionItems.Add(MakeItem(
                            isTextCopyable ? "复制文件内容" : "复制文件（可粘贴）",
                            "copy_content",
                            exists,
                            menuFont,
                            onClick));
                        menu.Items.Add(actionItems[actionItems.Count - 1]);
                        actionItems.Add(MakeItem("在资源管理器中打开", "reveal", exists, menuFont, onClick));
                        menu.Items.Add(actionItems[actionItems.Count - 1]);
                        actionItems.Add(MakeItem("在终端中打开目录", "open_terminal", exists, menuFont, onClick));
                        menu.Items.Add(actionItems[actionItems.Count - 1]);

                        int maxW = minItemW;
                        for (int i = 0; i < actionItems.Count; i++)
                        {
                            Size textSz = TextRenderer.MeasureText(
                                actionItems[i].Text,
                                menuFont,
                                new Size(int.MaxValue, itemH),
                                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                            int w = textLeft + textSz.Width + rightPad;
                            if (w > maxW) maxW = w;
                        }
                        if (maxW > maxItemW) maxW = maxItemW;

                        if (headerItem != null)
                        {
                            headerItem.Size = new Size(maxW, headerH);
                        }
                        for (int i = 0; i < actionItems.Count; i++)
                        {
                            actionItems[i].Size = new Size(maxW, itemH);
                        }
                        for (int i = 0; i < seps.Count; i++)
                        {
                            seps[i].Size = new Size(maxW, sepH);
                        }

                        Rectangle activeWa = Screen.FromPoint(clickCursor).WorkingArea;
                        Stopwatch openWatch = new Stopwatch();
                        bool armed = false;
                        bool closing = false;

                        Action safeCloseMenu = delegate
                        {
                            if (closing) return;
                            closing = true;
                            watchTimer.Stop();
                            try
                            {
                                if (menu.Visible && !menu.IsDisposed)
                                {
                                    menu.Close(ToolStripDropDownCloseReason.AppClicked);
                                }
                            }
                            catch
                            {
                            }
                        };

                        watchTimer.Interval = 30;
                        watchTimer.Tick += delegate
                        {
                            if (closing || menu.IsDisposed || !menu.Visible)
                            {
                                watchTimer.Stop();
                                return;
                            }

                            bool anyDown = IsAnyMouseButtonDown();
                            if (!armed)
                            {
                                if (!anyDown && openWatch.ElapsedMilliseconds >= 80)
                                {
                                    armed = true;
                                }
                                return;
                            }

                            if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0)
                            {
                                safeCloseMenu();
                                return;
                            }

                            if (anyDown && !menu.Bounds.Contains(Cursor.Position))
                            {
                                safeCloseMenu();
                            }
                        };

                        menu.Opened += delegate
                        {
                            if (menu.IsHandleCreated)
                            {
                                bool dwmOk = ApplyModernFrame(menu.Handle, isDark);
                                renderer.UseNativeDwmBorder = dwmOk;

                                Rectangle b = menu.Bounds;
                                const int margin = 6;
                                int maxX = Math.Max(activeWa.Left + margin, activeWa.Right - b.Width - margin);
                                int maxY = Math.Max(activeWa.Top + margin, activeWa.Bottom - b.Height - margin);
                                int tx = Clamp(b.X, activeWa.Left + margin, maxX);
                                int ty = Clamp(b.Y, activeWa.Top + margin, maxY);
                                if (tx != b.X || ty != b.Y)
                                {
                                    MoveWindowNoResize(menu.Handle, tx, ty);
                                }
                            }
                            openWatch.Restart();
                            watchTimer.Start();
                        };

                        menu.Closed += delegate
                        {
                            closing = true;
                            watchTimer.Stop();
                            try
                            {
                                if (!owner.IsDisposed && owner.IsHandleCreated)
                                {
                                    owner.BeginInvoke(new Action(delegate
                                    {
                                        try
                                        {
                                            if (!owner.IsDisposed) owner.Close();
                                        }
                                        catch
                                        {
                                        }
                                    }));
                                }
                            }
                            catch
                            {
                            }
                        };

                        owner.Deactivate += delegate
                        {
                            if (armed && !menu.Bounds.Contains(Cursor.Position))
                            {
                                safeCloseMenu();
                            }
                        };

                        owner.Shown += delegate
                        {
                            lock (MenuLock)
                            {
                                _activeOwner = owner;
                            }

                            owner.Activate();
                            ForceForeground(owner.Handle);

                            Size sz = menu.GetPreferredSize(Size.Empty);
                            const int margin = 6;
                            int x = clickCursor.X;
                            int y = clickCursor.Y;

                            if (x + sz.Width > activeWa.Right - margin)
                            {
                                x = clickCursor.X - sz.Width;
                            }
                            if (y + sz.Height > activeWa.Bottom - margin)
                            {
                                y = clickCursor.Y - sz.Height;
                            }

                            int maxX = Math.Max(activeWa.Left + margin, activeWa.Right - sz.Width - margin);
                            int maxY = Math.Max(activeWa.Top + margin, activeWa.Bottom - sz.Height - margin);
                            x = Clamp(x, activeWa.Left + margin, maxX);
                            y = Clamp(y, activeWa.Top + margin, maxY);

                            menu.Show(new Point(x, y));
                        };

                        try
                        {
                            Application.Run(owner);
                        }
                        finally
                        {
                            watchTimer.Stop();
                            lock (MenuLock)
                            {
                                if (_activeOwner == owner)
                                {
                                    _activeOwner = null;
                                }
                            }
                        }
                    }
                }
            }));

            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();

            return selectedAction;
        }

        private static ToolStripMenuItem MakeItem(string text, string actionTag, bool enabled, Font font, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.AutoSize = false;
            item.Tag = actionTag;
            item.Enabled = enabled;
            item.Font = font;
            item.Margin = Padding.Empty;
            item.Padding = Padding.Empty;
            if (onClick != null)
            {
                item.Click += onClick;
            }
            return item;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    internal sealed class NativeFileMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool _isDark;
        private readonly float _dpi;
        private readonly int _textLeft;
        private readonly int _rightPad;

        public bool UseNativeDwmBorder { get; set; }

        public NativeFileMenuRenderer(bool isDark, float dpi, int textLeft, int rightPad)
            : base(new NativeMenuColorTable(isDark))
        {
            _isDark = isDark;
            _dpi = dpi < 0.75f ? 1.0f : dpi;
            _textLeft = textLeft;
            _rightPad = rightPad;
            UseNativeDwmBorder = true;
            RoundedEdges = false;
        }

        public Color BackgroundColor
        {
            get { return _isDark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(255, 255, 255); }
        }

        private Color HeaderPillColor
        {
            get { return _isDark ? Color.FromArgb(38, 43, 54) : Color.FromArgb(241, 245, 249); }
        }

        private Color BorderColor
        {
            get { return _isDark ? Color.FromArgb(62, 71, 90) : Color.FromArgb(208, 217, 230); }
        }

        private Color HoverFillColor
        {
            get { return _isDark ? Color.FromArgb(44, 50, 64) : Color.FromArgb(237, 242, 252); }
        }

        private Color HoverBorderColor
        {
            get { return _isDark ? Color.FromArgb(62, 71, 91) : Color.FromArgb(200, 216, 242); }
        }

        private Color TextColor
        {
            get { return _isDark ? Color.FromArgb(238, 241, 245) : Color.FromArgb(23, 28, 38); }
        }

        private Color HeaderTextColor
        {
            get { return _isDark ? Color.FromArgb(164, 174, 192) : Color.FromArgb(84, 96, 116); }
        }

        private Color MutedColor
        {
            get { return _isDark ? Color.FromArgb(154, 163, 178) : Color.FromArgb(90, 100, 117); }
        }

        private Color DisabledColor
        {
            get { return _isDark ? Color.FromArgb(100, 109, 124) : Color.FromArgb(164, 174, 190); }
        }

        private Color SeparatorColor
        {
            get { return _isDark ? Color.FromArgb(46, 52, 64) : Color.FromArgb(226, 232, 240); }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(BackgroundColor))
            {
                e.Graphics.FillRectangle(bg, e.AffectedBounds);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (UseNativeDwmBorder) return;

            Rectangle rect = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string tag = e.Item.Tag as string;

            if (string.Equals(tag, "Header", StringComparison.Ordinal))
            {
                float hx = 2f * _dpi;
                float hy = 1.5f * _dpi;
                float hr = 5.5f * _dpi;
                RectangleF hRect = new RectangleF(hx, hy, e.Item.Width - hx * 2f, e.Item.Height - hy * 2f);
                using (GraphicsPath hp = CreateRoundedRect(hRect, hr))
                using (SolidBrush hb = new SolidBrush(HeaderPillColor))
                {
                    g.FillPath(hb, hp);
                }
                return;
            }

            if (e.Item.Enabled && e.Item.Selected)
            {
                float insetX = 2f * _dpi;
                float insetY = 1.5f * _dpi;
                float radius = 6f * _dpi;
                RectangleF rect = new RectangleF(insetX, insetY, e.Item.Width - insetX * 2f, e.Item.Height - insetY * 2f);
                using (GraphicsPath path = CreateRoundedRect(rect, radius))
                using (SolidBrush fill = new SolidBrush(HoverFillColor))
                using (Pen pen = new Pen(HoverBorderColor, Math.Max(1f, 0.85f * _dpi)))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            }

            if (!string.IsNullOrEmpty(tag))
            {
                Color iconColor = !e.Item.Enabled
                    ? DisabledColor
                    : (e.Item.Selected ? TextColor : MutedColor);
                float iconSize = 13.5f * _dpi;
                float ix = 12f * _dpi;
                float iy = (e.Item.Height - iconSize) / 2f;
                DrawActionIcon(g, tag, new RectangleF(ix, iy, iconSize, iconSize), iconColor, Math.Max(1.15f, 1.25f * _dpi));
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            string tag = e.Item.Tag as string;

            if (string.Equals(tag, "Header", StringComparison.Ordinal))
            {
                int hPadX = (int)Math.Round(10f * _dpi);
                Rectangle hRect = new Rectangle(hPadX, 0, Math.Max(1, e.Item.Width - hPadX * 2), e.Item.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    e.Text,
                    e.TextFont,
                    hRect,
                    HeaderTextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }

            e.TextColor = e.Item.Enabled ? TextColor : DisabledColor;
            Rectangle textRect = new Rectangle(
                _textLeft,
                0,
                Math.Max(1, e.Item.Width - _textLeft - _rightPad),
                e.Item.Height);

            TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.TextFont,
                textRect,
                e.TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            int padX = (int)Math.Round(10f * _dpi);
            using (Pen pen = new Pen(SeparatorColor, Math.Max(1f, 0.9f * _dpi)))
            {
                e.Graphics.DrawLine(pen, padX, y, e.Item.Width - padX, y);
            }
        }

        private static void DrawActionIcon(Graphics g, string tag, RectangleF r, Color color, float stroke)
        {
            float x = r.X;
            float y = r.Y;
            float w = r.Width;
            float h = r.Height;

            using (Pen pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (tag == "open_default")
                {
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.16f, x + w * 0.16f, y + h * 0.16f);
                    g.DrawLine(pen, x + w * 0.16f, y + h * 0.16f, x + w * 0.16f, y + h * 0.86f);
                    g.DrawLine(pen, x + w * 0.16f, y + h * 0.86f, x + w * 0.84f, y + h * 0.86f);
                    g.DrawLine(pen, x + w * 0.84f, y + h * 0.86f, x + w * 0.84f, y + h * 0.52f);
                    g.DrawLine(pen, x + w * 0.44f, y + h * 0.56f, x + w * 0.88f, y + h * 0.12f);
                    g.DrawLine(pen, x + w * 0.62f, y + h * 0.12f, x + w * 0.88f, y + h * 0.12f);
                    g.DrawLine(pen, x + w * 0.88f, y + h * 0.12f, x + w * 0.88f, y + h * 0.38f);
                }
                else if (tag == "preview")
                {
                    using (GraphicsPath eye = new GraphicsPath())
                    {
                        eye.AddBezier(
                            x + w * 0.06f, y + h * 0.50f,
                            x + w * 0.28f, y + h * 0.12f,
                            x + w * 0.72f, y + h * 0.12f,
                            x + w * 0.94f, y + h * 0.50f);
                        eye.AddBezier(
                            x + w * 0.94f, y + h * 0.50f,
                            x + w * 0.72f, y + h * 0.88f,
                            x + w * 0.28f, y + h * 0.88f,
                            x + w * 0.06f, y + h * 0.50f);
                        g.DrawPath(pen, eye);
                    }
                    float pr = w * 0.17f;
                    g.DrawEllipse(pen, x + w * 0.50f - pr, y + h * 0.50f - pr, pr * 2f, pr * 2f);
                }
                else if (tag == "open_with")
                {
                    float s = w * 0.34f;
                    float g1 = w * 0.10f;
                    float g2 = w * 0.56f;
                    g.DrawRectangle(pen, x + g1, y + g1, s, s);
                    g.DrawRectangle(pen, x + g2, y + g1, s, s);
                    g.DrawRectangle(pen, x + g1, y + g2, s, s);
                    g.DrawRectangle(pen, x + g2, y + g2, s, s);
                }
                else if (tag == "save_as")
                {
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.12f, x + w * 0.50f, y + h * 0.64f);
                    g.DrawLine(pen, x + w * 0.28f, y + h * 0.44f, x + w * 0.50f, y + h * 0.66f);
                    g.DrawLine(pen, x + w * 0.72f, y + h * 0.44f, x + w * 0.50f, y + h * 0.66f);
                    g.DrawLine(pen, x + w * 0.14f, y + h * 0.68f, x + w * 0.14f, y + h * 0.88f);
                    g.DrawLine(pen, x + w * 0.14f, y + h * 0.88f, x + w * 0.86f, y + h * 0.88f);
                    g.DrawLine(pen, x + w * 0.86f, y + h * 0.88f, x + w * 0.86f, y + h * 0.68f);
                }
                else if (tag == "copy_path")
                {
                    g.DrawLine(pen, x + w * 0.34f, y + h * 0.66f, x + w * 0.66f, y + h * 0.34f);
                    float r1 = w * 0.20f;
                    g.DrawArc(pen, x + w * 0.08f, y + h * 0.44f, r1 * 2f, r1 * 2f, 45, 180);
                    g.DrawArc(pen, x + w * 0.52f, y + h * 0.16f, r1 * 2f, r1 * 2f, 225, 180);
                    g.DrawLine(pen, x + w * 0.20f, y + h * 0.50f, x + w * 0.36f, y + h * 0.34f);
                    g.DrawLine(pen, x + w * 0.38f, y + h * 0.80f, x + w * 0.54f, y + h * 0.64f);
                    g.DrawLine(pen, x + w * 0.46f, y + h * 0.24f, x + w * 0.62f, y + h * 0.14f);
                    g.DrawLine(pen, x + w * 0.72f, y + h * 0.64f, x + w * 0.88f, y + h * 0.48f);
                }
                else if (tag == "copy_content")
                {
                    g.DrawRectangle(pen, x + w * 0.36f, y + h * 0.32f, w * 0.52f, h * 0.56f);
                    g.DrawLine(pen, x + w * 0.22f, y + h * 0.64f, x + w * 0.12f, y + h * 0.64f);
                    g.DrawLine(pen, x + w * 0.12f, y + h * 0.64f, x + w * 0.12f, y + h * 0.12f);
                    g.DrawLine(pen, x + w * 0.12f, y + h * 0.12f, x + w * 0.64f, y + h * 0.12f);
                    g.DrawLine(pen, x + w * 0.64f, y + h * 0.12f, x + w * 0.64f, y + h * 0.22f);
                }
                else if (tag == "reveal")
                {
                    PointF[] folder = new PointF[]
                    {
                        new PointF(x + w * 0.10f, y + h * 0.22f),
                        new PointF(x + w * 0.40f, y + h * 0.22f),
                        new PointF(x + w * 0.50f, y + h * 0.34f),
                        new PointF(x + w * 0.90f, y + h * 0.34f),
                        new PointF(x + w * 0.90f, y + h * 0.84f),
                        new PointF(x + w * 0.10f, y + h * 0.84f)
                    };
                    g.DrawPolygon(pen, folder);
                }
                else if (tag == "open_terminal")
                {
                    // Prompt chevron >_
                    g.DrawLine(pen, x + w * 0.16f, y + h * 0.26f, x + w * 0.48f, y + h * 0.52f);
                    g.DrawLine(pen, x + w * 0.48f, y + h * 0.52f, x + w * 0.16f, y + h * 0.78f);
                    g.DrawLine(pen, x + w * 0.54f, y + h * 0.78f, x + w * 0.88f, y + h * 0.78f);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float r = Math.Max(0.5f, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
            float d = r * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class NativeMenuColorTable : ProfessionalColorTable
    {
        private readonly bool _isDark;

        public NativeMenuColorTable(bool isDark)
        {
            _isDark = isDark;
        }

        public override Color ToolStripDropDownBackground
        {
            get { return _isDark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(255, 255, 255); }
        }

        public override Color ImageMarginGradientBegin
        {
            get { return ToolStripDropDownBackground; }
        }

        public override Color ImageMarginGradientMiddle
        {
            get { return ToolStripDropDownBackground; }
        }

        public override Color ImageMarginGradientEnd
        {
            get { return ToolStripDropDownBackground; }
        }

        public override Color MenuBorder
        {
            get { return _isDark ? Color.FromArgb(62, 71, 90) : Color.FromArgb(208, 217, 230); }
        }
    }
}
