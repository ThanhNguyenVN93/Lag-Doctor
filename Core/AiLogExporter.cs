using System.Text;

namespace frm_lag_doctor.Core;

public static class AiLogExporter
{
    public static string BuildDiagnosticPrompt(SystemSnapshot snap, List<StartupAppInfo> startups)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# LagDoctor Diagnostic Snapshot (Windows)");
        sb.AppendLine($"- Timestamp: {snap.Timestamp:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"- Overall Lag Score: {snap.OverallLagScore}/100 ({snap.OverallSeverity})");
        sb.AppendLine();

        sb.AppendLine("## 1. 4 Bottleneck Pillars");
        sb.AppendLine($"- RAM & Pagefile: {snap.RamScore}/100 | Free RAM: {snap.RamFreePercent:F1}% ({FormatGb(snap.RamAvailableBytes)} / {FormatGb(snap.RamTotalBytes)}) | Commit/Pagefile: {FormatGb(snap.PagefileUsedBytes)} / {FormatGb(snap.PagefileLimitBytes)}");
        sb.AppendLine($"- Handles & Explorer: {snap.HandlesScore}/100 | Total Handles: {snap.TotalHandles:N0} | explorer.exe Handles: {snap.ExplorerHandles:N0} ({snap.ExplorerProcessCount} proc)");
        sb.AppendLine($"- CPU ({snap.CpuCoreCount} Cores): {snap.CpuScore}/100 | Total: {snap.CpuTotalPercent:F1}% | Max Single Core: {snap.CpuMaxCorePercent:F1}%");
        sb.AppendLine($"- Storage & GPU: {snap.DiskGpuScore}/100 | Disk Latency: {snap.DiskLatencyMs:F1} ms | VRAM: {FormatGb(snap.VramUsedBytes)} / {FormatGb(snap.VramTotalBytes)}");
        sb.AppendLine();

        sb.AppendLine("## 2. Top 15 Process Groups by Lag Score");
        sb.AppendLine("| App | Type | Procs | LagScore | RAM (MB) | Pagefile (MB) | Handles | CPU % | Disk I/O |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var g in snap.ProcessGroups.Take(15))
        {
            double ramMb = g.RamBytes / (1024.0 * 1024.0);
            double pfMb = g.PagefileBytes / (1024.0 * 1024.0);
            double ioKb = g.DiskIoBytesPerSec / 1024.0;
            sb.AppendLine($"| {g.AppName} | {g.Category} | {g.ChildCount} | {g.LagScore}/100 | {ramMb:N0} | {pfMb:N0} | {g.Handles:N0} | {g.CpuPercent:F1}% | {ioKb:N0} KB/s |");
        }
        sb.AppendLine();

        var activeStartups = startups.Where(s => s.IsEnabled && s.IsRunning).Take(15).ToList();
        if (activeStartups.Count > 0)
        {
            sb.AppendLine("## 3. Enabled Startup Apps Currently Running");
            foreach (var s in activeStartups)
            {
                sb.AppendLine($"- {s.Name} ({s.Source}): RAM {s.RunningRamBytes / (1024 * 1024):N0} MB | Handles {s.RunningHandles:N0} | Impact {s.LagImpactScore}/100");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## Prompt for AI");
        sb.AppendLine("Dựa vào snapshot thực tế ở trên, hãy phân tích nguyên nhân gốc rễ đang gây lag/khựng máy (không đề xuất dọn rác hay dọn registry bừa bãi) và đưa ra các bước xử lý cụ thể, an toàn nhất.");
        return sb.ToString();
    }

    private static string FormatGb(long bytes)
    {
        if (bytes <= 0) return "0 GB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
    }
}
