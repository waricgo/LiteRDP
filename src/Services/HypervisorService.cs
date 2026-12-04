using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using LiteRDP.Models;
using Microsoft.Win32;

namespace LiteRDP.Services
{
    public sealed class HypervisorVmItem
    {
        public string Name { get; set; }
        public string Id { get; set; }

        public HypervisorVmItem(string name, string id)
        {
            Name = name ?? "";
            Id = id ?? "";
        }

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(Id)
                && !string.Equals(Name, Id, StringComparison.OrdinalIgnoreCase)
                && Id.EndsWith(".vmx", StringComparison.OrdinalIgnoreCase))
            {
                return string.Format("{0}  [{1}]", Name, Path.GetFileName(Id));
            }
            return string.IsNullOrEmpty(Name) ? Id : Name;
        }
    }

    /// <summary>
    /// Единый сервис для работы с Hyper-V, Oracle VirtualBox и VMware Workstation/Player:
    /// список ВМ, фоновый автозапуск и автоопределение IPv4-адреса.
    /// </summary>
    public static class HypervisorService
    {
        public static List<HypervisorVmItem> ListVms(
            HypervisorType type,
            out bool accessDenied,
            out bool unavailable)
        {
            accessDenied = false;
            unavailable = false;
            List<HypervisorVmItem> result = new List<HypervisorVmItem>();

            if (type == HypervisorType.HyperV)
            {
                List<string> names = HyperVService.ListVmNames(out accessDenied, out unavailable);
                foreach (string n in names)
                {
                    result.Add(new HypervisorVmItem(n, n));
                }
                return result;
            }

            if (type == HypervisorType.VirtualBox)
            {
                string vboxManage = FindVBoxManagePath();
                if (string.IsNullOrEmpty(vboxManage))
                {
                    unavailable = true;
                    return result;
                }

                int exitCode;
                string err;
                string output = RunHiddenProcess(vboxManage, "list vms", 8000, null, out exitCode, out err);
                foreach (string name in ParseVBoxListOutput(output))
                {
                    result.Add(new HypervisorVmItem(name, name));
                }
                return result;
            }

            if (type == HypervisorType.VMware)
            {
                string vmrun = FindVmrunPath();
                List<HypervisorVmItem> inv = LoadVMwareInventoryItems();
                if (string.IsNullOrEmpty(vmrun) && inv.Count == 0)
                {
                    unavailable = true;
                    return result;
                }

                HashSet<string> knownPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (HypervisorVmItem item in inv)
                {
                    if (knownPaths.Add(item.Id))
                    {
                        result.Add(item);
                    }
                }

                if (!string.IsNullOrEmpty(vmrun))
                {
                    int exitCode;
                    string err;
                    string listOut = RunHiddenProcess(vmrun, "list", 8000, null, out exitCode, out err);
                    foreach (string vmx in ParseVmrunRunningList(listOut))
                    {
                        if (knownPaths.Add(vmx))
                        {
                            result.Add(new HypervisorVmItem(Path.GetFileNameWithoutExtension(vmx), vmx));
                        }
                    }
                }
                return result;
            }

            return result;
        }

        public static HyperVStartResult EnsureVmRunning(
            HypervisorType type,
            string vmIdentifier,
            bool wantAutoIp,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            if (string.IsNullOrWhiteSpace(vmIdentifier))
            {
                throw new InvalidOperationException("Не указана виртуальная машина.");
            }

            string id = vmIdentifier.Trim();

            if (type == HypervisorType.HyperV)
            {
                return HyperVService.EnsureVmRunning(id, wantAutoIp, reportStatus, isCancelled);
            }

            if (type == HypervisorType.VirtualBox)
            {
                return EnsureVirtualBoxRunning(id, reportStatus, isCancelled);
            }

            if (type == HypervisorType.VMware)
            {
                return EnsureVMwareRunning(id, reportStatus, isCancelled);
            }

            return new HyperVStartResult { WasAlreadyRunning = true };
        }

        public static string TryGetVmIpv4(HypervisorType type, string vmIdentifier, out bool accessDenied)
        {
            accessDenied = false;
            if (string.IsNullOrWhiteSpace(vmIdentifier)) return "";
            string id = vmIdentifier.Trim();

            if (type == HypervisorType.HyperV)
            {
                return HyperVService.TryGetVmIpv4(id, out accessDenied);
            }

            if (type == HypervisorType.VirtualBox)
            {
                string vboxManage = FindVBoxManagePath();
                if (string.IsNullOrEmpty(vboxManage)) return "";

                int exitCode;
                string err;
                string output = RunHiddenProcess(
                    vboxManage,
                    "guestproperty enumerate \"" + id.Replace("\"", "\\\"") + "\"",
                    6000,
                    null,
                    out exitCode,
                    out err);
                return HyperVService.PickBestIpv4(ParseVBoxGuestIps(output));
            }

            if (type == HypervisorType.VMware)
            {
                string vmrun = FindVmrunPath();
                if (string.IsNullOrEmpty(vmrun)) return "";
                string vmxPath = ResolveVMwareVmxPath(id);
                if (string.IsNullOrEmpty(vmxPath)) return "";

                int exitCode;
                string err;
                string output = RunHiddenProcess(
                    vmrun,
                    "getGuestIPAddress \"" + vmxPath + "\"",
                    6000,
                    null,
                    out exitCode,
                    out err);
                if (exitCode != 0 || string.IsNullOrWhiteSpace(output)) return "";
                string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                return HyperVService.PickBestIpv4(lines);
            }

            return "";
        }

        private static HyperVStartResult EnsureVirtualBoxRunning(
            string vmName,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            string vboxManage = FindVBoxManagePath();
            if (string.IsNullOrEmpty(vboxManage))
            {
                throw new InvalidOperationException("Oracle VirtualBox (VBoxManage.exe) не найден на этом ПК.");
            }

            if (reportStatus != null) reportStatus("VirtualBox: проверка состояния «" + vmName + "»...");

            int exitCode;
            string err;
            string runningOut = RunHiddenProcess(vboxManage, "list runningvms", 8000, isCancelled, out exitCode, out err);
            List<string> running = ParseVBoxListOutput(runningOut);
            foreach (string r in running)
            {
                if (string.Equals(r, vmName, StringComparison.OrdinalIgnoreCase))
                {
                    string info = RunHiddenProcess(
                        vboxManage,
                        "showvminfo \"" + vmName.Replace("\"", "\\\"") + "\" --machinereadable",
                        8000,
                        isCancelled,
                        out exitCode,
                        out err);
                    if (info.IndexOf("VMState=\"paused\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (reportStatus != null) reportStatus("VirtualBox: снятие с паузы «" + vmName + "»...");
                        RunHiddenProcess(
                            vboxManage,
                            "controlvm \"" + vmName.Replace("\"", "\\\"") + "\" resume",
                            15000,
                            isCancelled,
                            out exitCode,
                            out err);
                        return new HyperVStartResult { StartedNow = true };
                    }
                    return new HyperVStartResult { WasAlreadyRunning = true };
                }
            }

            if (reportStatus != null) reportStatus("VirtualBox: запуск ВМ «" + vmName + "» в фоне...");
            RunHiddenProcess(
                vboxManage,
                "startvm \"" + vmName.Replace("\"", "\\\"") + "\" --type headless",
                45000,
                isCancelled,
                out exitCode,
                out err);

            if (exitCode != 0)
            {
                throw new InvalidOperationException("Не удалось запустить ВМ VirtualBox «" + vmName + "»: " + err.Trim());
            }

            return new HyperVStartResult { StartedNow = true };
        }

        private static HyperVStartResult EnsureVMwareRunning(
            string vmIdentifier,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            string vmrun = FindVmrunPath();
            if (string.IsNullOrEmpty(vmrun))
            {
                throw new InvalidOperationException("VMware (vmrun.exe) не найден на этом ПК.");
            }

            string vmxPath = ResolveVMwareVmxPath(vmIdentifier);
            if (string.IsNullOrEmpty(vmxPath) || !File.Exists(vmxPath))
            {
                throw new InvalidOperationException("Не найден .vmx файл виртуальной машины VMware: " + vmIdentifier);
            }

            if (reportStatus != null) reportStatus("VMware: проверка состояния ВМ...");
            int exitCode;
            string err;
            string listOut = RunHiddenProcess(vmrun, "list", 8000, isCancelled, out exitCode, out err);
            foreach (string runningVmx in ParseVmrunRunningList(listOut))
            {
                if (string.Equals(Path.GetFullPath(runningVmx), Path.GetFullPath(vmxPath), StringComparison.OrdinalIgnoreCase))
                {
                    return new HyperVStartResult { WasAlreadyRunning = true };
                }
            }

            if (reportStatus != null) reportStatus("VMware: запуск ВМ в фоне...");
            RunHiddenProcess(
                vmrun,
                "start \"" + vmxPath + "\" nogui",
                60000,
                isCancelled,
                out exitCode,
                out err);

            if (exitCode != 0)
            {
                throw new InvalidOperationException("Не удалось запустить ВМ VMware: " + err.Trim());
            }

            return new HyperVStartResult { StartedNow = true };
        }

        public static List<string> ParseVBoxListOutput(string output)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Regex rx = new Regex("^\"([^\"]+)\"\\s+\\{[^}]+\\}", RegexOptions.CultureInvariant);
            foreach (string line in lines)
            {
                Match m = rx.Match(line.Trim());
                if (m.Success)
                {
                    list.Add(m.Groups[1].Value);
                }
            }
            list.Sort(StringComparer.CurrentCultureIgnoreCase);
            return list;
        }

        public static List<string> ParseVBoxGuestIps(string output)
        {
            List<string> ips = new List<string>();
            if (string.IsNullOrWhiteSpace(output)) return ips;

            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Regex rx = new Regex(@"^Name:\s+/VirtualBox/GuestInfo/Net/\d+/V4/IP,\s+value:\s+([^,\s]+)", RegexOptions.IgnoreCase);
            foreach (string line in lines)
            {
                Match m = rx.Match(line.Trim());
                if (m.Success)
                {
                    ips.Add(m.Groups[1].Value.Trim());
                }
            }
            return ips;
        }

        public static List<HypervisorVmItem> ParseVMwareInventory(string content)
        {
            List<HypervisorVmItem> result = new List<HypervisorVmItem>();
            if (string.IsNullOrWhiteSpace(content)) return result;

            Dictionary<string, string> configs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Regex rx = new Regex(@"^(vmlist\d+)\.(config|DisplayName)\s*=\s*""(.*)""\s*$", RegexOptions.IgnoreCase);
            foreach (string raw in lines)
            {
                Match m = rx.Match(raw.Trim());
                if (!m.Success) continue;
                string key = m.Groups[1].Value;
                string prop = m.Groups[2].Value;
                string val = m.Groups[3].Value;
                if (string.Equals(prop, "config", StringComparison.OrdinalIgnoreCase))
                {
                    configs[key] = val;
                }
                else
                {
                    names[key] = val;
                }
            }

            foreach (KeyValuePair<string, string> kv in configs)
            {
                if (string.IsNullOrWhiteSpace(kv.Value)) continue;
                string disp;
                if (!names.TryGetValue(kv.Key, out disp) || string.IsNullOrWhiteSpace(disp))
                {
                    disp = Path.GetFileNameWithoutExtension(kv.Value);
                }
                result.Add(new HypervisorVmItem(disp, kv.Value));
            }
            return result;
        }

        private static List<string> ParseVmrunRunningList(string output)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(output)) return list;
            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.EndsWith(".vmx", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(line);
                }
            }
            return list;
        }

        private static List<HypervisorVmItem> LoadVMwareInventoryItems()
        {
            try
            {
                string invPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"VMware\inventory.vmls");
                if (File.Exists(invPath))
                {
                    return ParseVMwareInventory(File.ReadAllText(invPath, Encoding.UTF8));
                }
            }
            catch
            {
            }
            return new List<HypervisorVmItem>();
        }

        private static string ResolveVMwareVmxPath(string vmIdentifier)
        {
            if (string.IsNullOrWhiteSpace(vmIdentifier)) return "";
            string trimmed = vmIdentifier.Trim().Trim('"');
            if (trimmed.EndsWith(".vmx", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
            foreach (HypervisorVmItem item in LoadVMwareInventoryItems())
            {
                if (string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return item.Id;
                }
            }
            return trimmed;
        }

        public static string FindVBoxManagePath()
        {
            string envDir = Environment.GetEnvironmentVariable("VBOX_MSI_INSTALL_PATH");
            if (!string.IsNullOrEmpty(envDir))
            {
                string candidate = Path.Combine(envDir, "VBoxManage.exe");
                if (File.Exists(candidate)) return candidate;
            }

            string[] staticPaths = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Oracle\VirtualBox\VBoxManage.exe"),
                @"C:\Program Files\Oracle\VirtualBox\VBoxManage.exe"
            };
            foreach (string p in staticPaths)
            {
                if (File.Exists(p)) return p;
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Oracle\VirtualBox"))
                {
                    string dir = key != null ? key.GetValue("InstallDir") as string : null;
                    if (!string.IsNullOrEmpty(dir))
                    {
                        string candidate = Path.Combine(dir, "VBoxManage.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                }
            }
            catch
            {
            }

            return FindExecutableInPath("VBoxManage.exe");
        }

        public static string FindVmrunPath()
        {
            string[] staticPaths = new string[]
            {
                @"C:\Program Files (x86)\VMware\VMware Workstation\vmrun.exe",
                @"C:\Program Files\VMware\VMware Workstation\vmrun.exe",
                @"C:\Program Files (x86)\VMware\VMware VIX\vmrun.exe",
                @"C:\Program Files\VMware\VMware VIX\vmrun.exe"
            };
            foreach (string p in staticPaths)
            {
                if (File.Exists(p)) return p;
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\VMware, Inc.\VMware Workstation"))
                {
                    string dir = key != null ? key.GetValue("InstallPath") as string : null;
                    if (!string.IsNullOrEmpty(dir))
                    {
                        string candidate = Path.Combine(dir, "vmrun.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                }
            }
            catch
            {
            }

            return FindExecutableInPath("vmrun.exe");
        }

        private static string FindExecutableInPath(string exeName)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch
                {
                }
            }
            return "";
        }

        private static string RunHiddenProcess(
            string fileName,
            string arguments,
            int timeoutMs,
            Func<bool> isCancelled,
            out int exitCode,
            out string stderr)
        {
            exitCode = -1;
            stderr = "";

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            StringBuilder stdoutSb = new StringBuilder();
            StringBuilder stderrSb = new StringBuilder();

            using (Process proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) stdoutSb.AppendLine(e.Data);
                };
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) stderrSb.AppendLine(e.Data);
                };

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                Stopwatch sw = Stopwatch.StartNew();
                while (!proc.HasExited)
                {
                    if (isCancelled != null && isCancelled())
                    {
                        try { proc.Kill(); } catch { }
                        throw new OperationCanceledException("Отменено пользователем.");
                    }
                    if (sw.ElapsedMilliseconds > timeoutMs)
                    {
                        try { proc.Kill(); } catch { }
                        throw new TimeoutException("Превышено время ожидания ответа от " + Path.GetFileName(fileName));
                    }
                    Thread.Sleep(100);
                }

                proc.WaitForExit();
                exitCode = proc.ExitCode;
                stderr = stderrSb.ToString();
                return stdoutSb.ToString();
            }
        }
    }
}
