using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace frm_lag_doctor.Core;

public sealed class TelemetryEngine : IDisposable
{
    private sealed class ProcDelta
    {
        public TimeSpan TotalProcessorTime { get; set; }
        public ulong TotalIoBytes { get; set; }
        public DateTime SampleTime { get; set; }
    }

    private readonly Dictionary<int, ProcDelta> _prevProcs = new();
    private readonly Dictionary<string, Image?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _friendlyNameCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<PerformanceCounter> _coreCounters = new();
    private PerformanceCounter? _totalCpuCounter;
    private PerformanceCounter? _diskLatencyCounter;
    private readonly List<PerformanceCounter> _gpuVramCounters = new();

    private long _cachedVramTotalBytes;
    private int _scanCounter;
    private bool _countersInitialized;

    private static readonly HashSet<string> SystemProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass", "lsaiso",
        "svchost", "dwm", "fontdrvhost", "Memory Compression", "MsMpEng", "NisSrv",
        "SecurityHealthService", "SearchIndexer", "SearchHost", "StartMenuExperienceHost",
        "ShellExperienceHost", "spoolsv", "conhost", "RuntimeBroker", "sihost", "ctfmon",
        "taskhostw", "audiodg", "WmiPrvSE", "dllhost", "explorer", "dasHost", "AggregatorHost",
        "winlogon", "TextInputHost", "ApplicationFrameHost", "SystemSettings", "CompPkgSrv",
        "backgroundTaskHost", "smartscreen", "MoUsoCoreWorker", "TiWorker", "TrustedInstaller"
    };

    private static readonly Dictionary<string, string> KnownAppNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["firefox"] = "Firefox",
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["brave"] = "Brave",
        ["coccoc"] = "Cốc Cốc",
        ["opera"] = "Opera",
        ["Code"] = "VS Code",
        ["devenv"] = "Visual Studio",
        ["node"] = "Node",
        ["python"] = "Python",
        ["pythonw"] = "Python",
        ["Zalo"] = "Zalo",
        ["Dropbox"] = "Dropbox",
        ["steamwebhelper"] = "Steamwebhelper",
        ["steam"] = "Steam",
        ["Discord"] = "Discord",
        ["Claude"] = "Claude",
        ["ChatGPT"] = "ChatGPT",
        ["explorer"] = "Windows Explorer",
        ["svchost"] = "Service Host (svchost)",
        ["MsMpEng"] = "Windows Defender",
        ["dwm"] = "Desktop Window Manager"
    };

    public TelemetryEngine()
    {
        _cachedVramTotalBytes = DetectTotalVramBytes();
        InitializeCounters();
    }

    private void InitializeCounters()
    {
        if (_countersInitialized) return;
        _countersInitialized = true;

        try
        {
            var cpuCat = new PerformanceCounterCategory("Processor");
            var instances = cpuCat.GetInstanceNames();
            foreach (var inst in instances)
            {
                if (inst == "_Total")
                {
                    _totalCpuCounter = new PerformanceCounter("Processor", "% Processor Time", inst, true);
                    _totalCpuCounter.NextValue();
                }
                else if (int.TryParse(inst, out _))
                {
                    var c = new PerformanceCounter("Processor", "% Processor Time", inst, true);
                    c.NextValue();
                    _coreCounters.Add(c);
                }
            }
        }
        catch { /* Fallback if performance counters disabled */ }

        try
        {
            _diskLatencyCounter = new PerformanceCounter("PhysicalDisk", "Avg. Disk sec/Transfer", "_Total", true);
            _diskLatencyCounter.NextValue();
        }
        catch { }

        RefreshGpuCounters();
    }

    private void RefreshGpuCounters()
    {
        foreach (var c in _gpuVramCounters) c.Dispose();
        _gpuVramCounters.Clear();

        try
        {
            if (PerformanceCounterCategory.Exists("GPU Adapter Memory"))
            {
                var cat = new PerformanceCounterCategory("GPU Adapter Memory");
                foreach (var inst in cat.GetInstanceNames())
                {
                    var c = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, true);
                    c.NextValue();
                    _gpuVramCounters.Add(c);
                }
            }
        }
        catch { }
    }

    private static long DetectTotalVramBytes()
    {
        long maxVram = 0;
        try
        {
            using var displayKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (displayKey != null)
            {
                foreach (var subName in displayKey.GetSubKeyNames())
                {
                    if (!int.TryParse(subName, out _)) continue;
                    using var sub = displayKey.OpenSubKey(subName);
                    var val = sub?.GetValue("HardwareInformation.qwMemorySize");
                    if (val is long l && l > maxVram) maxVram = l;
                    else if (val is byte[] bytes && bytes.Length >= 8)
                    {
                        long qword = BitConverter.ToInt64(bytes, 0);
                        if (qword > maxVram) maxVram = qword;
                    }
                }
            }
        }
        catch { }

        if (maxVram > 0) return maxVram;

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT AdapterRAM FROM Win32_VideoController");
            foreach (var obj in searcher.Get())
            {
                if (obj["AdapterRAM"] != null && long.TryParse(obj["AdapterRAM"].ToString(), out long ram) && ram > maxVram)
                {
                    maxVram = ram;
                }
            }
        }
        catch { }

        return maxVram;
    }

    public SystemSnapshot CaptureSnapshot()
    {
        _scanCounter++;
        var now = DateTime.UtcNow;
        var snap = new SystemSnapshot
        {
            Timestamp = DateTime.Now,
            ScanCount = _scanCounter,
            CpuCoreCount = Environment.ProcessorCount,
            VramTotalBytes = _cachedVramTotalBytes
        };

        // 1. RAM & Pagefile / System Handles
        var memStatus = new NativeInterop.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeInterop.MEMORYSTATUSEX>() };
        if (NativeInterop.GlobalMemoryStatusEx(ref memStatus))
        {
            snap.RamTotalBytes = (long)memStatus.ullTotalPhys;
            snap.RamAvailableBytes = (long)memStatus.ullAvailPhys;
        }

        if (NativeInterop.GetPerformanceInfo(out var perfInfo, (uint)Marshal.SizeOf<NativeInterop.PERFORMANCE_INFORMATION>()))
        {
            long pageSize = (long)perfInfo.PageSize.ToUInt64();
            snap.PagefileUsedBytes = (long)perfInfo.CommitTotal.ToUInt64() * pageSize;
            snap.PagefileLimitBytes = (long)perfInfo.CommitLimit.ToUInt64() * pageSize;
            snap.TotalHandles = (int)perfInfo.HandleCount;
        }

        // 2. CPU Total & Per-Core
        try
        {
            if (_totalCpuCounter != null)
                snap.CpuTotalPercent = Math.Clamp(_totalCpuCounter.NextValue(), 0, 100);

            double maxCore = 0;
            foreach (var c in _coreCounters)
            {
                double val = Math.Clamp(c.NextValue(), 0, 100);
                if (val > maxCore) maxCore = val;
            }
            snap.CpuMaxCorePercent = maxCore;
        }
        catch { }

        // 2b. Power Plan & CPU frequency limit (throttle evidence)
        try
        {
            snap.ActivePowerSchemeGuid = NativeInterop.GetActivePowerScheme();
            var mhz = NativeInterop.GetProcessorMhzLimit(snap.CpuCoreCount);
            if (mhz is { } m)
            {
                snap.CpuMaxMhz = m.maxMhz;
                snap.CpuMhzLimit = m.mhzLimit;
            }
        }
        catch { }

        // 3. Disk Latency & GPU VRAM
        try
        {
            if (_diskLatencyCounter != null)
            {
                double sec = _diskLatencyCounter.NextValue();
                snap.DiskLatencyMs = Math.Round(Math.Max(0, sec * 1000.0), 1);
            }
        }
        catch { }

        try
        {
            long vramUsed = 0;
            foreach (var c in _gpuVramCounters)
            {
                vramUsed += (long)Math.Max(0, c.NextValue());
            }
            snap.VramUsedBytes = vramUsed;
        }
        catch { }

        // 4. Processes grouped by App
        var groups = new Dictionary<string, ProcessGroupInfo>(StringComparer.OrdinalIgnoreCase);
        var alivePids = new HashSet<int>();
        int explorerHandles = 0;
        int explorerCount = 0;
        int coreCount = Math.Max(1, Environment.ProcessorCount);

        var processes = Process.GetProcesses();
        foreach (var proc in processes)
        {
            try
            {
                int pid = proc.Id;
                if (pid == 0) continue;
                alivePids.Add(pid);

                string rawName = proc.ProcessName;
                string? exePath = null;
                try { exePath = proc.MainModule?.FileName; } catch { }

                string appName = ResolveFriendlyName(rawName, exePath);
                var category = ClassifyProcess(rawName, exePath);

                long ramBytes = 0;
                long pagefileBytes = 0;
                int handles = 0;
                ulong ioBytes = 0;

                IntPtr hProc = NativeInterop.OpenProcess(NativeInterop.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc != IntPtr.Zero)
                {
                    try
                    {
                        var memCounters = new NativeInterop.PROCESS_MEMORY_COUNTERS_EX
                        {
                            cb = (uint)Marshal.SizeOf<NativeInterop.PROCESS_MEMORY_COUNTERS_EX>()
                        };
                        if (NativeInterop.GetProcessMemoryInfo(hProc, out memCounters, memCounters.cb))
                        {
                            ramBytes = (long)memCounters.WorkingSetSize.ToUInt64();
                            pagefileBytes = (long)memCounters.PrivateUsage.ToUInt64();
                        }

                        if (NativeInterop.GetProcessHandleCount(hProc, out uint hCount))
                        {
                            handles = (int)hCount;
                        }

                        if (NativeInterop.GetProcessIoCounters(hProc, out var ioCounters))
                        {
                            ioBytes = ioCounters.ReadTransferCount + ioCounters.WriteTransferCount;
                        }
                    }
                    finally
                    {
                        NativeInterop.CloseHandle(hProc);
                    }
                }
                else
                {
                    try
                    {
                        ramBytes = proc.WorkingSet64;
                        pagefileBytes = proc.PrivateMemorySize64;
                        handles = proc.HandleCount;
                    }
                    catch { }
                }

                if (rawName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                {
                    explorerHandles += handles;
                    explorerCount++;
                }

                double cpuPct = 0;
                double ioRate = 0;
                try
                {
                    TimeSpan cpuTime = proc.TotalProcessorTime;
                    if (_prevProcs.TryGetValue(pid, out var prev))
                    {
                        double elapsedSec = (now - prev.SampleTime).TotalSeconds;
                        if (elapsedSec > 0.1)
                        {
                            double cpuDeltaMs = (cpuTime - prev.TotalProcessorTime).TotalMilliseconds;
                            cpuPct = Math.Clamp((cpuDeltaMs / (elapsedSec * 1000.0 * coreCount)) * 100.0, 0, 100);
                            if (ioBytes >= prev.TotalIoBytes)
                            {
                                ioRate = (ioBytes - prev.TotalIoBytes) / elapsedSec;
                            }
                        }
                    }

                    _prevProcs[pid] = new ProcDelta
                    {
                        TotalProcessorTime = cpuTime,
                        TotalIoBytes = ioBytes,
                        SampleTime = now
                    };
                }
                catch { }

                if (!groups.TryGetValue(appName, out var grp))
                {
                    grp = new ProcessGroupInfo
                    {
                        AppName = appName,
                        Category = category,
                        ExecutablePath = exePath,
                        IconImage = GetCachedIcon(exePath)
                    };
                    groups[appName] = grp;
                }

                grp.ChildCount++;
                grp.RamBytes += ramBytes;
                grp.PagefileBytes += pagefileBytes;
                grp.Handles += handles;
                grp.CpuPercent += cpuPct;
                grp.DiskIoBytesPerSec += ioRate;
                grp.Pids.Add(pid);
                if (grp.ExecutablePath == null && exePath != null)
                {
                    grp.ExecutablePath = exePath;
                    grp.IconImage ??= GetCachedIcon(exePath);
                }
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        // Cleanup exited PIDs
        foreach (var deadPid in _prevProcs.Keys.Where(k => !alivePids.Contains(k)).ToList())
        {
            _prevProcs.Remove(deadPid);
        }

        snap.ExplorerHandles = explorerHandles;
        snap.ExplorerProcessCount = explorerCount;

        // 5. Compute Scores
        ComputeScores(snap, groups.Values);

        snap.ProcessGroups = groups.Values
            .OrderByDescending(g => g.LagScore)
            .ThenByDescending(g => g.RamBytes + g.PagefileBytes)
            .ToList();

        return snap;
    }

    private void ComputeScores(SystemSnapshot snap, IEnumerable<ProcessGroupInfo> groups)
    {
        // RAM & Pagefile score (0-100)
        double ramUsedPct = 100.0 - snap.RamFreePercent;
        double commitRatio = snap.PagefileLimitBytes > 0
            ? (snap.PagefileUsedBytes * 100.0 / snap.PagefileLimitBytes)
            : ramUsedPct;
        snap.RamScore = (int)Math.Clamp(Math.Round(ramUsedPct * 0.6 + commitRatio * 0.4), 0, 100);

        // Handles & Explorer score (0-100)
        // Explorer > 5000 handles or Total > 250k handles indicates noticeable shell lag
        double expScore = Math.Clamp((snap.ExplorerHandles - 1000) / 6000.0 * 100.0, 0, 100);
        double totalHandleScore = Math.Clamp((snap.TotalHandles - 60000) / 300000.0 * 100.0, 0, 100);
        snap.HandlesScore = (int)Math.Clamp(Math.Round(expScore * 0.55 + totalHandleScore * 0.45), 0, 100);

        // CPU score (0-100) - catches single-core bottleneck
        double cpuWeighted = snap.CpuTotalPercent * 0.45 + snap.CpuMaxCorePercent * 0.55;
        snap.CpuScore = (int)Math.Clamp(Math.Round(cpuWeighted), 0, 100);

        // NVMe SSD & GPU score (0-100)
        double diskScore = Math.Clamp(snap.DiskLatencyMs * 4.0, 0, 100); // 25ms avg latency = 100
        double vramPct = snap.VramTotalBytes > 0 ? (snap.VramUsedBytes * 100.0 / snap.VramTotalBytes) : 0;
        // Moderate VRAM usage (apps/browsers caching GPU resources) is normal and does not stutter;
        // real contention only shows up as usage approaches exhaustion, so score it from 75% up.
        double vramPressureScore = Math.Clamp((vramPct - 75.0) * 4.0, 0, 100);
        snap.DiskGpuScore = (int)Math.Clamp(Math.Round(Math.Max(diskScore, vramPressureScore)), 0, 100);

        // Overall Lag Score
        snap.OverallLagScore = (int)Math.Clamp(Math.Round(
            snap.RamScore * 0.34 +
            snap.HandlesScore * 0.24 +
            snap.CpuScore * 0.26 +
            snap.DiskGpuScore * 0.16), 0, 100);
        snap.OverallSeverity = ToSeverity(snap.OverallLagScore);

        // Per-app Lag Score
        double totalRamGb = Math.Max(1.0, snap.RamTotalBytes / (1024.0 * 1024.0 * 1024.0));
        foreach (var g in groups)
        {
            double ramGb = g.RamBytes / (1024.0 * 1024.0 * 1024.0);
            double pfGb = g.PagefileBytes / (1024.0 * 1024.0 * 1024.0);
            double memScore = ((ramGb + pfGb * 0.7) / totalRamGb) * 260.0;
            double handleScore = Math.Clamp(g.Handles / 25000.0 * 35.0, 0, 35);
            double cpuScore = Math.Clamp(g.CpuPercent * 1.4, 0, 45);
            double diskScoreApp = Math.Clamp((g.DiskIoBytesPerSec / (1024.0 * 1024.0)) * 0.5, 0, 30);

            g.LagScore = (int)Math.Clamp(Math.Round(memScore + handleScore + cpuScore + diskScoreApp), 0, 100);
            g.Severity = ToSeverity(g.LagScore);
        }
    }

    public static LagSeverity ToSeverity(int score) => score switch
    {
        >= 80 => LagSeverity.Severe,
        >= 60 => LagSeverity.Lagging,
        >= 40 => LagSeverity.Normal,
        _ => LagSeverity.Light
    };

    private string ResolveFriendlyName(string rawName, string? exePath)
    {
        if (KnownAppNames.TryGetValue(rawName, out var known))
            return known;

        if (!string.IsNullOrEmpty(exePath))
        {
            if (_friendlyNameCache.TryGetValue(exePath, out var cached))
                return cached;

            try
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                {
                    string desc = info.FileDescription.Trim();
                    if (desc.Length <= 34)
                    {
                        _friendlyNameCache[exePath] = desc;
                        return desc;
                    }
                }
            }
            catch { }

            _friendlyNameCache[exePath] = rawName;
        }

        return char.ToUpper(rawName[0]) + rawName[1..];
    }

    private static AppCategory ClassifyProcess(string rawName, string? exePath)
    {
        if (SystemProcessNames.Contains(rawName))
            return AppCategory.System;

        if (!string.IsNullOrEmpty(exePath))
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (exePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                return AppCategory.System;
        }

        return AppCategory.UserApp;
    }

    private Image? GetCachedIcon(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return null;
        if (_iconCache.TryGetValue(exePath, out var cached)) return cached;

        Image? img = null;
        try
        {
            if (File.Exists(exePath))
            {
                using var ico = Icon.ExtractAssociatedIcon(exePath);
                if (ico != null)
                {
                    img = new Bitmap(ico.ToBitmap(), new Size(20, 20));
                }
            }
        }
        catch { }

        if (_iconCache.Count < 250)
            _iconCache[exePath] = img;

        return img;
    }

    public void Dispose()
    {
        _totalCpuCounter?.Dispose();
        _diskLatencyCounter?.Dispose();
        foreach (var c in _coreCounters) c.Dispose();
        foreach (var c in _gpuVramCounters) c.Dispose();
        foreach (var img in _iconCache.Values) img?.Dispose();
        _iconCache.Clear();
    }
}
