using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using LiteRDP.Controls;
using LiteRDP.Forms;
using LiteRDP.Models;
using LiteRDP.Services;
using MSTSCLib;

namespace LiteRDP
{
    internal static class Program
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int HTBOTTOMRIGHT = 17;
        private const int HTBORDER = 18;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        private static Assembly OnResolveAssembly(object sender, ResolveEventArgs args)
        {
            string requestedName = new AssemblyName(args.Name).Name;
            if (!string.Equals(requestedName, "MSTSCLib", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MSTSCLib.dll"))
            {
                if (stream == null) return null;
                byte[] buffer = new byte[stream.Length];
                int read = 0;
                while (read < buffer.Length)
                {
                    int n = stream.Read(buffer, read, buffer.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                return Assembly.Load(buffer);
            }
        }

        private static void EnableHighDpi()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    return;
                }
            }
            catch
            {
            }
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        private static Icon _cachedAppIcon;

        public static Icon GetAppIcon()
        {
            if (_cachedAppIcon != null) return _cachedAppIcon;
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                {
                    if (s != null)
                    {
                        _cachedAppIcon = new Icon(s);
                        return _cachedAppIcon;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += OnResolveAssembly;
            EnableHighDpi();
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    string outPath = args.Length > 1
                        ? args[1]
                        : Path.Combine(Path.GetTempPath(), "literdp_selftest.txt");
                    return RunSelfTest(outPath);
                }

                if (string.Equals(args[0], "--capture-screenshots", StringComparison.OrdinalIgnoreCase) && args.Length > 1)
                {
                    string auditDir = args.Length > 2 ? args[2] : null;
                    return CaptureDemoScreenshots(args[1], auditDir);
                }

                if (string.Equals(args[0], "--connect", StringComparison.OrdinalIgnoreCase) && args.Length > 1)
                {
                    Application.Run(LiteRdpAppContext.CreateForProfileId(args[1]));
                    return 0;
                }

                if (File.Exists(args[0]))
                {
                    FileAssociationService.EnsureLrdpAssociationRegistered();
                    Application.Run(LiteRdpAppContext.CreateForFile(args[0]));
                    return 0;
                }
            }

            FileAssociationService.EnsureLrdpAssociationRegistered();
            Application.Run(LiteRdpAppContext.CreateForManager());
            return 0;
        }

        private static int RunSelfTest(string reportPath)
        {
            StringBuilder log = new StringBuilder();
            bool passed = true;

            try
            {
                log.AppendLine("=== LiteRDP SelfTest ===");
                log.AppendLine("64-bit Process: " + Environment.Is64BitProcess);
                if (!Environment.Is64BitProcess)
                {
                    throw new InvalidOperationException("Process is not x64.");
                }

                // 1. Проверка нативного ActiveX mstscax.dll и всех требуемых COM-интерфейсов.
                string clsid = RdpAxHost.ResolveBestClsid();
                log.AppendLine("Resolved CLSID: " + clsid);
                using (Form hostForm = new Form())
                using (RdpAxHost rdp = new RdpAxHost())
                {
                    hostForm.ShowInTaskbar = false;
                    hostForm.StartPosition = FormStartPosition.Manual;
                    hostForm.Location = new Point(-32000, -32000);
                    hostForm.Size = new Size(320, 200);
                    rdp.Dock = DockStyle.Fill;
                    ((System.ComponentModel.ISupportInitialize)rdp).BeginInit();
                    hostForm.Controls.Add(rdp);
                    ((System.ComponentModel.ISupportInitialize)rdp).EndInit();
                    IntPtr fh = hostForm.Handle;
                    rdp.EnsureOcxCreated();

                    IMsRdpClient8 c8 = rdp.Client;
                    IMsRdpClient9 c9 = rdp.GetOcx() as IMsRdpClient9;
                    IMsRdpClientNonScriptable5 ns5 = rdp.NonScriptable;
                    if (c8 == null || ns5 == null || c8.AdvancedSettings7 == null || c8.AdvancedSettings8 == null)
                    {
                        throw new InvalidOperationException("Missing required MSTSCLib COM interfaces.");
                    }
                    c8.DesktopWidth = 1920;
                    c8.DesktopHeight = 1080;
                    c8.AdvancedSettings2.allowBackgroundInput = 1;
                    if (c8.AdvancedSettings2.allowBackgroundInput != 1)
                    {
                        throw new InvalidOperationException("Failed to enable allowBackgroundInput on COM object.");
                    }
                    c8.AdvancedSettings7.SmartSizing = true;
                    c8.AdvancedSettings6.RedirectClipboard = true;
                    c8.AdvancedSettings6.AudioRedirectionMode = 0;
                    c8.AdvancedSettings8.AudioCaptureRedirectionMode = true;
                    string defaultConnStatus = c8.ConnectedStatusText;
                    c8.ConnectedStatusText = "";
                    if (!string.IsNullOrEmpty(c8.ConnectedStatusText))
                    {
                        throw new InvalidOperationException("Failed to clear ConnectedStatusText.");
                    }
                    rdp.SuppressBuiltInStatusOverlay();
                    log.AppendLine(string.Format("COM OK: IMsRdpClient9={0}, Desktop={1}x{2}, SmartSizing={3}, BgInput={4}, ClearedStatus='{5}'",
                        c9 != null, c8.DesktopWidth, c8.DesktopHeight, c8.AdvancedSettings7.SmartSizing, c8.AdvancedSettings2.allowBackgroundInput, defaultConnStatus ?? ""));
                }

                // 2. Проверка сканера локальных дисков и устройств.
                HostResourcesSnapshot snap = RdpAxHost.ScanHostResources();
                log.AppendLine(string.Format("Host Scan OK: Drives={0}, Devices={1}, Cameras={2}",
                    snap.Drives.Count, snap.Devices.Count, snap.Cameras.Count));
                if (snap.Drives.Count < 1)
                {
                    throw new InvalidOperationException("No host drives enumerated.");
                }

                // 3. Проверка DPAPI шифрования и JSON-хранилища.
                string tmpJson = Path.Combine(Path.GetTempPath(), "literdp_test_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    StorageService testStorage = new StorageService(tmpJson);
                    AppConfig cfg = new AppConfig();
                    cfg.Language = "ja";
                    cfg.Theme = "Dark";
                    cfg.ShowGroups = true;
                    VmProfile prof = new VmProfile
                    {
                        Name = "Test-VM",
                        Host = "192.168.10.50",
                        Username = "admin",
                        EncryptedPassword = StorageService.EncryptPassword("P@ssw0rd_Тест!"),
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        UseMultimon = true,
                        WindowWidth = 960,
                        WindowHeight = 540,
                        LockWindowSize = true,
                        Borderless = true,
                        WindowOpacity = 85,
                        RedirectClipboard = true,
                        RedirectMicrophone = true,
                        DriveMode = ResourceRedirectMode.Selected,
                        SelectedDrives = new List<string> { "C:", "D:" },
                        RedirectDynamicDrives = true,
                        Hypervisor = HypervisorType.VirtualBox,
                        HyperVAutoStart = true,
                        HyperVAutoDetectIp = true,
                        HyperVVmName = "Win11-Work"
                    };
                    cfg.Profiles.Add(prof);
                    testStorage.Save(cfg);

                    AppConfig reloaded = testStorage.Load();
                    if (reloaded.Profiles.Count != 1) throw new InvalidOperationException("Profile reload count mismatch.");
                    if (reloaded.Language != "ja") throw new InvalidOperationException("AppConfig.Language round-trip mismatch: " + reloaded.Language);
                    if (reloaded.Theme != "Dark" || !reloaded.ShowGroups) throw new InvalidOperationException("AppConfig.Theme/ShowGroups round-trip mismatch.");
                    VmProfile rProf = reloaded.Profiles[0];
                    string decrypted = StorageService.DecryptPassword(rProf.EncryptedPassword);
                    if (decrypted != "P@ssw0rd_Тест!") throw new InvalidOperationException("DPAPI round-trip mismatch.");
                    if (rProf.RemoteWidth != 1920 || rProf.RemoteHeight != 1080 || !rProf.SmartSizing || !rProf.LockWindowSize
                        || !rProf.UseMultimon || !rProf.Borderless || rProf.WindowOpacity != 85)
                    {
                        throw new InvalidOperationException("Profile display/lock/borderless/multimon flags mismatch.");
                    }
                    log.AppendLine("DPAPI + JSON Round-Trip OK");

                    // 3b. Проверка зашифрованного бэкапа (.lrdpbak) с мастер-паролем (AES-256 + HMAC-SHA256).
                    string tmpBak = Path.Combine(Path.GetTempPath(), "literdp_bak_" + Guid.NewGuid().ToString("N") + ".lrdpbak");
                    try
                    {
                        StorageService.ExportEncryptedBackup(tmpBak, cfg, "MasterSecret#2026");
                        List<VmProfile> importedBak = StorageService.ImportEncryptedBackup(tmpBak, "MasterSecret#2026");
                        if (importedBak.Count != 1 || StorageService.DecryptPassword(importedBak[0].EncryptedPassword) != "P@ssw0rd_Тест!")
                        {
                            throw new InvalidOperationException("Encrypted backup round-trip password/profile mismatch.");
                        }
                        bool wrongRejected = false;
                        try
                        {
                            StorageService.ImportEncryptedBackup(tmpBak, "WrongPassword");
                        }
                        catch
                        {
                            wrongRejected = true;
                        }
                        if (!wrongRejected)
                        {
                            throw new InvalidOperationException("Encrypted backup accepted wrong master password!");
                        }
                        log.AppendLine("Encrypted Backup (.lrdpbak) AES-256 + HMAC OK");
                    }
                    finally
                    {
                        if (File.Exists(tmpBak)) File.Delete(tmpBak);
                    }

                    string tmpLrdpLocal = Path.Combine(Path.GetTempPath(), "literdp_local_" + Guid.NewGuid().ToString("N") + ".lrdp");
                    string tmpLrdpPort = Path.Combine(Path.GetTempPath(), "literdp_port_" + Guid.NewGuid().ToString("N") + ".lrdp");
                    try
                    {
                        StorageService.SaveLrdpFile(tmpLrdpLocal, prof, false);
                        StorageService.SaveLrdpFile(tmpLrdpPort, prof, true);

                        VmProfile loadedLocal = StorageService.LoadLrdpFile(tmpLrdpLocal);
                        VmProfile loadedPort = StorageService.LoadLrdpFile(tmpLrdpPort);

                        if (StorageService.IsPortablePassword(loadedLocal.EncryptedPassword))
                            throw new InvalidOperationException("Local .lrdp should use DPAPI, not PORTABLE.");
                        if (!StorageService.IsPortablePassword(loadedPort.EncryptedPassword))
                            throw new InvalidOperationException("Portable .lrdp must use PORTABLE prefix.");
                        if (StorageService.DecryptPassword(loadedLocal.EncryptedPassword) != "P@ssw0rd_Тест!"
                            || StorageService.DecryptPassword(loadedPort.EncryptedPassword) != "P@ssw0rd_Тест!")
                            throw new InvalidOperationException(".lrdp password decrypt mismatch.");
                        if (!loadedPort.HyperVAutoStart || !loadedPort.HyperVAutoDetectIp || loadedPort.HyperVVmName != "Win11-Work" || loadedPort.Hypervisor != HypervisorType.VirtualBox)
                            throw new InvalidOperationException(".lrdp Hypervisor fields round-trip mismatch.");

                        log.AppendLine(".lrdp Local DPAPI + Portable AES-256 + Hypervisor Round-Trip OK");
                    }
                    finally
                    {
                        if (File.Exists(tmpLrdpLocal)) File.Delete(tmpLrdpLocal);
                        if (File.Exists(tmpLrdpPort)) File.Delete(tmpLrdpPort);
                    }
                }
                finally
                {
                    if (File.Exists(tmpJson)) File.Delete(tmpJson);
                }

                // 4b. Проверка HyperVService (список ВМ, выбор IPv4, проверка готовности TCP-порта).
                if (!HyperVService.IsVmGuidName("12345678-1234-1234-1234-123456789abc")
                    || HyperVService.IsVmGuidName(Environment.MachineName))
                {
                    throw new InvalidOperationException("IsVmGuidName check failed.");
                }
                bool hvDenied;
                bool hvUnavailable;
                List<string> hvVms = HyperVService.ListVmNames(out hvDenied, out hvUnavailable);
                string pickedIp = HyperVService.PickBestIpv4(new string[] { "fe80::1", "169.254.1.2", "127.0.0.1", "192.168.137.55" });
                if (pickedIp != "192.168.137.55")
                {
                    throw new InvalidOperationException("PickBestIpv4 returned unexpected IP: " + pickedIp);
                }
                TcpListener tcpProbe = new TcpListener(IPAddress.Loopback, 0);
                tcpProbe.Start();
                try
                {
                    int probePort = ((IPEndPoint)tcpProbe.LocalEndpoint).Port;
                    bool tcpOk = HyperVService.WaitForTcpPort("127.0.0.1", probePort, 3, null, null);
                    if (!tcpOk)
                    {
                        throw new InvalidOperationException("WaitForTcpPort failed on open loopback listener.");
                    }
                    ReachabilityResult reach = ReachabilityService.ProbeSingle("127.0.0.1", probePort, 1000);
                    if (!reach.IsOnline || reach.LatencyMs < 1)
                    {
                        throw new InvalidOperationException("ReachabilityService.ProbeSingle failed on open loopback listener.");
                    }
                    log.AppendLine("ReachabilityService OK: Online=True, LatencyMs=" + reach.LatencyMs);
                }
                finally
                {
                    tcpProbe.Stop();
                }
                log.AppendLine(string.Format("HyperVService OK: VMs={0}, AccessDenied={1}, Unavailable={2}, PickBestIpv4={3}, TcpProbe=True",
                    hvVms.Count, hvDenied, hvUnavailable, pickedIp));

                // 4c. Проверка парсеров VirtualBox и VMware в HypervisorService.
                List<string> vboxParsed = HypervisorService.ParseVBoxListOutput("\"Win11\" {1111}\r\n\"Ubuntu Dev\" {2222}");
                if (vboxParsed.Count != 2 || vboxParsed[0] != "Ubuntu Dev" || vboxParsed[1] != "Win11")
                {
                    throw new InvalidOperationException("ParseVBoxListOutput mismatch.");
                }
                List<string> vboxIps = HypervisorService.ParseVBoxGuestIps("Name: /VirtualBox/GuestInfo/Net/0/V4/IP, value: 192.168.56.101, timestamp: 123\r\n");
                if (vboxIps.Count != 1 || vboxIps[0] != "192.168.56.101")
                {
                    throw new InvalidOperationException("ParseVBoxGuestIps mismatch.");
                }
                List<HypervisorVmItem> vmwParsed = HypervisorService.ParseVMwareInventory(
                    "vmlist1.config = \"C:\\VMs\\Win11\\Win11.vmx\"\nvmlist1.DisplayName = \"Win11 Pro\"\n");
                if (vmwParsed.Count != 1 || vmwParsed[0].Name != "Win11 Pro" || vmwParsed[0].Id != @"C:\VMs\Win11\Win11.vmx")
                {
                    throw new InvalidOperationException("ParseVMwareInventory mismatch.");
                }
                bool vbDenied, vbUnavail, vmwDenied, vmwUnavail;
                HypervisorService.ListVms(HypervisorType.VirtualBox, out vbDenied, out vbUnavail);
                HypervisorService.ListVms(HypervisorType.VMware, out vmwDenied, out vmwUnavail);
                log.AppendLine(string.Format("HypervisorService VBox/VMware OK: VBoxUnavail={0}, VMwareUnavail={1}", vbUnavail, vmwUnavail));

                // 5. Проверка независимости окна ВМ при закрытии главного окна (сворачивание в трей).
                string tmpCtxJson = Path.Combine(Path.GetTempPath(), "literdp_ctx_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    LiteRdpAppContext ctx = new LiteRdpAppContext(new StorageService(tmpCtxJson), false);
                    MainForm mgr = ctx.ShowMainForm();
                    mgr.SuppressAutoPing = true;
                    mgr.Opacity = 0;
                    mgr.ShowInTaskbar = false;

                    VmProfile ctxVm = new VmProfile { Name = "IndependentVM", Host = "127.0.0.1", WindowWidth = 640, WindowHeight = 400 };
                    SessionForm vmWin = ctx.OpenOrFocusSession(ctxVm, null, false);
                    vmWin.Opacity = 0;
                    vmWin.ShowInTaskbar = false;
                    Application.DoEvents();

                    mgr.Close(); // Имитируем закрытие главного окна пользователем (CloseReason.UserClosing)
                    Application.DoEvents();

                    if (mgr.Visible)
                        throw new InvalidOperationException("MainForm should hide when a VM session is open.");
                    if (vmWin.IsDisposed || !vmWin.Visible || ctx.OpenSessionCount != 1)
                        throw new InvalidOperationException("VM SessionForm must remain alive after closing MainForm.");

                    vmWin.Close();
                    Application.DoEvents();
                    if (ctx.OpenSessionCount != 0)
                        throw new InvalidOperationException("OpenSessionCount should be 0 after closing VM window.");

                    log.AppendLine("Independent VM Window / Manager Hide-to-Tray OK");
                }
                finally
                {
                    if (File.Exists(tmpCtxJson)) File.Delete(tmpCtxJson);
                }

                // 4. Проверка SessionForm: минимальный размер окна (320x180), хоткеи по умолчанию и блокировка рамки.
                VmProfile winProf = new VmProfile
                {
                    Name = "WindowTest",
                    Host = "127.0.0.1",
                    RemoteWidth = 1920,
                    RemoteHeight = 1080,
                    SmartSizing = true,
                    WindowWidth = 320,
                    WindowHeight = 180,
                    LockWindowSize = true
                };
                if (winProf.KeyboardHookMode != 2 || !winProf.AllowBackgroundScroll)
                {
                    throw new InvalidOperationException("Default KeyboardHookMode must be 2 and AllowBackgroundScroll must be true.");
                }
                using (SessionForm sf = new SessionForm(winProf, null, false))
                {
                    sf.ShowInTaskbar = false;
                    sf.Opacity = 0;
                    sf.Show();
                    sf.Location = new Point(100, 100);
                    Application.DoEvents();

                    if (sf.ClientSize.Width != 320 || sf.ClientSize.Height != 180)
                    {
                        throw new InvalidOperationException("Unexpected ClientSize: " + sf.ClientSize);
                    }
                    if (sf.Text.IndexOf("1920x1080  —  127.0.0.1", StringComparison.Ordinal) < 0)
                    {
                        throw new InvalidOperationException("Expected active IP in SessionForm titlebar, got: " + sf.Text);
                    }
                    if (sf.MaximizeBox)
                    {
                        throw new InvalidOperationException("MaximizeBox should be disabled when locked.");
                    }

                    Rectangle bounds = sf.Bounds;
                    IntPtr cornerPt = MakeLParam(bounds.Right - 2, bounds.Bottom - 2);
                    int hitLocked = SendMessage(sf.Handle, WM_NCHITTEST, IntPtr.Zero, cornerPt).ToInt32();
                    if (hitLocked != HTBORDER)
                    {
                        throw new InvalidOperationException("Expected HTBORDER (18) when locked, got " + hitLocked);
                    }

                    sf.SetWindowSizeLocked(false);
                    int hitUnlocked = SendMessage(sf.Handle, WM_NCHITTEST, IntPtr.Zero, cornerPt).ToInt32();
                    if (hitUnlocked != HTBOTTOMRIGHT)
                    {
                        throw new InvalidOperationException("Expected HTBOTTOMRIGHT (17) when unlocked, got " + hitUnlocked);
                    }

                    // Проверка адаптивной раскладки оверлея на мини-окнах и большом окне.
                    Loc.SetLanguage("ru");
                    Size[] testSizes = new Size[]
                    {
                        new Size(400, 225),
                        new Size(320, 180),
                        new Size(180, 120),
                        new Size(1280, 720)
                    };
                    string multiLineMsg = "Ваш сеанс служб удаленных рабочих столов завершен.\r\n\r\nУдаленный компьютер перезагружается. (3)";
                    foreach (Size sz in testSizes)
                    {
                        sf.ClientSize = sz;
                        Application.DoEvents();
                        string ovErr;

                        sf.ShowOverlayForTest("Сеанс завершён", multiLineMsg, true, false);
                        Application.DoEvents();
                        if (!sf.ValidateOverlayLayoutForTest(out ovErr))
                        {
                            throw new InvalidOperationException("Overlay actions layout failed at " + sz + ": " + ovErr);
                        }

                        sf.ShowOverlayForTest("Подготовка ВМ Hyper-V «vm1»...", "Hyper-V: определение IP-адреса ВМ «vm1» (7 сек)...", false, true);
                        Application.DoEvents();
                        if (!sf.ValidateOverlayLayoutForTest(out ovErr))
                        {
                            throw new InvalidOperationException("Overlay cancel layout failed at " + sz + ": " + ovErr);
                        }
                    }
                    sf.ClientSize = new Size(320, 180);
                    Application.DoEvents();

                    sf.ApplyBorderlessMode(true);
                    if (sf.FormBorderStyle != FormBorderStyle.None)
                    {
                        throw new InvalidOperationException("ApplyBorderlessMode(true) did not set FormBorderStyle.None.");
                    }
                    sf.SetWindowOpacity(85);
                    if (Math.Abs(sf.Opacity - 0.85) > 0.02)
                    {
                        throw new InvalidOperationException("SetWindowOpacity(85) did not apply Opacity.");
                    }

                    log.AppendLine(string.Format("SessionForm Lock/Resize/Borderless/Opacity/Overlay OK: Client={0}x{1}, LockedHit={2}, UnlockedHit={3}",
                        sf.ClientSize.Width, sf.ClientSize.Height, hitLocked, hitUnlocked));
                    sf.Close();
                }

                // 4c. Проверка отклонения битых координат (например LastWindowY = -24) и центрирования окна.
                VmProfile offTopProf = new VmProfile
                {
                    Name = "CenterRecoverTest",
                    Host = "127.0.0.1",
                    WindowWidth = 403,
                    WindowHeight = 211,
                    RememberWindowBounds = true,
                    LastWindowX = 749,
                    LastWindowY = -24
                };
                using (SessionForm sfCenter = new SessionForm(offTopProf, null, false))
                {
                    sfCenter.ShowInTaskbar = false;
                    sfCenter.Opacity = 0;
                    sfCenter.Show();
                    Application.DoEvents();

                    Rectangle wa = Screen.FromControl(sfCenter).WorkingArea;
                    if (sfCenter.Top <= wa.Top || sfCenter.Top < wa.Top + 50)
                    {
                        throw new InvalidOperationException("Expected SessionForm to ignore negative LastWindowY=-24 and center cleanly; got Bounds=" + sfCenter.Bounds + ", WorkingArea=" + wa);
                    }
                    int expectedCenterY = wa.Top + Math.Max(0, (wa.Height - sfCenter.Height) / 2);
                    if (Math.Abs(sfCenter.Top - expectedCenterY) > 4)
                    {
                        throw new InvalidOperationException("Expected SessionForm centered Y near " + expectedCenterY + ", got " + sfCenter.Top);
                    }
                    sfCenter.Close();
                    Application.DoEvents();
                    if (!offTopProf.LastWindowY.HasValue || offTopProf.LastWindowY.Value < wa.Top)
                    {
                        throw new InvalidOperationException("Saved LastWindowY must be clamped inside WorkingArea.");
                    }
                    log.AppendLine(string.Format("SessionForm Offscreen Bounds Recovery OK: Centered={0},{1}", offTopProf.LastWindowX, offTopProf.LastWindowY));
                }

                // 5b. Проверка ThemeService и UpdateService.CompareVersions.
                ThemeService.SetTheme("Dark");
                if (!ThemeService.IsDark) throw new InvalidOperationException("ThemeService Dark mode failed.");
                ThemeService.SetTheme("Light");
                if (ThemeService.IsDark) throw new InvalidOperationException("ThemeService Light mode failed.");
                ThemeService.SetTheme("System");
                if (UpdateService.CompareVersions("1.2.0", "v1.2.1") <= 0
                    || UpdateService.CompareVersions("1.2.0", "v1.2.0") != 0
                    || UpdateService.CompareVersions("1.2.0", "v1.1.9") >= 0)
                {
                    throw new InvalidOperationException("UpdateService.CompareVersions mismatch.");
                }
                log.AppendLine("ThemeService + UpdateService.CompareVersions OK");

                // 5c. Проверка ShortcutService (создание .lnk с AppUserModelID).
                string tmpLnk = Path.Combine(Path.GetTempPath(), "literdp_shortcut_" + Guid.NewGuid().ToString("N") + ".lnk");
                try
                {
                    ShortcutService.CreateVmShortcut(tmpLnk, winProf, Assembly.GetExecutingAssembly().Location);
                    FileInfo lfi = new FileInfo(tmpLnk);
                    if (!lfi.Exists || lfi.Length < 100)
                    {
                        throw new InvalidOperationException("ShortcutService did not create a valid .lnk file.");
                    }
                    log.AppendLine("ShortcutService .lnk Creation OK: Bytes=" + lfi.Length);
                }
                finally
                {
                    if (File.Exists(tmpLnk)) File.Delete(tmpLnk);
                }

                // 6. Проверка локализации (20 языков, полнота ключей, живое переключение).
                IList<LanguageItem> supportedLangs = Loc.GetSupportedLanguages();
                if (supportedLangs.Count != 20)
                {
                    throw new InvalidOperationException("Expected 20 supported languages, got " + supportedLangs.Count);
                }
                List<string> missingKeys = Loc.AuditCompleteness();
                if (missingKeys.Count > 0)
                {
                    int previewCount = Math.Min(10, missingKeys.Count);
                    throw new InvalidOperationException("Missing localization keys (" + missingKeys.Count + "): " + string.Join(", ", missingKeys.GetRange(0, previewCount).ToArray()));
                }
                string[] sampleLangs = new string[] { "en", "ru", "de", "ja", "zh-CN", "es" };
                HashSet<string> distinctTitles = new HashSet<string>(StringComparer.Ordinal);
                int langChangeEvents = 0;
                EventHandler onLangChanged = delegate { langChangeEvents++; };
                Loc.LanguageChanged += onLangChanged;
                try
                {
                    foreach (string code in sampleLangs)
                    {
                        Loc.SetLanguage(code);
                        string title = Loc.T("app.title");
                        string connBtn = Loc.T("btn.connect");
                        if (string.IsNullOrWhiteSpace(title) || title == "app.title"
                            || string.IsNullOrWhiteSpace(connBtn) || connBtn == "btn.connect")
                        {
                            throw new InvalidOperationException("Invalid translation for language: " + code);
                        }
                        distinctTitles.Add(title);
                    }
                }
                finally
                {
                    Loc.LanguageChanged -= onLangChanged;
                }
                if (distinctTitles.Count < sampleLangs.Length)
                {
                    throw new InvalidOperationException("Expected distinct app.title across sample languages, got " + distinctTitles.Count);
                }
                if (langChangeEvents < sampleLangs.Length - 1)
                {
                    throw new InvalidOperationException("Loc.LanguageChanged did not fire as expected: " + langChangeEvents);
                }
                log.AppendLine(string.Format("Localization OK: Languages={0}, MissingKeys=0, SampleDistinctTitles={1}",
                    supportedLangs.Count, distinctTitles.Count));

                log.AppendLine("SELFTEST PASS");
            }
            catch (Exception ex)
            {
                passed = false;
                log.AppendLine("SELFTEST FAIL: " + ex);
            }

            try
            {
                File.WriteAllText(reportPath, log.ToString(), Encoding.UTF8);
            }
            catch
            {
            }

            return passed ? 0 : 1;
        }

        private static int CaptureDemoScreenshots(string outDir, string auditDir)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                string tmpJson = Path.Combine(Path.GetTempPath(), "literdp_demo_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    StorageService demoStorage = new StorageService(tmpJson);
                    AppConfig demoCfg = new AppConfig
                    {
                        MainWindowWidth = 1190,
                        MainWindowHeight = 520,
                        Language = "en",
                        Theme = "Dark",
                        ShowGroups = true
                    };

                    VmProfile vm1 = new VmProfile
                    {
                        Name = "Win11-Work",
                        Group = "Work",
                        Host = "192.168.10.21",
                        Username = "dev",
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        WindowWidth = 960,
                        WindowHeight = 540,
                        LockWindowSize = true,
                        RedirectClipboard = true,
                        RedirectMicrophone = true,
                        RedirectDynamicDrives = true,
                        Hypervisor = HypervisorType.HyperV,
                        HyperVAutoStart = true,
                        HyperVAutoDetectIp = true,
                        HyperVVmName = "Win11-Work"
                    };
                    VmProfile vm2 = new VmProfile
                    {
                        Name = "Prod-App-01",
                        Group = "Work",
                        Host = "192.168.10.22",
                        Username = "admin",
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        WindowWidth = 640,
                        WindowHeight = 360,
                        UseMultimon = true,
                        RedirectClipboard = true,
                        AudioMode = 0,
                        RedirectMicrophone = false
                    };
                    VmProfile vm3 = new VmProfile
                    {
                        Name = "Build-Server",
                        Group = "Work",
                        Host = "192.168.10.23",
                        Username = "builder",
                        RemoteWidth = 2560,
                        RemoteHeight = 1440,
                        SmartSizing = true,
                        WindowWidth = 480,
                        WindowHeight = 270,
                        LockWindowSize = true,
                        DriveMode = ResourceRedirectMode.Selected,
                        SelectedDrives = new List<string> { "D:" },
                        RedirectDynamicDrives = true
                    };
                    VmProfile vm4 = new VmProfile
                    {
                        Name = "Lab-Ubuntu",
                        Group = "Lab",
                        Host = "192.168.10.31",
                        Username = "user",
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        WindowWidth = 800,
                        WindowHeight = 450,
                        Hypervisor = HypervisorType.VirtualBox,
                        HyperVAutoStart = true,
                        HyperVVmName = "Lab-Ubuntu"
                    };
                    VmProfile vm5 = new VmProfile
                    {
                        Name = "Test-SQL",
                        Group = "Lab",
                        Host = "192.168.10.32",
                        Username = "sa_admin",
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        WindowWidth = 1280,
                        WindowHeight = 720,
                        Borderless = true
                    };
                    demoCfg.Profiles.AddRange(new VmProfile[] { vm1, vm2, vm3, vm4, vm5 });
                    demoStorage.Save(demoCfg);

                    Dictionary<string, ReachabilityResult> demoReach = new Dictionary<string, ReachabilityResult>();
                    demoReach[vm1.Id] = new ReachabilityResult { IsOnline = true, LatencyMs = 2, Checked = true };
                    demoReach[vm2.Id] = new ReachabilityResult { IsOnline = true, LatencyMs = 4, Checked = true };
                    demoReach[vm3.Id] = new ReachabilityResult { IsOnline = true, LatencyMs = 1, Checked = true };
                    demoReach[vm4.Id] = new ReachabilityResult { IsOnline = true, LatencyMs = 6, Checked = true };
                    demoReach[vm5.Id] = new ReachabilityResult { IsOnline = false, LatencyMs = -1, Checked = true };

                    HashSet<string> demoOpen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    demoOpen.Add(vm1.Id);

                    Loc.SetLanguage("en");
                    ThemeService.SetTheme("Dark");

                    LiteRdpAppContext ctx = new LiteRdpAppContext(demoStorage, false);
                    MainForm mgr = new MainForm(ctx);
                    mgr.SuppressAutoPing = true;
                    mgr.StartPosition = FormStartPosition.Manual;
                    mgr.Location = new Point(40, 40);
                    mgr.ClientSize = new Size(1190, 500);
                    mgr.InjectDemoReachability(demoReach, demoOpen);
                    mgr.Show();
                    mgr.Refresh();
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(250);
                    Application.DoEvents();

                    SaveWindowPng(mgr, Path.Combine(outDir, "main-dark.png"));

                    // Switch to Light + Russian for second screenshot
                    Loc.SetLanguage("ru");
                    ThemeService.SetTheme("Light");
                    mgr.ApplyLocalization();
                    mgr.ApplyTheme();
                    mgr.Refresh();
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(200);
                    Application.DoEvents();

                    SaveWindowPng(mgr, Path.Combine(outDir, "main-light-ru.png"));
                    mgr.Close();
                    mgr.Dispose();

                    // Settings dialog in Dark Mode (English, Display & Window tab)
                    Loc.SetLanguage("en");
                    ThemeService.SetTheme("Dark");
                    using (ProfileEditorForm ed = new ProfileEditorForm(vm1))
                    {
                        ed.StartPosition = FormStartPosition.Manual;
                        ed.Location = new Point(80, 40);
                        ed.SelectTab(1);
                        ed.Show();
                        ed.Refresh();
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(250);
                        Application.DoEvents();

                        SaveWindowPng(ed, Path.Combine(outDir, "settings-dark.png"));

                        if (!string.IsNullOrWhiteSpace(auditDir))
                        {
                            Directory.CreateDirectory(auditDir);
                            ed.SelectTab(0);
                            ed.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(ed, Path.Combine(auditDir, "settings-conn-dark.png"));

                            ed.SelectTab(2);
                            ed.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(ed, Path.Combine(auditDir, "settings-dev-dark.png"));
                        }
                        ed.Close();
                    }

                    if (!string.IsNullOrWhiteSpace(auditDir))
                    {
                        using (BackupPasswordDialog bak = new BackupPasswordDialog(true))
                        {
                            bak.StartPosition = FormStartPosition.Manual;
                            bak.Location = new Point(100, 100);
                            bak.Show();
                            bak.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(bak, Path.Combine(auditDir, "backup-dark.png"));
                            bak.Close();
                        }

                        Loc.SetLanguage("ru");
                        ThemeService.SetTheme("Dark");
                        VmProfile ovProf = new VmProfile
                        {
                            Name = "vm1",
                            Host = "192.168.1.242",
                            RemoteWidth = 1920,
                            RemoteHeight = 1080,
                            WindowWidth = 400,
                            WindowHeight = 225,
                            LockWindowSize = false
                        };
                        using (SessionForm sf = new SessionForm(ovProf, null, false))
                        {
                            sf.StartPosition = FormStartPosition.Manual;
                            sf.Location = new Point(80, 60);
                            sf.Show();
                            Application.DoEvents();

                            sf.ClientSize = new Size(400, 225);
                            sf.ShowOverlayForTest(
                                "Сеанс завершён",
                                "Ваш сеанс служб удаленных рабочих столов завершен.\r\n\r\nУдаленный компьютер перезагружается. (3)",
                                true,
                                false);
                            sf.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(sf, Path.Combine(auditDir, "session-mini-ended.png"));

                            sf.ShowOverlayForTest(
                                "Подготовка ВМ Hyper-V «vm1»...",
                                "Hyper-V: определение IP-адреса ВМ «vm1» (7 сек)...",
                                false,
                                true);
                            sf.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(sf, Path.Combine(auditDir, "session-mini-hvprep.png"));

                            sf.ClientSize = new Size(1100, 620);
                            sf.ShowOverlayForTest(
                                "Сеанс завершён",
                                "Ваш сеанс служб удаленных рабочих столов завершен.\r\n\r\nУдаленный компьютер перезагружается. (3)",
                                true,
                                false);
                            sf.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(sf, Path.Combine(auditDir, "session-large-ended.png"));

                            sf.Close();
                        }
                    }
                }
                finally
                {
                    if (File.Exists(tmpJson)) File.Delete(tmpJson);
                }
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        private static void SaveWindowPng(Form form, string path)
        {
            int w = form.Width;
            int h = form.Height;
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                bool ok = false;
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        ok = PrintWindow(form.Handle, hdc, 2); // PW_RENDERFULLCONTENT
                    }
                    finally
                    {
                        g.ReleaseHdc(hdc);
                    }
                }
                if (!ok)
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        private static IntPtr MakeLParam(int x, int y)
        {
            return (IntPtr)((y << 16) | (x & 0xFFFF));
        }
    }
}
