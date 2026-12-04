using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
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
        public Color InputBg;
        public Color InputFg;
        public Color ButtonBg;
        public Color ButtonFg;
        public Color ButtonBorder;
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
    /// Управление темой интерфейса (System / Light / Dark) и нативной тёмной шапкой окон Windows 10/11.
    /// </summary>
    public static class ThemeService
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly ThemePalette LightPalette = new ThemePalette
        {
            IsDark = false,
            WindowBg = Color.FromArgb(245, 247, 250),
            SurfaceBg = Color.White,
            ToolbarBg = Color.White,
            FilterBarBg = Color.FromArgb(248, 250, 252),
            HintBg = Color.FromArgb(237, 243, 252),
            HintFg = Color.FromArgb(40, 62, 95),
            InputBg = Color.White,
            InputFg = Color.FromArgb(25, 30, 38),
            ButtonBg = Color.FromArgb(236, 240, 245),
            ButtonFg = Color.FromArgb(30, 35, 42),
            ButtonBorder = Color.FromArgb(215, 220, 228),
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
            BorderColor = Color.FromArgb(218, 224, 232)
        };

        private static readonly ThemePalette DarkPalette = new ThemePalette
        {
            IsDark = true,
            WindowBg = Color.FromArgb(24, 27, 33),
            SurfaceBg = Color.FromArgb(32, 36, 44),
            ToolbarBg = Color.FromArgb(30, 34, 42),
            FilterBarBg = Color.FromArgb(26, 30, 37),
            HintBg = Color.FromArgb(32, 43, 58),
            HintFg = Color.FromArgb(174, 206, 248),
            InputBg = Color.FromArgb(42, 47, 56),
            InputFg = Color.FromArgb(234, 238, 244),
            ButtonBg = Color.FromArgb(45, 50, 60),
            ButtonFg = Color.FromArgb(232, 236, 242),
            ButtonBorder = Color.FromArgb(66, 73, 86),
            PrimaryBg = Color.FromArgb(37, 128, 222),
            PrimaryFg = Color.White,
            TileBg = Color.FromArgb(34, 56, 84),
            TileFg = Color.FromArgb(148, 200, 255),
            DangerFg = Color.FromArgb(248, 122, 122),
            TextPrimary = Color.FromArgb(234, 238, 244),
            TextMuted = Color.FromArgb(154, 164, 178),
            ListBg = Color.FromArgb(28, 31, 38),
            ListFg = Color.FromArgb(232, 236, 242),
            OpenRowFg = Color.FromArgb(116, 184, 255),
            OnlineFg = Color.FromArgb(88, 214, 134),
            OfflineFg = Color.FromArgb(136, 145, 160),
            StatusBg = Color.FromArgb(22, 25, 31),
            StatusFg = Color.FromArgb(182, 190, 204),
            BorderColor = Color.FromArgb(56, 62, 74)
        };

        private static string _currentMode = "System";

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
            if (string.Equals(_currentMode, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _currentMode = normalized;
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

        public static void ApplyToContextMenu(ContextMenuStrip menu)
        {
            if (menu == null) return;
            ThemePalette p = Palette;
            if (p.IsDark)
            {
                menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColorTable(p));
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
            strip.Renderer = p.IsDark
                ? new ToolStripProfessionalRenderer(new DarkMenuColorTable(p))
                : new ToolStripProfessionalRenderer();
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

                TabPage tp = ctrl as TabPage;
                if (tp != null)
                {
                    tp.UseVisualStyleBackColor = false;
                    tp.BackColor = p.WindowBg;
                    tp.ForeColor = p.TextPrimary;
                    ApplyToChildren(tp.Controls, p);
                    continue;
                }

                GroupBox gb = ctrl as GroupBox;
                if (gb != null)
                {
                    gb.BackColor = p.WindowBg;
                    gb.ForeColor = p.TextPrimary;
                    ApplyToChildren(gb.Controls, p);
                    continue;
                }

                TextBox tb = ctrl as TextBox;
                if (tb != null)
                {
                    tb.BackColor = p.InputBg;
                    tb.ForeColor = p.InputFg;
                    continue;
                }

                NumericUpDown nud = ctrl as NumericUpDown;
                if (nud != null)
                {
                    nud.BackColor = p.InputBg;
                    nud.ForeColor = p.InputFg;
                    continue;
                }

                ComboBox cb = ctrl as ComboBox;
                if (cb != null)
                {
                    cb.BackColor = p.InputBg;
                    cb.ForeColor = p.InputFg;
                    continue;
                }

                CheckedListBox clb = ctrl as CheckedListBox;
                if (clb != null)
                {
                    clb.BackColor = p.InputBg;
                    clb.ForeColor = p.InputFg;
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
                    chk.ForeColor = p.TextPrimary;
                    continue;
                }

                if (ctrl.Controls.Count > 0)
                {
                    ApplyToChildren(ctrl.Controls, p);
                }
            }
        }

        private sealed class DarkMenuColorTable : ProfessionalColorTable
        {
            private readonly ThemePalette _p;

            public DarkMenuColorTable(ThemePalette p)
            {
                _p = p;
            }

            public override Color ToolStripDropDownBackground { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientBegin { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientMiddle { get { return _p.SurfaceBg; } }
            public override Color ImageMarginGradientEnd { get { return _p.SurfaceBg; } }
            public override Color MenuBorder { get { return _p.BorderColor; } }
            public override Color MenuItemBorder { get { return _p.PrimaryBg; } }
            public override Color MenuItemSelected { get { return Color.FromArgb(46, 62, 84); } }
            public override Color SeparatorDark { get { return _p.BorderColor; } }
            public override Color SeparatorLight { get { return _p.BorderColor; } }
            public override Color StatusStripGradientBegin { get { return _p.StatusBg; } }
            public override Color StatusStripGradientEnd { get { return _p.StatusBg; } }
        }
    }
}
