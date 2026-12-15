using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LiteRDP.Services;

namespace LiteRDP.Controls
{
    /// <summary>
    /// Выпадающий список с полноценной тёмной/светлой отрисовкой (без белых системных рамок и кнопок).
    /// </summary>
    public sealed class ThemedComboBox : ComboBox
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_CTLCOLOREDIT = 0x0133;
        private const int WM_CTLCOLORSTATIC = 0x0138;

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(int crColor);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern int SetBkColor(IntPtr hdc, int crColor);

        [DllImport("gdi32.dll")]
        private static extern int SetTextColor(IntPtr hdc, int crColor);

        private IntPtr _darkEditBrush;
        private Color _darkEditBrushColor;

        public ThemedComboBox()
        {
            FlatStyle = FlatStyle.Flat;
            ItemHeight = Math.Max(17, Font.Height + 3);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ItemHeight = Math.Max(17, Font.Height + 3);
        }

        protected override void Dispose(bool disposing)
        {
            if (_darkEditBrush != IntPtr.Zero)
            {
                DeleteObject(_darkEditBrush);
                _darkEditBrush = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate(true);
        }

        public new ComboBoxStyle DropDownStyle
        {
            get { return base.DropDownStyle; }
            set
            {
                base.DropDownStyle = value;
                if (value == ComboBoxStyle.DropDownList)
                {
                    DrawMode = DrawMode.OwnerDrawFixed;
                }
                else
                {
                    DrawMode = DrawMode.Normal;
                }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RefreshTheme();
        }

        public void RefreshTheme()
        {
            ThemePalette p = ThemeService.Palette;
            BackColor = p.InputBg;
            ForeColor = p.InputFg;
            if (IsHandleCreated)
            {
                ThemeService.ApplyNativeControlTheme(Handle, p.IsDark, "DarkMode_CFD");
            }
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            ThemePalette p = ThemeService.Palette;
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected
                && (e.State & DrawItemState.ComboBoxEdit) != DrawItemState.ComboBoxEdit;
            bool isEditArea = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;

            Color bg = isSelected ? p.PrimaryBg : (isEditArea ? p.InputBg : p.SurfaceBg);
            Color fg = isSelected ? Color.White : p.InputFg;
            if (!Enabled)
            {
                bg = p.DisabledBg;
                fg = p.DisabledFg;
            }

            using (SolidBrush br = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(br, e.Bounds);
            }

            if (e.Index >= 0 && e.Index < Items.Count)
            {
                string text = GetItemText(Items[e.Index]);
                Rectangle textRect = new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 6), e.Bounds.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    text,
                    e.Font ?? Font,
                    textRect,
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WM_CTLCOLORSTATIC || m.Msg == WM_CTLCOLOREDIT)
                && DropDownStyle != ComboBoxStyle.DropDownList
                && ThemeService.IsDark)
            {
                ThemePalette pal = ThemeService.Palette;
                Color bg = Enabled ? pal.InputBg : pal.DisabledBg;
                Color fg = Enabled ? pal.InputFg : pal.DisabledFg;
                SetBkColor(m.WParam, ColorTranslator.ToWin32(bg));
                SetTextColor(m.WParam, ColorTranslator.ToWin32(fg));
                if (_darkEditBrush == IntPtr.Zero || _darkEditBrushColor != bg)
                {
                    if (_darkEditBrush != IntPtr.Zero)
                    {
                        DeleteObject(_darkEditBrush);
                    }
                    _darkEditBrush = CreateSolidBrush(ColorTranslator.ToWin32(bg));
                    _darkEditBrushColor = bg;
                }
                m.Result = _darkEditBrush;
                return;
            }

            base.WndProc(ref m);
            if (m.Msg == WM_PAINT && IsHandleCreated)
            {
                ThemePalette p = ThemeService.Palette;
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    Color bg = Enabled ? p.InputBg : p.DisabledBg;
                    Color border = Enabled ? p.ButtonBorder : p.DisabledBorder;
                    Color arrowColor = Enabled ? p.TextMuted : p.DisabledFg;

                    // Перекрываем системную светлую внутреннюю кромку и кнопку стрелки.
                    int btnW = 19;
                    Rectangle arrowBox = new Rectangle(Width - btnW - 1, 1, btnW, Math.Max(1, Height - 2));
                    using (SolidBrush bgBr = new SolidBrush(bg))
                    using (Pen innerPen = new Pen(bg, 2f))
                    using (Pen borderPen = new Pen(border, 1f))
                    {
                        g.DrawRectangle(innerPen, 1, 1, Math.Max(0, Width - 3), Math.Max(0, Height - 3));
                        g.FillRectangle(bgBr, arrowBox);
                        g.DrawRectangle(borderPen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
                    }

                    // Чёткая векторная стрелка вниз.
                    int cx = arrowBox.Left + arrowBox.Width / 2;
                    int cy = arrowBox.Top + arrowBox.Height / 2;
                    Point[] tri = new Point[]
                    {
                        new Point(cx - 4, cy - 2),
                        new Point(cx + 4, cy - 2),
                        new Point(cx, cy + 3)
                    };
                    SmoothingMode prevMode = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush arrowBr = new SolidBrush(arrowColor))
                    {
                        g.FillPolygon(arrowBr, tri);
                    }
                    g.SmoothingMode = prevMode;
                }
            }
        }
    }

    /// <summary>
    /// TabControl с полностью плоской тёмной/светлой отрисовкой без белых рамок и вкладок.
    /// </summary>
    public sealed class ThemedTabControl : TabControl
    {
        public ThemedTabControl()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SizeMode = TabSizeMode.Normal;
            Padding = new Point(14, 5);
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            ThemePalette p = ThemeService.Palette;
            using (SolidBrush br = new SolidBrush(p.WindowBg))
            {
                pevent.Graphics.FillRectangle(br, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeService.Palette;
            Graphics g = e.Graphics;

            using (SolidBrush bgBr = new SolidBrush(p.WindowBg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }

            // Рамка вокруг области содержимого вкладок.
            Rectangle bodyRect = DisplayRectangle;
            Rectangle frameRect = new Rectangle(
                Math.Max(0, bodyRect.Left - 2),
                Math.Max(0, bodyRect.Top - 2),
                Math.Min(Width - 1, bodyRect.Width + 3),
                Math.Min(Height - 1, bodyRect.Height + 3));

            using (Pen borderPen = new Pen(p.BorderColor, 1f))
            {
                g.DrawRectangle(borderPen, frameRect);
            }

            // Отрисовка заголовков вкладок.
            for (int i = 0; i < TabPages.Count; i++)
            {
                Rectangle tabRect = GetTabRect(i);
                bool active = (i == SelectedIndex);
                Rectangle drawRect = new Rectangle(tabRect.X, tabRect.Y, tabRect.Width, frameRect.Top - tabRect.Y + (active ? 1 : 0));

                Color tabBg = active ? p.SurfaceBg : p.WindowBg;
                Color tabFg = active ? p.TextPrimary : p.TextMuted;

                using (SolidBrush tBr = new SolidBrush(tabBg))
                {
                    g.FillRectangle(tBr, drawRect);
                }

                if (active)
                {
                    using (Pen bPen = new Pen(p.BorderColor, 1f))
                    {
                        g.DrawLine(bPen, drawRect.Left, drawRect.Top, drawRect.Left, drawRect.Bottom - 1);
                        g.DrawLine(bPen, drawRect.Right - 1, drawRect.Top, drawRect.Right - 1, drawRect.Bottom - 1);
                    }
                    using (SolidBrush accentBr = new SolidBrush(p.PrimaryBg))
                    {
                        g.FillRectangle(accentBr, drawRect.Left, drawRect.Top, drawRect.Width, 3);
                    }
                }
                else
                {
                    using (Pen bPen = new Pen(p.BorderColor, 1f))
                    {
                        g.DrawLine(bPen, drawRect.Left, drawRect.Bottom - 1, drawRect.Right - 1, drawRect.Bottom - 1);
                    }
                }

                Font tabFont = active ? new Font(Font, FontStyle.Bold) : Font;
                try
                {
                    TextRenderer.DrawText(
                        g,
                        TabPages[i].Text,
                        tabFont,
                        drawRect,
                        tabFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                finally
                {
                    if (active && tabFont != Font) tabFont.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// GroupBox с мягкой 1px-рамкой в цвет темы (без резкого белого контура).
    /// </summary>
    public sealed class ThemedGroupBox : GroupBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeService.Palette;
            Graphics g = e.Graphics;
            Color bg = Parent != null ? Parent.BackColor : p.WindowBg;

            using (SolidBrush bgBr = new SolidBrush(bg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }

            Size textSize = TextRenderer.MeasureText(
                g,
                Text ?? "",
                Font,
                new Size(Math.Max(10, Width - 20), Height),
                TextFormatFlags.NoPrefix);

            int borderTop = Math.Max(6, textSize.Height / 2);
            Rectangle borderRect = new Rectangle(0, borderTop, Math.Max(0, Width - 1), Math.Max(0, Height - borderTop - 1));
            using (Pen pen = new Pen(p.BorderColor, 1f))
            {
                g.DrawRectangle(pen, borderRect);
            }

            if (!string.IsNullOrEmpty(Text))
            {
                Rectangle textRect = new Rectangle(10, 0, Math.Min(Width - 16, textSize.Width + 6), textSize.Height + 2);
                using (SolidBrush clearBr = new SolidBrush(bg))
                {
                    g.FillRectangle(clearBr, textRect);
                }
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    new Rectangle(12, 0, Math.Max(0, Width - 18), textSize.Height + 2),
                    p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>
    /// Кнопка с читаемым отображением отключённого состояния (!Enabled) в светлой и тёмной темах.
    /// </summary>
    public sealed class ThemedButton : Button
    {
        protected override void OnPaint(PaintEventArgs pevent)
        {
            if (!Enabled)
            {
                ThemePalette p = ThemeService.Palette;
                Graphics g = pevent.Graphics;
                using (SolidBrush br = new SolidBrush(p.DisabledBg))
                using (Pen pen = new Pen(p.DisabledBorder, 1f))
                {
                    g.FillRectangle(br, ClientRectangle);
                    g.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
                }
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    ClientRectangle,
                    p.DisabledFg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }
            base.OnPaint(pevent);
        }
    }

    /// <summary>
    /// NumericUpDown с тёмной рамкой и тёмными стрелками ▲▼ в тёмной теме.
    /// </summary>
    public sealed class ThemedNumericUpDown : NumericUpDown
    {
        private DarkUpDownSpinnerWindow _spinnerPainter;

        public ThemedNumericUpDown()
        {
            BorderStyle = BorderStyle.FixedSingle;
            DarkBorderHelper.Attach(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RefreshTheme();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            RefreshTheme();
        }

        public void RefreshTheme()
        {
            ThemePalette p = ThemeService.Palette;
            BackColor = Enabled ? p.InputBg : p.DisabledBg;
            ForeColor = Enabled ? p.InputFg : p.DisabledFg;
            if (IsHandleCreated)
            {
                ThemeService.ApplyNativeControlTheme(Handle, p.IsDark, "DarkMode_Explorer");
            }
            if (Controls.Count > 0)
            {
                Control upDown = Controls[0];
                if (_spinnerPainter == null)
                {
                    _spinnerPainter = new DarkUpDownSpinnerWindow(upDown);
                }
                upDown.Invalidate();
            }
            if (Controls.Count > 1)
            {
                Controls[1].BackColor = Enabled ? p.InputBg : p.DisabledBg;
                Controls[1].ForeColor = Enabled ? p.InputFg : p.DisabledFg;
            }
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _spinnerPainter != null)
            {
                _spinnerPainter.Detach();
                _spinnerPainter = null;
            }
            base.Dispose(disposing);
        }

        private sealed class DarkUpDownSpinnerWindow : NativeWindow
        {
            private const int WM_PAINT = 0x000F;
            private readonly Control _ctrl;

            public DarkUpDownSpinnerWindow(Control ctrl)
            {
                _ctrl = ctrl;
                if (_ctrl.IsHandleCreated) AssignHandle(_ctrl.Handle);
                _ctrl.HandleCreated += OnCreated;
                _ctrl.HandleDestroyed += OnDestroyed;
            }

            private void OnCreated(object sender, EventArgs e)
            {
                if (Handle == IntPtr.Zero && _ctrl.IsHandleCreated) AssignHandle(_ctrl.Handle);
            }

            private void OnDestroyed(object sender, EventArgs e)
            {
                if (Handle != IntPtr.Zero) ReleaseHandle();
            }

            public void Detach()
            {
                _ctrl.HandleCreated -= OnCreated;
                _ctrl.HandleDestroyed -= OnDestroyed;
                if (Handle != IntPtr.Zero) ReleaseHandle();
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == WM_PAINT && ThemeService.IsDark && Handle != IntPtr.Zero)
                {
                    ThemePalette p = ThemeService.Palette;
                    int w = _ctrl.Width;
                    int h = _ctrl.Height;
                    if (w <= 2 || h <= 2) return;

                    using (Graphics g = Graphics.FromHwnd(Handle))
                    {
                        int mid = h / 2;
                        bool enabled = _ctrl.Enabled;
                        Color bgColor = enabled ? p.ButtonBg : p.DisabledBg;
                        Color borderColor = enabled ? p.ButtonBorder : p.DisabledBorder;
                        Color triColor = enabled ? p.TextMuted : p.DisabledFg;

                        using (SolidBrush bgBr = new SolidBrush(bgColor))
                        using (Pen borderPen = new Pen(borderColor, 1f))
                        using (SolidBrush triBr = new SolidBrush(triColor))
                        {
                            g.FillRectangle(bgBr, 0, 0, w, h);
                            g.DrawLine(borderPen, 0, 0, 0, h - 1);
                            g.DrawLine(borderPen, 0, mid, w - 1, mid);

                            int cx = w / 2;
                            int cyUp = Math.Max(3, mid / 2);
                            int cyDn = Math.Min(h - 3, mid + (h - mid) / 2);
                            int triHalfW = Math.Max(3, Math.Min(5, w / 5));
                            int triHalfH = Math.Max(2, triHalfW - 1);

                            SmoothingMode prev = g.SmoothingMode;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.FillPolygon(triBr, new Point[]
                            {
                                new Point(cx, cyUp - triHalfH),
                                new Point(cx - triHalfW, cyUp + triHalfH),
                                new Point(cx + triHalfW, cyUp + triHalfH)
                            });
                            g.FillPolygon(triBr, new Point[]
                            {
                                new Point(cx - triHalfW, cyDn - triHalfH),
                                new Point(cx + triHalfW, cyDn - triHalfH),
                                new Point(cx, cyDn + triHalfH)
                            });
                            g.SmoothingMode = prev;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Перерисовывает внешнюю рамку (WM_NCPAINT / WM_PAINT) для TextBox, NumericUpDown и CheckedListBox
    /// цветом темы, устраняя яркую белую 1px-обводку в тёмном режиме.
    /// </summary>
    public sealed class DarkBorderHelper : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_NCPAINT = 0x0085;

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        private static readonly ConditionalWeakTable<Control, DarkBorderHelper> _attached =
            new ConditionalWeakTable<Control, DarkBorderHelper>();

        private readonly Control _ctrl;

        private DarkBorderHelper(Control ctrl)
        {
            _ctrl = ctrl;
            if (_ctrl.IsHandleCreated)
            {
                AssignHandle(_ctrl.Handle);
            }
            _ctrl.HandleCreated += OnHandleCreated;
            _ctrl.HandleDestroyed += OnHandleDestroyed;
            _ctrl.Disposed += OnDisposed;
        }

        public static void Attach(Control ctrl)
        {
            if (ctrl == null || ctrl.IsDisposed) return;
            DarkBorderHelper existing;
            if (_attached.TryGetValue(ctrl, out existing))
            {
                return;
            }
            _attached.Add(ctrl, new DarkBorderHelper(ctrl));
        }

        private void OnHandleCreated(object sender, EventArgs e)
        {
            if (Handle == IntPtr.Zero && _ctrl.IsHandleCreated)
            {
                AssignHandle(_ctrl.Handle);
            }
        }

        private void OnHandleDestroyed(object sender, EventArgs e)
        {
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }

        private void OnDisposed(object sender, EventArgs e)
        {
            _attached.Remove(_ctrl);
            _ctrl.HandleCreated -= OnHandleCreated;
            _ctrl.HandleDestroyed -= OnHandleDestroyed;
            _ctrl.Disposed -= OnDisposed;
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if ((m.Msg == WM_NCPAINT || m.Msg == WM_PAINT) && ThemeService.IsDark && Handle != IntPtr.Zero)
            {
                IntPtr hdc = GetWindowDC(Handle);
                if (hdc != IntPtr.Zero)
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHdc(hdc))
                        {
                            ThemePalette p = ThemeService.Palette;
                            Color border = _ctrl.Enabled ? p.ButtonBorder : p.DisabledBorder;
                            using (Pen pen = new Pen(border, 1f))
                            {
                                g.DrawRectangle(pen, 0, 0, Math.Max(0, _ctrl.Width - 1), Math.Max(0, _ctrl.Height - 1));
                            }
                        }
                    }
                    finally
                    {
                        ReleaseDC(Handle, hdc);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Закрашивает фон системного заголовка SysHeader32 таблицы ListView (включая пустую область справа
    /// от последней колонки), полностью убирая белую полосу в тёмной теме.
    /// </summary>
    public sealed class DarkListHeaderPainter : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;
        private const int LVM_GETHEADER = 0x101F;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        private readonly ListView _listView;

        public DarkListHeaderPainter(ListView listView)
        {
            _listView = listView;
            AttachToHeader();
            _listView.HandleCreated += delegate { AttachToHeader(); };
            _listView.HandleDestroyed += delegate { Detach(); };
            _listView.Disposed += delegate { Detach(); };
        }

        public void AttachToHeader()
        {
            if (_listView == null || !_listView.IsHandleCreated) return;
            IntPtr headerHwnd = SendMessage(_listView.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
            if (headerHwnd == IntPtr.Zero) return;

            if (Handle != headerHwnd)
            {
                if (Handle != IntPtr.Zero) ReleaseHandle();
                AssignHandle(headerHwnd);
            }
            ThemeService.ApplyNativeControlTheme(headerHwnd, ThemeService.IsDark, "DarkMode_ItemsView");
        }

        public void RefreshHeader()
        {
            AttachToHeader();
            if (Handle != IntPtr.Zero)
            {
                ThemeService.ApplyNativeControlTheme(Handle, ThemeService.IsDark, "DarkMode_ItemsView");
                _listView.Invalidate(true);
            }
        }

        public void Detach()
        {
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND && Handle != IntPtr.Zero)
            {
                RECT rc;
                if (GetClientRect(Handle, out rc))
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    using (SolidBrush br = new SolidBrush(ThemeService.Palette.HeaderBg))
                    {
                        g.FillRectangle(br, 0, 0, rc.Right - rc.Left, rc.Bottom - rc.Top);
                    }
                    m.Result = (IntPtr)1;
                    return;
                }
            }

            base.WndProc(ref m);

            if (m.Msg == WM_PAINT && Handle != IntPtr.Zero)
            {
                RECT rc;
                if (GetClientRect(Handle, out rc))
                {
                    int totalColsWidth = 0;
                    foreach (ColumnHeader col in _listView.Columns)
                    {
                        totalColsWidth += col.Width;
                    }
                    int headerW = rc.Right - rc.Left;
                    int headerH = rc.Bottom - rc.Top;
                    if (headerW > totalColsWidth)
                    {
                        ThemePalette p = ThemeService.Palette;
                        using (Graphics g = Graphics.FromHwnd(Handle))
                        using (SolidBrush br = new SolidBrush(p.HeaderBg))
                        using (Pen pen = new Pen(p.BorderColor, 1f))
                        {
                            Rectangle trail = new Rectangle(totalColsWidth, 0, headerW - totalColsWidth, headerH);
                            g.FillRectangle(br, trail);
                            g.DrawLine(pen, trail.Left, headerH - 1, headerW, headerH - 1);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// CheckBox с полноценной отрисовкой в светлой и тёмной темах для всех состояний и масштабированием DPI.
    /// </summary>
    public sealed class ThemedCheckBox : CheckBox
    {
        private bool _hovered;

        public ThemedCheckBox()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
        }

        private int GetBoxSize()
        {
            return Math.Max(13, (int)Math.Round(Font.Height * 0.82));
        }

        private int GetBoxGap()
        {
            int boxSize = GetBoxSize();
            return Math.Max(5, (int)Math.Round(boxSize * 0.4));
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int boxSize = GetBoxSize();
            int gap = GetBoxGap();
            int textLeft = boxSize + gap;
            string text = Text ?? "";
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine;
            if (!UseMnemonic) measureFlags |= TextFormatFlags.NoPrefix;
            Size textSize = string.IsNullOrEmpty(text)
                ? new Size(0, Font.Height)
                : TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), measureFlags);
            return new Size(textLeft + textSize.Width + 2, Math.Max(boxSize + 2, textSize.Height + 2));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            ThemePalette p = ThemeService.Palette;
            Graphics g = pevent.Graphics;

            Color parentBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : p.WindowBg;
            using (SolidBrush bgBr = new SolidBrush(parentBg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }

            int boxSize = GetBoxSize();
            int gap = GetBoxGap();
            int boxY = Math.Max(0, (Height - boxSize) / 2);
            Rectangle boxRect = new Rectangle(0, boxY, boxSize, boxSize);

            Color boxBg;
            Color boxBorder;
            Color checkColor;
            Color textColor;

            if (!Enabled)
            {
                boxBg = p.DisabledBg;
                boxBorder = p.DisabledBorder;
                checkColor = p.DisabledFg;
                textColor = p.DisabledFg;
            }
            else if (Checked)
            {
                boxBg = p.PrimaryBg;
                boxBorder = _hovered ? (p.IsDark ? Color.FromArgb(120, 185, 255) : Color.FromArgb(15, 90, 175)) : p.PrimaryBg;
                checkColor = p.PrimaryFg;
                textColor = p.TextPrimary;
            }
            else
            {
                boxBg = p.InputBg;
                boxBorder = _hovered ? p.PrimaryBg : p.ButtonBorder;
                checkColor = p.PrimaryFg;
                textColor = p.TextPrimary;
            }

            using (SolidBrush boxBr = new SolidBrush(boxBg))
            using (Pen borderPen = new Pen(boxBorder, 1f))
            {
                g.FillRectangle(boxBr, boxRect);
                g.DrawRectangle(borderPen, boxRect.X, boxRect.Y, boxSize - 1, boxSize - 1);
            }

            if (Checked)
            {
                SmoothingMode prev = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float penWidth = Math.Max(1.6f, boxSize * 0.14f);
                using (Pen checkPen = new Pen(checkColor, penWidth))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    PointF p1 = new PointF(boxRect.Left + boxSize * 0.22f, boxRect.Top + boxSize * 0.52f);
                    PointF p2 = new PointF(boxRect.Left + boxSize * 0.42f, boxRect.Top + boxSize * 0.72f);
                    PointF p3 = new PointF(boxRect.Left + boxSize * 0.78f, boxRect.Top + boxSize * 0.30f);
                    g.DrawLines(checkPen, new PointF[] { p1, p2, p3 });
                }
                g.SmoothingMode = prev;
            }

            int textX = boxSize + gap;
            Rectangle textRect = new Rectangle(textX, 0, Math.Max(0, Width - textX), Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            if (!UseMnemonic) flags |= TextFormatFlags.NoPrefix;
            if (!AutoSize) flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, Font, textRect, textColor, flags);

            if (Focused && ShowFocusCues && textRect.Width > 2 && textRect.Height > 2)
            {
                Rectangle focusRect = new Rectangle(
                    textRect.X,
                    Math.Max(0, boxY - 1),
                    Math.Max(1, textRect.Width - 1),
                    Math.Min(Height - 1, boxSize + 2));
                ControlPaint.DrawFocusRectangle(g, focusRect, textColor, parentBg);
            }
        }
    }

    /// <summary>
    /// CheckedListBox с полноценной отрисовкой в светлой и тёмной темах (включая disabled) и DPI-высотой строк.
    /// </summary>
    public sealed class ThemedCheckedListBox : CheckedListBox
    {
        private const int LB_SETITEMHEIGHT = 0x01A0;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private int _itemHeight = 18;

        public ThemedCheckedListBox()
        {
            BorderStyle = BorderStyle.FixedSingle;
            IntegralHeight = false;
            CheckOnClick = true;
            DarkBorderHelper.Attach(this);
            _itemHeight = Math.Max(18, Font.Height + 4);
        }

        public override int ItemHeight
        {
            get { return _itemHeight > 0 ? _itemHeight : 18; }
            set
            {
                int clamped = Math.Max(14, value);
                bool changed = (_itemHeight != clamped);
                _itemHeight = clamped;
                if (IsHandleCreated)
                {
                    SendMessage(Handle, LB_SETITEMHEIGHT, IntPtr.Zero, (IntPtr)_itemHeight);
                    if (changed) Refresh();
                    else Invalidate();
                }
                else if (changed)
                {
                    Invalidate();
                }
            }
        }

        public void RefreshTheme()
        {
            ThemePalette p = ThemeService.Palette;
            BackColor = Enabled ? p.InputBg : p.DisabledBg;
            ForeColor = Enabled ? p.InputFg : p.DisabledFg;
            ItemHeight = Math.Max(18, Font.Height + 4);
            if (IsHandleCreated)
            {
                ThemeService.ApplyNativeControlTheme(Handle, p.IsDark, "DarkMode_Explorer");
            }
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SendMessage(Handle, LB_SETITEMHEIGHT, IntPtr.Zero, (IntPtr)_itemHeight);
            RefreshTheme();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            RefreshTheme();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            RefreshTheme();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            ThemePalette p = ThemeService.Palette;
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                Color emptyBg = Enabled ? p.InputBg : p.DisabledBg;
                using (SolidBrush br = new SolidBrush(emptyBg))
                {
                    e.Graphics.FillRectangle(br, e.Bounds);
                }
                return;
            }

            bool isChecked = GetItemChecked(e.Index);
            bool isSelected = Enabled && ((e.State & DrawItemState.Selected) == DrawItemState.Selected);
            bool hasFocus = Enabled && ((e.State & DrawItemState.Focus) == DrawItemState.Focus) && ShowFocusCues;

            Color rowBg = !Enabled
                ? p.DisabledBg
                : (isSelected ? p.PrimaryBg : p.InputBg);
            Color textColor = !Enabled
                ? p.DisabledFg
                : (isSelected ? p.PrimaryFg : p.InputFg);

            using (SolidBrush bgBr = new SolidBrush(rowBg))
            {
                e.Graphics.FillRectangle(bgBr, e.Bounds);
            }

            Font itemFont = e.Font ?? Font;
            int boxSize = Math.Max(12, (int)Math.Round(itemFont.Height * 0.78));
            boxSize = Math.Min(boxSize, Math.Max(12, e.Bounds.Height - 4));
            int boxX = e.Bounds.Left + 4;
            int boxY = e.Bounds.Top + Math.Max(0, (e.Bounds.Height - boxSize) / 2);
            Rectangle boxRect = new Rectangle(boxX, boxY, boxSize, boxSize);

            Color boxBg;
            Color boxBorder;
            Color checkColor;
            if (!Enabled)
            {
                boxBg = p.DisabledBg;
                boxBorder = p.DisabledBorder;
                checkColor = p.DisabledFg;
            }
            else if (isChecked)
            {
                boxBg = isSelected ? p.PrimaryFg : p.PrimaryBg;
                boxBorder = isSelected ? p.PrimaryFg : p.PrimaryBg;
                checkColor = isSelected ? p.PrimaryBg : p.PrimaryFg;
            }
            else
            {
                boxBg = p.InputBg;
                boxBorder = isSelected ? p.PrimaryFg : p.ButtonBorder;
                checkColor = p.PrimaryFg;
            }

            using (SolidBrush boxBr = new SolidBrush(boxBg))
            using (Pen borderPen = new Pen(boxBorder, 1f))
            {
                e.Graphics.FillRectangle(boxBr, boxRect);
                e.Graphics.DrawRectangle(borderPen, boxRect.X, boxRect.Y, boxSize - 1, boxSize - 1);
            }

            if (isChecked)
            {
                SmoothingMode prev = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float penWidth = Math.Max(1.5f, boxSize * 0.14f);
                using (Pen checkPen = new Pen(checkColor, penWidth))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    PointF p1 = new PointF(boxRect.Left + boxSize * 0.22f, boxRect.Top + boxSize * 0.52f);
                    PointF p2 = new PointF(boxRect.Left + boxSize * 0.42f, boxRect.Top + boxSize * 0.72f);
                    PointF p3 = new PointF(boxRect.Left + boxSize * 0.78f, boxRect.Top + boxSize * 0.30f);
                    e.Graphics.DrawLines(checkPen, new PointF[] { p1, p2, p3 });
                }
                e.Graphics.SmoothingMode = prev;
            }

            string text = GetItemText(Items[e.Index]);
            int gap = Math.Max(5, (int)Math.Round(boxSize * 0.4));
            int textX = boxRect.Right + gap;
            Rectangle textRect = new Rectangle(textX, e.Bounds.Top, Math.Max(0, e.Bounds.Right - textX - 2), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                itemFont,
                textRect,
                textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (hasFocus)
            {
                ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, textColor, rowBg);
            }
        }
    }
}
