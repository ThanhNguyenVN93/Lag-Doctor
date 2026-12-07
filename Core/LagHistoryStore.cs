using System.Globalization;

namespace frm_lag_doctor.Core;

public readonly record struct LagHistoryEntry(DateTime TimestampUtc, int OverallLagScore, int RamScore, int HandlesScore, int CpuScore, int DiskGpuScore);

/// <summary>
/// Append-only CSV log of Lag Score samples across app sessions, used to show a trend
/// over time (not just the in-memory sparkline, which resets on restart). Kept deliberately
/// simple (no DB) to stay within the app's ultra-lightweight footprint.
/// </summary>
public static class LagHistoryStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LagDoctor", "lag_history.csv");

    private const int MaxLines = 20_000; // ~2 weeks at a 1-sample/minute cadence
    private static DateTime _lastAppendUtc = DateTime.MinValue;

    public static void AppendIfDue(SystemSnapshot snap, TimeSpan minInterval)
    {
        var now = DateTime.UtcNow;
        if (now - _lastAppendUtc < minInterval) return;
        _lastAppendUtc = now;

        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (dir != null) Directory.CreateDirectory(dir);

            bool isNew = !File.Exists(FilePath);
            using var writer = new StreamWriter(FilePath, append: true);
            if (isNew) writer.WriteLine("TimestampUtc,OverallLagScore,RamScore,HandlesScore,CpuScore,DiskGpuScore");
            writer.WriteLine(string.Join(',',
                now.ToString("O", CultureInfo.InvariantCulture),
                snap.OverallLagScore, snap.RamScore, snap.HandlesScore, snap.CpuScore, snap.DiskGpuScore));
        }
        catch { /* history is best-effort, never block the live dashboard */ }

        TrimIfOversized();
    }

    private static void TrimIfOversized()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var lines = File.ReadAllLines(FilePath);
            if (lines.Length <= MaxLines + 1) return;

            var kept = new string[MaxLines + 1];
            kept[0] = lines[0];
            Array.Copy(lines, lines.Length - MaxLines, kept, 1, MaxLines);
            File.WriteAllLines(FilePath, kept);
        }
        catch { }
    }

    public static List<LagHistoryEntry> ReadEntries(TimeSpan lookback)
    {
        var result = new List<LagHistoryEntry>();
        try
        {
            if (!File.Exists(FilePath)) return result;
            var cutoff = DateTime.UtcNow - lookback;

            foreach (var line in File.ReadLines(FilePath).Skip(1))
            {
                var parts = line.Split(',');
                if (parts.Length != 6) continue;
                if (!DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var ts))
                    continue;
                if (ts < cutoff) continue;

                result.Add(new LagHistoryEntry(
                    ts,
                    int.Parse(parts[1], CultureInfo.InvariantCulture),
                    int.Parse(parts[2], CultureInfo.InvariantCulture),
                    int.Parse(parts[3], CultureInfo.InvariantCulture),
                    int.Parse(parts[4], CultureInfo.InvariantCulture),
                    int.Parse(parts[5], CultureInfo.InvariantCulture)));
            }
        }
        catch { }

        return result;
    }
}
