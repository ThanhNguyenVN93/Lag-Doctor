# PROGRESS.md — LagDoctor (`frm_lag_doctor`)

## Current State (2026-12-07)
- **Status:** Interactive Dark UI upgraded & verified; builds with `0 Warning(s), 0 Error(s)` on `.NET 10` (`Release`), smoke-tested at `~33.8 MB` RAM. Versioned `v1.1.0` (`<Version>` in `frm_lag_doctor.csproj`; window title reads it via `Assembly.GetExecutingAssembly().GetName().Version`).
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
  - `Core/TelemetryEngine.cs` `ComputeScores`: Fixed a Lag Score false-positive spotted from a real snapshot (16GB RAM, VRAM 7.7/16GB ≈ 48% used) — the old `DiskGpuScore` scaled linearly with raw VRAM usage % (`vramPct * 0.6`), so routine GPU memory caching by browsers/apps (normal well under capacity) inflated the "SSD/GPU" dimension even with no actual stutter. VRAM pressure now only scores once usage is within 25 points of exhaustion (`Clamp((vramPct - 75) * 4, 0, 100)`), since real GPU-memory-driven lag shows up near capacity, not at moderate usage.
  - **Fixed a real dashboard rendering bug** (reported via screenshot: only the RAM card showed up, the rest of the window was blank): `MainForm.LayoutDashboardCards()` was wired to `_cardsContainer.Resize`, but that handler is attached *after* the container's initial `Dock=Top` layout pass already ran — so the 4 `MetricCardPanel`s + `LagScoreEqualizerPanel` never got positioned and all sat stacked at their default `(0,0)`/`200x100` bounds until the user manually resized the window. Now `LayoutDashboardCards()` is also called explicitly from the `Shown` handler, once the form has its real size.
- **Interactive UI Prototype:** Saved in Antigravity conversation artifact `lag_doctor_ui_prototype.html`.

## Next Potential Enhancements
- Add `app.ico` + GitHub Actions CI/release workflow once this repo has a GitHub remote to run them against (currently no remote configured).
- Fine-tune RAM/Handles/CPU score weights & thresholds on low-RAM (2–4 GB) test machines; the VRAM-pressure fix above was the first data-driven pass, done from a single real snapshot rather than dedicated test hardware.
