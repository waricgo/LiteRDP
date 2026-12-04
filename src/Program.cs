using System;
using System.Collections.Generic;
using System.Drawing;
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
                    log.AppendLine(string.Format("COM OK: IMsRdpClient9={0}, Desktop={1}x{2}, SmartSizing={3}, BgInput={4}",
                        c9 != null, c8.DesktopWidth, c8.DesktopHeight, c8.AdvancedSettings7.SmartSizing, c8.AdvancedSettings2.allowBackgroundInput));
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
                    VmProfile prof = new VmProfile
                    {
                        Name = "Test-VM",
                        Host = "192.168.10.50",
                        Username = "admin",
                        EncryptedPassword = StorageService.EncryptPassword("P@ssw0rd_Тест!"),
                        RemoteWidth = 1920,
                        RemoteHeight = 1080,
                        SmartSizing = true,
                        WindowWidth = 960,
                        WindowHeight = 540,
                        LockWindowSize = true,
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
                    VmProfile rProf = reloaded.Profiles[0];
                    string decrypted = StorageService.DecryptPassword(rProf.EncryptedPassword);
                    if (decrypted != "P@ssw0rd_Тест!") throw new InvalidOperationException("DPAPI round-trip mismatch.");
                    if (rProf.RemoteWidth != 1920 || rProf.RemoteHeight != 1080 || !rProf.SmartSizing || !rProf.LockWindowSize)
                    {
                        throw new InvalidOperationException("Profile display/lock flags mismatch.");
                    }
                    log.AppendLine("DPAPI + JSON Round-Trip OK");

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

                    log.AppendLine(string.Format("SessionForm Lock/Resize OK: Client={0}x{1}, LockedHit={2}, UnlockedHit={3}",
                        sf.ClientSize.Width, sf.ClientSize.Height, hitLocked, hitUnlocked));
                    sf.Close();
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

        private static IntPtr MakeLParam(int x, int y)
        {
            return (IntPtr)((y << 16) | (x & 0xFFFF));
        }
    }
}
