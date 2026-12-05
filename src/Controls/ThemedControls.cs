using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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
            ItemHeight = 19;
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
    /// Кнопка с читаемым отображением отключённого состояния (!Enabled) в тёмной теме.
    /// </summary>
    public sealed class ThemedButton : Button
    {
        protected override void OnPaint(PaintEventArgs pevent)
        {
            if (!Enabled && ThemeService.IsDark)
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

        public void RefreshTheme()
        {
            ThemePalette p = ThemeService.Palette;
            BackColor = p.InputBg;
            ForeColor = p.InputFg;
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
                Controls[1].BackColor = p.InputBg;
                Controls[1].ForeColor = p.InputFg;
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
                        using (SolidBrush bgBr = new SolidBrush(p.ButtonBg))
                        using (Pen borderPen = new Pen(p.ButtonBorder, 1f))
                        using (SolidBrush triBr = new SolidBrush(p.TextMuted))
                        {
                            g.FillRectangle(bgBr, 0, 0, w, h);
                            g.DrawLine(borderPen, 0, 0, 0, h);
                            g.DrawLine(borderPen, 0, mid, w, mid);

                            int cx = w / 2;
                            int cyUp = Math.Max(3, mid / 2);
                            int cyDn = Math.Min(h - 3, mid + (h - mid) / 2);

                            SmoothingMode prev = g.SmoothingMode;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.FillPolygon(triBr, new Point[]
                            {
                                new Point(cx, cyUp - 2),
                                new Point(cx - 3, cyUp + 2),
                                new Point(cx + 3, cyUp + 2)
                            });
                            g.FillPolygon(triBr, new Point[]
                            {
                                new Point(cx - 3, cyDn - 2),
                                new Point(cx + 3, cyDn - 2),
                                new Point(cx, cyDn + 2)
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
            if (ctrl == null) return;
            if (ctrl.Tag == null)
            {
                ctrl.Tag = new DarkBorderHelper(ctrl);
            }
            else if (!(ctrl.Tag is DarkBorderHelper))
            {
                // Сохраняем существующий строковый Tag (например, theme:muted), но всё равно прикрепляем хелпер.
                new DarkBorderHelper(ctrl);
            }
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
                            using (Pen pen = new Pen(p.ButtonBorder, 1f))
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
    /// CheckBox с читаемой тёмной отрисовкой в неактивном (disabled) состоянии.
    /// </summary>
    public sealed class ThemedCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs pevent)
        {
            if (Enabled || !ThemeService.IsDark)
            {
                base.OnPaint(pevent);
                return;
            }

            ThemePalette p = ThemeService.Palette;
            Color bg = Parent != null ? Parent.BackColor : p.WindowBg;
            using (SolidBrush bgBr = new SolidBrush(bg))
            {
                pevent.Graphics.FillRectangle(bgBr, ClientRectangle);
            }

            int boxSize = 13;
            int boxY = Math.Max(0, (Height - boxSize) / 2);
            Rectangle boxRect = new Rectangle(0, boxY, boxSize, boxSize);
            using (SolidBrush boxBg = new SolidBrush(p.DisabledBg))
            using (Pen boxBorder = new Pen(p.DisabledBorder))
            {
                pevent.Graphics.FillRectangle(boxBg, boxRect);
                pevent.Graphics.DrawRectangle(boxBorder, boxRect.X, boxRect.Y, boxSize - 1, boxSize - 1);
            }

            if (Checked)
            {
                using (Pen checkPen = new Pen(p.DisabledFg, 1.8f))
                {
                    pevent.Graphics.DrawLines(checkPen, new Point[]
                    {
                        new Point(boxRect.Left + 3, boxRect.Top + 6),
                        new Point(boxRect.Left + 5, boxRect.Top + 9),
                        new Point(boxRect.Left + 10, boxRect.Top + 4)
                    });
                }
            }

            Rectangle textRect = new Rectangle(18, 0, Math.Max(0, Width - 18), Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
            if (!UseMnemonic) flags |= TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(pevent.Graphics, Text, Font, textRect, p.DisabledFg, flags);
        }
    }
}
