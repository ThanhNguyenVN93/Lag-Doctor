using System.Diagnostics;

namespace frm_lag_doctor.Core;

public static class FixEngine
{
    public static List<FixRecommendation> AnalyzeRecommendations(SystemSnapshot snap, bool isEnglish)
    {
        var list = new List<FixRecommendation>();

        // 1. RAM & Pagefile pressure -> Trim working sets
        if (snap.RamScore >= 55 || snap.RamFreePercent < 35)
        {
            var heavyMemApps = snap.ProcessGroups
                .Where(g => g.Category == AppCategory.UserApp && g.RamBytes > 150L * 1024 * 1024)
                .Take(8)
                .ToList();

            if (heavyMemApps.Count > 0)
            {
                list.Add(new FixRecommendation
                {
                    ActionType = FixActionType.TrimWorkingSets,
                    Title = isEnglish
                        ? "Trim unused RAM working sets of heavy apps"
                        : "Giải phóng RAM đệm (Working Set) các app đang ngốn RAM",
                    Description = isEnglish
                        ? $"Frees standby memory from {heavyMemApps.Count} heavy apps without closing them."
                        : $"Thu hồi RAM chưa dùng của {heavyMemApps.Count} app nặng mà không làm tắt app.",
                    TargetPids = heavyMemApps.SelectMany(a => a.Pids).ToList(),
                    SeverityScore = snap.RamScore,
                    Selected = true
                });
            }
        }

        // 2. Explorer handle bloat -> Restart Explorer
        if (snap.ExplorerHandles >= 3500 || snap.HandlesScore >= 60)
        {
            list.Add(new FixRecommendation
            {
                ActionType = FixActionType.RestartExplorer,
                Title = isEnglish
                    ? $"Restart Windows Explorer ({snap.ExplorerHandles:N0} handles)"
                    : $"Khởi động lại Windows Explorer ({snap.ExplorerHandles:N0} handles)",
                Description = isEnglish
                    ? "Clears leaked shell handles causing right-click freeze and slow folder opening."
                    : "Xả handle bị rò rỉ gây đơ chuột phải và mở thư mục chậm.",
                TargetApp = "explorer",
                SeverityScore = snap.HandlesScore,
                Selected = snap.ExplorerHandles >= 4000
            });
        }

        // 3. High CPU / High Lag user apps -> Lower priority (safe) or Kill (unchecked)
        var cpuHogs = snap.ProcessGroups
            .Where(g => g.Category == AppCategory.UserApp && (g.CpuPercent >= 20 || g.LagScore >= 75))
            .Take(3)
            .ToList();

        foreach (var hog in cpuHogs)
        {
            list.Add(new FixRecommendation
            {
                ActionType = FixActionType.LowerHighCpuPriority,
                Title = isEnglish
                    ? $"Lower CPU priority of {hog.AppName} (Lag {hog.LagScore}/100)"
                    : $"Hạ mức ưu tiên CPU của {hog.AppName} (Lag {hog.LagScore}/100)",
                Description = isEnglish
                    ? "Sets priority to BelowNormal so mouse, keyboard, and audio stay responsive."
                    : "Đưa về BelowNormal để chuột, phím và âm thanh không bị giật.",
                TargetApp = hog.AppName,
                TargetPids = hog.Pids.ToList(),
                SeverityScore = hog.LagScore,
                Selected = hog.CpuPercent >= 25
            });

            list.Add(new FixRecommendation
            {
                ActionType = FixActionType.KillHeavyApp,
                Title = isEnglish
                    ? $"Force close {hog.AppName} ({hog.RamBytes / (1024 * 1024):N0} MB RAM)"
                    : $"Đóng hẳn {hog.AppName} ({hog.RamBytes / (1024 * 1024):N0} MB RAM)",
                Description = isEnglish
                    ? "Immediately terminates all processes of this app (unsaved work may be lost)."
                    : "Đóng toàn bộ process con của app này ngay lập tức (lưu ý dữ liệu chưa lưu).",
                TargetApp = hog.AppName,
                TargetPids = hog.Pids.ToList(),
                SeverityScore = hog.LagScore,
                Selected = false
            });
        }

        // 4. Power Plan throttling CPU -> Switch to High performance
        if (snap.ActivePowerSchemeGuid.HasValue
            && snap.ActivePowerSchemeGuid.Value != NativeInterop.PowerPlanHighPerformance
            && snap.CpuMaxMhz > 0 && snap.CpuMhzLimit < snap.CpuMaxMhz)
        {
            int throttlePercent = (int)(100 - (snap.CpuMhzLimit * 100.0 / snap.CpuMaxMhz));
            if (throttlePercent >= 5)
            {
                list.Add(new FixRecommendation
                {
                    ActionType = FixActionType.SwitchHighPerformancePower,
                    Title = isEnglish
                        ? $"Switch to High performance power plan (CPU capped {throttlePercent}%)"
                        : $"Đổi sang Power Plan Hiệu suất cao (CPU đang bị giới hạn {throttlePercent}%)",
                    Description = isEnglish
                        ? $"Current plan limits CPU to {snap.CpuMhzLimit}MHz of {snap.CpuMaxMhz}MHz max, causing avoidable stutter."
                        : $"Plan hiện tại giới hạn CPU ở {snap.CpuMhzLimit}MHz trên tối đa {snap.CpuMaxMhz}MHz, gây giật không cần thiết.",
                    SeverityScore = Math.Min(100, throttlePercent * 2),
                    Selected = throttlePercent >= 15
                });
            }
        }

        return list;
    }

