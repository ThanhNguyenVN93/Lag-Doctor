namespace frm_lag_doctor.Core;

/// <summary>
/// Launches the sibling "System Monitor" HUD app. The two tools stay separate processes
/// (System Monitor needs Admin + a kernel sensor driver for live temps/power; LagDoctor
/// stays unprivileged and lightweight) but are cross-linked for convenience: once the user
/// points this at the right exe, the path is remembered.
/// </summary>
public static class AppLinker
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LagDoctor", "settings.cfg");

    private const string SystemMonitorKey = "SystemMonitorPath";

    private static readonly string[] CommonCandidates =
    {
        @"C:\Program Files\System Monitor\System Monitor.exe",
        @"C:\Program Files (x86)\System Monitor\System Monitor.exe",
    };

    public static string? FindSystemMonitorExe()
    {
        string? saved = ReadSetting(SystemMonitorKey);
        if (!string.IsNullOrEmpty(saved) && File.Exists(saved))
            return saved;

        foreach (var candidate in CommonCandidates)
        {
            if (File.Exists(candidate))
            {
                WriteSetting(SystemMonitorKey, candidate);
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Launches System Monitor if known/found; otherwise asks the user to locate it once and remembers the choice.</summary>
    public static void LaunchOrLocateSystemMonitor(IWin32Window owner, bool isEnglish)
    {
        string? exePath = FindSystemMonitorExe();

        if (exePath == null)
        {
            using var dlg = new OpenFileDialog
            {
                Title = isEnglish ? "Locate System Monitor.exe" : "Chọn file System Monitor.exe",
                Filter = "System Monitor (*.exe)|*.exe",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(owner) != DialogResult.OK) return;
            exePath = dlg.FileName;
            WriteSetting(SystemMonitorKey, exePath);
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                isEnglish ? $"Could not launch System Monitor:\n{ex.Message}" : $"Không mở được System Monitor:\n{ex.Message}",
                "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string? ReadSetting(string key)
    {
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            foreach (var line in File.ReadAllLines(SettingsPath))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                if (line[..eq].Trim() == key) return line[(eq + 1)..].Trim();
            }
        }
        catch { }
        return null;
    }

    private static void WriteSetting(string key, string value)
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsPath);
            if (dir != null) Directory.CreateDirectory(dir);

            var lines = File.Exists(SettingsPath) ? File.ReadAllLines(SettingsPath).ToList() : new List<string>();
            int idx = lines.FindIndex(l => l.StartsWith(key + "=", StringComparison.Ordinal));
            string newLine = $"{key}={value}";
            if (idx >= 0) lines[idx] = newLine;
            else lines.Add(newLine);
            File.WriteAllLines(SettingsPath, lines);
        }
        catch { }
    }
}
