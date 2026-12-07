# PROGRESS.md — LagDoctor (`frm_lag_doctor`)

## Current State (2026-12-07)
- **Status:** MVP complete, builds with `0 Warning(s), 0 Error(s)` on `.NET 10` (`Release`), smoke-tested at `~34.4 MB` RAM.
- **Implemented:**
  - `Core/TelemetryEngine.cs` & `Core/NativeInterop.cs`: Live capture of RAM/Pagefile, Total Handles & `explorer.exe` handles, Per-core CPU + Total CPU, Disk latency (ms) & GPU VRAM, grouped process table with extracted icons and Lag Score (0–100).
  - `Core/StartupAnalyzer.cs`: Scans Registry Run keys + Startup folder + `StartupApproved`, correlates with running processes, supports safe Enable/Disable toggle.
  - `Core/FixEngine.cs` & `UI/FixDialog.cs`: Targeted fixes (`EmptyWorkingSet`, restart `explorer.exe`, lower CPU priority to `BelowNormal`, optional kill).
  - `Core/AiLogExporter.cs`: Markdown snapshot generator copied to clipboard / saved to `.md`.
  - `MainForm.cs` & `UI/ThemeControls.cs`: Dark dashboard UI with 4 clickable metric cards, 5-bar `LagScoreEqualizerPanel`, `Quét nhanh` / `Quét kỹ 60s`, process filters/search, context menu, and `VIE`/`ENG` toggle.
- **Interactive UI Prototype:** Saved in Antigravity conversation artifact `lag_doctor_ui_prototype.html`.

## Next Potential Enhancements
- Add optional 60-second peak/average summary report when `Deep Scan 60s` finishes.
- Add app icon (`app.ico`) and GitHub Actions release workflow (matching `frm_sys_monitor` / `frm_CAMLogCleaner`).
- Add Task Scheduler startup items to `StartupAnalyzer.cs`.
- Fine-tune Lag Score weights & thresholds on low-RAM (2–4 GB) test machines.