    public static List<string> ExecuteFixes(IEnumerable<FixRecommendation> actions, bool isEnglish)
    {
        var results = new List<string>();

        foreach (var act in actions.Where(a => a.Selected))
        {
            switch (act.ActionType)
            {
                case FixActionType.TrimWorkingSets:
                {
                    int trimmed = 0;
                    foreach (int pid in act.TargetPids)
                    {
                        IntPtr h = NativeInterop.OpenProcess(NativeInterop.PROCESS_SET_QUOTA | NativeInterop.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                        if (h != IntPtr.Zero)
                        {
                            try
                            {
                                if (NativeInterop.EmptyWorkingSet(h)) trimmed++;
                            }
                            finally
                            {
                                NativeInterop.CloseHandle(h);
                            }
                        }
                    }
                    results.Add(FormatResult(trimmed, act.TargetPids.Count, isEnglish,
                        okEn: n => $"[OK] Trimmed working set on {n} processes.",
                        okVi: n => $"[OK] Đã giải phóng RAM đệm cho {n} process.",
                        failEn: "[FAILED] Could not trim — process may be protected or owned by another user (needs Admin).",
                        failVi: "[THẤT BẠI] Không giải phóng được RAM — process có thể được Windows bảo vệ hoặc thuộc user khác (cần quyền Admin)."));
                    break;
                }

                case FixActionType.RestartExplorer:
                {
                    try
                    {
                        foreach (var p in Process.GetProcessesByName("explorer"))
                        {
                            try { p.Kill(); } catch { }
                            finally { p.Dispose(); }
                        }
                        Thread.Sleep(500);
                        Process.Start("explorer.exe");
                        results.Add(isEnglish
                            ? "[OK] Restarted Windows Explorer."
                            : "[OK] Đã khởi động lại Windows Explorer.");
                    }
                    catch (Exception ex)
                    {
                        results.Add($"[ERR] Explorer: {ex.Message}");
                    }
                    break;
                }

                case FixActionType.LowerHighCpuPriority:
                {
                    int changed = 0;
                    foreach (int pid in act.TargetPids)
                    {
                        try
                        {
                            using var p = Process.GetProcessById(pid);
                            p.PriorityClass = ProcessPriorityClass.BelowNormal;
                            changed++;
                        }
                        catch { }
                    }
                    results.Add(FormatResult(changed, act.TargetPids.Count, isEnglish,
                        okEn: n => $"[OK] Lowered priority for {act.TargetApp} ({n} processes).",
                        okVi: n => $"[OK] Đã hạ ưu tiên CPU cho {act.TargetApp} ({n} process).",
                        failEn: $"[FAILED] Could not lower priority for {act.TargetApp} — it may be protected or owned by another user (needs Admin).",
                        failVi: $"[THẤT BẠI] Không hạ được ưu tiên CPU cho {act.TargetApp} — process có thể được Windows bảo vệ hoặc thuộc user khác (cần quyền Admin)."));
                    break;
                }

                case FixActionType.KillHeavyApp:
                {
                    int killed = 0;
                    foreach (int pid in act.TargetPids)
                    {
                        try
                        {
                            using var p = Process.GetProcessById(pid);
                            p.Kill();
                            killed++;
                        }
                        catch { }
                    }
                    results.Add(FormatResult(killed, act.TargetPids.Count, isEnglish,
                        okEn: n => $"[OK] Closed {act.TargetApp} ({n} processes).",
                        okVi: n => $"[OK] Đã đóng {act.TargetApp} ({n} process).",
                        failEn: $"[FAILED] Could not close {act.TargetApp} — Windows protects this process (common for System/svchost), or it's owned by another user (needs Admin).",
                        failVi: $"[THẤT BẠI] Không đóng được {act.TargetApp} — Windows bảo vệ process này (thường gặp ở System/svchost), hoặc thuộc user khác (cần quyền Admin)."));
                    break;
                }

                case FixActionType.SwitchHighPerformancePower:
                {
                    bool ok = NativeInterop.SetActivePowerScheme(NativeInterop.PowerPlanHighPerformance);
                    results.Add(ok
                        ? (isEnglish ? "[OK] Switched to High performance power plan." : "[OK] Đã đổi sang Power Plan Hiệu suất cao.")
                        : "[ERR] Power Plan: could not switch scheme.");
                    break;
                }
            }
        }

        return results;
    }

    // Reports [OK] only when at least one targeted process actually succeeded; otherwise [FAILED]
    // with a reason, instead of a silent "[OK] ... (0 processes)" that looks like success at a
    // glance but did nothing — the usual cause is a protected/System process or one owned by
    // another user, which needs Admin (see Program.cs's try-elevate-with-fallback).
    private static string FormatResult(int succeeded, int total, bool isEnglish,
        Func<int, string> okEn, Func<int, string> okVi, string failEn, string failVi)
    {
        if (succeeded > 0) return isEnglish ? okEn(succeeded) : okVi(succeeded);
        return isEnglish ? failEn : failVi;
    }
}
