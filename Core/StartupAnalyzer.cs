using System.Diagnostics;
using Microsoft.Win32;

namespace frm_lag_doctor.Core;

public static class StartupAnalyzer
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunWowSubKey = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static List<StartupAppInfo> ScanStartupApps(SystemSnapshot? latestSnapshot, bool isEnglish)
    {
        var list = new List<StartupAppInfo>();

        ReadRegistryRun(Registry.CurrentUser, "HKCU", RunSubKey, ApprovedRunSubKey, list);
        ReadRegistryRun(Registry.LocalMachine, "HKLM", RunSubKey, ApprovedRunSubKey, list);
        ReadRegistryRun(Registry.LocalMachine, "HKLM (32-bit)", RunWowSubKey, ApprovedRunSubKey, list);
        ReadStartupFolder(Environment.SpecialFolder.Startup, "Startup Folder", list);
        ReadTaskScheduler(list);

        // Cross-reference with currently running process groups
        if (latestSnapshot != null)
        {
            foreach (var item in list)
            {
                string exeName = Path.GetFileNameWithoutExtension(item.ExecutablePath);
                var match = latestSnapshot.ProcessGroups.FirstOrDefault(g =>
                    (!string.IsNullOrEmpty(item.ExecutablePath) &&
                     !string.IsNullOrEmpty(g.ExecutablePath) &&
                     g.ExecutablePath.Equals(item.ExecutablePath, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(exeName) &&
                     (g.AppName.Equals(exeName, StringComparison.OrdinalIgnoreCase) ||
                      g.AppName.Contains(exeName, StringComparison.OrdinalIgnoreCase))));

                if (match != null)
                {
                    item.IsRunning = true;
                    item.RunningRamBytes = match.RamBytes;
                    item.RunningHandles = match.Handles;
                    item.RunningCpuPercent = match.CpuPercent;
                    item.LagImpactScore = match.LagScore;
                    item.ImpactSummary = match.LagScore >= 60
                        ? (isEnglish ? "High impact - causing lag" : "Nặng - đang gây lag")
                        : match.LagScore >= 30
                            ? (isEnglish ? "Moderate background load" : "Tải nền trung bình")
                            : (isEnglish ? "Light impact" : "Nhẹ");
                }
                else
                {
                    item.IsRunning = false;
                    item.LagImpactScore = item.IsEnabled ? 5 : 0;
                    item.ImpactSummary = item.IsEnabled
                        ? (isEnglish ? "Not currently running" : "Không chạy nền lúc này")
                        : (isEnglish ? "Disabled" : "Đã tắt");
                }
            }
        }

        return list
            .OrderByDescending(x => x.LagImpactScore)
            .ThenByDescending(x => x.RunningRamBytes)
            .ThenBy(x => x.Name)
            .ToList();
    }

    private static void ReadRegistryRun(RegistryKey root, string hiveLabel, string subKeyPath, string approvedPath, List<StartupAppInfo> output)
    {
        try
        {
            using var key = root.OpenSubKey(subKeyPath, false);
            if (key == null) return;

            using var approvedKey = root.OpenSubKey(approvedPath, false);

            foreach (var valueName in key.GetValueNames())
            {
                var cmd = key.GetValue(valueName)?.ToString();
                if (string.IsNullOrWhiteSpace(cmd)) continue;

                bool enabled = true;
                if (approvedKey?.GetValue(valueName) is byte[] bytes && bytes.Length >= 1)
                {
                    // Windows StartupApproved: 0x02 or 0x06 = enabled; 0x03 or 0x07 = disabled
                    enabled = bytes[0] % 2 == 0;
                }

                output.Add(new StartupAppInfo
                {
                    Name = valueName,
                    Command = cmd,
                    ExecutablePath = ExtractExePath(cmd),
                    Source = hiveLabel,
                    RegistryHive = root == Registry.CurrentUser ? "HKCU" : "HKLM",
                    RegistrySubKey = subKeyPath,
                    IsEnabled = enabled
                });
            }
        }
        catch { }
    }

    private static void ReadStartupFolder(Environment.SpecialFolder folder, string sourceLabel, List<StartupAppInfo> output)
    {
        try
        {
            string dir = Environment.GetFolderPath(folder);
            if (!Directory.Exists(dir)) return;

            foreach (var file in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (ext.Equals(".ini", StringComparison.OrdinalIgnoreCase)) continue;

                output.Add(new StartupAppInfo
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Command = file,
                    ExecutablePath = file,
                    Source = sourceLabel,
                    IsEnabled = true
                });
            }
        }
        catch { }
    }

    private const string TaskSchedulerSourceLabel = "Task Scheduler";

    private static void ReadTaskScheduler(List<StartupAppInfo> output)
    {
        try
        {
            Type? schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType == null) return;

            dynamic? service = Activator.CreateInstance(schedulerType);
            if (service == null) return;

            service.Connect();
            EnumerateTaskFolder(service.GetFolder(@"\"), output);
        }
        catch { }
    }

    private static void EnumerateTaskFolder(dynamic folder, List<StartupAppInfo> output)
    {
        try
        {
            foreach (dynamic task in folder.GetTasks(1)) // 1 = include hidden tasks
            {
                try
                {
                    if (!(bool)task.Enabled) continue;

                    dynamic triggers = task.Definition.Triggers;
                    bool runsAtLogonOrBoot = false;
                    int triggerCount = (int)triggers.Count;
                    for (int i = 1; i <= triggerCount; i++)
                    {
                        int triggerType = (int)triggers[i].Type;
                        // TASK_TRIGGER_BOOT = 8, TASK_TRIGGER_LOGON = 9
                        if (triggerType == 8 || triggerType == 9)
                        {
                            runsAtLogonOrBoot = true;
                            break;
                        }
                    }
                    if (!runsAtLogonOrBoot) continue;

                    dynamic actions = task.Definition.Actions;
                    if ((int)actions.Count < 1) continue;

                    dynamic action = actions[1];
                    if ((int)action.Type != 0) continue; // TASK_ACTION_EXEC

                    string exePath = (string?)action.Path ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(exePath)) continue;
                    string args = (string?)action.Arguments ?? string.Empty;

                    output.Add(new StartupAppInfo
                    {
                        Name = (string)task.Name,
                        Command = string.IsNullOrEmpty(args) ? exePath : $"{exePath} {args}",
                        ExecutablePath = exePath,
                        Source = TaskSchedulerSourceLabel,
                        RegistrySubKey = (string)task.Path,
                        IsEnabled = true
                    });
                }
                catch { }
            }

            foreach (dynamic subFolder in folder.GetFolders(0))
            {
                EnumerateTaskFolder(subFolder, output);
            }
        }
        catch { }
    }

    private static bool TrySetTaskSchedulerEnabled(StartupAppInfo item, bool enable, out string error)
    {
        error = string.Empty;
        try
        {
            Type? schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType == null)
            {
                error = "Task Scheduler COM service is unavailable.";
                return false;
            }

            dynamic? service = Activator.CreateInstance(schedulerType);
            if (service == null)
            {
                error = "Task Scheduler COM service is unavailable.";
                return false;
            }

            service.Connect();
            string folderPath = item.RegistrySubKey.Contains('\\')
                ? item.RegistrySubKey[..item.RegistrySubKey.LastIndexOf('\\')]
                : @"\";
            dynamic folder = service.GetFolder(string.IsNullOrEmpty(folderPath) ? @"\" : folderPath);
            dynamic task = folder.GetTask(item.Name);
            task.Enabled = enable;
            item.IsEnabled = enable;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool TrySetStartupEnabled(StartupAppInfo item, bool enable, out string error)
    {
        error = string.Empty;

        if (item.Source == TaskSchedulerSourceLabel)
        {
            return TrySetTaskSchedulerEnabled(item, enable, out error);
        }

        if (string.IsNullOrEmpty(item.RegistryHive))
        {
            error = "Startup folder items cannot be toggled via registry.";
            return false;
        }

        try
        {
            RegistryKey root = item.RegistryHive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
            using var approvedKey = root.CreateSubKey(ApprovedRunSubKey, true);
            byte[] data = new byte[12];
            data[0] = enable ? (byte)0x02 : (byte)0x03;
            approvedKey.SetValue(item.Name, data, RegistryValueKind.Binary);
            item.IsEnabled = enable;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Cần quyền Administrator để thay đổi mục HKLM này.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private const string AutoStartValueName = "LagDoctor";

    /// <summary>Whether LagDoctor itself is registered to launch at Windows logon (HKCU Run key, pointing at the current exe with --tray).</summary>
    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, false);
            string? cmd = key?.GetValue(AutoStartValueName)?.ToString();
            return !string.IsNullOrEmpty(cmd) && cmd.Contains(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetAutoStart(bool enable, out string error)
    {
        error = string.Empty;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunSubKey, true);
            if (enable)
                key.SetValue(AutoStartValueName, $"\"{Application.ExecutablePath}\" --tray", RegistryValueKind.String);
            else
                key.DeleteValue(AutoStartValueName, false);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string ExtractExePath(string command)
    {
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1) return trimmed[1..endQuote];
        }

        int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
        {
            return trimmed[..(exeIdx + 4)].Trim('"');
        }

        int spaceIdx = trimmed.IndexOf(' ');
        return spaceIdx > 0 ? trimmed[..spaceIdx] : trimmed;
    }
}
