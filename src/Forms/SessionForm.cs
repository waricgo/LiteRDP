using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using LiteRDP.Controls;
using LiteRDP.Models;
using LiteRDP.Services;

namespace LiteRDP.Forms
{
    /// <summary>
    /// Отдельное чистое окно для одной виртуальной машины.
    /// Держит фиксированное разрешение внутри ВМ и растягивает картинку ровно на всё окно (SmartSizing).
    /// </summary>
    public sealed class SessionForm : Form
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_INPUTLANGCHANGE = 0x0051;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int WM_MOUSEWHEEL = 0x020A;
        private const int WM_MOUSEHWHEEL = 0x020E;
        private const int WM_DEVICECHANGE = 0x0219;

        private const int HTLEFT = 10;
        private const int HTBOTTOMRIGHT = 17;
        private const int HTBORDER = 18;

        private const int SC_SIZE = 0xF000;
        private const int SC_MAXIMIZE = 0xF030;

        private const uint MF_SEPARATOR = 0x0800;
        private const uint MF_STRING = 0x0000;
        private const uint MF_CHECKED = 0x0008;
        private const uint MF_UNCHECKED = 0x0000;
        private const uint MF_BYCOMMAND = 0x0000;

        private const int CMD_LOCK_SIZE = 0x1010;
        private const int CMD_TOPMOST = 0x1020;
        private const int CMD_SMART_SIZING = 0x1030;
        private const int CMD_SIZE_320 = 0x1031;
        private const int CMD_SIZE_400 = 0x1032;
        private const int CMD_SIZE_480 = 0x1033;
        private const int CMD_SIZE_640 = 0x1034;
        private const int CMD_SIZE_800 = 0x1035;
        private const int CMD_SIZE_960 = 0x1040;
        private const int CMD_SIZE_1280 = 0x1050;
        private const int CMD_SIZE_1600 = 0x1060;
        private const int CMD_SIZE_1920 = 0x1070;
        private const int CMD_FULLSCREEN = 0x1080;
        private const int CMD_CAD = 0x1090;
        private const int CMD_RECONNECT = 0x10A0;
        private const int CMD_HOST_HOTKEYS = 0x10B0;
        private const int CMD_BG_SCROLL = 0x10C0;
        private const int CMD_BORDERLESS = 0x10D0;
        private const int CMD_OPACITY_100 = 0x10E0;
        private const int CMD_OPACITY_85 = 0x10E1;
        private const int CMD_OPACITY_70 = 0x10E2;
        private const int CMD_SHOT_CLIP = 0x10F0;
        private const int CMD_SHOT_SAVE = 0x10F1;

        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;

