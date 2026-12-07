using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using frm_lag_doctor.Core;
using frm_lag_doctor.UI;

namespace frm_lag_doctor;

public sealed class MainForm : Form
{
    private readonly TelemetryEngine _telemetry = new();
    private SystemSnapshot? _latestSnapshot;
    private List<StartupAppInfo> _startupApps = new();

    private bool _isEnglish;
    private int _activeTab; // 0 = Lag Doctor, 1 = Startup
    private bool _isDeepScanning;
    private int _deepScanSecondsLeft;
    private int _deepScanSamples;
    private int _deepScanMaxScore;
    private long _deepScanSumScore;
    private double _deepScanPeakCpu;
    private bool _isCapturing;

    // Filter & selection state
    private string _categoryFilter = "All"; // All, User, System
    private bool _highLoadOnly;
    private LagSeverity? _severityFilter; // null = all levels
    private string _selectedDimension = "RAM"; // RAM, Handles, CPU, Disk
    private string _searchQuery = string.Empty;
    private string? _selectedAppName;

    // Startup filter state
    private string _startupFilter = "All"; // All, Enabled, Heavy
    private string _startupSearchQuery = string.Empty;

    private readonly System.Windows.Forms.Timer _liveTimer = new();

    // Header controls
    private Panel _headerPanel = null!;
    private RoundedButton _btnTabLag = null!;
    private RoundedButton _btnTabStartup = null!;
    private RoundedButton _btnLangVie = null!;
    private RoundedButton _btnLangEng = null!;
    private RoundedButton _btnOpenSysMonitor = null!;
    private RoundedButton _btnAdmin = null!;
    private readonly bool _isAdmin = AdminHelper.IsRunningAsAdmin();

    // Page containers
    private Panel _pageLag = null!;
    private Panel _pageStartup = null!;

    // Lag page toolbar
    private RoundedButton _btnQuickScan = null!;
    private RoundedButton _btnDeepScan = null!;
    private Label _lblLiveStatus = null!;
    private RoundedButton _btnExportAi = null!;
    private RoundedButton _btnHistory = null!;
    private Panel _deepScanBar = null!;

    // Metric cards & Equalizer
    private Panel _cardsContainer = null!;
    private MetricCardPanel _cardRam = null!;
    private MetricCardPanel _cardHandles = null!;
    private MetricCardPanel _cardCpu = null!;
    private MetricCardPanel _cardDiskGpu = null!;
    private LagScoreEqualizerPanel _equalizer = null!;
    private MetricInfoPopup _metricInfo = null!;

    // Process table & filters
    private Label _lblTableTitle = null!;
    private RoundedButton _btnFilterAll = null!;
    private RoundedButton _btnFilterUser = null!;
    private RoundedButton _btnFilterSystem = null!;
    private RoundedButton _btnFilterHigh = null!;
    private RoundedButton _btnFilterSeverity = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgvProcesses = null!;
    private ToolStripMenuItem _ctxLowerCpu = null!;
    private ToolStripMenuItem _ctxTrimRam = null!;
    private ToolStripMenuItem _ctxKillApp = null!;

    // Inline selected-process action bar
    private Label _lblSelectedProc = null!;
    private RoundedButton _btnRowTrim = null!;
    private RoundedButton _btnRowLowerCpu = null!;
    private RoundedButton _btnRowRestartExplorer = null!;
    private RoundedButton _btnRowKill = null!;

    // Startup page
    private MetricCardPanel _cardStartupScore = null!;
    private RoundedButton _btnStartupAll = null!;
    private RoundedButton _btnStartupEnabled = null!;
    private RoundedButton _btnStartupHeavy = null!;
    private TextBox _txtStartupSearch = null!;
    private RoundedButton _btnRescanStartup = null!;
    private RoundedButton _btnAutoStartLagDoctor = null!;
    private DataGridView _dgvStartup = null!;

    // Toast feedback
    private ToastBanner _toast = null!;

    // Tray alert (Lag Score threshold while minimized)
    private const int TrayAlertThreshold = 70;
    private NotifyIcon _trayIcon = null!;
    private bool _trayAlertArmed = true; // re-arms once score drops back below threshold
    private readonly bool _startHidden;

    public MainForm(bool startHidden = false)
    {
        _startHidden = startHidden;

        Text = $"LagDoctor v{System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(2)} - Real-time Lag Diagnostics";
        Size = new Size(1300, 840);
        MinimumSize = new Size(1100, 720);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        if (_startHidden)
        {
            // Start minimized + off the taskbar so the tray-launched background copy never flashes
            // a full window on screen at logon; Shown still fires so telemetry/history logging starts.
            WindowState = FormWindowState.Minimized;
            ShowInTaskbar = false;
        }

        HandleCreated += (_, _) => NativeInterop.EnableDarkTitleBar(Handle);

        BuildLayout();
        BuildTrayIcon();
        ApplyLocalization();

        _liveTimer.Interval = 2500;
        _liveTimer.Tick += async (_, _) => await RefreshTelemetryAsync();

        Shown += async (_, _) =>
        {
            // The initial Dock=Top layout pass runs before _cardsContainer.Resize is wired up, so
            // without this the 4 cards + equalizer stay stacked at their default (0,0)/200x100 bounds
            // until the user manually resizes the window. BeginInvoke defers it past this message-loop
            // turn, after the OS has finished resolving the form's final on-screen size.
            BeginInvoke(new Action(LayoutDashboardCards));
            await RefreshTelemetryAsync();
            RefreshStartupList();
            _liveTimer.Start();
            if (_startHidden) Hide();
        };

        FormClosing += (_, _) =>
        {
            _liveTimer.Stop();
            _telemetry.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        };
    }

