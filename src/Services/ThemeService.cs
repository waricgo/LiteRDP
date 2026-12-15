using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LiteRDP.Controls;
using Microsoft.Win32;

namespace LiteRDP.Services
{
    public sealed class ThemePalette
    {
        public bool IsDark;
        public Color WindowBg;
        public Color SurfaceBg;
        public Color ToolbarBg;
        public Color FilterBarBg;
        public Color HintBg;
        public Color HintFg;
        public Color HeaderBg;
        public Color HeaderFg;
        public Color RowDivider;
        public Color InputBg;
        public Color InputFg;
        public Color ButtonBg;
        public Color ButtonFg;
        public Color ButtonBorder;
        public Color DisabledBg;
        public Color DisabledFg;
        public Color DisabledBorder;
        public Color PrimaryBg;
        public Color PrimaryFg;
        public Color TileBg;
        public Color TileFg;
        public Color DangerFg;
        public Color TextPrimary;
        public Color TextMuted;
        public Color ListBg;
        public Color ListFg;
        public Color OpenRowFg;
        public Color OnlineFg;
        public Color OfflineFg;
        public Color StatusBg;
        public Color StatusFg;
        public Color BorderColor;
    }

    /// <summary>
    /// Управление темой интерфейса (System / Light / Dark), нативной тёмной шапкой окон Windows 10/11
    /// и тёмной темой системных контролов (uxtheme.dll).
    /// </summary>
    public static class ThemeService
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#136")]
        private static extern void FlushMenuThemes();

        private static int _lastAppMode = -1;

        public static void SyncPreferredAppMode()
        {
            int desired = IsDark ? 2 : 3; // 2 = ForceDark, 3 = ForceLight
            if (_lastAppMode == desired) return;
            _lastAppMode = desired;
            try
            {
                SetPreferredAppMode(desired);
                FlushMenuThemes();
            }
            catch
            {
            }
        }

        private static readonly ThemePalette LightPalette = new ThemePalette
        {
            IsDark = false,
            WindowBg = Color.FromArgb(245, 247, 250),
            SurfaceBg = Color.White,
            ToolbarBg = Color.White,
            FilterBarBg = Color.FromArgb(248, 250, 252),
            HintBg = Color.FromArgb(237, 243, 252),
            HintFg = Color.FromArgb(40, 62, 95),
            HeaderBg = Color.FromArgb(241, 244, 248),
            HeaderFg = Color.FromArgb(59, 70, 86),
            RowDivider = Color.FromArgb(234, 238, 244),
            InputBg = Color.White,
            InputFg = Color.FromArgb(25, 30, 38),
            ButtonBg = Color.FromArgb(236, 240, 245),
            ButtonFg = Color.FromArgb(30, 35, 42),
            ButtonBorder = Color.FromArgb(215, 220, 228),
            DisabledBg = Color.FromArgb(238, 241, 246),
            DisabledFg = Color.FromArgb(150, 158, 170),
            DisabledBorder = Color.FromArgb(220, 224, 232),
            PrimaryBg = Color.FromArgb(25, 118, 210),
            PrimaryFg = Color.White,
            TileBg = Color.FromArgb(230, 242, 255),
            TileFg = Color.FromArgb(13, 71, 161),
            DangerFg = Color.FromArgb(180, 40, 40),
            TextPrimary = Color.FromArgb(25, 30, 38),
            TextMuted = Color.FromArgb(100, 112, 128),
            ListBg = Color.White,
            ListFg = Color.FromArgb(25, 30, 38),
            OpenRowFg = Color.FromArgb(13, 71, 161),
            OnlineFg = Color.FromArgb(22, 130, 60),
            OfflineFg = Color.FromArgb(130, 140, 152),
            StatusBg = Color.FromArgb(238, 242, 247),
            StatusFg = Color.FromArgb(45, 55, 70),
            BorderColor = Color.FromArgb(214, 220, 229)
        };

