# CLAUDE.md — Project Guidelines for LagDoctor (`frm_lag_doctor`)

Shared context and engineering rules for both **Claude Code** and **Antigravity**.

## 1. Product Philosophy (Strict)
- **Real-time Lag Diagnostics & Targeted Fix ONLY.**
- **DO NOT** add junk file cleaners, temp cleaners, registry cleaners, or blind Windows service/setting disablers.
- Every diagnosis and fix must be backed by **live machine telemetry** (RAM/Pagefile, Handles & `explorer.exe`, Per-core CPU, Disk Latency & GPU VRAM, Process groups, Startup impact).
- Must stay ultra-lightweight (~25–45 MB RAM) so even **2 GB RAM machines** can run it smoothly. Do **NOT** introduce Electron, WebView2, or local LLM runtimes inside this app.

## 2. Tech Stack & Architecture
- **Framework:** C# WinForms on `.NET 10` (`net10.0-windows`, `x64`).
- **Dependencies:** Pure WinForms + GDI+ custom controls + `System.Management` + Win32 P/Invoke (`kernel32.dll`, `psapi.dll`, PDH `PerformanceCounter`). Avoid heavy UI frameworks.
- **Directory Layout:**
  - `Program.cs`, `MainForm.cs` — Entry point and main dashboard UI (2 tabs: `Lag Doctor & Fix`, `Startup Check & Optimize`, VIE/ENG toggle).
  - `Core/Models.cs` — Snapshots, ProcessGroupInfo, StartupAppInfo, FixRecommendation.
  - `Core/NativeInterop.cs` — Win32 P/Invoke (`GlobalMemoryStatusEx`, `GetPerformanceInfo`, `GetProcessMemoryInfo`, `GetProcessIoCounters`, `GetProcessHandleCount`, `EmptyWorkingSet`).
  - `Core/TelemetryEngine.cs` — Real-time metrics collection, process grouping, and Lag Score (0–100) calculation.
  - `Core/StartupAnalyzer.cs` — Reads `HKCU`/`HKLM` Run + Startup folder + `StartupApproved`, cross-references with live process usage.
  - `Core/FixEngine.cs` — Safe targeted fixes (trim working set, restart `explorer.exe`, lower CPU priority, optional kill).
  - `Core/AiLogExporter.cs` — Generates Markdown diagnostic snapshot for external AI analysis.
  - `UI/ThemeControls.cs` — Double-buffered dark theme controls (`DarkTheme`, `RoundedButton`, `MetricCardPanel`, `LagScoreEqualizerPanel`).
  - `UI/FixDialog.cs` — Modal dialog to review and apply targeted fixes.

## 3. Build & Run Commands
```powershell
dotnet build "D:\code\System_Monitor_Restore\frm_lag_doctor\frm_lag_doctor.csproj" -c Release
```
Output binary: `bin\Release\net10.0-windows\LagDoctor.exe`

## 4. Handoff Protocol Between AIs
- Read `PROGRESS.md` and run `git status` + `git log -n 5 --oneline` before starting work.
- After completing changes, update `PROGRESS.md`, verify `dotnet build -c Release`, and commit cleanly with a descriptive message so the next AI can inspect `git diff` / `git log`.