    private void BuildTrayIcon()
    {
        var menu = new ContextMenuStrip();
        var openItem = menu.Items.Add(_isEnglish ? "Open LagDoctor" : "Mở LagDoctor");
        openItem.Click += (_, _) => RestoreFromTray();
        menu.Items.Add(new ToolStripSeparator());
        var exitItem = menu.Items.Add(_isEnglish ? "Exit" : "Thoát");
        exitItem.Click += (_, _) => Close();

        _trayIcon = new NotifyIcon
        {
            Icon = Icon,
            Text = "LagDoctor",
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        _trayIcon.BalloonTipClicked += (_, _) => RestoreFromTray();
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void CheckTrayAlert(SystemSnapshot snap)
    {
        if (snap.OverallLagScore >= TrayAlertThreshold)
        {
            if (WindowState == FormWindowState.Minimized && _trayAlertArmed)
            {
                _trayAlertArmed = false;
                string title = _isEnglish ? "LagDoctor - High lag detected" : "LagDoctor - Phát hiện lag nặng";
                string body = _isEnglish
                    ? $"Lag Score {snap.OverallLagScore}/100 ({SeverityText(snap.OverallSeverity)}). Click to open and fix."
                    : $"Lag Score {snap.OverallLagScore}/100 ({SeverityText(snap.OverallSeverity)}). Nhấn để mở và xử lý.";
                _trayIcon.ShowBalloonTip(8000, title, body, ToolTipIcon.Warning);
            }
        }
        else
        {
            _trayAlertArmed = true;
        }
    }

    private void BuildLayout()
    {
        // 1. Header
        _headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = DarkTheme.BgHeader,
            Padding = new Padding(16, 10, 16, 10)
        };
        _headerPanel.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Brand pulse badge
            var iconRect = new Rectangle(16, 15, 32, 32);
            using var iconPath = DarkTheme.RoundedRect(iconRect, 8);
            using var iconBg = new SolidBrush(Color.FromArgb(24, 52, 90));
            using var iconPen = new Pen(DarkTheme.AccentCyan, 1.3f);
            g.FillPath(iconBg, iconPath);
            g.DrawPath(iconPen, iconPath);

            using var pulsePen = new Pen(DarkTheme.AccentGreen, 2f);
            g.DrawLines(pulsePen, new[]
            {
                new Point(20, 32),
                new Point(25, 32),
                new Point(28, 23),
                new Point(32, 40),
                new Point(35, 27),
                new Point(38, 32),
                new Point(44, 32)
            });

            // Bottom hairline divider
            using var linePen = new Pen(DarkTheme.CardBorder, 1f);
            g.DrawLine(linePen, 0, _headerPanel.Height - 1, _headerPanel.Width, _headerPanel.Height - 1);
        };
        Controls.Add(_headerPanel);

        var lblBrand = new Label
        {
            Text = "LagDoctor",
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(56, 16),
            AutoSize = true
        };
        _headerPanel.Controls.Add(lblBrand);

        var lblVer = new Label
        {
            Text = "LIVE",
            Font = new Font("Segoe UI", 7f, FontStyle.Bold),
            ForeColor = DarkTheme.AccentCyan,
            Location = new Point(158, 23),
            AutoSize = true
        };
        _headerPanel.Controls.Add(lblVer);

        _btnTabLag = new RoundedButton
        {
            Location = new Point(224, 11),
            Size = new Size(235, 42),
            BackColor = Color.FromArgb(24, 48, 82),
            IsActive = true,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };
        _btnTabLag.Click += (_, _) => SwitchTab(0);
        _headerPanel.Controls.Add(_btnTabLag);

        _btnTabStartup = new RoundedButton
        {
            Location = new Point(468, 11),
            Size = new Size(235, 42),
            BackColor = DarkTheme.CardBg,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };
        _btnTabStartup.Click += (_, _) => SwitchTab(1);
        _headerPanel.Controls.Add(_btnTabStartup);

        _btnOpenSysMonitor = new RoundedButton
        {
            Size = new Size(150, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(_headerPanel.Width - 282, 17),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnOpenSysMonitor.Click += (_, _) => AppLinker.LaunchOrLocateSystemMonitor(this, _isEnglish);
        _headerPanel.Controls.Add(_btnOpenSysMonitor);

        _btnAdmin = new RoundedButton
        {
            Size = new Size(130, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(_headerPanel.Width - 420, 17),
            BackColor = _isAdmin ? DarkTheme.AccentGreen : DarkTheme.CardBgAlt,
            ForeColor = _isAdmin ? Color.FromArgb(15, 20, 28) : DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        // Already elevated: this is just a status pill, nothing to click. Otherwise, it offers a
        // manual retry (e.g. the user declined UAC at startup but wants full visibility now).
        if (!_isAdmin)
        {
            _btnAdmin.Click += (_, _) =>
            {
                if (AdminHelper.TryRelaunchElevated(Environment.GetCommandLineArgs().Skip(1)))
                    Application.Exit();
            };
        }
        _headerPanel.Controls.Add(_btnAdmin);

        _btnLangVie = new RoundedButton
        {
            Text = "VIE",
            Size = new Size(50, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(_headerPanel.Width - 124, 17),
            BackColor = DarkTheme.WarnAmber,
            ForeColor = Color.FromArgb(15, 20, 28),
            BorderColor = DarkTheme.WarnAmber,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnLangVie.Click += (_, _) => { _isEnglish = false; ApplyLocalization(); };
        _headerPanel.Controls.Add(_btnLangVie);

        _btnLangEng = new RoundedButton
        {
            Text = "ENG",
            Size = new Size(50, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(_headerPanel.Width - 68, 17),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnLangEng.Click += (_, _) => { _isEnglish = true; ApplyLocalization(); };
        _headerPanel.Controls.Add(_btnLangEng);

        // 2. Page Containers
        _pageLag = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgMain, Padding = new Padding(16, 10, 16, 14) };
        _pageStartup = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgMain, Padding = new Padding(16, 12, 16, 14), Visible = false };

        Controls.Add(_pageStartup);
        Controls.Add(_pageLag);
        _headerPanel.SendToBack();

        // Toast notification overlay
        _toast = new ToastBanner
        {
            Size = new Size(460, 40),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            Location = new Point(ClientSize.Width - 478, ClientSize.Height - 56)
        };
        Controls.Add(_toast);
        _toast.BringToFront();

        // Metric "why this score" info popup overlay
        _metricInfo = new MetricInfoPopup();
        _metricInfo.CloseRequested += () => _metricInfo.Visible = false;
        Controls.Add(_metricInfo);
        _metricInfo.BringToFront();

        BuildLagPage();
        BuildStartupPage();
    }

    private void BuildLagPage()
    {
        // Toolbar
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = DarkTheme.BgMain };
        _pageLag.Controls.Add(toolbar);

        _btnQuickScan = new RoundedButton
        {
            Location = new Point(0, 4),
            Size = new Size(122, 34),
            BackColor = DarkTheme.CardBgAlt,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnQuickScan.Click += async (_, _) => await RefreshTelemetryAsync();
        toolbar.Controls.Add(_btnQuickScan);

        _btnDeepScan = new RoundedButton
        {
            Location = new Point(132, 4),
            Size = new Size(138, 34),
            BackColor = DarkTheme.AccentBlue,
            BorderColor = DarkTheme.AccentBlue,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnDeepScan.Click += (_, _) => ToggleDeepScan();
        toolbar.Controls.Add(_btnDeepScan);

        _lblLiveStatus = new Label
        {
            Location = new Point(284, 10),
            Size = new Size(460, 22),
            ForeColor = DarkTheme.GoodGreen,
            Font = new Font("Segoe UI", 9f)
        };
        toolbar.Controls.Add(_lblLiveStatus);

        _btnExportAi = new RoundedButton
        {
            Size = new Size(136, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(toolbar.Width - 136, 4),
            BackColor = DarkTheme.CardBgAlt,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnExportAi.Click += (_, _) => ExportAiLog();
        toolbar.Controls.Add(_btnExportAi);

        _btnHistory = new RoundedButton
        {
            Size = new Size(104, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(toolbar.Width - 248, 4),
            BackColor = DarkTheme.CardBgAlt,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnHistory.Click += (_, _) => ShowHistoryDialog();
        toolbar.Controls.Add(_btnHistory);

        // Deep scan progress strip
        _deepScanBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 4,
            BackColor = DarkTheme.CardBg,
            Visible = false
        };
        _deepScanBar.Paint += (_, e) =>
        {
            float progress = Math.Clamp((60 - _deepScanSecondsLeft) / 60f, 0f, 1f);
            int w = (int)(_deepScanBar.Width * progress);
            if (w > 0)
            {
                using var brush = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, w), _deepScanBar.Height),
                    DarkTheme.AccentBlue,
                    DarkTheme.AccentCyan,
                    LinearGradientMode.Horizontal);
                e.Graphics.FillRectangle(brush, 0, 0, w, _deepScanBar.Height);
            }
        };
        _pageLag.Controls.Add(_deepScanBar);

        // Top Dashboard (4 Cards + Equalizer)
        _cardsContainer = new Panel { Dock = DockStyle.Top, Height = 260, BackColor = DarkTheme.BgMain, Padding = new Padding(0, 6, 0, 10) };
        _pageLag.Controls.Add(_cardsContainer);

        _cardRam = new MetricCardPanel { DimensionKey = "RAM", IsSelected = true };
        _cardHandles = new MetricCardPanel { DimensionKey = "Handles" };
        _cardCpu = new MetricCardPanel { DimensionKey = "CPU" };
        _cardDiskGpu = new MetricCardPanel { DimensionKey = "Disk" };
        _equalizer = new LagScoreEqualizerPanel();

        _cardRam.Click += (_, _) => SelectDimension("RAM");
        _cardHandles.Click += (_, _) => SelectDimension("Handles");
        _cardCpu.Click += (_, _) => SelectDimension("CPU");
        _cardDiskGpu.Click += (_, _) => SelectDimension("Disk");
        _equalizer.DimensionClicked += SelectDimension;

        _cardRam.InfoClicked += () => ShowMetricInfo(_cardRam, "RAM");
        _cardHandles.InfoClicked += () => ShowMetricInfo(_cardHandles, "Handles");
        _cardCpu.InfoClicked += () => ShowMetricInfo(_cardCpu, "CPU");
        _cardDiskGpu.InfoClicked += () => ShowMetricInfo(_cardDiskGpu, "Disk");
        _equalizer.FixNowButton.Click += async (_, _) => await OpenFixDialogAsync();

        _cardsContainer.Controls.AddRange(new Control[] { _cardRam, _cardHandles, _cardCpu, _cardDiskGpu, _equalizer });
        _cardsContainer.Resize += (_, _) => LayoutDashboardCards();

        // Bottom Process Panel
        var procWrapper = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.CardBg, Padding = new Padding(12, 10, 12, 8) };
        _pageLag.Controls.Add(procWrapper);
        procWrapper.BringToFront();

        var filterBar = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = DarkTheme.CardBg };
        procWrapper.Controls.Add(filterBar);

        _lblTableTitle = new Label
        {
            Location = new Point(4, 9),
            Size = new Size(340, 24),
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary
        };
        filterBar.Controls.Add(_lblTableTitle);

        _txtSearch = new TextBox
        {
            Width = 175,
            Height = 26,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 179, 7),
            BackColor = DarkTheme.BgMain,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Tìm app..."
        };
        _txtSearch.TextChanged += (_, _) => { _searchQuery = _txtSearch.Text.Trim(); RenderProcessGrid(); };
        filterBar.Controls.Add(_txtSearch);

        _btnFilterHigh = new RoundedButton
        {
            Size = new Size(118, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 305, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterHigh.Click += (_, _) => { _highLoadOnly = !_highLoadOnly; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterHigh);

        _btnFilterSystem = new RoundedButton
        {
            Size = new Size(76, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 389, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterSystem.Click += (_, _) => { _categoryFilter = "System"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterSystem);

        _btnFilterUser = new RoundedButton
        {
            Size = new Size(94, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 491, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterUser.Click += (_, _) => { _categoryFilter = "User"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterUser);

        _btnFilterAll = new RoundedButton
        {
            Size = new Size(72, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 571, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterAll.Click += (_, _) => { _categoryFilter = "All"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterAll);

        _btnFilterSeverity = new RoundedButton
        {
            Size = new Size(108, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 687, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterSeverity.Click += (_, _) =>
        {
            _severityFilter = _severityFilter switch
            {
                null => LagSeverity.Light,
                LagSeverity.Light => LagSeverity.Normal,
                LagSeverity.Normal => LagSeverity.Lagging,
                LagSeverity.Lagging => LagSeverity.Severe,
                _ => null
            };
            UpdateFilterButtons();
            RenderProcessGrid();
        };
        filterBar.Controls.Add(_btnFilterSeverity);

        // Quick Action Bar at bottom of Process Panel
        var actionBar = new Panel { Dock = DockStyle.Bottom, Height = 42, BackColor = DarkTheme.CardBgAlt, Padding = new Padding(10, 6, 10, 6) };
        procWrapper.Controls.Add(actionBar);

        _lblSelectedProc = new Label
        {
            Location = new Point(10, 11),
            Size = new Size(460, 20),
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 8.8f)
        };
        actionBar.Controls.Add(_lblSelectedProc);

        _btnRowKill = new RoundedButton
        {
            Size = new Size(104, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(actionBar.Width - 112, 7),
            BackColor = Color.FromArgb(72, 28, 34),
            BorderColor = DarkTheme.DangerRed,
            ForeColor = DarkTheme.DangerRed,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Enabled = false
        };
        _btnRowKill.Click += (_, _) => RunRowAction(FixActionType.KillHeavyApp);
        actionBar.Controls.Add(_btnRowKill);

        _btnRowRestartExplorer = new RoundedButton
        {
            Size = new Size(134, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(actionBar.Width - 254, 7),
            BackColor = DarkTheme.CardBg,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold)
        };
        _btnRowRestartExplorer.Click += (_, _) => RunDirectFix(FixActionType.RestartExplorer, "explorer.exe");
        actionBar.Controls.Add(_btnRowRestartExplorer);

        _btnRowLowerCpu = new RoundedButton
        {
            Size = new Size(124, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(actionBar.Width - 386, 7),
            BackColor = DarkTheme.CardBg,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Enabled = false
        };
        _btnRowLowerCpu.Click += (_, _) => RunRowAction(FixActionType.LowerHighCpuPriority);
        actionBar.Controls.Add(_btnRowLowerCpu);

        _btnRowTrim = new RoundedButton
        {
            Size = new Size(118, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(actionBar.Width - 512, 7),
            BackColor = DarkTheme.CardBg,
            BorderColor = DarkTheme.GoodGreen,
            ForeColor = DarkTheme.GoodGreen,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Enabled = false
        };
        _btnRowTrim.Click += (_, _) => RunRowAction(FixActionType.TrimWorkingSets);
        actionBar.Controls.Add(_btnRowTrim);

        _dgvProcesses = CreateDarkGrid();
        _dgvProcesses.Dock = DockStyle.Fill;
        _dgvProcesses.RowTemplate.Height = 36;
        procWrapper.Controls.Add(_dgvProcesses);
        _dgvProcesses.BringToFront();

        _dgvProcesses.Columns.Add(new DataGridViewImageColumn { Name = "Icon", HeaderText = "", Width = 34, ImageLayout = DataGridViewImageCellLayout.Zoom });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "App", HeaderText = "App", Width = 220 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Loại", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Procs", HeaderText = "Process con", Width = 92 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "LagScore", HeaderText = "Lag Score", Width = 105 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "RAM", HeaderText = "RAM", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Pagefile", HeaderText = "Pagefile", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Handles", HeaderText = "Handles", Width = 90 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "CPU", HeaderText = "CPU", Width = 80 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiskIO", HeaderText = "Disk I/O", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        _dgvProcesses.SelectionChanged += (_, _) => UpdateSelectedProcessBar();

        var ctx = new ContextMenuStrip
        {
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextPrimary
        };
        _ctxLowerCpu = new ToolStripMenuItem("", null, (_, _) => RunRowAction(FixActionType.LowerHighCpuPriority));
        _ctxTrimRam = new ToolStripMenuItem("", null, (_, _) => RunRowAction(FixActionType.TrimWorkingSets));
        _ctxKillApp = new ToolStripMenuItem("", null, (_, _) => RunRowAction(FixActionType.KillHeavyApp));
        ctx.Items.AddRange(new ToolStripItem[] { _ctxLowerCpu, _ctxTrimRam, new ToolStripSeparator(), _ctxKillApp });
        _dgvProcesses.ContextMenuStrip = ctx;

        UpdateFilterButtons();
    }

    private void BuildStartupPage()
    {
        var topBar = new Panel { Dock = DockStyle.Top, Height = 186, BackColor = DarkTheme.BgMain };
        _pageStartup.Controls.Add(topBar);

        _cardStartupScore = new MetricCardPanel
        {
            DimensionKey = "Startup",
            Title = _isEnglish ? "Startup Log Score" : "Startup Log Score",
            Location = new Point(2, 6),
            Size = new Size(400, 120)
        };
        _cardStartupScore.InfoClicked += () => ShowMetricInfo(_cardStartupScore, "Startup");
        topBar.Controls.Add(_cardStartupScore);

        _btnAutoStartLagDoctor = new RoundedButton
        {
            Location = new Point(2, 144),
            Size = new Size(280, 28),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnAutoStartLagDoctor.Click += (_, _) =>
        {
            bool target = !StartupAnalyzer.IsAutoStartEnabled();
            if (StartupAnalyzer.SetAutoStart(target, out string err))
            {
                UpdateAutoStartButton();
                _toast.ShowToast(
                    target
                        ? (_isEnglish ? "LagDoctor will launch in tray at Windows logon." : "LagDoctor sẽ tự chạy nền (tray) khi khởi động Windows.")
                        : (_isEnglish ? "Auto-start disabled." : "Đã tắt tự khởi động cùng Windows."),
                    DarkTheme.AccentCyan, 4000);
            }
            else
            {
                _toast.ShowToast($"[ERR] {err}", DarkTheme.DangerRed, 5000);
            }
        };
        topBar.Controls.Add(_btnAutoStartLagDoctor);

        _btnRescanStartup = new RoundedButton
        {
            Size = new Size(138, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 138, 138),
            BackColor = DarkTheme.AccentBlue,
            BorderColor = DarkTheme.AccentBlue,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnRescanStartup.Click += (_, _) => RefreshStartupList();
        topBar.Controls.Add(_btnRescanStartup);

        _txtStartupSearch = new TextBox
        {
            Width = 170,
            Height = 26,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 320, 142),
            BackColor = DarkTheme.CardBg,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        _txtStartupSearch.TextChanged += (_, _) => { _startupSearchQuery = _txtStartupSearch.Text.Trim(); RenderStartupGrid(); };
        topBar.Controls.Add(_txtStartupSearch);

        _btnStartupHeavy = new RoundedButton
        {
            Size = new Size(92, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 420, 141),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnStartupHeavy.Click += (_, _) => { _startupFilter = "Heavy"; UpdateStartupFilterButtons(); RenderStartupGrid(); };
        topBar.Controls.Add(_btnStartupHeavy);

        _btnStartupEnabled = new RoundedButton
        {
            Size = new Size(88, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 514, 141),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnStartupEnabled.Click += (_, _) => { _startupFilter = "Enabled"; UpdateStartupFilterButtons(); RenderStartupGrid(); };
        topBar.Controls.Add(_btnStartupEnabled);

        _btnStartupAll = new RoundedButton
        {
            Size = new Size(72, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 592, 10),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnStartupAll.Click += (_, _) => { _startupFilter = "All"; UpdateStartupFilterButtons(); RenderStartupGrid(); };
        topBar.Controls.Add(_btnStartupAll);

        _dgvStartup = CreateDarkGrid();
        _dgvStartup.Dock = DockStyle.Fill;
        _dgvStartup.RowTemplate.Height = 38;
        _pageStartup.Controls.Add(_dgvStartup);
        _dgvStartup.BringToFront();

        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "App", Width = 220 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "Nguồn", Width = 100 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái", Width = 100 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Running", HeaderText = "Đang chạy", Width = 95 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ram", HeaderText = "RAM", Width = 95 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Handles", HeaderText = "Handles", Width = 90 });
        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Impact", HeaderText = "Ảnh hưởng Lag", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _dgvStartup.Columns.Add(new DataGridViewButtonColumn { Name = "Toggle", HeaderText = "Hành động", Width = 110, UseColumnTextForButtonValue = false });

        _dgvStartup.CellContentClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _dgvStartup.Columns["Toggle"]!.Index) return;
            if (_dgvStartup.Rows[e.RowIndex].Tag is StartupAppInfo item)
            {
                bool targetState = !item.IsEnabled;
                if (StartupAnalyzer.TrySetStartupEnabled(item, targetState, out string err))
                {
                    RefreshStartupList();
                    string msg = _isEnglish
                        ? $"{item.Name} startup {(targetState ? "enabled" : "disabled")}."
                        : $"Đã {(targetState ? "bật" : "tắt")} khởi động cùng Win: {item.Name}.";
                    _toast.ShowToast(msg, targetState ? DarkTheme.GoodGreen : DarkTheme.AccentCyan);
                }
                else
                {
                    MessageBox.Show(err, "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        };

        UpdateStartupFilterButtons();
    }

    private void LayoutDashboardCards()
    {
        int w = _cardsContainer.ClientSize.Width;
        int h = _cardsContainer.ClientSize.Height - 16;
        if (w < 400 || h < 120) return;

        int eqW = Math.Max(315, (int)(w * 0.34));
        int leftW = w - eqW - 12;
        int cardW = (leftW - 10) / 2;
        int cardH = (h - 10) / 2;

        _cardRam.SetBounds(0, 6, cardW, cardH);
        _cardHandles.SetBounds(cardW + 10, 6, cardW, cardH);
        _cardCpu.SetBounds(0, 6 + cardH + 10, cardW, cardH);
        _cardDiskGpu.SetBounds(cardW + 10, 6 + cardH + 10, cardW, cardH);
        _equalizer.SetBounds(leftW + 12, 6, eqW, h);
    }

    private static DataGridView CreateDarkGrid()
    {
        var dgv = new DataGridView
        {
            BackgroundColor = DarkTheme.CardBg,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(30, 40, 56),
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            EnableHeadersVisualStyles = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false
        };

        typeof(DataGridView).InvokeMember(
            "DoubleBuffered",
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.SetProperty,
            null,
            dgv,
            new object[] { true });

        dgv.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
            Padding = new Padding(6, 4, 6, 4),
            Alignment = DataGridViewContentAlignment.MiddleLeft
        };
        dgv.ColumnHeadersHeight = 34;

        dgv.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DarkTheme.CardBg,
            ForeColor = DarkTheme.TextPrimary,
            SelectionBackColor = Color.FromArgb(30, 52, 82),
            SelectionForeColor = DarkTheme.TextPrimary,
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(6, 2, 6, 2)
        };
        dgv.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(18, 24, 35),
            ForeColor = DarkTheme.TextPrimary,
            SelectionBackColor = Color.FromArgb(30, 52, 82),
            SelectionForeColor = DarkTheme.TextPrimary,
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(6, 2, 6, 2)
        };

        return dgv;
    }

    private void SwitchTab(int tabIndex)
    {
        _activeTab = tabIndex;
        _pageLag.Visible = tabIndex == 0;
        _pageStartup.Visible = tabIndex == 1;
        _metricInfo.Visible = false;

        _btnTabLag.IsActive = tabIndex == 0;
        _btnTabLag.BackColor = tabIndex == 0 ? Color.FromArgb(24, 48, 82) : DarkTheme.CardBg;
        _btnTabStartup.IsActive = tabIndex == 1;
        _btnTabStartup.BackColor = tabIndex == 1 ? Color.FromArgb(24, 48, 82) : DarkTheme.CardBg;

        _btnTabLag.Invalidate();
        _btnTabStartup.Invalidate();

        if (tabIndex == 1) RefreshStartupList();
    }

    private void SelectDimension(string dim)
    {
        _selectedDimension = dim;
        _cardRam.IsSelected = dim == "RAM";
        _cardHandles.IsSelected = dim == "Handles";
        _cardCpu.IsSelected = dim == "CPU";
        _cardDiskGpu.IsSelected = dim == "Disk";
        _cardRam.Invalidate();
        _cardHandles.Invalidate();
        _cardCpu.Invalidate();
        _cardDiskGpu.Invalidate();
        UpdateTableTitle();
        RenderProcessGrid();
    }

    private void ShowMetricInfo(MetricCardPanel card, string dim)
    {
        var (title, sections) = BuildMetricInfoContent(dim);
        _metricInfo.SetContent(title, _isEnglish ? "Close" : "Đóng", sections);

        var screenPt = card.PointToScreen(new Point(0, card.Height));
        var formPt = PointToClient(screenPt);
        int x = Math.Min(formPt.X, ClientSize.Width - _metricInfo.Width - 12);
        int y = Math.Min(formPt.Y + 4, ClientSize.Height - _metricInfo.Height - 12);
        _metricInfo.Location = new Point(Math.Max(12, x), Math.Max(12, y));
        _metricInfo.Visible = true;
        _metricInfo.BringToFront();
    }

    private (string Title, MetricInfoSection[] Sections) BuildMetricInfoContent(string dim)
    {
        if (_isEnglish)
        {
            return dim switch
            {
                "RAM" => ("RAM & Pagefile", new[]
                {
                    new MetricInfoSection("What this checks",
                        "Tracks the % of physical RAM in use and how much of the Pagefile (virtual memory) commit limit Windows has allocated."),
                    new MetricInfoSection("Normal vs overloaded",
                        "Normal: RAM usage under ~70%, Pagefile under ~70% of its commit limit. Overloaded: RAM near full (>90%) or Pagefile near its commit limit — switching apps or opening new ones stalls while Windows swaps to disk."),
                    new MetricInfoSection("How it's actually measured",
                        "Score = 60% from RAM used % + 40% from the Pagefile/commit-limit ratio, read directly from Windows' GlobalMemoryStatusEx on every scan."),
                }),
                "Handles" => ("Handles & File Explorer", new[]
                {
                    new MetricInfoSection("What this checks",
                        "Every file, folder, network connection, or window an app opens costs Windows one Handle. This tracks total handles machine-wide, plus explorer.exe's own count, to catch handle leaks that freeze the Taskbar/File Explorer."),
                    new MetricInfoSection("Normal vs overloaded",
                        "Normal: under ~60,000 handles machine-wide, explorer.exe under ~1,000. Overloaded: over ~360,000 total or explorer.exe over ~7,000 — usually a handle leak, which stalls right-click menus and the Taskbar."),
                    new MetricInfoSection("How it's actually measured",
                        "Score = 55% from explorer.exe's handle count (0 at 1,000, maxed at 7,000) + 45% from the machine-wide total (0 at 60,000, maxed at 360,000)."),
                }),
                "CPU" => ("CPU", new[]
                {
                    new MetricInfoSection("What this checks",
                        "Reads total CPU % across all cores and the % of the single busiest core — catching a single-core bottleneck that total CPU % alone would hide."),
                    new MetricInfoSection("Normal vs overloaded",
                        "Normal: total CPU under ~40%, busiest core under ~60%. Overloaded: the busiest core sits near 100% even while total CPU looks low — a sign one single-threaded app is maxing out one core, which still causes stutter."),
                    new MetricInfoSection("How it's actually measured",
                        "Score = 45% from total CPU % + 55% from the busiest single core's %, read from PerformanceCounters on every scan."),
                }),
                "Startup" => ("Startup Log Score", new[]
                {
                    new MetricInfoSection("What this checks",
                        "Reads every app registered to auto-start (HKCU/HKLM Run keys + Startup folder) and cross-references it with what's actually running right now, including its live RAM usage."),
                    new MetricInfoSection("Normal vs overloaded",
                        "Normal: few enabled startup apps, none individually heavy. Overloaded: several enabled apps score 40+ impact each, or enabled+running startup apps together hold a large share of total RAM — both slow down boot and keep eating RAM/CPU afterward."),
                    new MetricInfoSection("How it's actually measured",
                        "Score = the higher of (% of enabled startup apps that are \"heavy\", impact score ≥ 40) and (RAM used by enabled+running startup apps as a share of total RAM, scaled up ×4) — both read from live process data, not estimates."),
                }),
                _ => ("NVMe SSD & GPU", new[]
                {
                    new MetricInfoSection("What this checks",
                        "Measures disk read/write latency and how much GPU memory (VRAM) is in use relative to total capacity."),
                    new MetricInfoSection("Normal vs overloaded",
                        "Normal: disk latency under ~6ms, VRAM under ~75% used. Overloaded: latency over ~25ms (disk I/O is bottlenecked) or VRAM pushing past ~75% toward exhaustion — moderate VRAM caching by browsers/apps is normal and not counted as a problem."),
                    new MetricInfoSection("How it's actually measured",
                        "Score = the higher of (disk latency × 4, capped at 25ms) and (VRAM pressure, only counted from 75% usage upward) — since using VRAM for caching is normal; real stutter only starts near exhaustion."),
                }),
            };
        }

        return dim switch
        {
            "RAM" => ("RAM & Pagefile", new[]
            {
                new MetricInfoSection("Đang kiểm tra những gì",
                    "Theo dõi % RAM vật lý đang dùng và tỷ lệ Pagefile (bộ nhớ ảo) đã cấp phát so với giới hạn commit của Windows."),
                new MetricInfoSection("Bao nhiêu là bình thường hay quá tải",
                    "Bình thường: RAM dùng dưới ~70%, Pagefile dùng dưới ~70% giới hạn commit. Quá tải: RAM gần đầy (>90%) hoặc Pagefile sát giới hạn commit — máy bắt đầu giật khi Alt+Tab, mở app mới phải chờ swap ra ổ đĩa."),
                new MetricInfoSection("Cách đo thực tế bên trong",
                    "Điểm = 60% theo % RAM đã dùng + 40% theo tỷ lệ Pagefile/giới hạn commit, đọc trực tiếp từ GlobalMemoryStatusEx của Windows mỗi lần quét."),
            }),
            "Handles" => ("Handles kết nối tài nguyên & File Explorer", new[]
            {
                new MetricInfoSection("Đang kiểm tra những gì",
                    "Mỗi khi app mở 1 file, thư mục, kết nối mạng, hoặc cửa sổ giao diện, Windows cấp 1 Handle để quản lý. Mục này đếm tổng Handles toàn máy, riêng explorer.exe để phát hiện rò rỉ handle làm đơ Taskbar/File Explorer."),
                new MetricInfoSection("Bao nhiêu là bình thường hay quá tải",
                    "Bình thường: Toàn máy dưới ~60.000 handles, explorer.exe dưới ~1.000. Quá tải: Toàn máy trên ~360.000 handles hoặc explorer.exe trên ~7.000 — thường do rò rỉ handle (Handle Leak), làm chuột phải/Taskbar bị đơ."),
                new MetricInfoSection("Cách đo thực tế bên trong",
                    "Điểm = 55% theo handles của explorer.exe (0 điểm ở 1.000, tối đa ở 7.000) + 45% theo tổng handles toàn máy (0 điểm ở 60.000, tối đa ở 360.000)."),
            }),
            "CPU" => ("CPU", new[]
            {
                new MetricInfoSection("Đang kiểm tra những gì",
                    "Đo % CPU tổng toàn máy và % của lõi (core) đang bận nhất — phát hiện tình trạng nghẽn 1 lõi mà % tổng không phản ánh được."),
                new MetricInfoSection("Bao nhiêu là bình thường hay quá tải",
                    "Bình thường: Tổng CPU dưới ~40%, lõi bận nhất dưới ~60%. Quá tải: Lõi bận nhất gần 100% dù CPU tổng vẫn thấp — dấu hiệu 1 app đơn luồng đang ăn hết 1 lõi, vẫn gây giật dù Task Manager tổng quan trông bình thường."),
                new MetricInfoSection("Cách đo thực tế bên trong",
                    "Điểm = 45% theo % CPU tổng toàn máy + 55% theo % của lõi bận nhất, đọc qua PerformanceCounter mỗi lần quét."),
            }),
            "Startup" => ("Startup Log Score", new[]
            {
                new MetricInfoSection("Đang kiểm tra những gì",
                    "Đọc toàn bộ app được đăng ký tự khởi động (khóa Run HKCU/HKLM + thư mục Startup) và đối chiếu với tiến trình đang chạy thật, kèm RAM đang dùng thực tế."),
                new MetricInfoSection("Bao nhiêu là bình thường hay quá tải",
                    "Bình thường: ít app khởi động được bật, không app nào nặng riêng lẻ. Quá tải: nhiều app bật có điểm ảnh hưởng ≥40, hoặc tổng RAM của các app khởi động đang bật+đang chạy chiếm tỷ lệ lớn RAM máy — cả hai đều làm chậm lúc mở máy và tiếp tục ăn RAM/CPU sau đó."),
                new MetricInfoSection("Cách đo thực tế bên trong",
                    "Điểm = giá trị cao hơn giữa (% app khởi động đang bật thuộc loại \"nặng\", điểm ảnh hưởng ≥40) và (RAM của các app khởi động đang bật+đang chạy / tổng RAM máy, nhân ×4) — cả hai đọc từ dữ liệu tiến trình thật, không ước lượng."),
            }),
            _ => ("NVMe SSD & GPU", new[]
            {
                new MetricInfoSection("Đang kiểm tra những gì",
                    "Đo độ trễ (latency) đọc/ghi ổ đĩa và % VRAM (bộ nhớ GPU) đang dùng so với tổng dung lượng."),
                new MetricInfoSection("Bao nhiêu là bình thường hay quá tải",
                    "Bình thường: Độ trễ ổ đĩa dưới ~6ms, VRAM dùng dưới ~75%. Quá tải: Độ trễ trên ~25ms (ổ đĩa nghẽn I/O) hoặc VRAM trên ~75% và tăng dần tới gần hết dung lượng — dùng VRAM vừa phải để cache của trình duyệt/app là bình thường, không tính là lỗi."),
                new MetricInfoSection("Cách đo thực tế bên trong",
                    "Điểm = giá trị cao hơn giữa (độ trễ ổ đĩa × 4, tối đa ở 25ms) và (áp lực VRAM, chỉ tính từ mốc 75% sử dụng trở lên) — vì dùng VRAM để cache vừa phải là bình thường, chỉ khi gần cạn dung lượng mới thực sự gây giật."),
            }),
        };
    }

    private void ToggleDeepScan()
    {
        if (_isDeepScanning)
        {
            _isDeepScanning = false;
            _deepScanBar.Visible = false;
            _liveTimer.Interval = 2500;
            ApplyLocalization();
            return;
        }

        _isDeepScanning = true;
        _deepScanSecondsLeft = 60;
        _deepScanSamples = 0;
        _deepScanMaxScore = 0;
        _deepScanSumScore = 0;
        _deepScanPeakCpu = 0;
        _deepScanBar.Visible = true;
        _deepScanBar.Invalidate();
        _liveTimer.Interval = 1000;
        ApplyLocalization();
    }

    private async Task RefreshTelemetryAsync()
    {
        if (_isCapturing) return;
        _isCapturing = true;
        try
        {
            bool deepScanFinishedNow = false;
            if (_isDeepScanning)
            {
                _deepScanSecondsLeft--;
                _deepScanBar.Invalidate();
                if (_deepScanSecondsLeft <= 0)
                {
                    _isDeepScanning = false;
                    _deepScanBar.Visible = false;
                    _liveTimer.Interval = 2500;
                    deepScanFinishedNow = true;
                }
            }

            var snap = await Task.Run(() => _telemetry.CaptureSnapshot());
            _latestSnapshot = snap;

            LagHistoryStore.AppendIfDue(snap, TimeSpan.FromMinutes(1));
            CheckTrayAlert(snap);

            _cardRam.PushHistory(snap.RamScore);
            _cardHandles.PushHistory(snap.HandlesScore);
            _cardCpu.PushHistory(snap.CpuScore);
            _cardDiskGpu.PushHistory(snap.DiskGpuScore);

            if (_isDeepScanning || deepScanFinishedNow)
            {
                _deepScanSamples++;
                _deepScanMaxScore = Math.Max(_deepScanMaxScore, snap.OverallLagScore);
                _deepScanSumScore += snap.OverallLagScore;
                _deepScanPeakCpu = Math.Max(_deepScanPeakCpu, snap.CpuTotalPercent);
            }

            if (deepScanFinishedNow)
            {
                int avg = _deepScanSamples > 0 ? (int)(_deepScanSumScore / _deepScanSamples) : snap.OverallLagScore;
                string summary = _isEnglish
                    ? $"Deep Scan 60s complete: Avg {avg}/100, Peak {_deepScanMaxScore}/100, Peak CPU {_deepScanPeakCpu:F0}%"
                    : $"Quét kỹ 60s xong: TB {avg}/100, Đỉnh {_deepScanMaxScore}/100, CPU đỉnh {_deepScanPeakCpu:F0}%";
                _toast.ShowToast(summary, DarkTheme.ScoreColor(_deepScanMaxScore), 6500);
                ApplyLocalization();
            }

            RenderSnapshot(snap);
        }
        finally
        {
            _isCapturing = false;
        }
    }

    private void RenderSnapshot(SystemSnapshot snap)
    {
        _btnTabLag.Text = $"Lag Doctor & Fix  ({snap.OverallLagScore}/100 - {SeverityText(snap.OverallSeverity)})";
        _btnTabLag.Invalidate();

        string timeStr = snap.Timestamp.ToString("HH:mm:ss");
        _lblLiveStatus.ForeColor = _isDeepScanning ? DarkTheme.AccentCyan : DarkTheme.GoodGreen;
        _lblLiveStatus.Text = _isDeepScanning
            ? (_isEnglish ? $"● Deep Scan 60s ({_deepScanSecondsLeft}s) • #{snap.ScanCount}" : $"● Đang quét kỹ ({_deepScanSecondsLeft}s) • Lần #{snap.ScanCount}")
            : (_isEnglish ? $"● Live  Updated {timeStr} • Scan #{snap.ScanCount}" : $"● Live  Cập nhật {timeStr} • Lần đo #{snap.ScanCount}");

        string activeBadge = _isEnglish ? "SORT" : "LỌC";

        // 4 Cards
        _cardRam.Title = "RAM & Pagefile";
        _cardRam.Score = snap.RamScore;
        _cardRam.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.RamScore));
        _cardRam.ActiveBadgeText = activeBadge;
        _cardRam.Description = _isEnglish
            ? "Full memory causes micro-stutters when Alt+Tab switching apps"
            : "Đầy sẽ khựng máy khi Alt+Tab chuyển app";
        _cardRam.BottomLeftText = _isEnglish
            ? $"Free RAM {snap.RamFreePercent:F0}% ({FormatGb(snap.RamAvailableBytes)})"
            : $"RAM trống {snap.RamFreePercent:F0}% ({FormatGb(snap.RamAvailableBytes)})";
        _cardRam.BottomRightText = $"Pagefile {FormatGb(snap.PagefileUsedBytes)}";
        _cardRam.Invalidate();

        _cardHandles.Title = "Handles & Explorer";
        _cardHandles.Score = snap.HandlesScore;
        _cardHandles.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.HandlesScore));
        _cardHandles.ActiveBadgeText = activeBadge;
        _cardHandles.Description = _isEnglish
            ? "Handle bloat freezes right-click menu and slows folder opening"
            : "Quá tải làm đơ chuột phải và chậm mở thư mục";
        _cardHandles.BottomLeftText = _isEnglish
            ? $"System {snap.TotalHandles:N0}"
            : $"Toàn máy {snap.TotalHandles:N0}";
        _cardHandles.BottomRightText = $"Explorer {snap.ExplorerHandles:N0} handles";
        _cardHandles.Invalidate();

        _cardCpu.Title = $"CPU ({snap.CpuCoreCount} Cores)";
        _cardCpu.Score = snap.CpuScore;
        _cardCpu.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.CpuScore));
        _cardCpu.ActiveBadgeText = activeBadge;
        _cardCpu.Description = _isEnglish
            ? "Core saturation causes mouse stutter, key delay and audio crackle"
            : "Quá tải làm đơ chuột, trễ phím và giật tiếng";
        _cardCpu.BottomLeftText = _isEnglish
            ? $"Load {snap.CpuTotalPercent:F1}%"
            : $"Đang tải {snap.CpuTotalPercent:F1}%";
        _cardCpu.BottomRightText = _isEnglish
            ? $"Peak core {snap.CpuMaxCorePercent:F0}%"
            : $"Core cao nhất {snap.CpuMaxCorePercent:F0}%";

        // If the plan is already High Performance but the CPU is still measurably capped below its
        // max clock, the Power Plan fix can't explain it — the remaining common cause is thermal
        // throttling (dust/thermal paste), which software can diagnose but not safely "fix".
        if (snap.CpuMaxMhz > 0 && snap.CpuMhzLimit < snap.CpuMaxMhz
            && snap.ActivePowerSchemeGuid == NativeInterop.PowerPlanHighPerformance)
        {
            int throttlePct = (int)(100 - (snap.CpuMhzLimit * 100.0 / snap.CpuMaxMhz));
            if (throttlePct >= 5)
            {
                _cardCpu.Description = _isEnglish
                    ? $"CPU capped {throttlePct}% below max MHz despite High Performance plan — likely overheating, check cooling/dust"
                    : $"CPU bị giảm {throttlePct}% xung dù đã bật Hiệu suất cao — khả năng do quá nhiệt, kiểm tra tản nhiệt/bụi";
            }
        }

        _cardCpu.Invalidate();

        _cardDiskGpu.Title = "NVMe SSD & GPU";
        _cardDiskGpu.Score = snap.DiskGpuScore;
        _cardDiskGpu.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.DiskGpuScore));
        _cardDiskGpu.ActiveBadgeText = activeBadge;
        _cardDiskGpu.Description = _isEnglish
            ? "I/O bottleneck slows file opening and causes scrolling stutter"
            : "Nghẽn làm chậm mở file và giật hình khi cuộn";
        _cardDiskGpu.BottomLeftText = snap.VramTotalBytes > 0
            ? $"VRAM {FormatGb(snap.VramUsedBytes)} / {FormatGb(snap.VramTotalBytes)}"
            : "VRAM N/A";
        _cardDiskGpu.BottomRightText = _isEnglish
            ? $"Disk latency {snap.DiskLatencyMs:F1} ms"
            : $"Độ trễ ổ {snap.DiskLatencyMs:F1} ms";
        _cardDiskGpu.Invalidate();

        // Equalizer
        _equalizer.RamScore = snap.RamScore;
        _equalizer.HandlesScore = snap.HandlesScore;
        _equalizer.CpuScore = snap.CpuScore;
        _equalizer.DiskGpuScore = snap.DiskGpuScore;
        _equalizer.OverallScore = snap.OverallLagScore;
        _equalizer.SeverityText = SeverityText(snap.OverallSeverity);
        _equalizer.HintText = _isEnglish ? "Click a card or bar to sort" : "Nhấn thẻ hoặc cột để lọc";
        _equalizer.Invalidate();

        RenderProcessGrid();
    }

    private void RenderProcessGrid()
    {
        if (_latestSnapshot == null) return;

        IEnumerable<ProcessGroupInfo> query = _latestSnapshot.ProcessGroups;

        if (_categoryFilter == "User")
            query = query.Where(g => g.Category == AppCategory.UserApp);
        else if (_categoryFilter == "System")
            query = query.Where(g => g.Category == AppCategory.System);

        if (_highLoadOnly)
            query = query.Where(g => g.LagScore >= 30 || g.CpuPercent >= 5 || g.RamBytes >= 300L * 1024 * 1024);

        if (_severityFilter.HasValue)
            query = query.Where(g => g.Severity == _severityFilter.Value);

        if (!string.IsNullOrEmpty(_searchQuery))
            query = query.Where(g => g.AppName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase));

        query = _selectedDimension switch
        {
            "Handles" => query.OrderByDescending(g => g.Handles),
            "CPU" => query.OrderByDescending(g => g.CpuPercent).ThenByDescending(g => g.LagScore),
            "Disk" => query.OrderByDescending(g => g.DiskIoBytesPerSec).ThenByDescending(g => g.LagScore),
            _ => query.OrderByDescending(g => g.LagScore).ThenByDescending(g => g.RamBytes + g.PagefileBytes)
        };

        var rows = query.Take(60).ToList();
        string? prevApp = _selectedAppName;

        _dgvProcesses.SuspendLayout();
        _dgvProcesses.Rows.Clear();

        int restoreIdx = -1;
        foreach (var g in rows)
        {
            int idx = _dgvProcesses.Rows.Add(
                g.IconImage!,
                g.AppName,
                g.Category == AppCategory.UserApp ? (_isEnglish ? "User App" : "App thường") : "System",
                g.ChildCount,
                $"{g.LagScore}/100",
                $"{g.RamBytes / (1024.0 * 1024.0):N0} MB",
                $"{g.PagefileBytes / (1024.0 * 1024.0):N0} MB",
                $"{g.Handles:N0}",
                $"{g.CpuPercent:F1}%",
                FormatRate(g.DiskIoBytesPerSec));

            var row = _dgvProcesses.Rows[idx];
            row.Tag = g;
            row.Cells["LagScore"].Style.ForeColor = DarkTheme.ScoreColor(g.LagScore);
            row.Cells["LagScore"].Style.Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);

            if (g.CpuPercent >= 25)
                row.Cells["CPU"].Style.ForeColor = g.CpuPercent >= 60 ? DarkTheme.DangerRed : DarkTheme.WarnAmber;

            if (!string.IsNullOrEmpty(prevApp) && string.Equals(g.AppName, prevApp, StringComparison.OrdinalIgnoreCase))
                restoreIdx = idx;
        }

        if (restoreIdx >= 0 && restoreIdx < _dgvProcesses.Rows.Count)
            _dgvProcesses.Rows[restoreIdx].Selected = true;

        _dgvProcesses.ResumeLayout();
        UpdateSelectedProcessBar();
    }

    private void UpdateSelectedProcessBar()
    {
        if (_dgvProcesses.SelectedRows.Count > 0 && _dgvProcesses.SelectedRows[0].Tag is ProcessGroupInfo grp)
        {
            _selectedAppName = grp.AppName;
            _lblSelectedProc.ForeColor = DarkTheme.TextPrimary;
            _lblSelectedProc.Text = _isEnglish
                ? $"Selected: {grp.AppName} ({grp.ChildCount} proc • {grp.RamBytes / (1024.0 * 1024.0):N0} MB • Score {grp.LagScore})"
                : $"Đang chọn: {grp.AppName} ({grp.ChildCount} tiến trình • {grp.RamBytes / (1024.0 * 1024.0):N0} MB • Điểm {grp.LagScore})";
            _btnRowTrim.Enabled = true;
            _btnRowLowerCpu.Enabled = true;
            _btnRowKill.Enabled = true;
        }
        else
        {
            _lblSelectedProc.ForeColor = DarkTheme.TextSecondary;
            _lblSelectedProc.Text = _isEnglish
                ? "Select any app row to trim RAM, lower CPU priority, or close."
                : "Chọn một app ở bảng trên để giải phóng RAM, hạ CPU hoặc đóng.";
            _btnRowTrim.Enabled = false;
            _btnRowLowerCpu.Enabled = false;
            _btnRowKill.Enabled = false;
        }
    }

    private void RefreshStartupList()
    {
        _startupApps = StartupAnalyzer.ScanStartupApps(_latestSnapshot, _isEnglish);
        _btnTabStartup.Text = _isEnglish
            ? $"Startup Check & Optimize ({_startupApps.Count})"
            : $"Startup Check & Optimize ({_startupApps.Count} app)";
        _btnTabStartup.Invalidate();

        int heavyCount = _startupApps.Count(s => s.IsEnabled && s.LagImpactScore >= 40);
        int enabledCount = _startupApps.Count(s => s.IsEnabled);
        long startupRamBytes = _startupApps.Where(s => s.IsEnabled && s.IsRunning).Sum(s => s.RunningRamBytes);

        int startupScore = heavyCount * 100 / Math.Max(1, enabledCount);
        if (_latestSnapshot != null && _latestSnapshot.RamTotalBytes > 0)
        {
            int ramShareScore = (int)(startupRamBytes * 100 / _latestSnapshot.RamTotalBytes * 4);
            startupScore = Math.Max(startupScore, ramShareScore);
        }
        startupScore = Math.Clamp(startupScore, 0, 100);

        _cardStartupScore.Score = startupScore;
        _cardStartupScore.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(startupScore));
        _cardStartupScore.Description = _isEnglish
            ? "Heavy startup apps slow down boot and keep eating RAM in the background"
            : "App khởi động nặng làm chậm lúc mở máy và tốn RAM khi chạy ngầm";
        _cardStartupScore.BottomLeftText = _isEnglish
            ? $"Found {_startupApps.Count} startup apps • {heavyCount} heavy"
            : $"Phát hiện {_startupApps.Count} app khởi động • {heavyCount} nặng";
        _cardStartupScore.BottomRightText = _isEnglish
            ? $"Using {FormatGb(startupRamBytes)} RAM"
            : $"Đang dùng {FormatGb(startupRamBytes)} RAM";
        _cardStartupScore.Invalidate();

        RenderStartupGrid();
    }

    private void RenderStartupGrid()
    {
        IEnumerable<StartupAppInfo> query = _startupApps;
        if (_startupFilter == "Enabled")
            query = query.Where(s => s.IsEnabled);
        else if (_startupFilter == "Heavy")
            query = query.Where(s => s.LagImpactScore >= 40);

        if (!string.IsNullOrEmpty(_startupSearchQuery))
            query = query.Where(s => s.Name.Contains(_startupSearchQuery, StringComparison.OrdinalIgnoreCase));

        _dgvStartup.SuspendLayout();
        _dgvStartup.Rows.Clear();

        foreach (var s in query)
        {
            int idx = _dgvStartup.Rows.Add(
                s.Name,
                s.Source,
                s.IsEnabled ? (_isEnglish ? "Enabled" : "Đang bật") : (_isEnglish ? "Disabled" : "Đã tắt"),
                s.IsRunning ? (_isEnglish ? "Running" : "Đang chạy") : "-",
                s.IsRunning ? $"{s.RunningRamBytes / (1024.0 * 1024.0):N0} MB" : "-",
                s.IsRunning ? $"{s.RunningHandles:N0}" : "-",
                $"{s.LagImpactScore}/100 - {s.ImpactSummary}",
                s.IsEnabled ? (_isEnglish ? "Disable" : "Tắt") : (_isEnglish ? "Enable" : "Bật"));

            var row = _dgvStartup.Rows[idx];
            row.Tag = s;
            row.Cells["Status"].Style.ForeColor = s.IsEnabled ? DarkTheme.GoodGreen : DarkTheme.TextMuted;
            row.Cells["Impact"].Style.ForeColor = DarkTheme.ScoreColor(s.LagImpactScore);
        }

        _dgvStartup.ResumeLayout();
    }

    private async Task OpenFixDialogAsync()
    {
        if (_latestSnapshot == null) return;
        var recs = FixEngine.AnalyzeRecommendations(_latestSnapshot, _isEnglish);
        using var dlg = new FixDialog(recs, _isEnglish);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ExecutionResults.Count > 0)
        {
            _toast.ShowToast(string.Join(" | ", dlg.ExecutionResults), DarkTheme.GoodGreen, 5200);
            await RefreshTelemetryAsync();
        }
    }

    private void RunRowAction(FixActionType actionType)
    {
        if (_dgvProcesses.SelectedRows.Count == 0) return;
        if (_dgvProcesses.SelectedRows[0].Tag is not ProcessGroupInfo grp) return;

        if (actionType == FixActionType.KillHeavyApp)
        {
            string confirmMsg = _isEnglish
                ? $"Close all {grp.ChildCount} process(es) of {grp.AppName}?"
                : $"Bạn có chắc muốn đóng toàn bộ {grp.ChildCount} tiến trình của {grp.AppName}?";
            if (MessageBox.Show(confirmMsg, "LagDoctor", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
        }

        var rec = new FixRecommendation
        {
            ActionType = actionType,
            TargetApp = grp.AppName,
            TargetPids = grp.Pids.ToList(),
            Selected = true
        };

        var results = FixEngine.ExecuteFixes(new[] { rec }, _isEnglish);
        if (results.Count > 0)
        {
            _toast.ShowToast(string.Join(" | ", results), actionType == FixActionType.KillHeavyApp ? DarkTheme.WarnAmber : DarkTheme.GoodGreen);
            _ = RefreshTelemetryAsync();
        }
    }

    private void RunDirectFix(FixActionType actionType, string targetApp)
    {
        if (actionType == FixActionType.RestartExplorer)
        {
            string confirmMsg = _isEnglish
                ? "Restart Windows Explorer (taskbar will flicker briefly)?"
                : "Khởi động lại Windows Explorer (thanh taskbar sẽ nháy nhẹ trong vài giây)?";
            if (MessageBox.Show(confirmMsg, "LagDoctor", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
        }

        var rec = new FixRecommendation
        {
            ActionType = actionType,
            TargetApp = targetApp,
            Selected = true
        };

        var results = FixEngine.ExecuteFixes(new[] { rec }, _isEnglish);
        if (results.Count > 0)
        {
            _toast.ShowToast(string.Join(" | ", results), DarkTheme.AccentCyan);
            _ = RefreshTelemetryAsync();
        }
    }

    private void ShowHistoryDialog()
    {
        using var dlg = new HistoryDialog(_isEnglish);
        dlg.ShowDialog(this);
    }

    private void ExportAiLog()
    {
        if (_latestSnapshot == null) return;
        if (_startupApps.Count == 0)
            _startupApps = StartupAnalyzer.ScanStartupApps(_latestSnapshot, _isEnglish);

        string report = AiLogExporter.BuildDiagnosticPrompt(_latestSnapshot, _startupApps);
        try
        {
            Clipboard.SetText(report);
        }
        catch { }

        _toast.ShowToast(
            _isEnglish ? "AI diagnostic log copied to clipboard!" : "Đã copy log chẩn đoán AI vào Clipboard!",
            DarkTheme.AccentCyan,
            4000);

        string msg = _isEnglish
            ? "AI diagnostic log copied to clipboard!\nDo you also want to save it as a .md file?"
            : "Đã copy log chẩn đoán AI vào Clipboard!\nBạn có muốn lưu thêm ra file .md không?";

        if (MessageBox.Show(msg, "LagDoctor - Export AI Log", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
        {
            using var sfd = new SaveFileDialog
            {
                Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt",
                FileName = $"LagDoctor_Log_{DateTime.Now:yyyyMMdd_HHmmss}.md"
            };
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                File.WriteAllText(sfd.FileName, report);
                _toast.ShowToast(_isEnglish ? "Saved diagnostic .md file." : "Đã lưu file chẩn đoán .md.", DarkTheme.GoodGreen);
            }
        }
    }

    private void ApplyLocalization()
    {
        _btnLangVie.BackColor = !_isEnglish ? DarkTheme.WarnAmber : DarkTheme.CardBgAlt;
        _btnLangVie.ForeColor = !_isEnglish ? Color.FromArgb(15, 20, 28) : DarkTheme.TextSecondary;
        _btnLangEng.BackColor = _isEnglish ? DarkTheme.WarnAmber : DarkTheme.CardBgAlt;
        _btnLangEng.ForeColor = _isEnglish ? Color.FromArgb(15, 20, 28) : DarkTheme.TextSecondary;
        _btnLangVie.Invalidate();
        _btnLangEng.Invalidate();

        _btnAdmin.Text = _isAdmin
            ? (_isEnglish ? "Admin ✓" : "Admin ✓")
            : (_isEnglish ? "Run as Admin" : "Chạy quyền Admin");

        _btnQuickScan.Text = _isEnglish ? "Quick Scan" : "Quét nhanh";
        _btnDeepScan.Text = _isDeepScanning
            ? (_isEnglish ? $"Stop ({_deepScanSecondsLeft}s)" : $"Dừng ({_deepScanSecondsLeft}s)")
            : (_isEnglish ? "Deep Scan 60s" : "Quét kỹ 60s");
        _btnExportAi.Text = _isEnglish ? "Export AI Log" : "Xuất log AI";
        _btnHistory.Text = _isEnglish ? "History" : "Lịch sử";
        _btnOpenSysMonitor.Text = _isEnglish ? "Open System Monitor" : "Mở System Monitor";

        _btnFilterAll.Text = _isEnglish ? "All" : "Tất cả";
        _btnFilterUser.Text = _isEnglish ? "User Apps" : "App thường";
        _btnFilterSystem.Text = "System";
        _btnFilterHigh.Text = _isEnglish ? "High Load" : "Chiếm tải cao";
        _btnFilterSeverity.Text = _severityFilter switch
        {
            LagSeverity.Light => _isEnglish ? "Light only" : "Chỉ Nhẹ",
            LagSeverity.Normal => _isEnglish ? "Normal only" : "Chỉ Bình thường",
            LagSeverity.Lagging => _isEnglish ? "Lagging only" : "Chỉ Gây lag",
            LagSeverity.Severe => _isEnglish ? "Severe only" : "Chỉ Lag nặng",
            _ => _isEnglish ? "All levels" : "Tất cả mức"
        };
        _txtSearch.PlaceholderText = _isEnglish ? "Search app..." : "Tìm app...";

        _btnRowTrim.Text = _isEnglish ? "Trim RAM" : "Giải phóng RAM";
        _btnRowLowerCpu.Text = _isEnglish ? "Lower CPU" : "Hạ ưu tiên CPU";
        _btnRowRestartExplorer.Text = _isEnglish ? "Restart Explorer" : "Khởi động Explorer";
        _btnRowKill.Text = _isEnglish ? "Kill App" : "Đóng App";

        _ctxLowerCpu.Text = _isEnglish ? "Lower CPU Priority (BelowNormal)" : "Hạ ưu tiên CPU (BelowNormal)";
        _ctxTrimRam.Text = _isEnglish ? "Trim Standby RAM (EmptyWorkingSet)" : "Giải phóng RAM đệm (Trim)";
        _ctxKillApp.Text = _isEnglish ? "Close App (Kill)" : "Đóng App (Kill)";

        _btnStartupAll.Text = _isEnglish ? "All" : "Tất cả";
        _btnStartupEnabled.Text = _isEnglish ? "Enabled" : "Đang bật";
        _btnStartupHeavy.Text = _isEnglish ? "Heavy" : "Nặng máy";
        _txtStartupSearch.PlaceholderText = _isEnglish ? "Search startup..." : "Tìm startup...";
        _btnRescanStartup.Text = _isEnglish ? "Rescan Startup" : "Quét lại Startup";
        UpdateAutoStartButton();

        UpdateTableTitle();
        UpdateSelectedProcessBar();
        if (_latestSnapshot != null) RenderSnapshot(_latestSnapshot);
        if (_activeTab == 1) RefreshStartupList();
    }

    private void UpdateTableTitle()
    {
        string dimName = _selectedDimension switch
        {
            "Handles" => "Handles",
            "CPU" => "CPU",
            "Disk" => "Disk I/O",
            _ => "RAM & Pagefile"
        };
        _lblTableTitle.Text = _isEnglish ? $"Process List: {dimName}" : $"Danh sách Process: {dimName}";
    }

    private void UpdateAutoStartButton()
    {
        bool enabled = StartupAnalyzer.IsAutoStartEnabled();
        _btnAutoStartLagDoctor.Text = enabled
            ? (_isEnglish ? "✓ Auto-start with Windows (tray)" : "✓ Tự khởi động cùng Windows (tray)")
            : (_isEnglish ? "Auto-start with Windows (tray)" : "Tự khởi động cùng Windows (tray)");
        _btnAutoStartLagDoctor.BackColor = enabled ? DarkTheme.AccentGreen : DarkTheme.CardBgAlt;
        _btnAutoStartLagDoctor.ForeColor = enabled ? Color.FromArgb(14, 22, 10) : DarkTheme.TextPrimary;
        _btnAutoStartLagDoctor.Invalidate();
    }

    private void UpdateFilterButtons()
    {
        _btnFilterAll.IsActive = _categoryFilter == "All";
        _btnFilterUser.IsActive = _categoryFilter == "User";
        _btnFilterSystem.IsActive = _categoryFilter == "System";
        _btnFilterHigh.IsActive = _highLoadOnly;
        _btnFilterSeverity.IsActive = _severityFilter.HasValue;

        _btnFilterAll.BackColor = _btnFilterAll.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterUser.BackColor = _btnFilterUser.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterSystem.BackColor = _btnFilterSystem.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterHigh.BackColor = _btnFilterHigh.IsActive ? DarkTheme.WarnAmber : DarkTheme.CardBgAlt;
        _btnFilterHigh.ForeColor = _btnFilterHigh.IsActive ? Color.FromArgb(15, 20, 28) : DarkTheme.TextPrimary;
        _btnFilterSeverity.BackColor = _btnFilterSeverity.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;

        _btnFilterSeverity.Text = _severityFilter switch
        {
            LagSeverity.Light => _isEnglish ? "Light only" : "Chỉ Nhẹ",
            LagSeverity.Normal => _isEnglish ? "Normal only" : "Chỉ Bình thường",
            LagSeverity.Lagging => _isEnglish ? "Lagging only" : "Chỉ Gây lag",
            LagSeverity.Severe => _isEnglish ? "Severe only" : "Chỉ Lag nặng",
            _ => _isEnglish ? "All levels" : "Tất cả mức"
        };

        _btnFilterAll.Invalidate();
        _btnFilterUser.Invalidate();
        _btnFilterSystem.Invalidate();
        _btnFilterHigh.Invalidate();
        _btnFilterSeverity.Invalidate();
    }

    private void UpdateStartupFilterButtons()
    {
        _btnStartupAll.IsActive = _startupFilter == "All";
        _btnStartupEnabled.IsActive = _startupFilter == "Enabled";
        _btnStartupHeavy.IsActive = _startupFilter == "Heavy";

        _btnStartupAll.BackColor = _btnStartupAll.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnStartupEnabled.BackColor = _btnStartupEnabled.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnStartupHeavy.BackColor = _btnStartupHeavy.IsActive ? DarkTheme.WarnAmber : DarkTheme.CardBgAlt;
        _btnStartupHeavy.ForeColor = _btnStartupHeavy.IsActive ? Color.FromArgb(15, 20, 28) : DarkTheme.TextPrimary;

        _btnStartupAll.Invalidate();
        _btnStartupEnabled.Invalidate();
        _btnStartupHeavy.Invalidate();
    }

    private string SeverityText(LagSeverity sev) => sev switch
    {
        LagSeverity.Severe => _isEnglish ? "Severe lag" : "Lag rất nặng",
        LagSeverity.Lagging => _isEnglish ? "Causing lag" : "Gây lag",
        LagSeverity.Normal => _isEnglish ? "Normal" : "Bình thường",
        _ => _isEnglish ? "Light" : "Nhẹ"
    };

    private static string FormatGb(long bytes)
    {
        if (bytes <= 0) return "0 GB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
    }

    private static string FormatRate(double bytesPerSec)
    {
        if (bytesPerSec < 1024) return "0 KB/s";
        double kb = bytesPerSec / 1024.0;
        if (kb < 1024) return $"{kb:N0} KB/s";
        return $"{kb / 1024.0:F1} MB/s";
    }
}
