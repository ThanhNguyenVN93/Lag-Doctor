namespace frm_lag_doctor.Core;

public enum AppCategory
{
    UserApp,
    System
}

public enum LagSeverity
{
    Light,      // Nhẹ (0-39)
    Normal,     // Bình thường (40-59)
    Lagging,    // Gây lag / Lag nhẹ (60-79)
    Severe      // Lag rất nặng (80-100)
}

public class ProcessGroupInfo
{
    public string AppName { get; set; } = string.Empty;
    public AppCategory Category { get; set; }
    public int ChildCount { get; set; }
    public int LagScore { get; set; }
    public LagSeverity Severity { get; set; }
    public long RamBytes { get; set; }
    public long PagefileBytes { get; set; }
    public int Handles { get; set; }
    public double CpuPercent { get; set; }
    public double DiskIoBytesPerSec { get; set; }
    public string? ExecutablePath { get; set; }
    public Image? IconImage { get; set; }
    public List<int> Pids { get; set; } = new();
}

public class SystemSnapshot
{
    public DateTime Timestamp { get; set; }
    public int ScanCount { get; set; }

    // RAM & Pagefile
    public long RamTotalBytes { get; set; }
    public long RamAvailableBytes { get; set; }
    public double RamFreePercent => RamTotalBytes > 0 ? (RamAvailableBytes * 100.0 / RamTotalBytes) : 0;
    public long PagefileUsedBytes { get; set; }
    public long PagefileLimitBytes { get; set; }

    // Handles & Explorer
    public int TotalHandles { get; set; }
    public int ExplorerHandles { get; set; }
    public int ExplorerProcessCount { get; set; }

    // CPU
    public int CpuCoreCount { get; set; }
    public double CpuTotalPercent { get; set; }
    public double CpuMaxCorePercent { get; set; }

    // NVMe SSD & GPU
    public double DiskLatencyMs { get; set; }
    public long VramUsedBytes { get; set; }
    public long VramTotalBytes { get; set; }

    // Power Plan / CPU throttle
    public Guid? ActivePowerSchemeGuid { get; set; }
    public uint CpuMaxMhz { get; set; }
    public uint CpuMhzLimit { get; set; }

    // Scores (0-100)
    public int RamScore { get; set; }
    public int HandlesScore { get; set; }
    public int CpuScore { get; set; }
    public int DiskGpuScore { get; set; }
    public int OverallLagScore { get; set; }
    public LagSeverity OverallSeverity { get; set; }

    public List<ProcessGroupInfo> ProcessGroups { get; set; } = new();
}

public class StartupAppInfo
{
    public string Name { get; set; } = string.Empty;
    public string Command { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string RegistryHive { get; set; } = string.Empty;
    public string RegistrySubKey { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public bool IsRunning { get; set; }
    public long RunningRamBytes { get; set; }
    public int RunningHandles { get; set; }
    public double RunningCpuPercent { get; set; }
    public int LagImpactScore { get; set; }
    public string ImpactSummary { get; set; } = string.Empty;
}

public enum FixActionType
{
    TrimWorkingSets,
    RestartExplorer,
    LowerHighCpuPriority,
    KillHeavyApp,
    SwitchHighPerformancePower
}

public class FixRecommendation
{
    public FixActionType ActionType { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string TargetApp { get; set; } = string.Empty;
    public List<int> TargetPids { get; set; } = new();
    public int SeverityScore { get; set; }
    public bool Selected { get; set; } = true;
}
