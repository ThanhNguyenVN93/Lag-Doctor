# PROGRESS.md — LagDoctor (`frm_lag_doctor`)

## Current State (2026-12-07)
- **Status:** Interactive Dark UI upgraded & verified; builds with `0 Warning(s), 0 Error(s)` on `.NET 10` (`Release`), smoke-tested at `~33.8 MB` RAM.
- **Implemented:**
  - `Core/TelemetryEngine.cs` & `Core/NativeInterop.cs`: Live capture of RAM/Pagefile, Total Handles & `explorer.exe` handles, Per-core CPU + Total CPU, Disk latency (ms) & GPU VRAM, grouped process table with extracted icons, Lag Score (0–100), and Windows DWM dark title bar support (`EnableDarkTitleBar`).
  - `Core/StartupAnalyzer.cs`: Scans Registry Run keys + Startup folder + `StartupApproved`, correlates with running processes, supports safe Enable/Disable toggle.
  - `Core/FixEngine.cs` & `UI/FixDialog.cs`: Targeted fixes (`EmptyWorkingSet`, restart `explorer.exe`, lower CPU priority to `BelowNormal`, optional kill) with interactive clickable recommendation cards and custom checkboxes.
  - `Core/AiLogExporter.cs`: Markdown snapshot generator copied to clipboard / saved to `.md`.
  - `MainForm.cs` & `UI/ThemeControls.cs`:
    - Branded dark header (`LagDoctor LIVE`), VIE/ENG toggle, and non-blocking `ToastBanner` notifications.
    - 4 interactive `MetricCardPanel`s with hover states, vector glyphs, live score sparklines, and active sort badges.
    - 5-bar `LagScoreEqualizerPanel` with rounded LED segments, severity pill, clickable dimension bars, and `Fix Now`.
    - `Deep Scan 60s` live progress bar and peak/average summary toast upon completion.
    - Process table with persistent row selection across refreshes, localized context menu, and an inline quick-action bar (`Trim RAM`, `Lower CPU`, `Restart Explorer`, `Kill App`).
    - Startup tab with `All` / `Enabled` / `Heavy` filters and live search.
  - `Core/StartupAnalyzer.cs`: Now also scans **Task Scheduler** (via late-bound `Schedule.Service` COM, no extra NuGet dependency) for tasks with a Boot or Logon trigger and an Exec action, listed alongside Run-key/Startup-folder entries with `Source = "Task Scheduler"`; Enable/Disable toggle supported for these tasks too (`task.Enabled`).
- **Interactive UI Prototype:** Saved in Antigravity conversation artifact `lag_doctor_ui_prototype.html`.

## Next Potential Enhancements
- Add app icon (`app.ico`) and GitHub Actions release workflow (matching `frm_sys_monitor` / `frm_CAMLogCleaner`).
- Fine-tune Lag Score weights & thresholds on low-RAM (2–4 GB) test machines.
