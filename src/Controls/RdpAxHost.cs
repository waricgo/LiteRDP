using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using LiteRDP.Models;
using LiteRDP.Services;
using Microsoft.Win32;
using MSTSCLib;

namespace LiteRDP.Controls
{
    public sealed class HostDriveInfo
    {
        public string Letter { get; set; }
        public string DisplayName { get; set; }
        public bool IsRemovable { get; set; }
    }

    public sealed class HostDeviceInfo
    {
        public string InstanceId { get; set; }
        public string DisplayName { get; set; }
    }

    public sealed class HostCameraInfo
    {
        public string InstanceId { get; set; }
        public string DisplayName { get; set; }
    }

    public sealed class HostResourcesSnapshot
    {
        public List<HostDriveInfo> Drives { get; set; }
        public List<HostDeviceInfo> Devices { get; set; }
        public List<HostCameraInfo> Cameras { get; set; }

        public HostResourcesSnapshot()
        {
            Drives = new List<HostDriveInfo>();
            Devices = new List<HostDeviceInfo>();
            Cameras = new List<HostCameraInfo>();
        }
    }

    public sealed class RdpDisconnectedEventArgs : EventArgs
    {
        public int Reason { get; private set; }
        public string Description { get; private set; }

        public RdpDisconnectedEventArgs(int reason, string description)
        {
            Reason = reason;
            Description = description;
        }
    }

    public sealed class RdpAutoReconnectEventArgs : EventArgs
    {
        public int Attempt { get; private set; }
        public int MaxAttempts { get; private set; }

        public RdpAutoReconnectEventArgs(int attempt, int maxAttempts)
        {
            Attempt = attempt;
            MaxAttempts = maxAttempts;
        }
    }

    public sealed class RdpFatalErrorEventArgs : EventArgs
    {
        public int ErrorCode { get; private set; }

        public RdpFatalErrorEventArgs(int errorCode)
        {
            ErrorCode = errorCode;
        }
    }

    /// <summary>
    /// Нативный ActiveX-хост поверх системного mstscax.dll (MsRdpClientNotSafeForScripting)
    /// с поддержкой фиксированного разрешения + SmartSizing и гибкого проброса ресурсов.
    /// </summary>
    public sealed class RdpAxHost : AxHost
    {
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int WM_INPUTLANGCHANGE = 0x0051;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int SW_HIDE = 0;
        private const int TTM_POP = 0x041C;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint dwThreadId, EnumChildProc lpfn, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        private static readonly string[] CandidateClsids = new string[]
        {
            "1df7c823-b2d4-4b54-975a-f2ac5d7cf8b8", // MsRdpClient11NotSafeForScripting
            "a0c63c30-f08d-4ab4-907c-34905d770c7d", // MsRdpClient10NotSafeForScripting
            "8b918b82-7985-4c24-89df-c33ad2bbfbcd", // MsRdpClient9NotSafeForScripting
            "a3bc03a0-041d-42e3-ad22-882b7865c9c5"  // MsRdpClient8NotSafeForScripting
        };

        private ConnectionPointCookie _cookie;
        private RdpEventSink _eventSink;
        private VmProfile _currentProfile;

        public event EventHandler Connected;
        public event EventHandler LoginComplete;
        public event EventHandler<RdpDisconnectedEventArgs> Disconnected;
        public event EventHandler<RdpAutoReconnectEventArgs> AutoReconnecting;
        public event EventHandler<RdpFatalErrorEventArgs> FatalError;
        public event EventHandler RequestLeaveFullScreen;

        public RdpAxHost()
            : base(ResolveBestClsid())
        {
        }

