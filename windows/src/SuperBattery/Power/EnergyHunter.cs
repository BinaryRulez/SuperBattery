using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SuperBattery.Power
{
    /// <summary>CPU used by an app (all its processes together).</summary>
    internal sealed class AppUsage
    {
        public string Key;        // full path of the exe, lower case (groups the app's processes)
        public string Name;       // display name ("Google Chrome")
        public string ExePath;    // null when unknown
        public double Cpu;        // % of one core, like the Mac version (Task Manager shows % of all cores)
    }

    /// <summary>Finds the apps that use the most CPU, hence the most battery. Same rules as the Mac version.</summary>
    internal sealed class EnergyHunter
    {
        private Dictionary<int, long> _lastCpu = new Dictionary<int, long>();   // pid → 100 ns CPU ticks
        private readonly Dictionary<int, string> _paths = new Dictionary<int, string>();
        private readonly Dictionary<string, string> _names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, AppUsage> _smoothed = new Dictionary<string, AppUsage>();
        private long _lastSample;
        private readonly int _me = Process.GetCurrentProcess().Id;
        private static readonly HashSet<string> Ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Idle", "System", "Registry", "Memory Compression", "Secure System" };

        public double TotalCpu { get; private set; }

        /// <summary>Takes a new measurement. Call it at a regular interval (every few seconds).</summary>
        public void Sample()
        {
            var now = Stopwatch.GetTimestamp();
            var cpuNow = new Dictionary<int, long>();
            var deltas = new Dictionary<string, (double ticks, string path, string fallbackName)>();

            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    var pid = p.Id;
                    if (pid == 0 || pid == 4 || pid == _me) continue;
                    string procName;
                    try { procName = p.ProcessName; } catch { continue; }
                    if (Ignored.Contains(procName)) continue;

                    var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                    if (h == IntPtr.Zero) continue;   // protected process: not measurable without admin rights
                    try
                    {
                        if (!GetProcessTimes(h, out _, out _, out var kernel, out var user)) continue;
                        var ticks = kernel + user;
                        cpuNow[pid] = ticks;
                        if (_lastSample == 0 || !_lastCpu.TryGetValue(pid, out var prev) || ticks <= prev) continue;

                        if (!_paths.TryGetValue(pid, out var path)) _paths[pid] = path = ImagePath(h);
                        var key = (path ?? procName).ToLowerInvariant();
                        deltas.TryGetValue(key, out var d);
                        deltas[key] = (d.ticks + (ticks - prev), path ?? d.path, procName);
                    }
                    finally { CloseHandle(h); }
                }
            }

            if (_lastSample > 0 && now > _lastSample)
            {
                var elapsedTicks = (now - _lastSample) * 10_000_000.0 / Stopwatch.Frequency;   // in 100 ns units
                var next = new Dictionary<string, AppUsage>();
                double total = 0;
                foreach (var k in deltas.Keys.Union(_smoothed.Keys))
                {
                    var has = deltas.TryGetValue(k, out var d);
                    var pct = has ? d.ticks / elapsedTicks * 100 : 0;
                    _smoothed.TryGetValue(k, out var old);
                    var oldCpu = old?.Cpu ?? pct;
                    var v = oldCpu + 0.5 * (pct - oldCpu);
                    if (v < 0.5) continue;
                    var path = has ? d.path : old?.ExePath;
                    next[k] = new AppUsage { Key = k, ExePath = path, Name = old?.Name ?? DisplayName(path, has ? d.fallbackName : k), Cpu = v };
                    total += v;
                }
                _smoothed = next;
                TotalCpu = total;
            }

            // Forget the processes that ended.
            foreach (var pid in _paths.Keys.Where(pid => !cpuNow.ContainsKey(pid)).ToList()) _paths.Remove(pid);
            _lastCpu = cpuNow;
            _lastSample = now;
        }

        /// <summary>The <paramref name="n"/> apps using the most CPU (at least 1 %).</summary>
        public List<AppUsage> Top(int n) =>
            _smoothed.Values.Where(a => a.Cpu >= 1).OrderByDescending(a => a.Cpu).Take(n).ToList();

        public AppUsage Usage(string key) => key != null && _smoothed.TryGetValue(key, out var a) ? a : null;

        /// <summary>Asks every window of the app to close (like clicking its X): never kills anything. Returns the number of windows asked.</summary>
        public static int CloseApp(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return 0;
            var pids = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
            {
                using (p)
                {
                    var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                    if (h == IntPtr.Zero) continue;
                    try { if (string.Equals(ImagePath(h), exePath, StringComparison.OrdinalIgnoreCase)) pids.Add(p.Id); }
                    finally { CloseHandle(h); }
                }
            }
            var windows = new List<IntPtr>();
            EnumWindows((hwnd, _) =>
            {
                if (IsWindowVisible(hwnd) && GetWindow(hwnd, GW_OWNER) == IntPtr.Zero)
                {
                    GetWindowThreadProcessId(hwnd, out var pid);
                    if (pids.Contains((int)pid)) windows.Add(hwnd);
                }
                return true;
            }, IntPtr.Zero);
            foreach (var w in windows) PostMessage(w, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            return windows.Count;
        }

        /// <summary>"Google Chrome" from chrome.exe's version information, else the file name.</summary>
        private string DisplayName(string path, string fallback)
        {
            if (path == null) return fallback;
            if (_names.TryGetValue(path, out var name)) return name;
            try
            {
                var d = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                name = string.IsNullOrEmpty(d) || d.Length > 40 ? null : d;
            }
            catch { name = null; }
            name = name ?? Path.GetFileNameWithoutExtension(path);
            _names[path] = name;
            return name;
        }

        private static string ImagePath(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }

        private const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint WM_CLOSE = 0x0010, GW_OWNER = 4;

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    }
}
