using System.Diagnostics;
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
    private bool _isCapturing;

    // Filter state
    private string _categoryFilter = "All"; // All, User, System
    private bool _highLoadOnly;
    private string _selectedDimension = "RAM"; // RAM, Handles, CPU, Disk
    private string _searchQuery = string.Empty;

    private readonly System.Windows.Forms.Timer _liveTimer = new();

    // Header controls
    private Panel _headerPanel = null!;
    private RoundedButton _btnTabLag = null!;
    private RoundedButton _btnTabStartup = null!;
    private RoundedButton _btnLangVie = null!;
    private RoundedButton _btnLangEng = null!;

    // Page containers
    private Panel _pageLag = null!;
    private Panel _pageStartup = null!;

    // Lag page toolbar
    private RoundedButton _btnQuickScan = null!;
    private RoundedButton _btnDeepScan = null!;
    private Label _lblLiveStatus = null!;
    private RoundedButton _btnExportAi = null!;

    // Metric cards & Equalizer
    private Panel _cardsContainer = null!;
    private MetricCardPanel _cardRam = null!;
    private MetricCardPanel _cardHandles = null!;
    private MetricCardPanel _cardCpu = null!;
    private MetricCardPanel _cardDiskGpu = null!;
    private LagScoreEqualizerPanel _equalizer = null!;

    // Process table & filters
    private Label _lblTableTitle = null!;
    private RoundedButton _btnFilterAll = null!;
    private RoundedButton _btnFilterUser = null!;
    private RoundedButton _btnFilterSystem = null!;
    private RoundedButton _btnFilterHigh = null!;
    private TextBox _txtSearch = null!;
    private DataGridView _dgvProcesses = null!;

    // Startup page
    private Label _lblStartupSummary = null!;
    private RoundedButton _btnRescanStartup = null!;
    private DataGridView _dgvStartup = null!;

    public MainForm()
    {
        Text = "LagDoctor v1.0 - Real-time Lag Diagnostics";
        Size = new Size(1280, 820);
        MinimumSize = new Size(1080, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();
        ApplyLocalization();

        _liveTimer.Interval = 2500;
        _liveTimer.Tick += async (_, _) => await RefreshTelemetryAsync();

        Shown += async (_, _) =>
        {
            await RefreshTelemetryAsync();
            RefreshStartupList();
            _liveTimer.Start();
        };

        FormClosing += (_, _) =>
        {
            _liveTimer.Stop();
            _telemetry.Dispose();
        };
    }

    private void BuildLayout()
    {
        // 1. Header
        _headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 62,
            BackColor = DarkTheme.BgHeader,
            Padding = new Padding(16, 10, 16, 10)
        };
        Controls.Add(_headerPanel);

        var lblBrand = new Label
        {
            Text = "LagDoctor",
            Font = new Font("Segoe UI", 14f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(18, 16),
            AutoSize = true
        };
        _headerPanel.Controls.Add(lblBrand);

        _btnTabLag = new RoundedButton
        {
            Location = new Point(220, 10),
            Size = new Size(220, 42),
            BackColor = Color.FromArgb(24, 48, 82),
            IsActive = true,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };
        _btnTabLag.Click += (_, _) => SwitchTab(0);
        _headerPanel.Controls.Add(_btnTabLag);

        _btnTabStartup = new RoundedButton
        {
            Location = new Point(450, 10),
            Size = new Size(220, 42),
            BackColor = DarkTheme.CardBg,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };
        _btnTabStartup.Click += (_, _) => SwitchTab(1);
        _headerPanel.Controls.Add(_btnTabStartup);

        _btnLangVie = new RoundedButton
        {
            Text = "VIE",
            Size = new Size(48, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(_headerPanel.Width - 122, 17),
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
            Size = new Size(48, 28),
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
        _headerPanel.SendToBack(); // Ensures Dock.Top stays at top, Dock.Fill fills remaining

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
            Size = new Size(134, 34),
            BackColor = DarkTheme.AccentBlue,
            BorderColor = DarkTheme.AccentBlue,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnDeepScan.Click += (_, _) => ToggleDeepScan();
        toolbar.Controls.Add(_btnDeepScan);

        _lblLiveStatus = new Label
        {
            Location = new Point(282, 10),
            Size = new Size(420, 22),
            ForeColor = DarkTheme.GoodGreen,
            Font = new Font("Segoe UI", 9f)
        };
        toolbar.Controls.Add(_lblLiveStatus);

        _btnExportAi = new RoundedButton
        {
            Size = new Size(134, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(toolbar.Width - 134, 4),
            BackColor = DarkTheme.CardBgAlt,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnExportAi.Click += (_, _) => ExportAiLog();
        toolbar.Controls.Add(_btnExportAi);

        // Top Dashboard (4 Cards + Equalizer)
        _cardsContainer = new Panel { Dock = DockStyle.Top, Height = 256, BackColor = DarkTheme.BgMain, Padding = new Padding(0, 6, 0, 10) };
        _pageLag.Controls.Add(_cardsContainer);

        _cardRam = new MetricCardPanel { IsSelected = true };
        _cardHandles = new MetricCardPanel();
        _cardCpu = new MetricCardPanel();
        _cardDiskGpu = new MetricCardPanel();
        _equalizer = new LagScoreEqualizerPanel();

        _cardRam.Click += (_, _) => SelectDimension("RAM");
        _cardHandles.Click += (_, _) => SelectDimension("Handles");
        _cardCpu.Click += (_, _) => SelectDimension("CPU");
        _cardDiskGpu.Click += (_, _) => SelectDimension("Disk");
        _equalizer.FixNowButton.Click += async (_, _) => await OpenFixDialogAsync();

        _cardsContainer.Controls.AddRange(new Control[] { _cardRam, _cardHandles, _cardCpu, _cardDiskGpu, _equalizer });
        _cardsContainer.Resize += (_, _) => LayoutDashboardCards();

        // Bottom Process Panel
        var procWrapper = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.CardBg, Padding = new Padding(12) };
        _pageLag.Controls.Add(procWrapper);

        // Order Dock properly: Bottom/Fill must be added in reverse Z-order or BringToFront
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
            Width = 170,
            Height = 26,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 174, 7),
            BackColor = DarkTheme.BgMain,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Tìm app..."
        };
        _txtSearch.TextChanged += (_, _) => { _searchQuery = _txtSearch.Text.Trim(); RenderProcessGrid(); };
        filterBar.Controls.Add(_txtSearch);

        _btnFilterHigh = new RoundedButton
        {
            Size = new Size(116, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 298, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterHigh.Click += (_, _) => { _highLoadOnly = !_highLoadOnly; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterHigh);

        _btnFilterSystem = new RoundedButton
        {
            Size = new Size(76, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 382, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterSystem.Click += (_, _) => { _categoryFilter = "System"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterSystem);

        _btnFilterUser = new RoundedButton
        {
            Size = new Size(94, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 484, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterUser.Click += (_, _) => { _categoryFilter = "User"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterUser);

        _btnFilterAll = new RoundedButton
        {
            Size = new Size(70, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(filterBar.Width - 562, 6),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnFilterAll.Click += (_, _) => { _categoryFilter = "All"; UpdateFilterButtons(); RenderProcessGrid(); };
        filterBar.Controls.Add(_btnFilterAll);

        _dgvProcesses = CreateDarkGrid();
        _dgvProcesses.Dock = DockStyle.Fill;
        _dgvProcesses.RowTemplate.Height = 38;
        procWrapper.Controls.Add(_dgvProcesses);
        _dgvProcesses.BringToFront();

        _dgvProcesses.Columns.Add(new DataGridViewImageColumn { Name = "Icon", HeaderText = "", Width = 32, ImageLayout = DataGridViewImageCellLayout.Zoom });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "App", HeaderText = "App", Width = 220 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Loại", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Procs", HeaderText = "Process con", Width = 90 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "LagScore", HeaderText = "Lag Score", Width = 105 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "RAM", HeaderText = "RAM", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Pagefile", HeaderText = "Pagefile", Width = 100 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Handles", HeaderText = "Handles", Width = 90 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "CPU", HeaderText = "CPU", Width = 80 });
        _dgvProcesses.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiskIO", HeaderText = "Disk I/O", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        var ctx = new ContextMenuStrip();
        ctx.Items.Add("Hạ ưu tiên CPU (BelowNormal)", null, (_, _) => RunRowAction(FixActionType.LowerHighCpuPriority));
        ctx.Items.Add("Giải phóng RAM đệm (Trim)", null, (_, _) => RunRowAction(FixActionType.TrimWorkingSets));
        ctx.Items.Add("Đóng App (Kill)", null, (_, _) => RunRowAction(FixActionType.KillHeavyApp));
        _dgvProcesses.ContextMenuStrip = ctx;

        UpdateFilterButtons();
    }

    private void BuildStartupPage()
    {
        var topBar = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = DarkTheme.BgMain };
        _pageStartup.Controls.Add(topBar);

        _lblStartupSummary = new Label
        {
            Location = new Point(2, 12),
            Size = new Size(700, 24),
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary
        };
        topBar.Controls.Add(_lblStartupSummary);

        _btnRescanStartup = new RoundedButton
        {
            Size = new Size(140, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topBar.Width - 140, 6),
            BackColor = DarkTheme.AccentBlue,
            BorderColor = DarkTheme.AccentBlue,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _btnRescanStartup.Click += (_, _) => RefreshStartupList();
        topBar.Controls.Add(_btnRescanStartup);

        _dgvStartup = CreateDarkGrid();
        _dgvStartup.Dock = DockStyle.Fill;
        _dgvStartup.RowTemplate.Height = 38;
        _pageStartup.Controls.Add(_dgvStartup);
        _dgvStartup.BringToFront();

        _dgvStartup.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "App", Width = 210 });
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
                }
                else
                {
                    MessageBox.Show(err, "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        };
    }

    private void LayoutDashboardCards()
    {
        int w = _cardsContainer.ClientSize.Width;
        int h = _cardsContainer.ClientSize.Height - 16;
        if (w < 400 || h < 120) return;

        int eqW = Math.Max(310, (int)(w * 0.34));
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
            SelectionBackColor = Color.FromArgb(32, 48, 72),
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

    private void ToggleDeepScan()
    {
        if (_isDeepScanning)
        {
            _isDeepScanning = false;
            _liveTimer.Interval = 2500;
            ApplyLocalization();
            return;
        }

        _isDeepScanning = true;
        _deepScanSecondsLeft = 60;
        _liveTimer.Interval = 1000;
        ApplyLocalization();
    }

    private async Task RefreshTelemetryAsync()
    {
        if (_isCapturing) return;
        _isCapturing = true;
        try
        {
            if (_isDeepScanning)
            {
                _deepScanSecondsLeft--;
                if (_deepScanSecondsLeft <= 0)
                {
                    _isDeepScanning = false;
                    _liveTimer.Interval = 2500;
                }
            }

            var snap = await Task.Run(() => _telemetry.CaptureSnapshot());
            _latestSnapshot = snap;
            RenderSnapshot(snap);
        }
        finally
        {
            _isCapturing = false;
        }
    }

    private void RenderSnapshot(SystemSnapshot snap)
    {
        // Header tab subtitle
        _btnTabLag.Text = $"Lag Doctor & Fix  ({snap.OverallLagScore}/100 - {SeverityText(snap.OverallSeverity)})";
        _btnTabLag.Invalidate();

        // Live status
        string timeStr = snap.Timestamp.ToString("HH:mm:ss");
        _lblLiveStatus.Text = _isDeepScanning
            ? (_isEnglish ? $"● Deep Scan 60s ({_deepScanSecondsLeft}s) • #{snap.ScanCount}" : $"● Đang quét kỹ ({_deepScanSecondsLeft}s) • Lần #{snap.ScanCount}")
            : (_isEnglish ? $"● Live  Updated {timeStr} • Scan #{snap.ScanCount}" : $"● Live  Cập nhật {timeStr} • Lần đo #{snap.ScanCount}");

        // 4 Cards
        _cardRam.Title = "RAM & Pagefile";
        _cardRam.Score = snap.RamScore;
        _cardRam.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.RamScore));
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
        _cardCpu.Description = _isEnglish
            ? "Core saturation causes mouse stutter, key delay and audio crackle"
            : "Quá tải làm đơ chuột, trễ phím và giật tiếng";
        _cardCpu.BottomLeftText = _isEnglish
            ? $"Load {snap.CpuTotalPercent:F1}%"
            : $"Đang tải {snap.CpuTotalPercent:F1}%";
        _cardCpu.BottomRightText = _isEnglish
            ? $"Peak core {snap.CpuMaxCorePercent:F0}%"
            : $"Core cao nhất {snap.CpuMaxCorePercent:F0}%";
        _cardCpu.Invalidate();

        _cardDiskGpu.Title = "NVMe SSD & GPU";
        _cardDiskGpu.Score = snap.DiskGpuScore;
        _cardDiskGpu.SeverityLabel = SeverityText(TelemetryEngine.ToSeverity(snap.DiskGpuScore));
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
        _equalizer.HintText = _isEnglish ? "Click a card to sort by dimension" : "Nhấn thẻ để lọc theo nhóm";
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

        _dgvProcesses.SuspendLayout();
        _dgvProcesses.Rows.Clear();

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
        }

        _dgvProcesses.ResumeLayout();
    }

    private void RefreshStartupList()
    {
        _startupApps = StartupAnalyzer.ScanStartupApps(_latestSnapshot, _isEnglish);
        _btnTabStartup.Text = _isEnglish
            ? $"Startup Check & Optimize ({_startupApps.Count})"
            : $"Startup Check & Optimize ({_startupApps.Count} app)";
        _btnTabStartup.Invalidate();

        int heavyCount = _startupApps.Count(s => s.IsEnabled && s.LagImpactScore >= 40);
        _lblStartupSummary.Text = _isEnglish
            ? $"Found {_startupApps.Count} startup apps • {heavyCount} heavy apps currently affecting performance"
            : $"Phát hiện {_startupApps.Count} app khởi động cùng Win • {heavyCount} app đang chạy nặng máy";

        _dgvStartup.SuspendLayout();
        _dgvStartup.Rows.Clear();

        foreach (var s in _startupApps)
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
            MessageBox.Show(string.Join(Environment.NewLine, dlg.ExecutionResults), "LagDoctor Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
            await RefreshTelemetryAsync();
        }
    }

    private void RunRowAction(FixActionType actionType)
    {
        if (_dgvProcesses.SelectedRows.Count == 0) return;
        if (_dgvProcesses.SelectedRows[0].Tag is not ProcessGroupInfo grp) return;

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
            MessageBox.Show(string.Join(Environment.NewLine, results), "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _ = RefreshTelemetryAsync();
        }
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

        _btnQuickScan.Text = _isEnglish ? "Quick Scan" : "Quét nhanh";
        _btnDeepScan.Text = _isDeepScanning
            ? (_isEnglish ? $"Stop ({_deepScanSecondsLeft}s)" : $"Dừng ({_deepScanSecondsLeft}s)")
            : (_isEnglish ? "Deep Scan 60s" : "Quét kỹ 60s");
        _btnExportAi.Text = _isEnglish ? "Export AI Log" : "Xuất log AI";

        _btnFilterAll.Text = _isEnglish ? "All" : "Tất cả";
        _btnFilterUser.Text = _isEnglish ? "User Apps" : "App thường";
        _btnFilterSystem.Text = "System";
        _btnFilterHigh.Text = _isEnglish ? "High Load" : "Chiếm tải cao";
        _txtSearch.PlaceholderText = _isEnglish ? "Search app..." : "Tìm app...";
        _btnRescanStartup.Text = _isEnglish ? "Rescan Startup" : "Quét lại Startup";

        UpdateTableTitle();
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

    private void UpdateFilterButtons()
    {
        _btnFilterAll.IsActive = _categoryFilter == "All";
        _btnFilterUser.IsActive = _categoryFilter == "User";
        _btnFilterSystem.IsActive = _categoryFilter == "System";
        _btnFilterHigh.IsActive = _highLoadOnly;

        _btnFilterAll.BackColor = _btnFilterAll.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterUser.BackColor = _btnFilterUser.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterSystem.BackColor = _btnFilterSystem.IsActive ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnFilterHigh.BackColor = _btnFilterHigh.IsActive ? DarkTheme.WarnAmber : DarkTheme.CardBgAlt;
        _btnFilterHigh.ForeColor = _btnFilterHigh.IsActive ? Color.FromArgb(15, 20, 28) : DarkTheme.TextPrimary;

        _btnFilterAll.Invalidate();
        _btnFilterUser.Invalidate();
        _btnFilterSystem.Invalidate();
        _btnFilterHigh.Invalidate();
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
