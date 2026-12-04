using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using LiteRDP.Models;

namespace LiteRDP.Services
{
    public sealed class ReachabilityResult
    {
        public bool IsOnline { get; set; }
        public int LatencyMs { get; set; }
        public bool Checked { get; set; }
    }

    /// <summary>
    /// Асинхронная неблокирующая проверка доступности TCP-порта RDP и задержки (пинга) для списка ВМ.
    /// </summary>
    public static class ReachabilityService
    {
        public static ReachabilityResult ProbeSingle(string rawHost, int configuredPort, int timeoutMs)
        {
            ReachabilityResult res = new ReachabilityResult
            {
                IsOnline = false,
                LatencyMs = -1,
                Checked = true
            };

            if (string.IsNullOrWhiteSpace(rawHost))
            {
                return res;
            }

            string host = rawHost.Trim();
            int port = (configuredPort > 0 && configuredPort <= 65535) ? configuredPort : 3389;
            int lastColon = host.LastIndexOf(':');
            if (lastColon > 0 && host.IndexOf(']') < lastColon)
            {
                int parsed;
                if (int.TryParse(host.Substring(lastColon + 1), out parsed) && parsed > 0 && parsed <= 65535)
                {
                    host = host.Substring(0, lastColon).Trim();
                    port = parsed;
                }
            }

            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(timeoutMs))
                    {
                        tcp.EndConnect(ar);
                        sw.Stop();
                        res.IsOnline = true;
                        res.LatencyMs = (int)Math.Max(1, sw.ElapsedMilliseconds);
                    }
                }
            }
            catch
            {
            }

            return res;
        }

        public static void ProbeAllAsync(
            IList<VmProfile> profiles,
            int timeoutMs,
            Action<string, ReachabilityResult> onProfileProbed,
            Action onAllDone)
        {
            if (profiles == null || profiles.Count == 0)
            {
                if (onAllDone != null) onAllDone();
                return;
            }

            List<VmProfile> snapshot = new List<VmProfile>();
            foreach (VmProfile p in profiles)
            {
                if (p != null && !string.IsNullOrWhiteSpace(p.Host))
                {
                    snapshot.Add(p);
                }
            }

            if (snapshot.Count == 0)
            {
                if (onAllDone != null) onAllDone();
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                int remaining = snapshot.Count;
                Semaphore gate = new Semaphore(6, 6);
                foreach (VmProfile p in snapshot)
                {
                    VmProfile captured = p;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        gate.WaitOne();
                        try
                        {
                            ReachabilityResult r = ProbeSingle(captured.Host, captured.Port, timeoutMs);
                            if (onProfileProbed != null)
                            {
                                onProfileProbed(captured.Id, r);
                            }
                        }
                        finally
                        {
                            gate.Release();
                            if (Interlocked.Decrement(ref remaining) == 0)
                            {
                                try { gate.Close(); } catch { }
                                if (onAllDone != null) onAllDone();
                            }
                        }
                    });
                }
            });
        }
    }
}