        public static string ResolveBestClsid()
        {
            foreach (string guid in CandidateClsids)
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey("CLSID\\{" + guid + "}"))
                {
                    if (key != null)
                    {
                        return guid;
                    }
                }
            }
            return CandidateClsids[CandidateClsids.Length - 1];
        }

        public IMsRdpClient8 Client
        {
            get { return GetOcx() as IMsRdpClient8; }
        }

        public IMsRdpClientNonScriptable5 NonScriptable
        {
            get { return GetOcx() as IMsRdpClientNonScriptable5; }
        }

        public bool IsSessionConnected
        {
            get
            {
                IMsRdpClient8 client = Client;
                return client != null && client.Connected == 1;
            }
        }

        public bool HasActiveConnection
        {
            get
            {
                IMsRdpClient8 client = Client;
                return client != null && client.Connected != 0;
            }
        }

        protected override void CreateSink()
        {
            try
            {
                object ocx = GetOcx();
                if (ocx != null)
                {
                    _eventSink = new RdpEventSink(this);
                    _cookie = new ConnectionPointCookie(ocx, _eventSink, typeof(IMsTscAxEvents));
                }
            }
            catch
            {
                _cookie = null;
                _eventSink = null;
            }
        }

        protected override void DetachSink()
        {
            try
            {
                if (_cookie != null)
                {
                    _cookie.Disconnect();
                }
            }
            catch
            {
            }
            finally
            {
                _cookie = null;
                _eventSink = null;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // При клике по неактивному окну виртуалки сразу передаём ему фокус клавиатуры.
            if (m.Msg == WM_MOUSEACTIVATE && !ContainsFocus)
            {
                try
                {
                    Focus();
                }
                catch
                {
                }
            }
            base.WndProc(ref m);
        }

        /// <summary>
        /// Гарантирует создание HWND и COM-экземпляра ActiveX даже для скрытого родительского окна.
        /// </summary>
        public void EnsureOcxCreated()
        {
            if (!IsHandleCreated)
            {
                CreateControl();
                IntPtr dummy = Handle;
            }
        }

        /// <summary>
        /// Применяет настройки профиля (фиксированное разрешение, SmartSizing, устройства) и запускает подключение.
        /// </summary>
        public void ConfigureAndConnect(VmProfile profile, string plainPassword)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            _currentProfile = profile;
            EnsureOcxCreated();

            IMsRdpClient8 client = Client;
            if (client == null)
            {
                throw new InvalidOperationException(Loc.T("rdp.err_activex"));
            }

            string host;
            int port;
            ResolveHostAndPort(profile.Host, profile.Port, out host, out port);

            client.Server = host;
            client.UserName = profile.Username ?? "";
            client.Domain = profile.Domain ?? "";
            client.ColorDepth = profile.ColorDepth;

            // Железобетонное внутреннее разрешение виртуалки.
            client.DesktopWidth = profile.RemoteWidth;
            client.DesktopHeight = profile.RemoteHeight;

            IMsRdpClientAdvancedSettings adv2 = client.AdvancedSettings2;
            adv2.RDPPort = port;
            adv2.EnableWindowsKey = (profile.KeyboardHookMode == 0) ? 0 : 1;
            adv2.AcceleratorPassthrough = 1;
            adv2.allowBackgroundInput = profile.AllowBackgroundScroll ? 1 : 0;
            adv2.GrabFocusOnConnect = true;

            IMsRdpClientAdvancedSettings2 adv3 = client.AdvancedSettings3;
            adv3.EnableAutoReconnect = profile.AutoReconnect;
            adv3.MaxReconnectAttempts = 20;
            adv3.RedirectPrinters = profile.RedirectPrinters;
            adv3.RedirectPorts = profile.RedirectPorts;
            adv3.RedirectSmartCards = profile.RedirectSmartCards;
            adv3.BitmapPersistence = 1;

            int perfFlags = 0;
            if (!profile.EnableWallpaper)
            {
                perfFlags |= 0x01; // TS_PERF_DISABLE_WALLPAPER
            }
            if (profile.EnableFontSmoothing)
            {
                perfFlags |= 0x80; // TS_PERF_ENABLE_FONT_SMOOTHING
            }
            perfFlags |= 0x100; // TS_PERF_ENABLE_DESKTOP_COMPOSITION
            adv3.PerformanceFlags = perfFlags;

            IMsRdpClientAdvancedSettings4 adv5 = client.AdvancedSettings5;
            adv5.AuthenticationLevel = 2; // Принимать самоподписанные сертификаты без лишнего диалога

            IMsRdpClientAdvancedSettings5 adv6 = client.AdvancedSettings6;
            adv6.DisplayConnectionBar = true;
            adv6.PinConnectionBar = false;
            adv6.RedirectClipboard = profile.RedirectClipboard;
            adv6.AudioRedirectionMode = (uint)profile.AudioMode;

            // Ключевая настройка: Умный автомасштаб на всё окно без смены разрешения ВМ.
            IMsRdpClientAdvancedSettings6 adv7 = client.AdvancedSettings7;
            adv7.SmartSizing = profile.SmartSizing;
            adv7.EnableCredSspSupport = true;

            IMsRdpClientAdvancedSettings7 adv8 = client.AdvancedSettings8;
            if (adv8 != null)
            {
                adv8.ConnectToAdministerServer = profile.ConnectToAdminConsole;
                adv8.AudioCaptureRedirectionMode = profile.RedirectMicrophone;
                adv8.AudioQualityMode = (uint)profile.AudioQuality;
                adv8.RedirectDirectX = profile.RedirectDirectX;
                adv8.NegotiateSecurityLayer = true;
                adv8.NetworkConnectionType = 6; // LAN / автоопределение качества
            }

            IMsRdpClientAdvancedSettings8 adv9 = client.AdvancedSettings9;
            if (adv9 != null)
            {
                adv9.BandwidthDetection = true;
            }

            if (client.SecuredSettings2 != null)
            {
                client.SecuredSettings2.KeyboardHookMode = profile.KeyboardHookMode;
            }
            IMsRdpClientSecuredSettings2 sec3 = client.SecuredSettings3;
            if (sec3 != null)
            {
                sec3.KeyboardHookMode = profile.KeyboardHookMode;
            }

            IMsRdpClientNonScriptable5 ns5 = NonScriptable;
            if (ns5 != null)
            {
                ns5.EnableCredSspSupport = true;
                ns5.NegotiateSecurityLayer = true;
                ns5.ShowRedirectionWarningDialog = false;
                ns5.WarnAboutClipboardRedirection = false;
                ns5.WarnAboutPrinterRedirection = false;
                ns5.WarnAboutSendingCredentials = false;
                ns5.PromptForCredentials = false;
                ns5.ConnectionBarText = string.IsNullOrWhiteSpace(profile.Name) ? host : profile.Name;
                if (profile.UseMultimon)
                {
                    try
                    {
                        ns5.UseMultimon = true;
                    }
                    catch
                    {
                    }
                }
            }

            if (!string.IsNullOrEmpty(plainPassword))
            {
                adv2.ClearTextPassword = plainPassword;
                if (ns5 != null)
                {
                    ns5.ClearTextPassword = plainPassword;
                }
            }

            ApplyDriveRedirection(profile, adv3, ns5);
            ApplyDeviceRedirection(profile, adv6, ns5);
            ApplyCameraRedirection(profile, GetOcx() as IMsRdpClientNonScriptable7);

            // Сбрасываем встроенные статусные подписи mstscax (у LiteRDP свой оверлей),
            // чтобы нативная табличка «Подключено» / "Connected" не зависала в левом верхнем углу.
            try { client.ConnectingText = ""; } catch { }
            try { client.DisconnectedText = ""; } catch { }
            try { client.ConnectedStatusText = ""; } catch { }
            client.Connect();
        }

        /// <summary>
        /// Убирает встроенную нативную плашку/подсказку mstscax («Подключено» / "Connected"),
        /// если Windows/ActiveX отрисовала её поверх левого верхнего угла сессии.
        /// </summary>
        public void SuppressBuiltInStatusOverlay()
        {
            if (!IsHandleCreated) return;

            try
            {
                IMsRdpClient8 c = Client;
                if (c != null)
                {
                    c.ConnectedStatusText = "";
                }
            }
            catch
            {
            }

            RECT hostRect;
            bool hasHostRect = GetWindowRect(Handle, out hostRect);

            try
            {
                EnumChildWindows(Handle, delegate(IntPtr child, IntPtr lp)
                {
                    if (!IsWindowVisible(child)) return true;

                    StringBuilder clsSb = new StringBuilder(64);
                    GetClassName(child, clsSb, clsSb.Capacity);
                    string cls = clsSb.ToString();

                    if (IsCoreRdpWindowClass(cls)) return true;

                    RECT cr;
                    if (!GetWindowRect(child, out cr)) return true;
                    int w = cr.Right - cr.Left;
                    int h = cr.Bottom - cr.Top;
                    if (w <= 0 || h <= 0 || w > 340 || h > 90) return true;

                    StringBuilder txtSb = new StringBuilder(128);
                    GetWindowText(child, txtSb, txtSb.Capacity);
                    string txt = txtSb.ToString().Trim();

                    bool isStatusClass = string.Equals(cls, "Static", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(cls, "msctls_statusbar32", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(cls, "tooltips_class32", StringComparison.OrdinalIgnoreCase);

                    bool isConnectedText = string.Equals(txt, "Подключено", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(txt, "Connected", StringComparison.OrdinalIgnoreCase);

                    if (isStatusClass || isConnectedText)
                    {
                        ShowWindow(child, SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            try
            {
                uint tid = GetCurrentThreadId();
                EnumThreadWindows(tid, delegate(IntPtr hwnd, IntPtr lp)
                {
                    if (!IsWindowVisible(hwnd)) return true;
                    StringBuilder clsSb = new StringBuilder(64);
                    GetClassName(hwnd, clsSb, clsSb.Capacity);
                    string cls = clsSb.ToString();
                    if (!string.Equals(cls, "tooltips_class32", StringComparison.OrdinalIgnoreCase)) return true;

                    StringBuilder txtSb = new StringBuilder(128);
                    GetWindowText(hwnd, txtSb, txtSb.Capacity);
                    string txt = txtSb.ToString().Trim();

                    bool nearTopLeft = false;
                    RECT tr;
                    if (hasHostRect && GetWindowRect(hwnd, out tr))
                    {
                        nearTopLeft = Math.Abs(tr.Left - hostRect.Left) <= 30
                            && Math.Abs(tr.Top - hostRect.Top) <= 30;
                    }

                    if (nearTopLeft
                        || string.Equals(txt, "Подключено", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(txt, "Connected", StringComparison.OrdinalIgnoreCase))
                    {
                        SendMessage(hwnd, TTM_POP, IntPtr.Zero, IntPtr.Zero);
                        ShowWindow(hwnd, SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            try
            {
                Invalidate(true);
                Update();
            }
            catch
            {
            }
        }

        private static bool IsCoreRdpWindowClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            return string.Equals(cls, "TscShellContainerClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "UIMainClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "UIContainerClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "IHWindowClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "OPContainerClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "OPWindowClass", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls, "BBar", StringComparison.OrdinalIgnoreCase);
        }

        private static void ApplyDriveRedirection(
            VmProfile profile,
            IMsRdpClientAdvancedSettings2 adv3,
            IMsRdpClientNonScriptable5 ns5)
        {
            if (profile.DriveMode == ResourceRedirectMode.All)
            {
                adv3.RedirectDrives = true;
                if (ns5 != null)
                {
                    ns5.RedirectDynamicDrives = profile.RedirectDynamicDrives;
                }
                return;
            }

            adv3.RedirectDrives = false;
            if (ns5 == null) return;

            ns5.RedirectDynamicDrives = profile.RedirectDynamicDrives;
            try
            {
                IMsRdpDriveCollection drives = ns5.DriveCollection;
                if (drives == null) return;

                drives.RescanDrives(profile.RedirectDynamicDrives);
                HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (profile.DriveMode == ResourceRedirectMode.Selected && profile.SelectedDrives != null)
                {
                    foreach (string d in profile.SelectedDrives)
                    {
                        string letter = NormalizeDriveLetter(d);
                        if (!string.IsNullOrEmpty(letter))
                        {
                            wanted.Add(letter);
                        }
                    }
                }

                uint count = drives.DriveCount;
                for (uint i = 0; i < count; i++)
                {
                    IMsRdpDrive drive = drives.DriveByIndex[i];
                    if (drive == null) continue;
                    string letter = NormalizeDriveLetter(drive.Name);
                    drive.RedirectionState = (profile.DriveMode == ResourceRedirectMode.Selected) && wanted.Contains(letter);
                }
            }
            catch
            {
            }
        }

        private static void ApplyDeviceRedirection(
            VmProfile profile,
            IMsRdpClientAdvancedSettings5 adv6,
            IMsRdpClientNonScriptable5 ns5)
        {
            if (profile.DeviceMode == ResourceRedirectMode.All)
            {
                adv6.RedirectDevices = true;
                if (ns5 != null)
                {
                    ns5.RedirectDynamicDevices = profile.RedirectDynamicDevices;
                }
                return;
            }

            adv6.RedirectDevices = false;
            if (ns5 == null) return;

            ns5.RedirectDynamicDevices = profile.RedirectDynamicDevices;
            try
            {
                IMsRdpDeviceCollection devices = ns5.DeviceCollection;
                if (devices == null) return;

                devices.RescanDevices(profile.RedirectDynamicDevices);
                HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (profile.DeviceMode == ResourceRedirectMode.Selected && profile.SelectedDeviceIds != null)
                {
                    foreach (string id in profile.SelectedDeviceIds)
                    {
                        if (!string.IsNullOrEmpty(id))
                        {
                            wanted.Add(id);
                        }
                    }
                }

                uint count = devices.DeviceCount;
                for (uint i = 0; i < count; i++)
                {
                    IMsRdpDevice dev = devices.DeviceByIndex[i];
                    if (dev == null) continue;
                    dev.RedirectionState = (profile.DeviceMode == ResourceRedirectMode.Selected) && wanted.Contains(dev.DeviceInstanceId);
                }
            }
            catch
            {
            }
        }

        private static void ApplyCameraRedirection(VmProfile profile, IMsRdpClientNonScriptable7 ns7)
        {
            if (ns7 == null) return;
            try
            {
                IMsRdpCameraRedirConfigCollection cams = ns7.CameraRedirConfigCollection;
                if (cams == null) return;

                cams.Rescan();
                if (profile.CameraMode == ResourceRedirectMode.All)
                {
                    cams.RedirectByDefault = true;
                }
                else
                {
                    cams.RedirectByDefault = false;
                }

                HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (profile.CameraMode == ResourceRedirectMode.Selected && profile.SelectedCameraIds != null)
                {
                    foreach (string id in profile.SelectedCameraIds)
                    {
                        if (!string.IsNullOrEmpty(id)) wanted.Add(id);
                    }
                }

                uint count = cams.Count;
                for (uint i = 0; i < count; i++)
                {
                    IMsRdpCameraRedirConfig cam = cams.ByIndex[i];
                    if (cam == null) continue;
                    if (profile.CameraMode == ResourceRedirectMode.All)
                    {
                        cam.Redirected = true;
                    }
                    else if (profile.CameraMode == ResourceRedirectMode.Selected)
                    {
                        cam.Redirected = wanted.Contains(cam.InstanceId) || wanted.Contains(cam.SymbolicLink);
                    }
                    else
                    {
                        cam.Redirected = false;
                    }
                }
            }
            catch
            {
            }
        }

        public void SetSmartSizing(bool enabled)
        {
            IMsRdpClient8 client = Client;
            if (client != null && client.AdvancedSettings7 != null)
            {
                client.AdvancedSettings7.SmartSizing = enabled;
            }
        }

        public void ToggleFullScreen(bool fullScreen)
        {
            IMsRdpClient8 client = Client;
            if (client != null)
            {
                client.FullScreen = fullScreen;
            }
        }

        /// <summary>
        /// Находит внутреннее окно ввода mstscax (IHWindowClass) для пересылки прокрутки в фоне.
        /// </summary>
        public IntPtr FindInputHandlerHwnd()
        {
            if (!IsHandleCreated) return IntPtr.Zero;
            IntPtr found = IntPtr.Zero;
            try
            {
                EnumChildWindows(Handle, delegate(IntPtr child, IntPtr lp)
                {
                    StringBuilder sb = new StringBuilder(64);
                    if (GetClassName(child, sb, sb.Capacity) > 0 &&
                        string.Equals(sb.ToString(), "IHWindowClass", StringComparison.OrdinalIgnoreCase))
                    {
                        found = child;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }
            return found;
        }

        /// <summary>
        /// Пересылает сообщение колеса мыши во внутреннее окно mstscax при прокрутке неактивного окна ВМ.
        /// </summary>
        public bool TryForwardInactiveWheel(IntPtr targetHwnd, int msg, IntPtr wParam, IntPtr lParam)
        {
            if (!IsHandleCreated || !IsSessionConnected) return false;
            if (targetHwnd != Handle && !IsChild(Handle, targetHwnd)) return false;

            IntPtr ihHwnd = FindInputHandlerHwnd();
            if (ihHwnd == IntPtr.Zero || targetHwnd == ihHwnd) return false;

            try
            {
                long raw = lParam.ToInt64();
                POINT pt = new POINT
                {
                    X = (short)(raw & 0xFFFF),
                    Y = (short)((raw >> 16) & 0xFFFF)
                };
                if (ScreenToClient(ihHwnd, ref pt))
                {
                    IntPtr clientLParam = (IntPtr)((pt.Y << 16) | (pt.X & 0xFFFF));
                    PostMessage(ihHwnd, WM_MOUSEMOVE, IntPtr.Zero, clientLParam);
                }
                PostMessage(ihHwnd, msg, wParam, lParam);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Пробрасывает смену раскладки клавиатуры (Win+Пробел / Alt+Shift) во внутреннее окно mstscax.
        /// </summary>
        public void ForwardInputLangChange(IntPtr wParam, IntPtr lParam)
        {
            if (!IsHandleCreated || !IsSessionConnected) return;
            try
            {
                EnumChildWindows(Handle, delegate(IntPtr child, IntPtr lp)
                {
                    PostMessage(child, WM_INPUTLANGCHANGE, wParam, lParam);
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Пробрасывает событие подключения/отключения USB-флешек и дисков в активную RDP-сессию.
        /// </summary>
        public void NotifyDeviceChange(IntPtr wParam, IntPtr lParam)
        {
            if (!IsSessionConnected) return;
            IMsRdpClientNonScriptable5 ns5 = NonScriptable;
            if (ns5 == null) return;
            try
            {
                ns5.NotifyRedirectDeviceChange((ulong)wParam.ToInt64(), lParam.ToInt64());
            }
            catch
            {
            }
        }

        /// <summary>
        /// Отправляет Ctrl+Alt+Del внутрь активной сессии виртуалки.
        /// </summary>
        public void SendCtrlAltDel()
        {
            IMsRdpClientNonScriptable5 ns5 = NonScriptable;
            if (ns5 == null || !IsSessionConnected) return;
            try
            {
                Focus();
                // Скан-коды: Left Ctrl (0x1D), Left Alt (0x38), Delete (0x53)
                bool[] keyUp = new bool[] { false, false, false, true, true, true };
                int[] keyData = new int[] { 0x1D, 0x38, 0x53, 0x53, 0x38, 0x1D };
                ns5.SendKeys(keyData.Length, ref keyUp[0], ref keyData[0]);
            }
            catch
            {
            }
        }

        public void SafeDisconnect()
        {
            try
            {
                IMsRdpClient8 client = Client;
                if (client != null && client.Connected != 0)
                {
                    client.Disconnect();
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Сканирует текущие локальные диски (включая USB-флешки), PnP-устройства и камеры через mstscax.dll.
        /// </summary>
        public static HostResourcesSnapshot ScanHostResources()
        {
            HostResourcesSnapshot snapshot = new HostResourcesSnapshot();
            Dictionary<string, DriveInfo> localDrives = new Dictionary<string, DriveInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (DriveInfo di in DriveInfo.GetDrives())
            {
                string key = NormalizeDriveLetter(di.Name);
                if (!string.IsNullOrEmpty(key))
                {
                    localDrives[key] = di;
                }
            }

            using (Form dummyForm = new Form())
            using (RdpAxHost host = new RdpAxHost())
            {
                dummyForm.ShowInTaskbar = false;
                dummyForm.StartPosition = FormStartPosition.Manual;
                dummyForm.Location = new System.Drawing.Point(-32000, -32000);
                dummyForm.Size = new System.Drawing.Size(100, 100);
                host.Dock = DockStyle.Fill;
                ((System.ComponentModel.ISupportInitialize)host).BeginInit();
                dummyForm.Controls.Add(host);
                ((System.ComponentModel.ISupportInitialize)host).EndInit();
                IntPtr fh = dummyForm.Handle;
                host.EnsureOcxCreated();

                IMsRdpClientNonScriptable5 ns5 = host.NonScriptable;
                if (ns5 != null)
                {
                    try
                    {
                        IMsRdpDriveCollection drives = ns5.DriveCollection;
                        if (drives != null)
                        {
                            drives.RescanDrives(true);
                            uint count = drives.DriveCount;
                            for (uint i = 0; i < count; i++)
                            {
                                IMsRdpDrive d = drives.DriveByIndex[i];
                                if (d == null) continue;
                                string letter = NormalizeDriveLetter(d.Name);
                                if (string.IsNullOrEmpty(letter)) continue;

                                string desc = letter + "\\";
                                bool removable = false;
                                DriveInfo di;
                                if (localDrives.TryGetValue(letter, out di))
                                {
                                    removable = (di.DriveType == DriveType.Removable);
                                    if (di.IsReady)
                                    {
                                        double gb = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                                        string label = string.IsNullOrWhiteSpace(di.VolumeLabel)
                                            ? (removable ? Loc.T("drv.usb_drive") : Loc.T("drv.local_disk"))
                                            : di.VolumeLabel;
                                        desc = Loc.Tf(removable ? "drv.fmt_usb_gb" : "drv.fmt_gb", letter, label, gb);
                                    }
                                    else
                                    {
                                        desc = string.Format("{0}\\  [{1}]", letter, di.DriveType);
                                    }
                                }

                                snapshot.Drives.Add(new HostDriveInfo
                                {
                                    Letter = letter,
                                    DisplayName = desc,
                                    IsRemovable = removable
                                });
                            }
                        }
                    }
                    catch
                    {
                    }

                    try
                    {
                        IMsRdpDeviceCollection devices = ns5.DeviceCollection;
                        if (devices != null)
                        {
                            devices.RescanDevices(true);
                            uint count = devices.DeviceCount;
                            for (uint i = 0; i < count; i++)
                            {
                                IMsRdpDevice dev = devices.DeviceByIndex[i];
                                if (dev == null) continue;
                                string title = !string.IsNullOrWhiteSpace(dev.FriendlyName)
                                    ? dev.FriendlyName
                                    : (!string.IsNullOrWhiteSpace(dev.DeviceDescription) ? dev.DeviceDescription : dev.DeviceInstanceId);
                                snapshot.Devices.Add(new HostDeviceInfo
                                {
                                    InstanceId = dev.DeviceInstanceId,
                                    DisplayName = title
                                });
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                IMsRdpClientNonScriptable7 ns7 = host.GetOcx() as IMsRdpClientNonScriptable7;
                if (ns7 != null)
                {
                    try
                    {
                        IMsRdpCameraRedirConfigCollection cams = ns7.CameraRedirConfigCollection;
                        if (cams != null)
                        {
                            cams.Rescan();
                            uint count = cams.Count;
                            for (uint i = 0; i < count; i++)
                            {
                                IMsRdpCameraRedirConfig cam = cams.ByIndex[i];
                                if (cam == null) continue;
                                snapshot.Cameras.Add(new HostCameraInfo
                                {
                                    InstanceId = cam.InstanceId ?? cam.SymbolicLink,
                                    DisplayName = string.IsNullOrWhiteSpace(cam.FriendlyName) ? cam.SymbolicLink : cam.FriendlyName
                                });
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            if (snapshot.Drives.Count == 0)
            {
                foreach (DriveInfo di in localDrives.Values)
                {
                    if (di.DriveType == DriveType.Fixed || di.DriveType == DriveType.Removable)
                    {
                        string letter = NormalizeDriveLetter(di.Name);
                        snapshot.Drives.Add(new HostDriveInfo
                        {
                            Letter = letter,
                            DisplayName = letter + "\\",
                            IsRemovable = (di.DriveType == DriveType.Removable)
                        });
                    }
                }
            }

            return snapshot;
        }

        public static string NormalizeDriveLetter(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.Trim();
            if (trimmed.Length >= 1 && char.IsLetter(trimmed[0]))
            {
                return char.ToUpperInvariant(trimmed[0]) + ":";
            }
            return "";
        }

        private static void ResolveHostAndPort(string rawHost, int configuredPort, out string host, out int port)
        {
            host = (rawHost ?? "").Trim();
            port = configuredPort > 0 && configuredPort <= 65535 ? configuredPort : 3389;
            if (string.IsNullOrEmpty(host)) return;

            int lastColon = host.LastIndexOf(':');
            if (lastColon > 0 && host.IndexOf(']') < lastColon)
            {
                string portText = host.Substring(lastColon + 1);
                int parsedPort;
                if (int.TryParse(portText, out parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                {
                    host = host.Substring(0, lastColon).Trim();
                    port = parsedPort;
                }
            }
        }

        private void RaiseConnected()
        {
            if (_currentProfile != null)
            {
                SetSmartSizing(_currentProfile.SmartSizing);
            }
            EventHandler h = Connected;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseLoginComplete()
        {
            if (_currentProfile != null)
            {
                SetSmartSizing(_currentProfile.SmartSizing);
            }
            EventHandler h = LoginComplete;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseDisconnected(int reason)
        {
            string desc = "";
            try
            {
                IMsRdpClient8 c = Client;
                if (c != null)
                {
                    desc = c.GetErrorDescription((uint)reason, (uint)c.ExtendedDisconnectReason);
                }
            }
            catch
            {
            }
            EventHandler<RdpDisconnectedEventArgs> h = Disconnected;
            if (h != null) h(this, new RdpDisconnectedEventArgs(reason, desc));
        }

        private void RaiseAutoReconnecting(int attempt, int maxAttempts)
        {
            EventHandler<RdpAutoReconnectEventArgs> h = AutoReconnecting;
            if (h != null) h(this, new RdpAutoReconnectEventArgs(attempt, maxAttempts));
        }

        private void RaiseFatalError(int errorCode)
        {
            EventHandler<RdpFatalErrorEventArgs> h = FatalError;
            if (h != null) h(this, new RdpFatalErrorEventArgs(errorCode));
        }

        private void RaiseRequestLeaveFullScreen()
        {
            EventHandler h = RequestLeaveFullScreen;
            if (h != null) h(this, EventArgs.Empty);
        }

        [ClassInterface(ClassInterfaceType.None)]
        private sealed class RdpEventSink : IMsTscAxEvents
        {
            private readonly RdpAxHost _owner;

            public RdpEventSink(RdpAxHost owner)
            {
                _owner = owner;
            }

            public void OnConnecting() { }

            public void OnConnected()
            {
                _owner.RaiseConnected();
            }

            public void OnLoginComplete()
            {
                _owner.RaiseLoginComplete();
            }

            public void OnDisconnected(int discReason)
            {
                _owner.RaiseDisconnected(discReason);
            }

            public void OnEnterFullScreenMode() { }

            public void OnLeaveFullScreenMode()
            {
                _owner.RaiseRequestLeaveFullScreen();
            }

            public void OnChannelReceivedData(string chanName, string data) { }
            public void OnRequestGoFullScreen() { }

            public void OnRequestLeaveFullScreen()
            {
                _owner.RaiseRequestLeaveFullScreen();
            }

            public void OnFatalError(int errorCode)
            {
                _owner.RaiseFatalError(errorCode);
            }

            public void OnWarning(int warningCode) { }
            public void OnRemoteDesktopSizeChange(int width, int height) { }
            public void OnIdleTimeoutNotification() { }
            public void OnRequestContainerMinimize() { }

            public void OnConfirmClose(out bool pfAllowClose)
            {
                pfAllowClose = true;
            }

            public void OnReceivedTSPublicKey(string publicKey, out bool pfContinueLogon)
            {
                pfContinueLogon = true;
            }

            public void OnAutoReconnecting(int disconnectReason, int attemptCount, out AutoReconnectContinueState pArcContinueStatus)
            {
                _owner.RaiseAutoReconnecting(attemptCount, 20);
                pArcContinueStatus = AutoReconnectContinueState.autoReconnectContinueAutomatic;
            }

            public void OnAuthenticationWarningDisplayed() { }
            public void OnAuthenticationWarningDismissed() { }
            public void OnRemoteProgramResult(string bstrRemoteProgram, RemoteProgramResult lError, bool vbIsExecutable) { }
            public void OnRemoteProgramDisplayed(bool vbDisplayed, uint uDisplayInformation) { }
            public void OnRemoteWindowDisplayed(bool vbDisplayed, ref _RemotableHandle hwnd, RemoteWindowDisplayedAttribute windowAttribute) { }
            public void OnLogonError(int lError) { }
            public void OnFocusReleased(int iDirection) { }
            public void OnUserNameAcquired(string bstrUserName) { }
            public void OnMouseInputModeChanged(bool fMouseModeRelative) { }
            public void OnServiceMessageReceived(string serviceMessage) { }
            public void OnConnectionBarPullDown() { }
            public void OnNetworkStatusChanged(uint qualityLevel, int bandwidth, int rtt) { }
            public void OnDevicesButtonPressed() { }

            public void OnAutoReconnected()
            {
                _owner.RaiseConnected();
            }

            public void OnAutoReconnecting2(int disconnectReason, bool networkAvailable, int attemptCount, int maxAttemptCount)
            {
                _owner.RaiseAutoReconnecting(attemptCount, maxAttemptCount);
            }
        }
    }
}