        [DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern uint CheckMenuItem(IntPtr hMenu, uint uIDCheckItem, uint uCheck);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private readonly VmProfile _profile;
        private readonly Action<VmProfile> _saveProfileCallback;
        private readonly bool _autoConnect;

        private Panel _rdpContainer;
        private RdpAxHost _rdpHost;
        private Panel _overlayPanel;
        private Label _overlayTitle;
        private Label _overlaySubtitle;
        private Button _btnReconnect;
        private Button _btnClose;
        private Button _btnCancelConnect;

        private bool _isSizeLocked;
        private bool _smartSizing;
        private bool _isBorderless;
        private int _windowOpacityPercent;
        private bool _boundsInitialized;
        private bool _systemMenuInitialized;
        private Size _lastNormalClientSize;
        private Point _lastNormalLocation;
        private volatile bool _connectCancelled;
        private int _connectGeneration;
        private InactiveWheelFilter _wheelFilter;
        private bool _wheelFilterRegistered;
        private Panel _borderlessBar;
        private string _tempTitleSuffix;
        private string _activeHost;
        private System.Windows.Forms.Timer _titleFlashTimer;
        private System.Windows.Forms.Timer _statusCleanupTimer;
        private int _statusCleanupTicks;

        public VmProfile Profile
        {
            get { return _profile; }
        }

        public bool IsSizeLocked
        {
            get { return _isSizeLocked; }
        }

        public SessionForm(VmProfile profile, Action<VmProfile> saveProfileCallback, bool autoConnect)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            _profile = profile;
            _saveProfileCallback = saveProfileCallback;
            _autoConnect = autoConnect;

            _isSizeLocked = profile.LockWindowSize;
            _smartSizing = profile.SmartSizing;
            _isBorderless = profile.Borderless;
            _windowOpacityPercent = profile.WindowOpacity > 0 ? profile.WindowOpacity : 100;
            _activeHost = (profile.Host ?? "").Trim();

            InitializeForm();
            Loc.LanguageChanged += OnLanguageChanged;
            ThemeService.ThemeChanged += OnThemeChanged;
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(ApplyTheme)); } catch { }
            }
            else
            {
                ApplyTheme();
            }
        }

        private void ApplyTheme()
        {
            if (IsDisposed) return;
            if (IsHandleCreated)
            {
                ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
            }
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(ApplyLocalization)); } catch { }
            }
            else
            {
                ApplyLocalization();
            }
        }

        private void ApplyLocalization()
        {
            if (IsDisposed) return;
            if (_btnReconnect != null) _btnReconnect.Text = Loc.T("sess.btn_reconnect");
            if (_btnClose != null) _btnClose.Text = Loc.T("sess.btn_close");
            if (_btnCancelConnect != null) _btnCancelConnect.Text = Loc.T("sess.btn_cancel");
            UpdateWindowTitle();
            if (IsHandleCreated)
            {
                GetSystemMenu(Handle, true);
                _systemMenuInitialized = false;
                InitSystemMenu();
            }
        }

        private void InitializeForm()
        {
            Icon = Program.GetAppIcon();
            BackColor = Color.FromArgb(18, 22, 28);
            FormBorderStyle = _isBorderless ? FormBorderStyle.None : FormBorderStyle.Sizable;
            MaximizeBox = !_isSizeLocked;
            TopMost = _profile.TopMost;
            if (_windowOpacityPercent < 100)
            {
                Opacity = Math.Max(0.3, Math.Min(1.0, _windowOpacityPercent / 100.0));
            }
            MinimumSize = new Size(160, 110);
            StartPosition = FormStartPosition.Manual;

            ClientSize = new Size(_profile.WindowWidth, _profile.WindowHeight);
            ApplyInitialLocation();
            _lastNormalClientSize = ClientSize;
            _lastNormalLocation = Location;

            _rdpContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Black
            };
            Controls.Add(_rdpContainer);

            _rdpHost = new RdpAxHost
            {
                Dock = DockStyle.Fill
            };
            _rdpHost.Connected += OnRdpConnected;
            _rdpHost.LoginComplete += OnRdpConnected;
            _rdpHost.Disconnected += OnRdpDisconnected;
            _rdpHost.AutoReconnecting += OnRdpAutoReconnecting;
            _rdpHost.FatalError += OnRdpFatalError;
            _rdpHost.RequestLeaveFullScreen += OnRdpLeaveFullScreen;
            ((System.ComponentModel.ISupportInitialize)_rdpHost).BeginInit();
            _rdpContainer.Controls.Add(_rdpHost);
            ((System.ComponentModel.ISupportInitialize)_rdpHost).EndInit();

            BuildOverlayPanel();
            BuildBorderlessMiniBar();
            UpdateWindowTitle();
        }

        private void BuildBorderlessMiniBar()
        {
            _borderlessBar = new Panel
            {
                Size = new Size(46, 20),
                BackColor = Color.FromArgb(30, 36, 46),
                Visible = _isBorderless,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };

            Label lblDrag = new Label
            {
                Text = "✥",
                Location = new Point(0, 0),
                Size = new Size(22, 20),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(200, 212, 228),
                Font = new Font("Segoe UI", 8.5f),
                Cursor = Cursors.SizeAll
            };
            lblDrag.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
                }
            };

            Button btnMenu = new Button
            {
                Text = "⋯",
                Location = new Point(22, 0),
                Size = new Size(24, 20),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(42, 50, 64),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnMenu.FlatAppearance.BorderSize = 0;
            btnMenu.Click += delegate
            {
                ContextMenuStrip menu = BuildBorderlessContextMenu();
                menu.Show(btnMenu, new Point(0, btnMenu.Height));
            };

            _borderlessBar.Controls.Add(lblDrag);
            _borderlessBar.Controls.Add(btnMenu);
            Controls.Add(_borderlessBar);
            PositionBorderlessMiniBar();
            _borderlessBar.BringToFront();
        }

        private void PositionBorderlessMiniBar()
        {
            if (_borderlessBar != null)
            {
                _borderlessBar.Location = new Point(Math.Max(0, ClientSize.Width - _borderlessBar.Width - 6), 4);
            }
        }

        private ContextMenuStrip BuildBorderlessContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem mBorderless = new ToolStripMenuItem(Loc.T("sys.borderless")) { Checked = _isBorderless };
            mBorderless.Click += delegate { ApplyBorderlessMode(!_isBorderless); };
            menu.Items.Add(mBorderless);

            ToolStripMenuItem mTop = new ToolStripMenuItem(Loc.T("sys.topmost")) { Checked = TopMost };
            mTop.Click += delegate { SetTopMost(!TopMost); };
            menu.Items.Add(mTop);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem mOp100 = new ToolStripMenuItem(Loc.T("sys.opacity_100")) { Checked = (_windowOpacityPercent >= 95) };
            mOp100.Click += delegate { SetWindowOpacity(100); };
            ToolStripMenuItem mOp85 = new ToolStripMenuItem(Loc.T("sys.opacity_85")) { Checked = (_windowOpacityPercent >= 78 && _windowOpacityPercent < 95) };
            mOp85.Click += delegate { SetWindowOpacity(85); };
            ToolStripMenuItem mOp70 = new ToolStripMenuItem(Loc.T("sys.opacity_70")) { Checked = (_windowOpacityPercent < 78) };
            mOp70.Click += delegate { SetWindowOpacity(70); };
            menu.Items.Add(mOp100);
            menu.Items.Add(mOp85);
            menu.Items.Add(mOp70);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("sys.shot_clip"), null, delegate { CaptureVmScreenshot(false); });
            menu.Items.Add(Loc.T("sys.shot_save"), null, delegate { CaptureVmScreenshot(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Loc.T("sys.fullscreen"), null, delegate { _rdpHost.ToggleFullScreen(true); });
            menu.Items.Add(Loc.T("sys.reconnect"), null, delegate { StartConnect(); });
            menu.Items.Add(Loc.T("sess.btn_close"), null, delegate { Close(); });
            ThemeService.ApplyToContextMenu(menu);
            return menu;
        }

        private void BuildOverlayPanel()
        {
            _overlayPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(24, 28, 36),
                Visible = true
            };

            _overlayTitle = new Label
            {
                AutoSize = false,
                Height = 40,
                Dock = DockStyle.Top,
                TextAlign = ContentAlignment.BottomCenter,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                Padding = new Padding(16, 0, 16, 0)
            };

            _overlaySubtitle = new Label
            {
                AutoSize = false,
                Height = 52,
                Dock = DockStyle.Top,
                TextAlign = ContentAlignment.TopCenter,
                ForeColor = Color.FromArgb(180, 195, 215),
                Font = new Font("Segoe UI", 9.5f),
                Padding = new Padding(24, 8, 24, 0)
            };

            Panel buttonsHost = new Panel
            {
                Height = 46,
                Dock = DockStyle.Top
            };

            _btnReconnect = new Button
            {
                Text = Loc.T("sess.btn_reconnect"),
                Width = 150,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(25, 118, 210),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f),
                Visible = false,
                Cursor = Cursors.Hand
            };
            _btnReconnect.FlatAppearance.BorderSize = 0;
            _btnReconnect.Click += delegate { StartConnect(); };

            _btnClose = new Button
            {
                Text = Loc.T("sess.btn_close"),
                Width = 130,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 62, 74),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f),
                Visible = false,
                Cursor = Cursors.Hand
            };
            _btnClose.FlatAppearance.BorderSize = 0;
            _btnClose.Click += delegate { Close(); };

            _btnCancelConnect = new Button
            {
                Text = Loc.T("sess.btn_cancel"),
                Width = 130,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(70, 78, 92),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f),
                Visible = false,
                Cursor = Cursors.Hand
            };
            _btnCancelConnect.FlatAppearance.BorderSize = 0;
            _btnCancelConnect.Click += delegate
            {
                CancelPendingConnect();
                ShowOverlay(Loc.T("sess.cancelled"), Loc.T("sess.cancelled_sub"), true, false);
            };

            buttonsHost.Controls.Add(_btnReconnect);
            buttonsHost.Controls.Add(_btnClose);
            buttonsHost.Controls.Add(_btnCancelConnect);
            buttonsHost.Resize += delegate
            {
                int gap = 12;
                int visibleCount = (_btnReconnect.Visible ? 1 : 0)
                                 + (_btnClose.Visible ? 1 : 0)
                                 + (_btnCancelConnect.Visible ? 1 : 0);
                int totalW = (_btnReconnect.Visible ? _btnReconnect.Width : 0)
                           + (_btnClose.Visible ? _btnClose.Width : 0)
                           + (_btnCancelConnect.Visible ? _btnCancelConnect.Width : 0)
                           + Math.Max(0, visibleCount - 1) * gap;
                int x = (buttonsHost.Width - totalW) / 2;
                if (_btnReconnect.Visible)
                {
                    _btnReconnect.Location = new Point(x, 6);
                    x += _btnReconnect.Width + gap;
                }
                if (_btnClose.Visible)
                {
                    _btnClose.Location = new Point(x, 6);
                    x += _btnClose.Width + gap;
                }
                if (_btnCancelConnect.Visible)
                {
                    _btnCancelConnect.Location = new Point(x, 6);
                }
            };

            Panel centerBox = new Panel
            {
                Width = 500,
                Height = 160,
                BackColor = Color.Transparent
            };
            centerBox.Controls.Add(buttonsHost);
            centerBox.Controls.Add(_overlaySubtitle);
            centerBox.Controls.Add(_overlayTitle);

            _overlayPanel.Controls.Add(centerBox);
            _overlayPanel.Resize += delegate
            {
                centerBox.Location = new Point(
                    Math.Max(0, (_overlayPanel.Width - centerBox.Width) / 2),
                    Math.Max(0, (_overlayPanel.Height - centerBox.Height) / 2));
            };

            Controls.Add(_overlayPanel);
            _overlayPanel.BringToFront();
        }

        private void ApplyInitialLocation()
        {
            if (_profile.RememberWindowBounds && _profile.LastWindowX.HasValue && _profile.LastWindowY.HasValue)
            {
                Point candidate = new Point(_profile.LastWindowX.Value, _profile.LastWindowY.Value);
                Rectangle testRect = new Rectangle(candidate, new Size(Math.Min(200, Width), Math.Min(100, Height)));
                foreach (Screen scr in Screen.AllScreens)
                {
                    if (scr.WorkingArea.IntersectsWith(testRect))
                    {
                        Location = candidate;
                        return;
                    }
                }
            }

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int x = area.Left + Math.Max(0, (area.Width - Width) / 2);
            int y = area.Top + Math.Max(0, (area.Height - Height) / 2);
            Location = new Point(x, y);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
            ShortcutService.ApplyWindowTaskbarIdentity(Handle, _profile);
            InitSystemMenu();
            RegisterWheelFilter();
        }

        private void RegisterWheelFilter()
        {
            if (_wheelFilterRegistered) return;
            _wheelFilter = new InactiveWheelFilter(this);
            Application.AddMessageFilter(_wheelFilter);
            _wheelFilterRegistered = true;
        }

        private void UnregisterWheelFilter()
        {
            if (!_wheelFilterRegistered || _wheelFilter == null) return;
            try
            {
                Application.RemoveMessageFilter(_wheelFilter);
            }
            catch
            {
            }
            _wheelFilterRegistered = false;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ClientSize = new Size(_profile.WindowWidth, _profile.WindowHeight);
            _lastNormalClientSize = ClientSize;
            _lastNormalLocation = Location;
            _boundsInitialized = true;

            if (_autoConnect)
            {
                StartConnect();
            }
            else
            {
                ShowOverlay(Loc.T("sess.ready"), Loc.Tf("sess.ready_sub", _profile.RemoteWidth, _profile.RemoteHeight), false, false);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            // При сворачивании в панель задач не меняем размеры ActiveX-контрола.
            if (WindowState == FormWindowState.Minimized)
            {
                return;
            }
            base.OnResize(e);
            PositionBorderlessMiniBar();
            if (_boundsInitialized && WindowState == FormWindowState.Normal)
            {
                _lastNormalClientSize = ClientSize;
            }
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (_boundsInitialized && WindowState == FormWindowState.Normal)
            {
                _lastNormalLocation = Location;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Loc.LanguageChanged -= OnLanguageChanged;
            ThemeService.ThemeChanged -= OnThemeChanged;
            if (_titleFlashTimer != null)
            {
                _titleFlashTimer.Stop();
                _titleFlashTimer.Dispose();
                _titleFlashTimer = null;
            }
            if (_statusCleanupTimer != null)
            {
                _statusCleanupTimer.Stop();
                _statusCleanupTimer.Dispose();
                _statusCleanupTimer = null;
            }
            UnregisterWheelFilter();
            CancelPendingConnect();
            SaveWindowBoundsToProfile();
            _rdpHost.SafeDisconnect();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Loc.LanguageChanged -= OnLanguageChanged;
                ThemeService.ThemeChanged -= OnThemeChanged;
                if (_titleFlashTimer != null)
                {
                    _titleFlashTimer.Stop();
                    _titleFlashTimer.Dispose();
                    _titleFlashTimer = null;
                }
                if (_statusCleanupTimer != null)
                {
                    _statusCleanupTimer.Stop();
                    _statusCleanupTimer.Dispose();
                    _statusCleanupTimer = null;
                }
                UnregisterWheelFilter();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (_isSizeLocked)
                {
                    int hit = m.Result.ToInt32();
                    if (hit >= HTLEFT && hit <= HTBOTTOMRIGHT)
                    {
                        m.Result = (IntPtr)HTBORDER;
                    }
                }
                return;
            }

            if (m.Msg == WM_SYSCOMMAND)
            {
                int rawId = m.WParam.ToInt32();
                int sysCmd = rawId & 0xFFF0;

                if (_isSizeLocked && (sysCmd == SC_SIZE || sysCmd == SC_MAXIMIZE))
                {
                    return;
                }

                switch (rawId)
                {
                    case CMD_LOCK_SIZE:
                        SetWindowSizeLocked(!_isSizeLocked);
                        return;
                    case CMD_TOPMOST:
                        SetTopMost(!TopMost);
                        return;
                    case CMD_SMART_SIZING:
                        SetSmartSizingEnabled(!_smartSizing);
                        return;
                    case CMD_HOST_HOTKEYS:
                        ToggleHostHotkeysInWindow();
                        return;
                    case CMD_BG_SCROLL:
                        ToggleBackgroundScroll();
                        return;
                    case CMD_BORDERLESS:
                        ApplyBorderlessMode(!_isBorderless);
                        return;
                    case CMD_OPACITY_100:
                        SetWindowOpacity(100);
                        return;
                    case CMD_OPACITY_85:
                        SetWindowOpacity(85);
                        return;
                    case CMD_OPACITY_70:
                        SetWindowOpacity(70);
                        return;
                    case CMD_SHOT_CLIP:
                        CaptureVmScreenshot(false);
                        return;
                    case CMD_SHOT_SAVE:
                        CaptureVmScreenshot(true);
                        return;
                    case CMD_SIZE_320:
                        ApplyClientSizePreset(320, 180);
                        return;
                    case CMD_SIZE_400:
                        ApplyClientSizePreset(400, 225);
                        return;
                    case CMD_SIZE_480:
                        ApplyClientSizePreset(480, 270);
                        return;
                    case CMD_SIZE_640:
                        ApplyClientSizePreset(640, 360);
                        return;
                    case CMD_SIZE_800:
                        ApplyClientSizePreset(800, 450);
                        return;
                    case CMD_SIZE_960:
                        ApplyClientSizePreset(960, 540);
                        return;
                    case CMD_SIZE_1280:
                        ApplyClientSizePreset(1280, 720);
                        return;
                    case CMD_SIZE_1600:
                        ApplyClientSizePreset(1600, 900);
                        return;
                    case CMD_SIZE_1920:
                        ApplyClientSizePreset(1920, 1080);
                        return;
                    case CMD_FULLSCREEN:
                        _rdpHost.ToggleFullScreen(true);
                        return;
                    case CMD_CAD:
                        _rdpHost.SendCtrlAltDel();
                        return;
                    case CMD_RECONNECT:
                        StartConnect();
                        return;
                }
            }

            if (m.Msg == WM_INPUTLANGCHANGE)
            {
                base.WndProc(ref m);
                _rdpHost.ForwardInputLangChange(m.WParam, m.LParam);
                return;
            }

            if (m.Msg == WM_DEVICECHANGE)
            {
                _rdpHost.NotifyDeviceChange(m.WParam, m.LParam);
            }

            base.WndProc(ref m);
        }

        public void SetWindowSizeLocked(bool locked)
        {
            _isSizeLocked = locked;
            _profile.LockWindowSize = locked;
            MaximizeBox = !locked;
            UpdateSystemMenuChecks();
            UpdateWindowTitle();
            PersistProfileChanges();
        }

        public void SetTopMost(bool topMost)
        {
            TopMost = topMost;
            _profile.TopMost = topMost;
            UpdateSystemMenuChecks();
            UpdateWindowTitle();
            PersistProfileChanges();
        }

        public void SetSmartSizingEnabled(bool enabled)
        {
            _smartSizing = enabled;
            _profile.SmartSizing = enabled;
            _rdpHost.SetSmartSizing(enabled);
            UpdateSystemMenuChecks();
            PersistProfileChanges();
        }

        public void ToggleHostHotkeysInWindow()
        {
            _profile.KeyboardHookMode = (_profile.KeyboardHookMode == 1) ? 2 : 1;
            UpdateSystemMenuChecks();
            PersistProfileChanges();
            StartConnect();
        }

        public void ToggleBackgroundScroll()
        {
            _profile.AllowBackgroundScroll = !_profile.AllowBackgroundScroll;
            UpdateSystemMenuChecks();
            PersistProfileChanges();
            StartConnect();
        }

        public void ApplyBorderlessMode(bool borderless)
        {
            _isBorderless = borderless;
            _profile.Borderless = borderless;
            Size prevClient = ClientSize;
            Point prevLoc = Location;
            FormBorderStyle = borderless ? FormBorderStyle.None : FormBorderStyle.Sizable;
            ClientSize = prevClient;
            Location = prevLoc;
            if (_borderlessBar != null)
            {
                _borderlessBar.Visible = borderless;
                PositionBorderlessMiniBar();
                if (borderless) _borderlessBar.BringToFront();
            }
            if (IsHandleCreated)
            {
                ThemeService.ApplyDarkTitleBar(Handle, ThemeService.IsDark);
                GetSystemMenu(Handle, true);
                _systemMenuInitialized = false;
                InitSystemMenu();
            }
            PersistProfileChanges();
        }

        public void SetWindowOpacity(int percent)
        {
            int clamped = Math.Max(30, Math.Min(100, percent));
            _windowOpacityPercent = clamped;
            _profile.WindowOpacity = clamped;
            Opacity = clamped / 100.0;
            UpdateSystemMenuChecks();
            PersistProfileChanges();
        }

        public void CaptureVmScreenshot(bool saveToFile)
        {
            try
            {
                bool prevBarVisible = (_borderlessBar != null && _borderlessBar.Visible);
                if (prevBarVisible) _borderlessBar.Visible = false;
                Application.DoEvents();

                Bitmap captured = null;
                try
                {
                    Size sz = _rdpContainer != null ? _rdpContainer.ClientSize : ClientSize;
                    if (sz.Width <= 0 || sz.Height <= 0) return;

                    Point screenPt = _rdpContainer != null
                        ? _rdpContainer.PointToScreen(Point.Empty)
                        : PointToScreen(Point.Empty);

                    // Используем CopyFromScreen на реальной клиентской области окна ВМ (надёжно для аппаратного RDP/DirectX).
                    captured = new Bitmap(sz.Width, sz.Height, PixelFormat.Format24bppRgb);
                    using (Graphics g = Graphics.FromImage(captured))
                    {
                        g.CopyFromScreen(screenPt, Point.Empty, sz, CopyPixelOperation.SourceCopy);
                    }
                }
                finally
                {
                    if (prevBarVisible && _borderlessBar != null)
                    {
                        _borderlessBar.Visible = true;
                        _borderlessBar.BringToFront();
                    }
                }

                if (captured == null) return;
                using (captured)
                {
                    if (!saveToFile)
                    {
                        Clipboard.SetImage(captured);
                        FlashTitleTag(Loc.T("tag.shot_copied"));
                    }
                    else
                    {
                        using (SaveFileDialog sfd = new SaveFileDialog())
                        {
                            string safeName = GetDisplayTitle();
                            foreach (char ch in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(ch, '_');
                            sfd.Title = Loc.T("dlg.shot_title");
                            sfd.Filter = "PNG Image (*.png)|*.png";
                            sfd.DefaultExt = "png";
                            sfd.FileName = string.Format("LiteRDP_{0}_{1:yyyyMMdd_HHmmss}.png", safeName, DateTime.Now);
                            if (sfd.ShowDialog(this) == DialogResult.OK)
                            {
                                captured.Save(sfd.FileName, ImageFormat.Png);
                                MessageBox.Show(this, Loc.Tf("dlg.shot_saved", sfd.FileName), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.Tf("dlg.save_err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void FlashTitleTag(string tag)
        {
            _tempTitleSuffix = " " + tag;
            UpdateWindowTitle();
            if (_titleFlashTimer == null)
            {
                _titleFlashTimer = new System.Windows.Forms.Timer { Interval = 2200 };
                _titleFlashTimer.Tick += delegate
                {
                    _titleFlashTimer.Stop();
                    _tempTitleSuffix = "";
                    UpdateWindowTitle();
                };
            }
            _titleFlashTimer.Stop();
            _titleFlashTimer.Start();
        }

        public void ApplyClientSizePreset(int width, int height)
        {
            if (WindowState != FormWindowState.Normal)
            {
                WindowState = FormWindowState.Normal;
            }
            ClientSize = new Size(width, height);
            _lastNormalClientSize = ClientSize;
            _profile.WindowWidth = width;
            _profile.WindowHeight = height;
            PersistProfileChanges();
        }

        private void CancelPendingConnect()
        {
            _connectCancelled = true;
            _connectGeneration++;
        }

        private bool IsCancelledForGeneration(int gen)
        {
            return _connectCancelled || _connectGeneration != gen || IsDisposed;
        }

        public void StartConnect()
        {
            _connectCancelled = false;
            int gen = ++_connectGeneration;

            HypervisorType hvType = _profile.Hypervisor;
            if (hvType == HypervisorType.None
                && (_profile.HyperVAutoStart || _profile.HyperVAutoDetectIp)
                && !string.IsNullOrWhiteSpace(_profile.HyperVVmName))
            {
                hvType = HypervisorType.HyperV;
            }

            bool useHypervisor = hvType != HypervisorType.None
                && (_profile.HyperVAutoStart || _profile.HyperVAutoDetectIp)
                && !string.IsNullOrWhiteSpace(_profile.HyperVVmName);

            if (!useHypervisor)
            {
                ConnectRdpNow(_profile.Host);
                return;
            }

            string vmName = _profile.HyperVVmName.Trim();
            string hvLabel = _profile.GetHypervisorDisplayName();
            if (string.IsNullOrEmpty(hvLabel)) hvLabel = "Hyper-V";

            ShowOverlay(
                Loc.Tf("sess.hv_prep", hvLabel, vmName),
                Loc.T("sess.hv_checking"),
                false,
                true);

            Thread worker = new Thread(delegate()
            {
                RunHypervisorPrepareAndConnect(gen, hvType, hvLabel, vmName);
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void RunHypervisorPrepareAndConnect(int gen, HypervisorType hvType, string hvLabel, string vmName)
        {
            try
            {
                HyperVStartResult startResult = null;
                if (_profile.HyperVAutoStart)
                {
                    startResult = HypervisorService.EnsureVmRunning(
                        hvType,
                        vmName,
                        _profile.HyperVAutoDetectIp,
                        delegate(string msg) { UpdateOverlaySubtitleSafe(gen, msg); },
                        delegate { return IsCancelledForGeneration(gen); });
                }

                if (IsCancelledForGeneration(gen)) return;

                string effectiveHost = (_profile.Host ?? "").Trim();
                if (_profile.HyperVAutoDetectIp)
                {
                    string detected = startResult != null ? startResult.DetectedIpv4 : "";
                    if (string.IsNullOrWhiteSpace(detected))
                    {
                        int waitIpSec = (startResult != null && startResult.StartedNow) ? 90 : 15;
                        Stopwatch sw = Stopwatch.StartNew();
                        while (sw.Elapsed.TotalSeconds < waitIpSec)
                        {
                            if (IsCancelledForGeneration(gen)) return;

                            UpdateOverlaySubtitleSafe(
                                gen,
                                Loc.Tf("sess.hv_ip_wait", hvLabel, vmName, (int)sw.Elapsed.TotalSeconds));

                            bool accessDenied;
                            detected = HypervisorService.TryGetVmIpv4(hvType, vmName, out accessDenied);
                            if (accessDenied && hvType == HypervisorType.HyperV)
                            {
                                HyperVStartResult ipRes = HyperVService.RunElevatedIpLookup(
                                    vmName,
                                    delegate(string msg) { UpdateOverlaySubtitleSafe(gen, msg); },
                                    delegate { return IsCancelledForGeneration(gen); });
                                detected = ipRes != null ? ipRes.DetectedIpv4 : "";
                                break;
                            }

                            if (!string.IsNullOrWhiteSpace(detected))
                            {
                                break;
                            }
                            Thread.Sleep(1200);
                        }
                    }

                    if (IsCancelledForGeneration(gen)) return;

                    if (!string.IsNullOrWhiteSpace(detected))
                    {
                        effectiveHost = detected.Trim();
                    }
                    else if (string.IsNullOrWhiteSpace(effectiveHost))
                    {
                        throw new InvalidOperationException(Loc.Tf("sess.hv_ip_fail", vmName, hvLabel));
                    }
                }

                if (startResult != null && startResult.StartedNow)
                {
                    string cleanHost;
                    int targetPort;
                    ParseTargetHostPort(effectiveHost, _profile.Port, out cleanHost, out targetPort);

                    bool portReady = HyperVService.WaitForTcpPort(
                        cleanHost,
                        targetPort,
                        90,
                        delegate(int sec)
                        {
                            UpdateOverlaySubtitleSafe(
                                gen,
                                Loc.Tf("sess.hv_rdp_wait", cleanHost, targetPort, sec));
                        },
                        delegate { return IsCancelledForGeneration(gen); });

                    if (IsCancelledForGeneration(gen)) return;
                    if (!portReady)
                    {
                        throw new TimeoutException(Loc.Tf("sess.hv_rdp_timeout", cleanHost, targetPort));
                    }

                    UpdateOverlaySubtitleSafe(gen, Loc.T("sess.hv_rdp_ready"));
                    for (int i = 0; i < 6; i++)
                    {
                        if (IsCancelledForGeneration(gen)) return;
                        Thread.Sleep(250);
                    }
                }

                if (IsCancelledForGeneration(gen)) return;

                BeginInvoke(new Action(delegate
                {
                    if (IsCancelledForGeneration(gen)) return;
                    if (!string.IsNullOrWhiteSpace(effectiveHost)
                        && !string.Equals(_profile.Host, effectiveHost, StringComparison.OrdinalIgnoreCase))
                    {
                        _profile.Host = effectiveHost;
                        PersistProfileChanges();
                    }
                    ConnectRdpNow(effectiveHost);
                }));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (IsCancelledForGeneration(gen)) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsCancelledForGeneration(gen))
                        {
                            ShowOverlay(Loc.Tf("sess.hv_error", hvLabel), ex.Message, true, false);
                        }
                    }));
                }
                catch
                {
                }
            }
        }

        private void UpdateOverlaySubtitleSafe(int gen, string text)
        {
            if (IsCancelledForGeneration(gen) || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (!IsCancelledForGeneration(gen))
                    {
                        _overlaySubtitle.Text = text;
                    }
                }));
            }
            catch
            {
            }
        }

        private void ConnectRdpNow(string targetHost)
        {
            try
            {
                string hostToUse = string.IsNullOrWhiteSpace(targetHost) ? _profile.Host : targetHost.Trim();
                if (!string.Equals(_profile.Host, hostToUse, StringComparison.OrdinalIgnoreCase))
                {
                    _profile.Host = hostToUse;
                }
                _activeHost = (hostToUse ?? "").Trim();
                UpdateWindowTitle();

                ShowOverlay(
                    Loc.Tf("sess.connecting", GetDisplayTitle()),
                    Loc.Tf("sess.connecting_sub",
                        hostToUse,
                        _profile.Port,
                        _profile.RemoteWidth,
                        _profile.RemoteHeight,
                        _smartSizing ? Loc.T("sess.on") : Loc.T("sess.off")),
                    false,
                    false);

                string password = StorageService.DecryptPassword(_profile.EncryptedPassword);
                _rdpHost.SafeDisconnect();
                _rdpHost.ConfigureAndConnect(_profile, password);
            }
            catch (Exception ex)
            {
                ShowOverlay(Loc.T("sess.connect_err"), ex.Message, true, false);
            }
        }

        private static void ParseTargetHostPort(string rawHost, int configuredPort, out string cleanHost, out int port)
        {
            cleanHost = (rawHost ?? "").Trim();
            port = (configuredPort > 0 && configuredPort <= 65535) ? configuredPort : 3389;
            int lastColon = cleanHost.LastIndexOf(':');
            if (lastColon > 0 && cleanHost.IndexOf(']') < lastColon)
            {
                int p;
                if (int.TryParse(cleanHost.Substring(lastColon + 1), out p) && p > 0 && p <= 65535)
                {
                    cleanHost = cleanHost.Substring(0, lastColon).Trim();
                    port = p;
                }
            }
        }

        private void OnRdpConnected(object sender, EventArgs e)
        {
            _overlayPanel.Visible = false;
            _rdpHost.SuppressBuiltInStatusOverlay();
            ScheduleStatusOverlayCleanup();
            _rdpHost.Focus();
            UpdateWindowTitle();
        }

        private void ScheduleStatusOverlayCleanup()
        {
            _statusCleanupTicks = 0;
            if (_statusCleanupTimer == null)
            {
                _statusCleanupTimer = new System.Windows.Forms.Timer { Interval = 250 };
                _statusCleanupTimer.Tick += delegate
                {
                    if (IsDisposed)
                    {
                        _statusCleanupTimer.Stop();
                        return;
                    }
                    _rdpHost.SuppressBuiltInStatusOverlay();
                    _statusCleanupTicks++;
                    if (_statusCleanupTicks >= 4)
                    {
                        _statusCleanupTimer.Stop();
                    }
                };
            }
            _statusCleanupTimer.Stop();
            _statusCleanupTimer.Start();
        }

        private void OnRdpAutoReconnecting(object sender, RdpAutoReconnectEventArgs e)
        {
            ShowOverlay(
                Loc.T("sess.reconnecting"),
                Loc.Tf("sess.reconnecting_sub", e.Attempt, e.MaxAttempts, GetDisplayTitle()),
                false,
                false);
        }

        private void OnRdpDisconnected(object sender, RdpDisconnectedEventArgs e)
        {
            // Коды 1 (local disconnect) и 2/3 (remote logoff/disconnect by user) — без пугающей ошибки.
            string msg = string.IsNullOrWhiteSpace(e.Description)
                ? Loc.Tf("sess.closed_code", e.Reason)
                : string.Format("{0} ({1})", e.Description, e.Reason);
            ShowOverlay(Loc.T("sess.ended"), msg, true, false);
        }

        private void OnRdpFatalError(object sender, RdpFatalErrorEventArgs e)
        {
            ShowOverlay(Loc.T("sess.fatal"), Loc.Tf("sess.error_code", e.ErrorCode), true, false);
        }

        private void OnRdpLeaveFullScreen(object sender, EventArgs e)
        {
            _rdpHost.ToggleFullScreen(false);
        }

        private void ShowOverlay(string title, string subtitle, bool showActionButtons, bool showCancelButton)
        {
            _overlayTitle.Text = title;
            _overlaySubtitle.Text = subtitle;
            _btnReconnect.Visible = showActionButtons;
            _btnClose.Visible = showActionButtons;
            _btnCancelConnect.Visible = showCancelButton;
            _overlayPanel.Visible = true;
            _overlayPanel.BringToFront();
            _overlayPanel.PerformLayout();
        }

        private void InitSystemMenu()
        {
            if (_systemMenuInitialized || !IsHandleCreated) return;
            IntPtr hMenu = GetSystemMenu(Handle, false);
            if (hMenu == IntPtr.Zero) return;

            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_LOCK_SIZE, Loc.T("sys.lock_size"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_TOPMOST, Loc.T("sys.topmost"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SMART_SIZING, Loc.T("sys.smart_sizing"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_HOST_HOTKEYS, Loc.T("sys.host_hotkeys"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_BG_SCROLL, Loc.T("sys.bg_scroll"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_BORDERLESS, Loc.T("sys.borderless"));
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_OPACITY_100, Loc.T("sys.opacity_100"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_OPACITY_85, Loc.T("sys.opacity_85"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_OPACITY_70, Loc.T("sys.opacity_70"));
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SHOT_CLIP, Loc.T("sys.shot_clip"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SHOT_SAVE, Loc.T("sys.shot_save"));
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_320, Loc.T("sys.size_320"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_400, Loc.T("sys.size_400"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_480, Loc.T("sys.size_480"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_640, Loc.T("sys.size_640"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_800, Loc.T("sys.size_800"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_960, Loc.T("sys.size_960"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1280, Loc.T("sys.size_1280"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1600, Loc.T("sys.size_1600"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1920, Loc.T("sys.size_1920"));
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_FULLSCREEN, Loc.T("sys.fullscreen"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_CAD, Loc.T("sys.cad"));
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_RECONNECT, Loc.T("sys.reconnect"));

            _systemMenuInitialized = true;
            UpdateSystemMenuChecks();
        }

        private void UpdateSystemMenuChecks()
        {
            if (!IsHandleCreated) return;
            IntPtr hMenu = GetSystemMenu(Handle, false);
            if (hMenu == IntPtr.Zero) return;

            CheckMenuItem(hMenu, CMD_LOCK_SIZE, MF_BYCOMMAND | (_isSizeLocked ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_TOPMOST, MF_BYCOMMAND | (TopMost ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_SMART_SIZING, MF_BYCOMMAND | (_smartSizing ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_HOST_HOTKEYS, MF_BYCOMMAND | (_profile.KeyboardHookMode != 1 ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_BG_SCROLL, MF_BYCOMMAND | (_profile.AllowBackgroundScroll ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_BORDERLESS, MF_BYCOMMAND | (_isBorderless ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_OPACITY_100, MF_BYCOMMAND | (_windowOpacityPercent >= 95 ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_OPACITY_85, MF_BYCOMMAND | (_windowOpacityPercent >= 78 && _windowOpacityPercent < 95 ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(hMenu, CMD_OPACITY_70, MF_BYCOMMAND | (_windowOpacityPercent < 78 ? MF_CHECKED : MF_UNCHECKED));
        }

        private bool HandleInactiveWheel(ref Message m)
        {
            if (IsDisposed || !_profile.AllowBackgroundScroll || Form.ActiveForm == this)
            {
                return false;
            }
            IntPtr target = (m.HWnd == Handle || (_rdpContainer != null && m.HWnd == _rdpContainer.Handle))
                ? _rdpHost.Handle
                : m.HWnd;
            return _rdpHost.TryForwardInactiveWheel(target, m.Msg, m.WParam, m.LParam);
        }

        private sealed class InactiveWheelFilter : IMessageFilter
        {
            private readonly SessionForm _owner;

            public InactiveWheelFilter(SessionForm owner)
            {
                _owner = owner;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_MOUSEWHEEL && m.Msg != WM_MOUSEHWHEEL)
                {
                    return false;
                }
                return _owner.HandleInactiveWheel(ref m);
            }
        }

        private void UpdateWindowTitle()
        {
            string title = GetDisplayTitle();
            string host = !string.IsNullOrWhiteSpace(_activeHost) ? _activeHost.Trim() : (_profile.Host ?? "").Trim();
            string hostDisplay = "";
            if (!string.IsNullOrEmpty(host))
            {
                hostDisplay = (_profile.Port != 3389 && host.IndexOf(':') < 0)
                    ? string.Format("{0}:{1}", host, _profile.Port)
                    : host;
            }
            string hostPart = (!string.IsNullOrEmpty(hostDisplay) && !string.Equals(title, hostDisplay, StringComparison.OrdinalIgnoreCase))
                ? ("  —  " + hostDisplay)
                : "";
            string lockTag = _isSizeLocked ? " " + Loc.T("tag.lock") : "";
            string pinTag = TopMost ? " " + Loc.T("tag.top") : "";
            string flash = _tempTitleSuffix ?? "";
            Text = string.Format("{0}  —  {1}x{2}{3}{4}{5}{6}",
                title,
                _profile.RemoteWidth,
                _profile.RemoteHeight,
                hostPart,
                lockTag,
                pinTag,
                flash);
        }

        private string GetDisplayTitle()
        {
            return string.IsNullOrWhiteSpace(_profile.Name) ? _profile.Host : _profile.Name;
        }

        private void SaveWindowBoundsToProfile()
        {
            if (!_profile.RememberWindowBounds || !_boundsInitialized) return;
            if (_lastNormalClientSize.Width >= 160 && _lastNormalClientSize.Height >= 90)
            {
                _profile.WindowWidth = _lastNormalClientSize.Width;
                _profile.WindowHeight = _lastNormalClientSize.Height;
            }
            _profile.LastWindowX = _lastNormalLocation.X;
            _profile.LastWindowY = _lastNormalLocation.Y;
            PersistProfileChanges();
        }

        private void PersistProfileChanges()
        {
            if (_saveProfileCallback != null)
            {
                _saveProfileCallback(_profile);
            }
        }
    }
}