        private static readonly ThemePalette DarkPalette = new ThemePalette
        {
            IsDark = true,
            WindowBg = Color.FromArgb(24, 27, 33),
            SurfaceBg = Color.FromArgb(32, 36, 44),
            ToolbarBg = Color.FromArgb(30, 34, 42),
            FilterBarBg = Color.FromArgb(26, 30, 37),
            HintBg = Color.FromArgb(30, 41, 56),
            HintFg = Color.FromArgb(174, 206, 248),
            HeaderBg = Color.FromArgb(31, 35, 43),
            HeaderFg = Color.FromArgb(188, 198, 214),
            RowDivider = Color.FromArgb(39, 44, 54),
            InputBg = Color.FromArgb(38, 43, 52),
            InputFg = Color.FromArgb(234, 238, 244),
            ButtonBg = Color.FromArgb(44, 49, 59),
            ButtonFg = Color.FromArgb(232, 236, 242),
            ButtonBorder = Color.FromArgb(64, 71, 84),
            DisabledBg = Color.FromArgb(34, 38, 46),
            DisabledFg = Color.FromArgb(110, 119, 135),
            DisabledBorder = Color.FromArgb(50, 56, 68),
            PrimaryBg = Color.FromArgb(37, 128, 222),
            PrimaryFg = Color.White,
            TileBg = Color.FromArgb(34, 56, 84),
            TileFg = Color.FromArgb(148, 200, 255),
            DangerFg = Color.FromArgb(248, 122, 122),
            TextPrimary = Color.FromArgb(234, 238, 244),
            TextMuted = Color.FromArgb(154, 164, 178),
            ListBg = Color.FromArgb(24, 27, 33),
            ListFg = Color.FromArgb(232, 236, 242),
            OpenRowFg = Color.FromArgb(116, 184, 255),
            OnlineFg = Color.FromArgb(88, 214, 134),
            OfflineFg = Color.FromArgb(136, 145, 160),
            StatusBg = Color.FromArgb(21, 24, 30),
            StatusFg = Color.FromArgb(182, 190, 204),
            BorderColor = Color.FromArgb(54, 60, 72)
        };

        private static string _currentMode = "System";
        private static bool _lastEffectiveDark;
        private static readonly ConditionalWeakTable<Control, object> _tabHandleSubscribed =
            new ConditionalWeakTable<Control, object>();

