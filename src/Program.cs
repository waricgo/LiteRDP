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
using System.Text.RegularExpressions;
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

                        string tmpCorruptBak = Path.Combine(Path.GetTempPath(), "literdp_corrupt_" + Guid.NewGuid().ToString("N") + ".lrdpbak");
                        try
                        {
                            string[] malformedPayloads = new string[]
                            {
                                "{not valid json!!!",
                                "{\"Version\":1,\"Salt\":\"!!!\",\"Iv\":\"AA==\",\"Hmac\":\"AA==\",\"Data\":\"AA==\"}",
                                "{\"Version\":1,\"Salt\":\"AAAA\",\"Iv\":\"AAAA\",\"Hmac\":\"AAAA\",\"Data\":\"AAAA\"}"
                            };
                            foreach (string badContent in malformedPayloads)
                            {
                                File.WriteAllText(tmpCorruptBak, badContent, Encoding.UTF8);
                                bool threwExpected = false;
                                try
                                {
                                    StorageService.ImportEncryptedBackup(tmpCorruptBak, "MasterSecret#2026");
                                }
                                catch (InvalidOperationException exBak)
                                {
                                    if (!string.Equals(exBak.Message, Loc.T("bak.err_decrypt"), StringComparison.Ordinal))
                                    {
                                        throw new InvalidOperationException("Expected bak.err_decrypt message on corrupted backup, got: " + exBak.Message);
                                    }
                                    threwExpected = true;
                                }
                                if (!threwExpected)
                                {
                                    throw new InvalidOperationException("Corrupted encrypted backup did not throw InvalidOperationException.");
                                }
                            }
                        }
                        finally
                        {
                            if (File.Exists(tmpCorruptBak)) File.Delete(tmpCorruptBak);
                        }
                        log.AppendLine("Encrypted Backup (.lrdpbak) AES-256 + HMAC + Malformed Rejection OK");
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
                string[] safeReleaseUrls = new string[]
                {
                    "https://github.com/waricgo/LiteRDP/releases/latest",
                    "https://github.com/waricgo/LiteRDP/releases/tag/v1.3.4"
                };
                foreach (string safeUrl in safeReleaseUrls)
                {
                    if (!UpdateService.IsSafeReleaseUrl(safeUrl))
                    {
                        throw new InvalidOperationException("UpdateService.IsSafeReleaseUrl rejected valid URL: " + safeUrl);
                    }
                }
                string[] unsafeReleaseUrls = new string[]
                {
                    "http://github.com/waricgo/LiteRDP/releases",
                    "https://evil.example/releases",
                    "https://user@github.com:8443/waricgo/LiteRDP/releases",
                    "https://github.com/other/repo/releases",
                    null,
                    ""
                };
                foreach (string unsafeUrl in unsafeReleaseUrls)
                {
                    if (UpdateService.IsSafeReleaseUrl(unsafeUrl))
                    {
                        throw new InvalidOperationException("UpdateService.IsSafeReleaseUrl accepted unsafe URL: " + (unsafeUrl ?? "<null>"));
                    }
                }
                log.AppendLine("ThemeService + UpdateService.CompareVersions + IsSafeReleaseUrl OK");

                // 5b2. Проверка DarkBorderHelper, ThemedComboBox и ThemedCheckedListBox.
                ThemeService.SetTheme("Dark");
                using (Form ctrlHost = new Form())
                {
                    ctrlHost.ShowInTaskbar = false;
                    ctrlHost.StartPosition = FormStartPosition.Manual;
                    ctrlHost.Location = new Point(-32000, -32000);
                    ctrlHost.Size = new Size(320, 240);

                    TextBox taggedTb = new TextBox();
                    taggedTb.Tag = "theme:muted";
                    taggedTb.BorderStyle = BorderStyle.FixedSingle;
                    ctrlHost.Controls.Add(taggedTb);

                    ThemedComboBox tcb = new ThemedComboBox();
                    tcb.Location = new Point(10, 40);
                    tcb.Size = new Size(160, 25);
                    ctrlHost.Controls.Add(tcb);

                    ThemedCheckedListBox tclb = new ThemedCheckedListBox();
                    tclb.Location = new Point(10, 80);
                    tclb.Size = new Size(200, 80);
                    tclb.Items.Add("Item 1", true);
                    tclb.Enabled = false;
                    ctrlHost.Controls.Add(tclb);

                    IntPtr hostHandle = ctrlHost.Handle;
                    DarkBorderHelper.Attach(taggedTb);
                    DarkBorderHelper.Attach(taggedTb);
                    DarkBorderHelper.Attach(taggedTb);
                    if (!string.Equals(taggedTb.Tag as string, "theme:muted", StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("DarkBorderHelper.Attach overwrote Tag='theme:muted'.");
                    }

                    if (tcb.ItemHeight < tcb.Font.Height + 3)
                    {
                        throw new InvalidOperationException("ThemedComboBox.ItemHeight too small: " + tcb.ItemHeight + " vs Font.Height=" + tcb.Font.Height);
                    }
                    tcb.Font = new Font("Segoe UI", 12f);
                    if (tcb.ItemHeight < tcb.Font.Height + 3)
                    {
                        throw new InvalidOperationException("ThemedComboBox.ItemHeight did not scale with Font: " + tcb.ItemHeight + " vs Font.Height=" + tcb.Font.Height);
                    }

                    tclb.RefreshTheme();
                    if (tclb.BackColor.ToArgb() != ThemeService.Palette.DisabledBg.ToArgb())
                    {
                        throw new InvalidOperationException("ThemedCheckedListBox disabled dark BackColor mismatch: " + tclb.BackColor + " vs " + ThemeService.Palette.DisabledBg);
                    }
                    if (tclb.ItemHeight < 18)
                    {
                        throw new InvalidOperationException("ThemedCheckedListBox.ItemHeight expected >= 18, got " + tclb.ItemHeight);
                    }
                    log.AppendLine(string.Format("ThemedControls OK: TagPreserved=True, ComboItemH={0}, CheckedListItemH={1}",
                        tcb.ItemHeight, tclb.ItemHeight));
                }

                // 5b3. Проверка LiteRdpAppContext.ExitAll() при скрытом MainForm + открытом SessionForm.
                string tmpExitJson = Path.Combine(Path.GetTempPath(), "literdp_exit_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    LiteRdpAppContext exitCtx = new LiteRdpAppContext(new StorageService(tmpExitJson), false);
                    MainForm exitMgr = exitCtx.ShowMainForm();
                    exitMgr.SuppressAutoPing = true;
                    exitMgr.Opacity = 0;
                    exitMgr.ShowInTaskbar = false;

                    VmProfile exitVm = new VmProfile { Name = "ExitTestVM", Host = "127.0.0.1", WindowWidth = 640, WindowHeight = 400 };
                    SessionForm exitWin = exitCtx.OpenOrFocusSession(exitVm, null, false);
                    exitWin.Opacity = 0;
                    exitWin.ShowInTaskbar = false;
                    Application.DoEvents();

                    exitMgr.Close();
                    Application.DoEvents();
                    if (exitMgr.Visible || exitCtx.OpenSessionCount != 1)
                    {
                        throw new InvalidOperationException("Expected hidden MainForm and 1 open SessionForm before ExitAll().");
                    }

                    exitCtx.ExitAll();
                    Application.DoEvents();
                    if (exitCtx.OpenSessionCount != 0 || !exitWin.IsDisposed || !exitMgr.IsDisposed)
                    {
                        throw new InvalidOperationException("LiteRdpAppContext.ExitAll() did not close all forms cleanly.");
                    }
                    exitCtx.ExitAll();
                    exitCtx.Dispose();
                    log.AppendLine("LiteRdpAppContext.ExitAll() Single-Exit OK");
                }
                finally
                {
                    if (File.Exists(tmpExitJson)) File.Delete(tmpExitJson);
                }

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

                // 6b. Проверка паритета фильтров (|) и плейсхолдеров ({0}, {1}, {2:N0}) во всех 20 языках.
                VerifyLocalizationFiltersAndPlaceholders();
                log.AppendLine("Localization Filter & Placeholder Parity (20 languages) OK");

                // 7. Проверка раскладки ProfileEditorForm (zero-scroll Devices tab, без перекрытий) и BackupPasswordDialog.
                VerifyDialogLayouts();
                log.AppendLine("Dialog Layout Audit (20 languages: ProfileEditorForm + BackupPasswordDialog) OK");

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

                        // Light-mode Russian audit screenshots for ProfileEditorForm and BackupPasswordDialog
                        Loc.SetLanguage("ru");
                        ThemeService.SetTheme("Light");
                        using (ProfileEditorForm edRu = new ProfileEditorForm(vm1))
                        {
                            edRu.StartPosition = FormStartPosition.Manual;
                            edRu.Location = new Point(80, 40);
                            edRu.SelectTab(0);
                            edRu.Show();
                            edRu.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(200);
                            Application.DoEvents();
                            SaveWindowPng(edRu, Path.Combine(auditDir, "settings-conn-light-ru.png"));

                            edRu.SelectTab(2);
                            edRu.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(edRu, Path.Combine(auditDir, "settings-dev-light-ru.png"));
                            edRu.Close();
                        }

                        using (BackupPasswordDialog bakRu = new BackupPasswordDialog(true))
                        {
                            bakRu.StartPosition = FormStartPosition.Manual;
                            bakRu.Location = new Point(100, 100);
                            bakRu.Show();
                            bakRu.Refresh();
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            SaveWindowPng(bakRu, Path.Combine(auditDir, "backup-light-ru.png"));
                            bakRu.Close();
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

        private static void VerifyLocalizationFiltersAndPlaceholders()
        {
            List<string> enKeys = LoadEnglishKeysFromResource();
            if (enKeys.Count == 0)
            {
                throw new InvalidOperationException("Failed to read [en] keys from embedded strings.txt.");
            }

            string prevLang = Loc.CurrentCode;
            try
            {
                string[] filterKeys = new string[] { "dlg.lrdp_filter", "dlg.import_filter", "ed.vmx_filter", "dlg.png_filter" };
                Loc.SetLanguage("en");

                Dictionary<string, string[]> enFilterParts = new Dictionary<string, string[]>(StringComparer.Ordinal);
                foreach (string fk in filterKeys)
                {
                    string enVal = Loc.T(fk);
                    if (enVal.IndexOf("\\|", StringComparison.Ordinal) >= 0)
                    {
                        throw new InvalidOperationException("Filter key contains escaped pipe in [en]: " + fk);
                    }
                    string[] parts = enVal.Split('|');
                    if (parts.Length < 2 || (parts.Length % 2) != 0)
                    {
                        throw new InvalidOperationException("Filter key has invalid segment count in [en]: " + fk);
                    }
                    enFilterParts[fk] = parts;
                }

                Dictionary<string, List<string>> enPlaceholders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (string key in enKeys)
                {
                    enPlaceholders[key] = ExtractFormatTokens(Loc.T(key));
                }

                object[] dummyArgs = new object[] { "A", "B", 123, 456, "E", "F", "G", "H" };
                IList<LanguageItem> langs = Loc.GetSupportedLanguages();
                foreach (LanguageItem lang in langs)
                {
                    Loc.SetLanguage(lang.Code);

                    foreach (string fk in filterKeys)
                    {
                        string val = Loc.T(fk);
                        if (val.IndexOf("\\|", StringComparison.Ordinal) >= 0)
                        {
                            throw new InvalidOperationException(string.Format("Escaped pipe '\\|' in {0}:{1}", lang.Code, fk));
                        }
                        string[] parts = val.Split('|');
                        string[] expectedParts = enFilterParts[fk];
                        if (parts.Length != expectedParts.Length || (parts.Length % 2) != 0)
                        {
                            throw new InvalidOperationException(string.Format("Filter segment count mismatch in {0}:{1} (expected {2}, got {3})",
                                lang.Code, fk, expectedParts.Length, parts.Length));
                        }
                        for (int i = 0; i < parts.Length; i++)
                        {
                            if ((i % 2) == 0)
                            {
                                if (string.IsNullOrWhiteSpace(parts[i]))
                                {
                                    throw new InvalidOperationException(string.Format("Empty filter description in {0}:{1} segment {2}", lang.Code, fk, i));
                                }
                            }
                            else
                            {
                                if (!string.Equals(parts[i], expectedParts[i], StringComparison.Ordinal))
                                {
                                    throw new InvalidOperationException(string.Format("Filter pattern mismatch in {0}:{1} (expected '{2}', got '{3}')",
                                        lang.Code, fk, expectedParts[i], parts[i]));
                                }
                            }
                        }
                        using (OpenFileDialog testDlg = new OpenFileDialog())
                        {
                            testDlg.Filter = val;
                        }
                    }

                    foreach (string key in enKeys)
                    {
                        string val = Loc.T(key);
                        List<string> expectedTokens = enPlaceholders[key];
                        List<string> actualTokens = ExtractFormatTokens(val);
                        if (actualTokens.Count != expectedTokens.Count)
                        {
                            throw new InvalidOperationException(string.Format("Placeholder count mismatch in {0}:{1} (expected [{2}], got [{3}])",
                                lang.Code, key, string.Join(", ", expectedTokens.ToArray()), string.Join(", ", actualTokens.ToArray())));
                        }
                        for (int i = 0; i < expectedTokens.Count; i++)
                        {
                            if (!string.Equals(actualTokens[i], expectedTokens[i], StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException(string.Format("Placeholder mismatch in {0}:{1} (expected '{2}', got '{3}')",
                                    lang.Code, key, expectedTokens[i], actualTokens[i]));
                            }
                        }
                        if (expectedTokens.Count > 0)
                        {
                            string formatted = string.Format(val, dummyArgs);
                            if (string.IsNullOrEmpty(formatted))
                            {
                                throw new InvalidOperationException("Formatted string unexpectedly empty for " + lang.Code + ":" + key);
                            }
                        }
                    }
                }
            }
            finally
            {
                Loc.SetLanguage(prevLang);
            }
        }

        private static List<string> LoadEnglishKeysFromResource()
        {
            List<string> keys = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("strings.txt"))
            {
                if (stream == null) return keys;
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    bool inEn = false;
                    string raw;
                    while ((raw = reader.ReadLine()) != null)
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                        if (line.Length > 2 && line[0] == '[' && line[line.Length - 1] == ']')
                        {
                            string section = line.Substring(1, line.Length - 2).Trim();
                            inEn = string.Equals(section, "en", StringComparison.OrdinalIgnoreCase);
                            continue;
                        }
                        if (!inEn) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        if (seen.Add(key))
                        {
                            keys.Add(key);
                        }
                    }
                }
            }
            return keys;
        }

        private static List<string> ExtractFormatTokens(string value)
        {
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(value)) return tokens;
            MatchCollection matches = Regex.Matches(value, @"\{[0-9]+(?:[,:][^}]*)?\}");
            foreach (Match m in matches)
            {
                tokens.Add(m.Value);
            }
            tokens.Sort(StringComparer.Ordinal);
            return tokens;
        }

        private static void VerifyDialogLayouts()
        {
            string prevLang = Loc.CurrentCode;
            string prevTheme = ThemeService.CurrentMode;
            try
            {
                ThemeService.SetTheme("Dark");

                IList<LanguageItem> allLangs = Loc.GetSupportedLanguages();
                VmProfile sampleProf = new VmProfile
                {
                    Name = "AuditVM",
                    Host = "192.168.10.21",
                    Username = "dev",
                    Hypervisor = HypervisorType.HyperV,
                    HyperVAutoStart = true,
                    HyperVAutoDetectIp = true,
                    HyperVVmName = "AuditVM",
                    DriveMode = ResourceRedirectMode.Selected,
                    SelectedDrives = new List<string> { "C:" }
                };

                foreach (LanguageItem langItem in allLangs)
                {
                    string lang = langItem.Code;
                    Loc.SetLanguage(lang);
                    using (ProfileEditorForm ed = new ProfileEditorForm(sampleProf))
                    {
                        ed.ShowInTaskbar = false;
                        ed.Opacity = 0;
                        ed.StartPosition = FormStartPosition.Manual;
                        ed.Location = new Point(40, 40);
                        ed.Show();
                        Application.DoEvents();

                        TabControl tabs = null;
                        foreach (Control c in ed.Controls)
                        {
                            TabControl tc = c as TabControl;
                            if (tc != null)
                            {
                                tabs = tc;
                                break;
                            }
                        }
                        if (tabs == null || tabs.TabPages.Count != 3)
                        {
                            throw new InvalidOperationException("ProfileEditorForm missing expected 3-tab TabControl.");
                        }

                        for (int tabIdx = 0; tabIdx < tabs.TabPages.Count; tabIdx++)
                        {
                            ed.SelectTab(tabIdx);
                            Application.DoEvents();
                            TabPage page = tabs.TabPages[tabIdx];
                            AssertNoSiblingOverlap(page, "ProfileEditorForm[" + lang + "].Tab" + tabIdx);
                        }

                        ed.SelectTab(2);
                        Application.DoEvents();
                        TabPage tabDevices = tabs.TabPages[2];
                        if (!tabDevices.AutoScroll)
                        {
                            throw new InvalidOperationException("ProfileEditorForm tabDevices.AutoScroll must remain true.");
                        }
                        if (ed.ClientSize.Height >= 660)
                        {
                            if (tabDevices.DisplayRectangle.Height > tabDevices.ClientSize.Height)
                            {
                                throw new InvalidOperationException(string.Format(
                                    "ProfileEditorForm[{0}] tabDevices DisplayRectangle.Height ({1}) exceeds ClientSize.Height ({2}).",
                                    lang, tabDevices.DisplayRectangle.Height, tabDevices.ClientSize.Height));
                            }
                            if (tabDevices.VerticalScroll.Visible)
                            {
                                throw new InvalidOperationException("ProfileEditorForm[" + lang + "] tabDevices VerticalScroll is unexpectedly visible.");
                            }
                        }

                        ed.Close();
                    }
                }

                bool[] exportModes = new bool[] { true, false };
                foreach (LanguageItem langItem in allLangs)
                {
                    string lang = langItem.Code;
                    Loc.SetLanguage(lang);
                    foreach (bool isExport in exportModes)
                    {
                        using (BackupPasswordDialog bak = new BackupPasswordDialog(isExport))
                        {
                            if (bak.AutoScaleMode != AutoScaleMode.Font)
                            {
                                throw new InvalidOperationException("BackupPasswordDialog[" + lang + "] must use AutoScaleMode.Font.");
                            }
                            bak.ShowInTaskbar = false;
                            bak.Opacity = 0;
                            bak.StartPosition = FormStartPosition.Manual;
                            bak.Location = new Point(40, 40);
                            bak.Show();
                            Application.DoEvents();

                            AssertNoSiblingOverlap(bak, string.Format("BackupPasswordDialog[{0},export={1}]", lang, isExport));
                            bak.Close();
                        }
                    }
                }
            }
            finally
            {
                Loc.SetLanguage(prevLang);
                ThemeService.SetTheme(prevTheme);
            }
        }

        private static void AssertNoSiblingOverlap(Control container, string context)
        {
            List<Control> visible = new List<Control>();
            foreach (Control c in container.Controls)
            {
                if (c.Visible)
                {
                    visible.Add(c);
                }
            }

            for (int i = 0; i < visible.Count; i++)
            {
                Control a = visible[i];
                Rectangle ra = a.Bounds;
                for (int j = i + 1; j < visible.Count; j++)
                {
                    Control b = visible[j];
                    Rectangle rb = b.Bounds;
                    if (ra.IntersectsWith(rb))
                    {
                        throw new InvalidOperationException(string.Format(
                            "Overlapping sibling controls in {0}: {1}('{2}', {3}) vs {4}('{5}', {6})",
                            context, a.GetType().Name, a.Text, ra, b.GetType().Name, b.Text, rb));
                    }
                }
            }

            foreach (Control c in visible)
            {
                if (c is GroupBox || c is Panel)
                {
                    AssertNoSiblingOverlap(c, context + "." + c.GetType().Name);
                }
            }
        }

        private static IntPtr MakeLParam(int x, int y)
        {
            return (IntPtr)((y << 16) | (x & 0xFFFF));
        }
    }
}
