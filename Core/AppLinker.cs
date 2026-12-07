using System.Net.Http;

namespace frm_lag_doctor.Core;

/// <summary>
/// Launches the sibling "System Monitor" HUD app. The two tools stay separate processes
/// (System Monitor needs Admin + a kernel sensor driver for live temps/power; LagDoctor
/// stays unprivileged and lightweight) but are cross-linked for convenience: if System
/// Monitor isn't found locally, it's fetched automatically from its public GitHub Release
/// (no login required, since that repo's releases are public) and the path is remembered.
/// </summary>
public static class AppLinker
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LagDoctor", "settings.cfg");

    private const string SystemMonitorKey = "SystemMonitorPath";

    private static readonly string[] ExeNames =
    {
        "System Monitor.exe",
        "SystemMonitor.exe",
        "System.Monitor.exe",
    };

    private static readonly string[] CandidateDirs =
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LagDoctor", "SystemMonitor"),
        AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        @"C:\Program Files\System Monitor",
        @"C:\Program Files (x86)\System Monitor",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SystemMonitor"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "System Monitor"),
    };

    private const string SystemMonitorDownloadUrl =
        "https://github.com/ThanhNguyenVN93/System-Monitor/releases/latest/download/System.Monitor.exe";

    private static readonly string DownloadDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LagDoctor", "SystemMonitor");

    public static string? FindSystemMonitorExe()
    {
        string? saved = ReadSetting(SystemMonitorKey);
        if (!string.IsNullOrEmpty(saved) && File.Exists(saved))
            return saved;

        // 1. Already running process (uses QueryFullProcessImageName so it works even when
        //    LagDoctor is unprivileged and System Monitor is elevated).
        string? running = FindRunningExePath("System Monitor")
            ?? FindRunningExePath("SystemMonitor")
            ?? FindRunningExePath("System.Monitor");
        if (running != null)
        {
            WriteSetting(SystemMonitorKey, running);
            return running;
        }

        // 2. Auto-start registration left by a previous System Monitor run.
        string? registered = FindAutoStartExePath();
        if (registered != null)
        {
            WriteSetting(SystemMonitorKey, registered);
            return registered;
        }

        // 3. Common install, download, and user folders across all exe name variants.
        foreach (var dir in CandidateDirs)
        {
            if (string.IsNullOrEmpty(dir)) continue;
            foreach (var name in ExeNames)
            {
                string candidate = Path.Combine(dir, name);
                if (File.Exists(candidate))
                {
                    WriteSetting(SystemMonitorKey, candidate);
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? FindRunningExePath(string processName)
    {
        try
        {
            foreach (var proc in System.Diagnostics.Process.GetProcessesByName(processName))
            {
                try
                {
                    string? path = NativeInterop.GetProcessImagePath(proc.Id) ?? proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
                catch { } // e.g. Access Denied reading another user's process
                finally { proc.Dispose(); }
            }
        }
        catch { }
        return null;
    }

    private static string? FindAutoStartExePath()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
            if (key?.GetValue("FrmSysMonitor") is string raw)
            {
                string path = raw.Trim().Trim('"');
                if (File.Exists(path)) return path;
            }
        }
        catch { }

        try
        {
            var svcType = Type.GetTypeFromProgID("Schedule.Service");
            if (svcType != null)
            {
                dynamic? svc = Activator.CreateInstance(svcType);
                if (svc != null)
                {
                    svc.Connect();
                    dynamic folder = svc.GetFolder(@"\");
                    dynamic task = folder.GetTask("FrmSysMonitor");
                    foreach (dynamic action in task.Definition.Actions)
                    {
                        if (action.Type == 0) // TASK_ACTION_EXEC
                        {
                            string path = ((string?)action.Path ?? "").Trim().Trim('"');
                            if (File.Exists(path)) return path;
                        }
                    }
                }
            }
        }
        catch { }

        return null;
    }

    private static bool TrySignalRunningHud()
    {
        try
        {
            using var showSignal = EventWaitHandle.OpenExisting(@"Local\frm_sys_monitor.show");
            showSignal.Set();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Launches System Monitor if known/found; otherwise fetches it silently from its GitHub Release, remembering the path.</summary>
    public static async void LaunchOrLocateSystemMonitor(IWin32Window owner, bool isEnglish)
    {
        if (TrySignalRunningHud())
            return;

        string? exePath = FindSystemMonitorExe();
        exePath ??= await DownloadSystemMonitorAsync(owner, isEnglish);
        if (exePath == null) return;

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

    private static async Task<string?> DownloadSystemMonitorAsync(IWin32Window owner, bool isEnglish)
    {
        using var progress = new DownloadProgressForm(isEnglish);
        progress.Show(owner);
        progress.Refresh();

        try
        {
            Directory.CreateDirectory(DownloadDir);
            string destPath = Path.Combine(DownloadDir, "System.Monitor.exe");
            string tempPath = destPath + ".download";

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var resp = await http.GetAsync(SystemMonitorDownloadUrl, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            using (var fs = File.Create(tempPath))
            using (var httpStream = await resp.Content.ReadAsStreamAsync())
                await httpStream.CopyToAsync(fs);

            File.Move(tempPath, destPath, overwrite: true);
            WriteSetting(SystemMonitorKey, destPath);
            return destPath;
        }
        catch (Exception ex)
        {
            progress.Hide();
            var result = MessageBox.Show(owner,
                isEnglish
                    ? $"Could not auto-download System Monitor:\n{ex.Message}\n\nLocate the file manually instead?"
                    : $"Không tự tải được System Monitor:\n{ex.Message}\n\nChọn file thủ công thay thế?",
                "LagDoctor", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (result != DialogResult.Yes) return null;

            using var dlg = new OpenFileDialog
            {
                Title = isEnglish ? "Locate System Monitor.exe" : "Chọn file System Monitor.exe",
                Filter = "System Monitor (*.exe)|*.exe",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
            WriteSetting(SystemMonitorKey, dlg.FileName);
            return dlg.FileName;
        }
        finally
        {
            progress.Close();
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

    /// <summary>Tiny borderless "downloading..." indicator shown while fetching the companion app.</summary>
    private sealed class DownloadProgressForm : Form
    {
        public DownloadProgressForm(bool isEnglish)
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(320, 90);
            Text = "LagDoctor";
            TopMost = true;

            var label = new Label
            {
                Text = isEnglish ? "Downloading System Monitor…" : "Đang tải System Monitor…",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 40
            };
            var bar = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 30,
                Dock = DockStyle.Bottom,
                Height = 20,
                Margin = new Padding(12)
            };
            Controls.Add(bar);
            Controls.Add(label);
        }
    }
}
