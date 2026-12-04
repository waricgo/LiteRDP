using System;
using System.Diagnostics;
using System.Drawing;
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

        [DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern uint CheckMenuItem(IntPtr hMenu, uint uIDCheckItem, uint uCheck);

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
        private bool _boundsInitialized;
        private bool _systemMenuInitialized;
        private Size _lastNormalClientSize;
        private Point _lastNormalLocation;
        private volatile bool _connectCancelled;
        private int _connectGeneration;
        private InactiveWheelFilter _wheelFilter;
        private bool _wheelFilterRegistered;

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

            InitializeForm();
        }

        private void InitializeForm()
        {
            Icon = Program.GetAppIcon();
            BackColor = Color.FromArgb(18, 22, 28);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = !_isSizeLocked;
            TopMost = _profile.TopMost;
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
            UpdateWindowTitle();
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
                Text = "Переподключить",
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
                Text = "Закрыть окно",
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
                Text = "Отмена",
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
                ShowOverlay("Подключение отменено", "Запуск или ожидание ВМ прерваны пользователем.", true, false);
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
                ShowOverlay("Готово к запуску", "Окно настроено: ВМ " + _profile.RemoteWidth + "x" + _profile.RemoteHeight, false, false);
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
                string.Format("Подготовка ВМ {0} «{1}»...", hvLabel, vmName),
                "Проверка состояния виртуальной машины...",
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
                                string.Format("{0}: определение IP-адреса ВМ «{1}» ({2} сек)...", hvLabel, vmName, (int)sw.Elapsed.TotalSeconds));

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
                        throw new InvalidOperationException(string.Format("Не удалось получить IPv4-адрес ВМ «{0}» из {1} (проверьте гостевые дополнения или укажите запасной IP).", vmName, hvLabel));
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
                                string.Format("ВМ запущена — ожидание службы RDP ({0}:{1}, {2} сек)...", cleanHost, targetPort, sec));
                        },
                        delegate { return IsCancelledForGeneration(gen); });

                    if (IsCancelledForGeneration(gen)) return;
                    if (!portReady)
                    {
                        throw new TimeoutException(string.Format("Порт RDP {0}:{1} не ответил за 90 секунд после запуска ВМ.", cleanHost, targetPort));
                    }

                    UpdateOverlaySubtitleSafe(gen, "Порт RDP открыт — вход в сеанс...");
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
                            ShowOverlay("Ошибка " + hvLabel + " / подключения", ex.Message, true, false);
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

                ShowOverlay(
                    "Подключение к " + GetDisplayTitle() + "...",
                    string.Format("{0}:{1}  |  Разрешение ВМ: {2}x{3}  |  Умный автомасштаб: {4}",
                        hostToUse,
                        _profile.Port,
                        _profile.RemoteWidth,
                        _profile.RemoteHeight,
                        _smartSizing ? "ВКЛ" : "ВЫКЛ"),
                    false,
                    false);

                string password = StorageService.DecryptPassword(_profile.EncryptedPassword);
                _rdpHost.SafeDisconnect();
                _rdpHost.ConfigureAndConnect(_profile, password);
            }
            catch (Exception ex)
            {
                ShowOverlay("Ошибка запуска подключения", ex.Message, true, false);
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
            _rdpHost.Focus();
            UpdateWindowTitle();
        }

        private void OnRdpAutoReconnecting(object sender, RdpAutoReconnectEventArgs e)
        {
            ShowOverlay(
                "Переподключение...",
                string.Format("Попытка {0} из {1} к {2}", e.Attempt, e.MaxAttempts, GetDisplayTitle()),
                false,
                false);
        }

        private void OnRdpDisconnected(object sender, RdpDisconnectedEventArgs e)
        {
            // Коды 1 (local disconnect) и 2/3 (remote logoff/disconnect by user) — без пугающей ошибки.
            string msg = string.IsNullOrWhiteSpace(e.Description)
                ? string.Format("Соединение закрыто (код {0}).", e.Reason)
                : string.Format("{0} (код {1})", e.Description, e.Reason);
            ShowOverlay("Сеанс завершён", msg, true, false);
        }

        private void OnRdpFatalError(object sender, RdpFatalErrorEventArgs e)
        {
            ShowOverlay("Критическая ошибка RDP", "Код ошибки: " + e.ErrorCode, true, false);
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
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_LOCK_SIZE, "Зафиксировать размер окна");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_TOPMOST, "Поверх всех окон");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SMART_SIZING, "Умный автомасштаб (растягивать)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_HOST_HOTKEYS, "Хоткеи основного ПК в окне (Alt+S и др.)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_BG_SCROLL, "Скролл колесом без клика по окну");
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_320, "Размер окна: 320x180 (Мини)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_400, "Размер окна: 400x225 (Компакт)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_480, "Размер окна: 480x270 (25%)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_640, "Размер окна: 640x360 (33%)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_800, "Размер окна: 800x450");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_960, "Размер окна: 960x540 (50%)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1280, "Размер окна: 1280x720 (67%)");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1600, "Размер окна: 1600x900");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_SIZE_1920, "Размер окна: 1920x1080 (100%)");
            AppendMenu(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_FULLSCREEN, "Полный экран");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_CAD, "Отправить Ctrl+Alt+Del");
            AppendMenu(hMenu, MF_STRING, (UIntPtr)CMD_RECONNECT, "Переподключить сессию");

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
            string lockTag = _isSizeLocked ? " [Фикс]" : "";
            string pinTag = TopMost ? " [Поверх]" : "";
            Text = string.Format("{0}  —  {1}x{2}{3}{4}",
                GetDisplayTitle(),
                _profile.RemoteWidth,
                _profile.RemoteHeight,
                lockTag,
                pinTag);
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
