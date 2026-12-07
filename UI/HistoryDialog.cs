using System.Drawing.Drawing2D;
using frm_lag_doctor.Core;

namespace frm_lag_doctor.UI;

public sealed class HistoryDialog : Form
{
    private readonly bool _isEnglish;
    private List<LagHistoryEntry> _entries = new();
    private TimeSpan _lookback = TimeSpan.FromHours(24);
    private Panel _chart = null!;
    private Label _lblSummary = null!;
    private RoundedButton _btn24h = null!;
    private RoundedButton _btn7d = null!;
    private RoundedButton _btnAll = null!;
    private Label _lblOffendersTitle = null!;
    private Label _lblOffenders = null!;

    public HistoryDialog(bool isEnglish)
    {
        _isEnglish = isEnglish;

        Text = isEnglish ? "LagDoctor - Lag Score History" : "LagDoctor - Lịch sử Lag Score";
        ClientSize = new Size(720, 580);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        HandleCreated += (_, _) => NativeInterop.EnableDarkTitleBar(Handle);

        BuildUi();
        LoadAndRender();
    }

    private void BuildUi()
    {
        var lblTitle = new Label
        {
            Text = _isEnglish ? "Lag Score trend across sessions" : "Xu hướng Lag Score qua các phiên chạy",
            Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold),
            Location = new Point(20, 16),
            // Previously 460 wide, which reached x=480 — overlapping the "24h" button starting at
            // x=400 (not double-buffered like RoundedButton, so the overlap painted as GDI
            // corruption: the button looked blank). Narrowed with a safety margin before the buttons,
            // plus ellipsis so a longer translation clips instead of growing back into them.
            Size = new Size(370, 24),
            AutoEllipsis = true
        };
        Controls.Add(lblTitle);

        _btn24h = MakeRangeButton(_isEnglish ? "24h" : "24 giờ", 400);
        _btn7d = MakeRangeButton(_isEnglish ? "7 days" : "7 ngày", 494);
        _btnAll = MakeRangeButton(_isEnglish ? "All" : "Tất cả", 588);
        _btn24h.Click += (_, _) => { _lookback = TimeSpan.FromHours(24); LoadAndRender(); };
        _btn7d.Click += (_, _) => { _lookback = TimeSpan.FromDays(7); LoadAndRender(); };
        _btnAll.Click += (_, _) => { _lookback = TimeSpan.FromDays(3650); LoadAndRender(); };

        _chart = new Panel
        {
            Location = new Point(20, 56),
            Size = new Size(668, 300),
            BackColor = DarkTheme.CardBg
        };
        _chart.Paint += Chart_Paint;
        Controls.Add(_chart);