        static ThemeService()
        {
            _lastEffectiveDark = IsDark;
            try
            {
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            }
            catch
            {
            }
        }

        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (!string.Equals(_currentMode, "System", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (e.Category != UserPreferenceCategory.General
                && e.Category != UserPreferenceCategory.Color
                && e.Category != UserPreferenceCategory.VisualStyle)
            {
                return;
            }

            bool nowDark = IsWindowsDarkMode();
            if (nowDark == _lastEffectiveDark)
            {
                return;
            }

            _lastEffectiveDark = nowDark;
            SyncPreferredAppMode();
            EventHandler handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        public static event EventHandler ThemeChanged;

        public static string CurrentMode
        {
            get { return _currentMode; }
        }

        public static bool IsDark
        {
            get
            {
                if (string.Equals(_currentMode, "Dark", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(_currentMode, "Light", StringComparison.OrdinalIgnoreCase)) return false;
                return IsWindowsDarkMode();
            }
        }

        public static ThemePalette Palette
        {
            get { return IsDark ? DarkPalette : LightPalette; }
        }

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase)) return "Dark";
            if (string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase)) return "Light";
            return "System";
        }

        public static void SetTheme(string mode)
        {
            string normalized = NormalizeMode(mode);
            bool changed = !string.Equals(_currentMode, normalized, StringComparison.OrdinalIgnoreCase);
            _currentMode = normalized;
            _lastEffectiveDark = IsDark;
            SyncPreferredAppMode();
            if (!changed)
            {
                return;
            }
            EventHandler handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        public static bool IsWindowsDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static void ApplyDarkTitleBar(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int useDark = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
            }
            catch
            {
            }
        }

        public static void ApplyNativeControlTheme(IntPtr hwnd, bool dark, string darkSubApp)
        {
            if (hwnd == IntPtr.Zero) return;
            SyncPreferredAppMode();
            try
            {
                string sub = dark ? (string.IsNullOrEmpty(darkSubApp) ? "DarkMode_Explorer" : darkSubApp) : "Explorer";
                SetWindowTheme(hwnd, sub, null);
            }
            catch
            {
            }
        }

        public static void ApplyToContextMenu(ContextMenuStrip menu)
        {
            if (menu == null) return;
            ThemePalette p = Palette;
            if (p.IsDark)
            {
                menu.Renderer = new ThemedToolStripRenderer(p);
                menu.BackColor = p.SurfaceBg;
                menu.ForeColor = p.TextPrimary;
            }
            else
            {
                menu.Renderer = new ToolStripProfessionalRenderer();
                menu.BackColor = SystemColors.Control;
                menu.ForeColor = SystemColors.ControlText;
            }
            foreach (ToolStripItem item in menu.Items)
            {
                item.ForeColor = p.IsDark ? p.TextPrimary : SystemColors.ControlText;
            }
        }

        public static void ApplyToStatusStrip(StatusStrip strip)
        {
            if (strip == null) return;
            ThemePalette p = Palette;
            strip.BackColor = p.StatusBg;
            strip.ForeColor = p.StatusFg;
            strip.Renderer = new ThemedToolStripRenderer(p);
            foreach (ToolStripItem item in strip.Items)
            {
                item.ForeColor = p.StatusFg;
            }
        }

        /// <summary>
        /// Рекурсивно применяет текущую цветовую палитру к диалогу и его контролам.
        /// </summary>
        public static void ApplyToForm(Form form)
        {
            if (form == null || form.IsDisposed) return;
            ThemePalette p = Palette;
            form.BackColor = p.WindowBg;
            form.ForeColor = p.TextPrimary;
            if (form.IsHandleCreated)
            {
                ApplyDarkTitleBar(form.Handle, p.IsDark);
            }
            ApplyToChildren(form.Controls, p);
            form.Invalidate(true);
        }

        private static void ApplyToChildren(Control.ControlCollection controls, ThemePalette p)
        {
            foreach (Control ctrl in controls)
            {
                string tagStr = ctrl.Tag as string;
                if (string.Equals(tagStr, "theme:primary", StringComparison.Ordinal))
                {
                    ctrl.BackColor = p.PrimaryBg;
                    ctrl.ForeColor = p.PrimaryFg;
                    continue;
                }

                TabControl tc = ctrl as TabControl;
                if (tc != null)
                {
                    tc.BackColor = p.WindowBg;
                    tc.ForeColor = p.TextPrimary;
                    ApplyToChildren(tc.Controls, p);
                    tc.Invalidate();
                    continue;
                }

                TabPage tp = ctrl as TabPage;
                if (tp != null)
                {
                    tp.UseVisualStyleBackColor = false;
                    tp.BackColor = p.WindowBg;
                    tp.ForeColor = p.TextPrimary;
                    if (tp.IsHandleCreated)
                    {
                        ApplyNativeControlTheme(tp.Handle, p.IsDark, "DarkMode_Explorer");
                    }
                    else
                    {
                        object dummy;
                        if (!_tabHandleSubscribed.TryGetValue(tp, out dummy))
                        {
                            _tabHandleSubscribed.Add(tp, new object());
                            TabPage capturedTp = tp;
                            capturedTp.HandleCreated += delegate
                            {
                                ApplyNativeControlTheme(capturedTp.Handle, IsDark, "DarkMode_Explorer");
                            };
                        }
                    }
                    ApplyToChildren(tp.Controls, p);
                    continue;
                }

                GroupBox gb = ctrl as GroupBox;
                if (gb != null)
                {
                    gb.BackColor = p.WindowBg;
                    gb.ForeColor = p.TextPrimary;
                    ApplyToChildren(gb.Controls, p);
                    gb.Invalidate();
                    continue;
                }

                TextBox tb = ctrl as TextBox;
                if (tb != null)
                {
                    tb.BorderStyle = BorderStyle.FixedSingle;
                    tb.BackColor = p.InputBg;
                    tb.ForeColor = p.InputFg;
                    DarkBorderHelper.Attach(tb);
                    if (tb.IsHandleCreated) ApplyNativeControlTheme(tb.Handle, p.IsDark, "DarkMode_Explorer");
                    continue;
                }

                ThemedNumericUpDown tnud = ctrl as ThemedNumericUpDown;
                if (tnud != null)
                {
                    tnud.RefreshTheme();
                    continue;
                }

                NumericUpDown nud = ctrl as NumericUpDown;
                if (nud != null)
                {
                    nud.BorderStyle = BorderStyle.FixedSingle;
                    nud.BackColor = p.InputBg;
                    nud.ForeColor = p.InputFg;
                    DarkBorderHelper.Attach(nud);
                    continue;
                }

                ThemedComboBox tcb = ctrl as ThemedComboBox;
                if (tcb != null)
                {
                    tcb.RefreshTheme();
                    continue;
                }

                ComboBox cb = ctrl as ComboBox;
                if (cb != null)
                {
                    cb.BackColor = p.InputBg;
                    cb.ForeColor = p.InputFg;
                    if (cb.IsHandleCreated) ApplyNativeControlTheme(cb.Handle, p.IsDark, "DarkMode_CFD");
                    continue;
                }

                ThemedCheckedListBox tclb = ctrl as ThemedCheckedListBox;
                if (tclb != null)
                {
                    tclb.RefreshTheme();
                    continue;
                }

                CheckedListBox clb = ctrl as CheckedListBox;
                if (clb != null)
                {
                    clb.BorderStyle = BorderStyle.FixedSingle;
                    clb.BackColor = clb.Enabled ? p.InputBg : p.DisabledBg;
                    clb.ForeColor = clb.Enabled ? p.InputFg : p.DisabledFg;
                    DarkBorderHelper.Attach(clb);
                    if (clb.IsHandleCreated) ApplyNativeControlTheme(clb.Handle, p.IsDark, "DarkMode_Explorer");
                    continue;
                }

                Button btn = ctrl as Button;
                if (btn != null)
                {
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.BackColor = p.ButtonBg;
                    btn.ForeColor = p.ButtonFg;
                    btn.FlatAppearance.BorderColor = p.ButtonBorder;
                    btn.FlatAppearance.BorderSize = 1;
                    continue;
                }

                Label lbl = ctrl as Label;
                if (lbl != null)
                {
                    if (string.Equals(tagStr, "theme:muted", StringComparison.Ordinal))
                    {
                        lbl.ForeColor = p.TextMuted;
                    }
                    else
                    {
                        lbl.ForeColor = p.TextPrimary;
                    }
                    continue;
                }

                CheckBox chk = ctrl as CheckBox;
                if (chk != null)
                {
                    chk.ForeColor = chk.Enabled ? p.TextPrimary : p.DisabledFg;
                    chk.Invalidate();
                    continue;
                }

                if (ctrl.Controls.Count > 0)
                {
                    ApplyToChildren(ctrl.Controls, p);
                }
            }
        }

        private sealed class ThemedToolStripRenderer : ToolStripProfessionalRenderer
        {
            private readonly ThemePalette _p;

            public ThemedToolStripRenderer(ThemePalette p)
                : base(new ThemedMenuColorTable(p))
            {
                _p = p;
                RoundedEdges = false;
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (e.ToolStrip is StatusStrip)
                {
                    using (Pen pen = new Pen(_p.BorderColor, 1f))
                    {
                        e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
                    }
                    return;
                }
                if (e.ToolStrip is ToolStripDropDown)
                {
                    using (Pen pen = new Pen(_p.BorderColor, 1f))
                    {
                        e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, e.ToolStrip.Width - 1), Math.Max(0, e.ToolStrip.Height - 1));
                    }
                    return;
                }
                base.OnRenderToolStripBorder(e);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (_p.IsDark)
                {
                    e.TextColor = e.Item.Enabled ? _p.TextPrimary : _p.DisabledFg;
                }
                base.OnRenderItemText(e);
            }
        }

        private sealed class ThemedMenuColorTable : ProfessionalColorTable
        {
            private readonly ThemePalette _p;

            public ThemedMenuColorTable(ThemePalette p)
            {
                _p = p;
            }

            public override Color ToolStripDropDownBackground { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientBegin { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientMiddle { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientEnd { get { return _p.SurfaceBg; } }
            public override Color MenuBorder { get { return _p.BorderColor; } }
            public override Color MenuItemBorder { get { return _p.PrimaryBg; } }
            public override Color MenuItemSelected { get { return _p.IsDark ? Color.FromArgb(46, 62, 84) : Color.FromArgb(224, 238, 255); } }
            public override Color SeparatorDark { get { return _p.BorderColor; } }
            public override Color SeparatorLight { get { return _p.BorderColor; } }
            public override Color StatusStripGradientBegin { get { return _p.StatusBg; } }
            public override Color StatusStripGradientEnd { get { return _p.StatusBg; } }
        }
    }
}
