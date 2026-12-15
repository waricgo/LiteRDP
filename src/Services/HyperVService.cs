using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteRDP.Services
{
    public sealed class HyperVStartResult
    {
        public bool WasAlreadyRunning { get; set; }
        public bool StartedNow { get; set; }
        public string DetectedIpv4 { get; set; }
    }

    /// <summary>
    /// Взаимодействие с Hyper-V через WMI (root\virtualization\v2) с резервным запуском через UAC,
    /// автоопределением IPv4-адреса ВМ и проверкой готовности порта RDP.
    /// </summary>
    public static class HyperVService
    {
        private const string HyperVScopePath = @"\\.\root\virtualization\v2";
        private const string HyperVAdminsSid = "S-1-5-32-578";

        public static bool IsVmGuidName(string systemName)
        {
            if (string.IsNullOrWhiteSpace(systemName)) return false;
            Guid parsed;
            return Guid.TryParse(systemName.Trim(), out parsed);
        }

        public static List<string> ListVmNames(out bool accessDenied, out bool hyperVUnavailable)
        {
            accessDenied = false;
            hyperVUnavailable = false;
            List<string> names = new List<string>();

            try
            {
                ManagementScope scope = new ManagementScope(HyperVScopePath);
                scope.Connect();
                // На неанглоязычной Windows (напр. русской) Caption локализован ("Виртуальная машина"),
                // а Name у всех ВМ Hyper-V всегда является GUID (в отличие от имени хоста ПК).
                ObjectQuery query = new ObjectQuery("SELECT Name, ElementName FROM Msvm_ComputerSystem");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope, query))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementBaseObject obj in results)
                    {
                        if (!IsVmGuidName(obj["Name"] as string)) continue;
                        string name = obj["ElementName"] as string;
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            names.Add(name);
                        }
                    }
                }
                names.Sort(StringComparer.CurrentCultureIgnoreCase);
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
            }
            catch (ManagementException ex)
            {
                if (ex.ErrorCode == ManagementStatus.AccessDenied)
                {
                    accessDenied = true;
                }
                else
                {
                    hyperVUnavailable = true;
                }
            }
            catch
            {
                hyperVUnavailable = true;
            }

            return names;
        }

        public static HyperVStartResult EnsureVmRunning(
            string vmName,
            bool wantAutoIp,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            if (string.IsNullOrWhiteSpace(vmName))
            {
                throw new InvalidOperationException(Loc.T("hv.err_no_vm"));
            }

            try
            {
                return EnsureVmRunningDirectWmi(vmName.Trim(), reportStatus, isCancelled);
            }
            catch (UnauthorizedAccessException)
            {
                return RunElevatedHyperVHelper(vmName.Trim(), true, wantAutoIp, reportStatus, isCancelled);
            }
            catch (ManagementException ex)
            {
                if (ex.ErrorCode == ManagementStatus.AccessDenied)
                {
                    return RunElevatedHyperVHelper(vmName.Trim(), true, wantAutoIp, reportStatus, isCancelled);
                }
                throw new InvalidOperationException(Loc.Tf("hv.err_wmi", ex.Message), ex);
            }
        }

        private static HyperVStartResult EnsureVmRunningDirectWmi(
            string vmName,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            ManagementScope scope = new ManagementScope(HyperVScopePath);
            scope.Connect();

            using (ManagementObject vm = FindVmObject(scope, vmName))
            {
                if (vm == null)
                {
                    throw new InvalidOperationException(Loc.Tf("hv.err_not_found", vmName));
                }

                ushort state = Convert.ToUInt16(vm["EnabledState"]);
                if (state == 2)
                {
                    return new HyperVStartResult { WasAlreadyRunning = true };
                }

                if (state == 10 || state == 32770)
                {
                    if (reportStatus != null) reportStatus(Loc.Tf("hv.status_starting", vmName));
                    WaitForVmRunningState(vm, 45, isCancelled);
                    return new HyperVStartResult { StartedNow = true };
                }

                if (reportStatus != null) reportStatus(Loc.Tf("hv.status_start", vmName));
                ManagementBaseObject inParams = vm.GetMethodParameters("RequestStateChange");
                inParams["RequestedState"] = (ushort)2; // Enabled / Running
                ManagementBaseObject outParams = vm.InvokeMethod("RequestStateChange", inParams, null);

                uint ret = outParams != null ? Convert.ToUInt32(outParams["ReturnValue"]) : 1u;
                if (ret == 0)
                {
                    WaitForVmRunningState(vm, 45, isCancelled);
                    return new HyperVStartResult { StartedNow = true };
                }
                if (ret == 4096)
                {
                    WaitForVmRunningState(vm, 45, isCancelled);
                    return new HyperVStartResult { StartedNow = true };
                }

                throw new InvalidOperationException(Loc.Tf("hv.err_start_wmi", vmName, ret));
            }
        }

        private static void WaitForVmRunningState(ManagementObject vm, int timeoutSeconds, Func<bool> isCancelled)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                if (isCancelled != null && isCancelled())
                {
                    throw new OperationCanceledException(Loc.T("hv.err_cancelled"));
                }

                try
                {
                    vm.Get();
                    ushort state = Convert.ToUInt16(vm["EnabledState"]);
                    if (state == 2)
                    {
                        return;
                    }
                }
                catch
                {
                }

                Thread.Sleep(500);
            }

            throw new TimeoutException(Loc.T("hv.err_timeout"));
        }

        public static string TryGetVmIpv4(string vmName, out bool accessDenied)
        {
            accessDenied = false;
            if (string.IsNullOrWhiteSpace(vmName)) return "";

            try
            {
                ManagementScope scope = new ManagementScope(HyperVScopePath);
                scope.Connect();

                using (ManagementObject vm = FindVmObject(scope, vmName.Trim()))
                {
                    if (vm == null) return "";

                    List<string> candidates = new List<string>();
                    using (ManagementObjectCollection settings = vm.GetRelated("Msvm_VirtualSystemSettingData"))
                    {
                        foreach (ManagementObject vssd in settings)
                        {
                            string vsType = vssd["VirtualSystemType"] as string;
                            if (!string.IsNullOrEmpty(vsType) &&
                                vsType.IndexOf("Realized", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                continue;
                            }

                            CollectIpsFromAdapterClass(vssd, "Msvm_SyntheticEthernetPortSettingData", candidates);
                            CollectIpsFromAdapterClass(vssd, "Msvm_EmulatedEthernetPortSettingData", candidates);
                        }
                    }

                    return PickBestIpv4(candidates);
                }
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
                return "";
            }
            catch (ManagementException ex)
            {
                if (ex.ErrorCode == ManagementStatus.AccessDenied)
                {
                    accessDenied = true;
                }
                return "";
            }
            catch
            {
                return "";
            }
        }

        private static void CollectIpsFromAdapterClass(ManagementObject vssd, string adapterClass, List<string> target)
        {
            try
            {
                using (ManagementObjectCollection nics = vssd.GetRelated(adapterClass))
                {
                    foreach (ManagementObject nic in nics)
                    {
                        using (ManagementObjectCollection guestConfigs = nic.GetRelated("Msvm_GuestNetworkAdapterConfiguration"))
                        {
                            foreach (ManagementObject cfg in guestConfigs)
                            {
                                string[] ips = cfg["IPAddresses"] as string[];
                                if (ips != null)
                                {
                                    target.AddRange(ips);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static HyperVStartResult RunElevatedIpLookup(
            string vmName,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            return RunElevatedHyperVHelper(vmName, false, true, reportStatus, isCancelled);
        }

        private static HyperVStartResult RunElevatedHyperVHelper(
            string vmName,
            bool startIfNeeded,
            bool wantAutoIp,
            Action<string> reportStatus,
            Func<bool> isCancelled)
        {
            if (isCancelled != null && isCancelled())
            {
                throw new OperationCanceledException(Loc.T("hv.err_cancelled"));
            }

            if (reportStatus != null)
            {
                reportStatus(startIfNeeded
                    ? Loc.Tf("hv.status_uac_start", vmName)
                    : Loc.Tf("hv.status_uac_ip", vmName));
            }

            string id = Guid.NewGuid().ToString("N");
            string scriptPath = Path.Combine(Path.GetTempPath(), "literdp_hv_" + id + ".ps1");
            string outPath = Path.Combine(Path.GetTempPath(), "literdp_hv_" + id + ".out");

            string safeVm = vmName.Replace("'", "''");
            string safeOut = outPath.Replace("'", "''");

            StringBuilder ps = new StringBuilder();
            ps.AppendLine("$ErrorActionPreference = 'Stop'");
            ps.AppendLine("$out = '" + safeOut + "'");
            ps.AppendLine("try {");
            ps.AppendLine("  $vm = Get-VM -Name '" + safeVm + "' -ErrorAction Stop | Select-Object -First 1");
            ps.AppendLine("  $status = 'ALREADY'");
            if (startIfNeeded)
            {
                ps.AppendLine("  if ($vm.State -eq 'Paused') { Resume-VM -VM $vm; $status = 'STARTED' }");
                ps.AppendLine("  elseif ($vm.State -ne 'Running') { Start-VM -VM $vm; $status = 'STARTED' }");
            }
            ps.AppendLine("  $ip = ''");
            if (wantAutoIp)
            {
                ps.AppendLine("  $deadline = (Get-Date).AddSeconds(35)");
                ps.AppendLine("  while ((Get-Date) -lt $deadline) {");
                ps.AppendLine("    $ips = @(Get-VMNetworkAdapter -VMName '" + safeVm + "' | ForEach-Object { $_.IPAddresses })");
                ps.AppendLine("    foreach ($cand in $ips) {");
                ps.AppendLine("      if ($cand -match '^\\d+\\.\\d+\\.\\d+\\.\\d+$' -and $cand -notlike '127.*' -and $cand -notlike '169.254.*' -and $cand -ne '0.0.0.0') {");
                ps.AppendLine("        $ip = $cand; break");
                ps.AppendLine("      }");
                ps.AppendLine("    }");
                ps.AppendLine("    if ($ip) { break }");
                ps.AppendLine("    Start-Sleep -Milliseconds 900");
                ps.AppendLine("  }");
            }
            ps.AppendLine("  Set-Content -Path $out -Encoding UTF8 -Value @(\"STATUS=$status\", \"IP=$ip\")");
            ps.AppendLine("} catch {");
            ps.AppendLine("  Set-Content -Path $out -Encoding UTF8 -Value @(\"ERROR=$($_.Exception.Message)\")");
            ps.AppendLine("  exit 1");
            ps.AppendLine("}");

            File.WriteAllText(scriptPath, ps.ToString(), Encoding.UTF8);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process proc;
                try
                {
                    proc = Process.Start(psi);
                }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode == 1223) // User cancelled UAC
                    {
                        throw new OperationCanceledException(Loc.T("hv.err_uac_cancelled"));
                    }
                    throw;
                }

                if (proc == null)
                {
                    throw new InvalidOperationException(Loc.T("hv.err_ps_start"));
                }

                while (!proc.HasExited)
                {
                    if (isCancelled != null && isCancelled())
                    {
                        try { proc.Kill(); } catch { }
                        throw new OperationCanceledException(Loc.T("hv.err_cancelled"));
                    }
                    Thread.Sleep(250);
                }

                if (!File.Exists(outPath))
                {
                    throw new InvalidOperationException(Loc.T("hv.err_no_result"));
                }

                HyperVStartResult result = new HyperVStartResult();
                string[] lines = File.ReadAllLines(outPath, Encoding.UTF8);
                foreach (string line in lines)
                {
                    if (line.StartsWith("ERROR=", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(line.Substring(6).Trim());
                    }
                    if (line.StartsWith("STATUS=", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = line.Substring(7).Trim();
                        result.WasAlreadyRunning = string.Equals(val, "ALREADY", StringComparison.OrdinalIgnoreCase);
                        result.StartedNow = string.Equals(val, "STARTED", StringComparison.OrdinalIgnoreCase);
                    }
                    if (line.StartsWith("IP=", StringComparison.OrdinalIgnoreCase))
                    {
                        result.DetectedIpv4 = line.Substring(3).Trim();
                    }
                }
                return result;
            }
            finally
            {
                try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
                try { if (File.Exists(outPath)) File.Delete(outPath); } catch { }
            }
        }

        private static ManagementObject FindVmObject(ManagementScope scope, string vmName)
        {
            string escaped = vmName.Replace("\\", "\\\\").Replace("'", "\\'");
            ObjectQuery query = new ObjectQuery(
                "SELECT * FROM Msvm_ComputerSystem WHERE ElementName = '" + escaped + "'");
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope, query))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject obj in results)
                {
                    if (IsVmGuidName(obj["Name"] as string))
                    {
                        return obj;
                    }
                    obj.Dispose();
                }
            }
            return null;
        }

        public static string PickBestIpv4(IEnumerable<string> candidates)
        {
            if (candidates == null) return "";
            foreach (string raw in candidates)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                IPAddress ip;
                if (!IPAddress.TryParse(raw.Trim(), out ip)) continue;
                if (ip.AddressFamily != AddressFamily.InterNetwork) continue;

                byte[] b = ip.GetAddressBytes();
                if (b[0] == 127) continue;                  // loopback
                if (b[0] == 0) continue;                    // 0.0.0.0
                if (b[0] == 169 && b[1] == 254) continue;   // APIPA link-local
                return ip.ToString();
            }
            return "";
        }

        public static bool WaitForTcpPort(
            string host,
            int port,
            int timeoutSeconds,
            Action<int> onSecondElapsed,
            Func<bool> isCancelled)
        {
            if (string.IsNullOrWhiteSpace(host) || port <= 0) return false;

            Stopwatch sw = Stopwatch.StartNew();
            int lastReportedSec = -1;

            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                if (isCancelled != null && isCancelled())
                {
                    return false;
                }

                int sec = (int)sw.Elapsed.TotalSeconds;
                if (sec != lastReportedSec)
                {
                    lastReportedSec = sec;
                    if (onSecondElapsed != null) onSecondElapsed(sec);
                }

                WaitHandle wh = null;
                try
                {
                    using (TcpClient tcp = new TcpClient())
                    {
                        IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                        wh = ar != null ? ar.AsyncWaitHandle : null;
                        if (wh != null && wh.WaitOne(800))
                        {
                            tcp.EndConnect(ar);
                            return true;
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    if (wh != null)
                    {
                        try { wh.Close(); } catch { }
                    }
                }

                Thread.Sleep(400);
            }

            return false;
        }

        public static bool IsCurrentUserInHyperVAdmins()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                if (identity == null) return false;
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(new SecurityIdentifier(HyperVAdminsSid));
            }
            catch
            {
                return false;
            }
        }

        public static void AddCurrentUserToHyperVAdmins(IWin32Window owner)
        {
            if (IsCurrentUserInHyperVAdmins())
            {
                MessageBox.Show(
                    owner,
                    Loc.T("hv.admins_already"),
                    "LiteRDP — Hyper-V",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            string currentUser = identity != null ? identity.Name : Environment.UserName;

            string groupName = "Hyper-V Administrators";
            try
            {
                string translated = new SecurityIdentifier(HyperVAdminsSid).Translate(typeof(NTAccount)).Value;
                int slash = translated.IndexOf('\\');
                groupName = slash >= 0 ? translated.Substring(slash + 1) : translated;
            }
            catch
            {
            }

            DialogResult confirm = MessageBox.Show(
                owner,
                Loc.Tf("hv.admins_confirm", currentUser, groupName),
                "LiteRDP — Hyper-V",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "net.exe",
                    Arguments = string.Format("localgroup \"{0}\" \"{1}\" /add", groupName, currentUser),
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process proc = Process.Start(psi);
                if (proc != null)
                {
                    proc.WaitForExit();
                    if (proc.ExitCode == 0 || proc.ExitCode == 2)
                    {
                        MessageBox.Show(
                            owner,
                            Loc.Tf("hv.admins_done", groupName),
                            "LiteRDP — Hyper-V",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(
                            owner,
                            Loc.Tf("hv.admins_err", proc.ExitCode),
                            "LiteRDP — Hyper-V",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223)
                {
                    MessageBox.Show(owner, Loc.Tf("dlg.save_err", ex.Message), "LiteRDP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