        _lblSummary = new Label
        {
            Location = new Point(20, 366),
            Size = new Size(668, 22),
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 9f)
        };
        Controls.Add(_lblSummary);

        _lblOffendersTitle = new Label
        {
            Text = _isEnglish ? "Repeat offenders (apps most often the #1 lag cause, score ≥60):" : "Thủ phạm lặp lại (app thường là nguyên nhân #1 gây lag, điểm ≥60):",
            Location = new Point(20, 398),
            Size = new Size(668, 20),
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary
        };
        Controls.Add(_lblOffendersTitle);

        _lblOffenders = new Label
        {
            Location = new Point(20, 422),
            Size = new Size(668, 90),
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 9f)
        };
        Controls.Add(_lblOffenders);

        var btnClose = new RoundedButton
        {
            Text = _isEnglish ? "Close" : "Đóng",
            Location = new Point(576, 518),
            Size = new Size(112, 36),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextPrimary
        };
        btnClose.Click += (_, _) => Close();
        Controls.Add(btnClose);
    }

    private RoundedButton MakeRangeButton(string text, int x)
    {
        var btn = new RoundedButton
        {
            Text = text,
            Location = new Point(x, 14),
            Size = new Size(88, 28),
            BackColor = DarkTheme.CardBgAlt,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        Controls.Add(btn);
        return btn;
    }

    private void LoadAndRender()
    {
        _entries = LagHistoryStore.ReadEntries(_lookback);

        _btn24h.BackColor = _lookback == TimeSpan.FromHours(24) ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btn7d.BackColor = _lookback == TimeSpan.FromDays(7) ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;
        _btnAll.BackColor = _lookback.TotalDays > 3000 ? DarkTheme.AccentBlue : DarkTheme.CardBgAlt;

        if (_entries.Count == 0)
        {
            _lblSummary.Text = _isEnglish
                ? "No history yet — keep the app running a bit longer to build a trend (1 sample/minute)."
                : "Chưa có dữ liệu — để app chạy thêm một lúc để tích lũy xu hướng (1 mẫu/phút).";
        }
        else
        {
            int avg = (int)_entries.Average(e => e.OverallLagScore);
            int peak = _entries.Max(e => e.OverallLagScore);
            var peakEntry = _entries.First(e => e.OverallLagScore == peak);
            _lblSummary.Text = _isEnglish
                ? $"{_entries.Count} samples • Avg {avg}/100 • Peak {peak}/100 at {peakEntry.TimestampUtc.ToLocalTime():dd/MM HH:mm}"
                : $"{_entries.Count} mẫu • TB {avg}/100 • Đỉnh {peak}/100 lúc {peakEntry.TimestampUtc.ToLocalTime():dd/MM HH:mm}";
        }

        var offenders = LagHistoryStore.GetRepeatOffenders(_lookback);
        _lblOffenders.Text = offenders.Count == 0
            ? (_isEnglish ? "None — no app has repeatedly driven the Lag Score up in this range." : "Không có — chưa app nào lặp lại là nguyên nhân chính trong khoảng thời gian này.")
            : string.Join(Environment.NewLine, offenders.Select((o, i) => _isEnglish
                ? $"{i + 1}. {o.AppName} — {o.IncidentCount} episodes, avg score {o.AvgScore}/100"
                : $"{i + 1}. {o.AppName} — {o.IncidentCount} lần, điểm TB {o.AvgScore}/100"));

        _chart.Invalidate();
    }

    private void Chart_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(DarkTheme.CardBg);

        const int padL = 36, padR = 14, padT = 14, padB = 26;
        int left = padL, right = _chart.Width - padR, top = padT, bottom = _chart.Height - padB;
        if (right <= left || bottom <= top) return;

        using var gridPen = new Pen(Color.FromArgb(40, DarkTheme.TextMuted));
        using var axisFont = new Font("Segoe UI", 7.5f);
        for (int level = 0; level <= 100; level += 25)
        {
            float y = bottom - (level / 100f) * (bottom - top);
            g.DrawLine(gridPen, left, y, right, y);
            TextRenderer.DrawText(g, level.ToString(), axisFont, new Rectangle(0, (int)y - 8, padL - 4, 16), DarkTheme.TextMuted, TextFormatFlags.Right);
        }

        if (_entries.Count < 2)
        {
            TextRenderer.DrawText(g, _isEnglish ? "Not enough data to draw a trend yet." : "Chưa đủ dữ liệu để vẽ xu hướng.",
                new Font("Segoe UI", 9f), new Rectangle(left, top, right - left, bottom - top),
                DarkTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var ordered = _entries.OrderBy(x => x.TimestampUtc).ToList();
        var minTs = ordered[0].TimestampUtc;
        var maxTs = ordered[^1].TimestampUtc;
        double spanTicks = Math.Max(1, (maxTs - minTs).Ticks);

        var pts = new PointF[ordered.Count];
        for (int i = 0; i < ordered.Count; i++)
        {
            float x = left + (float)((ordered[i].TimestampUtc - minTs).Ticks / spanTicks) * (right - left);
            float y = bottom - (ordered[i].OverallLagScore / 100f) * (bottom - top);
            pts[i] = new PointF(x, y);
        }

        using var linePen = new Pen(DarkTheme.AccentCyan, 1.8f) { LineJoin = LineJoin.Round };
        g.DrawLines(linePen, pts);

        using var fillBrush = new SolidBrush(Color.FromArgb(40, DarkTheme.AccentCyan));
        var fillPts = new List<PointF> { new(pts[0].X, bottom) };
        fillPts.AddRange(pts);
        fillPts.Add(new PointF(pts[^1].X, bottom));
        g.FillPolygon(fillBrush, fillPts.ToArray());

        using var axisFont2 = new Font("Segoe UI", 7.5f);
        TextRenderer.DrawText(g, minTs.ToLocalTime().ToString("dd/MM HH:mm"), axisFont2, new Rectangle(left, bottom + 4, 110, 16), DarkTheme.TextMuted);
        TextRenderer.DrawText(g, maxTs.ToLocalTime().ToString("dd/MM HH:mm"), axisFont2, new Rectangle(right - 110, bottom + 4, 110, 16), DarkTheme.TextMuted, TextFormatFlags.Right);
    }
}
