using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace frm_lag_doctor.UI;

internal static class DarkTheme
{
    public static readonly Color BgMain = Color.FromArgb(13, 18, 28);
    public static readonly Color BgHeader = Color.FromArgb(17, 23, 35);
    public static readonly Color CardBg = Color.FromArgb(21, 28, 40);
    public static readonly Color CardBgAlt = Color.FromArgb(26, 35, 50);
    public static readonly Color CardHover = Color.FromArgb(28, 38, 56);
    public static readonly Color CardBorder = Color.FromArgb(38, 50, 70);
    public static readonly Color AccentBlue = Color.FromArgb(28, 134, 238);
    public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);
    public static readonly Color AccentGreen = Color.FromArgb(148, 226, 46);
    public static readonly Color WarnAmber = Color.FromArgb(245, 166, 35);
    public static readonly Color DangerRed = Color.FromArgb(255, 86, 86);
    public static readonly Color GoodGreen = Color.FromArgb(46, 204, 113);
    public static readonly Color TextPrimary = Color.FromArgb(236, 242, 248);
    public static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
    public static readonly Color TextMuted = Color.FromArgb(100, 116, 139);

    public static Color ScoreColor(int score) => score switch
    {
        >= 80 => DangerRed,
        >= 60 => WarnAmber,
        >= 40 => GoodGreen,
        _ => Color.FromArgb(52, 211, 153)
    };

    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public sealed class RoundedButton : Button
{
    private bool _isHovered;
    private bool _isPressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 8;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = DarkTheme.CardBorder;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsActive { get; set; }

    public RoundedButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = DarkTheme.CardBgAlt;
        ForeColor = DarkTheme.TextPrimary;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _isHovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _isHovered = false;
        _isPressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _isPressed = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _isPressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = DarkTheme.RoundedRect(rect, CornerRadius);

        Color fill = BackColor;
        Color border = IsActive ? DarkTheme.AccentBlue : BorderColor;

        if (!Enabled)
        {
            fill = DarkTheme.Blend(BackColor, DarkTheme.BgMain, 0.55f);
            border = DarkTheme.CardBorder;
        }
        else if (_isPressed)
        {
            fill = DarkTheme.Blend(BackColor, Color.Black, 0.18f);
        }
        else if (_isHovered)
        {
            bool isBright = BackColor.GetBrightness() > 0.45f;
            fill = DarkTheme.Blend(BackColor, isBright ? Color.White : DarkTheme.AccentBlue, isBright ? 0.16f : 0.20f);
            border = IsActive ? DarkTheme.AccentCyan : DarkTheme.Blend(border, Color.White, 0.25f);
        }

        using var bgBrush = new SolidBrush(fill);
        using var borderPen = new Pen(border, IsActive ? 1.4f : 1f);

        e.Graphics.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        e.Graphics.FillPath(bgBrush, path);
        e.Graphics.DrawPath(borderPen, path);

        Color textCol = Enabled ? ForeColor : DarkTheme.TextMuted;
        var textRect = _isPressed ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height) : rect;
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            textRect,
            textCol,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public sealed class MetricCardPanel : Panel
{
    private readonly List<int> _history = new(18);
    private bool _isHovered;
    private bool _isInfoHovered;
    private Point _mouseDownAt;

    public event Action? InfoClicked;

    private Rectangle InfoIconRect => new(14, Height - 62, 16, 16);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DimensionKey { get; set; } = "RAM";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Score { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SeverityLabel { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Description { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BottomLeftText { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BottomRightText { get; set; } = string.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ActiveBadgeText { get; set; } = "SORT";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSelected { get; set; }

    public MetricCardPanel()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Padding = new Padding(14);
    }

    public void PushHistory(int score)
    {
        _history.Add(Math.Clamp(score, 0, 100));
        if (_history.Count > 18)
            _history.RemoveAt(0);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _isHovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _isHovered = false;
        if (_isInfoHovered) { _isInfoHovered = false; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool overInfo = InfoIconRect.Contains(e.Location);
        if (overInfo != _isInfoHovered)
        {
            _isInfoHovered = overInfo;
            Cursor = overInfo ? Cursors.Hand : Cursors.Hand;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _mouseDownAt = e.Location;
        base.OnMouseDown(e);
    }

    protected override void OnClick(EventArgs e)
    {
        if (InfoIconRect.Contains(_mouseDownAt))
        {
            InfoClicked?.Invoke();
            return;
        }
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        Color accent = DarkTheme.ScoreColor(Score);
        Color baseBg = Score >= 65
            ? Color.FromArgb(36, 28, 22)
            : DarkTheme.CardBg;
        Color cardBg = _isHovered ? DarkTheme.Blend(baseBg, DarkTheme.CardHover, 0.55f) : baseBg;
        Color borderColor = IsSelected
            ? DarkTheme.AccentBlue
            : (_isHovered ? DarkTheme.Blend(DarkTheme.CardBorder, DarkTheme.AccentCyan, 0.45f)
            : (Score >= 65 ? Color.FromArgb(145, accent) : DarkTheme.CardBorder));

        using var path = DarkTheme.RoundedRect(rect, 11);
        using var bgBrush = new SolidBrush(cardBg);
        using var borderPen = new Pen(borderColor, IsSelected ? 1.8f : 1.1f);

        g.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        g.FillPath(bgBrush, path);

        // Subtle left accent strip when selected
        if (IsSelected)
        {
            g.SetClip(path);
            using var stripBrush = new SolidBrush(DarkTheme.AccentBlue);
            g.FillRectangle(stripBrush, 1, 1, 4, Height - 2);
            g.ResetClip();
        }

        g.DrawPath(borderPen, path);

        // Mini sparkline behind lower-middle area
        DrawSparkline(g, accent);

        // Dimension glyph
        DrawDimensionGlyph(g, new Rectangle(14, 13, 16, 16), IsSelected ? DarkTheme.AccentCyan : accent);

        using var titleFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        using var scoreFont = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        using var smallFont = new Font("Segoe UI", 8f);
        using var badgeFont = new Font("Segoe UI", 7f, FontStyle.Bold);
        using var descFont = new Font("Segoe UI", 8.5f);
        using var bottomFont = new Font("Segoe UI Semibold", 8.5f);

        // Title
        int titleX = 35;
        TextRenderer.DrawText(g, Title, titleFont, new Rectangle(titleX, 11, Width - 140, 22), DarkTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

        // Active sort pill
        if (IsSelected)
        {
            var titleSize = TextRenderer.MeasureText(Title, titleFont);
            int pillX = Math.Min(titleX + titleSize.Width + 4, Width - 145);
            if (pillX + 42 < Width - 92)
            {
                var pillRect = new Rectangle(pillX, 14, 42, 16);
                using var pillPath = DarkTheme.RoundedRect(pillRect, 4);
                using var pillBrush = new SolidBrush(Color.FromArgb(35, DarkTheme.AccentBlue));
                using var pillPen = new Pen(Color.FromArgb(140, DarkTheme.AccentBlue), 1f);
                g.FillPath(pillBrush, pillPath);
                g.DrawPath(pillPen, pillPath);
                TextRenderer.DrawText(g, ActiveBadgeText, badgeFont, pillRect, DarkTheme.AccentCyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        // Score top right
        string scoreStr = $"{Score}/100";
        TextRenderer.DrawText(g, scoreStr, scoreFont, new Rectangle(Width - 90, 9, 76, 22), accent, TextFormatFlags.Right);
        TextRenderer.DrawText(g, SeverityLabel, smallFont, new Rectangle(Width - 110, 31, 96, 16), accent, TextFormatFlags.Right);

        // Description
        TextRenderer.DrawText(g, Description, descFont, new Rectangle(14, 38, Width - 118, 34), DarkTheme.TextSecondary, TextFormatFlags.WordBreak);

        // Info icon ("why this score / how to fix")
        var infoRect = InfoIconRect;
        Color infoColor = _isInfoHovered ? DarkTheme.AccentCyan : DarkTheme.TextMuted;
        using (var infoPen = new Pen(infoColor, 1.2f))
        {
            g.DrawEllipse(infoPen, infoRect);
        }
        using var infoFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        TextRenderer.DrawText(g, "i", infoFont, infoRect, infoColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // Progress bar
        int barY = Height - 42;
        var barBgRect = new Rectangle(14, barY, Width - 28, 6);
        using var barBgPath = DarkTheme.RoundedRect(barBgRect, 3);
        using var barBgBrush = new SolidBrush(Color.FromArgb(35, 45, 62));
        g.FillPath(barBgBrush, barBgPath);

        int fillW = Math.Max(6, (int)((Width - 28) * Math.Clamp(Score, 0, 100) / 100.0));
        var barFillRect = new Rectangle(14, barY, fillW, 6);
        using var barFillPath = DarkTheme.RoundedRect(barFillRect, 3);
        using var barFillBrush = new LinearGradientBrush(
            barFillRect,
            DarkTheme.Blend(accent, Color.White, 0.15f),
            accent,
            LinearGradientMode.Horizontal);
        g.FillPath(barFillBrush, barFillPath);

        // Bottom metrics
        TextRenderer.DrawText(g, BottomLeftText, bottomFont, new Rectangle(14, Height - 29, (Width - 28) / 2 + 24, 20), DarkTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, BottomRightText, smallFont, new Rectangle(Width / 2, Height - 29, Width / 2 - 14, 20), DarkTheme.TextSecondary, TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
    }

    private void DrawSparkline(Graphics g, Color accent)
    {
        if (_history.Count < 2) return;

        int left = Width - 96;
        int right = Width - 16;
        int top = 48;
        int bottom = Height - 48;
        if (bottom - top < 12) return;

        var pts = new PointF[_history.Count];
        float step = (float)(right - left) / (_history.Count - 1);
        for (int i = 0; i < _history.Count; i++)
        {
            float x = left + i * step;
            float y = bottom - (_history[i] / 100f) * (bottom - top);
            pts[i] = new PointF(x, y);
        }

        using var linePen = new Pen(Color.FromArgb(110, accent), 1.4f);
        g.DrawLines(linePen, pts);
    }

    private void DrawDimensionGlyph(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.5f);
        switch (DimensionKey)
        {
            case "RAM":
                g.DrawRectangle(pen, r.X + 2, r.Y + 3, r.Width - 4, r.Height - 6);
                g.DrawLine(pen, r.X + 5, r.Y + 6, r.X + 5, r.Y + 10);
                g.DrawLine(pen, r.X + 8, r.Y + 6, r.X + 8, r.Y + 10);
                g.DrawLine(pen, r.X + 11, r.Y + 6, r.X + 11, r.Y + 10);
                break;
            case "Handles":
                g.DrawEllipse(pen, r.X + 1, r.Y + 2, 5, 5);
                g.DrawEllipse(pen, r.X + 10, r.Y + 2, 5, 5);
                g.DrawEllipse(pen, r.X + 5, r.Y + 10, 5, 5);
                g.DrawLine(pen, r.X + 6, r.Y + 5, r.X + 10, r.Y + 5);
                g.DrawLine(pen, r.X + 4, r.Y + 7, r.X + 7, r.Y + 10);
                break;
            case "CPU":
                g.DrawRectangle(pen, r.X + 4, r.Y + 4, 8, 8);
                g.DrawLine(pen, r.X + 6, r.Y + 1, r.X + 6, r.Y + 4);
                g.DrawLine(pen, r.X + 10, r.Y + 1, r.X + 10, r.Y + 4);
                g.DrawLine(pen, r.X + 6, r.Y + 12, r.X + 6, r.Y + 15);
                g.DrawLine(pen, r.X + 10, r.Y + 12, r.X + 10, r.Y + 15);
                g.DrawLine(pen, r.X + 1, r.Y + 6, r.X + 4, r.Y + 6);
                g.DrawLine(pen, r.X + 1, r.Y + 10, r.X + 4, r.Y + 10);
                g.DrawLine(pen, r.X + 12, r.Y + 6, r.X + 15, r.Y + 6);
                g.DrawLine(pen, r.X + 12, r.Y + 10, r.X + 15, r.Y + 10);
                break;
            default:
                g.DrawRoundedRectangleCompat(pen, new Rectangle(r.X + 2, r.Y + 3, r.Width - 4, r.Height - 6), 2);
                g.DrawLine(pen, r.X + 5, r.Y + 8, r.X + 11, r.Y + 8);
                break;
        }
    }
}

internal static class GraphicsCompatExtensions
{
    public static void DrawRoundedRectangleCompat(this Graphics g, Pen pen, Rectangle rect, int radius)
    {
        using var path = DarkTheme.RoundedRect(rect, radius);
        g.DrawPath(pen, path);
    }
}

public sealed class LagScoreEqualizerPanel : Panel
{
    private readonly Rectangle[] _barHitBoxes = new Rectangle[5];
    private int _hoveredBar = -1;

    public event Action<string>? DimensionClicked;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RamScore { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int HandlesScore { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CpuScore { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DiskGpuScore { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int OverallScore { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SeverityText { get; set; } = "Nhẹ";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string HintText { get; set; } = "Nhấn thẻ để lọc theo nhóm";

    public RoundedButton FixNowButton { get; }

    public LagScoreEqualizerPanel()
    {
        DoubleBuffered = true;
        FixNowButton = new RoundedButton
        {
            Text = "Fix Now",
            BackColor = DarkTheme.AccentGreen,
            ForeColor = Color.FromArgb(14, 22, 10),
            BorderColor = DarkTheme.AccentGreen,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            Size = new Size(112, 32),
            CornerRadius = 8
        };
        Controls.Add(FixNowButton);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        FixNowButton.Location = new Point(Width - FixNowButton.Width - 16, Height - FixNowButton.Height - 13);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int found = -1;
        for (int i = 0; i < 4; i++)
        {
            if (_barHitBoxes[i].Contains(e.Location))
            {
                found = i;
                break;
            }
        }
        if (found != _hoveredBar)
        {
            _hoveredBar = found;
            Cursor = found >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoveredBar != -1)
        {
            _hoveredBar = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            string[] dims = { "RAM", "Handles", "CPU", "Disk" };
            for (int i = 0; i < 4; i++)
            {
                if (_barHitBoxes[i].Contains(e.Location))
                {
                    DimensionClicked?.Invoke(dims[i]);
                    break;
                }
            }
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        Color overallColor = DarkTheme.ScoreColor(OverallScore);
        using var path = DarkTheme.RoundedRect(rect, 11);
        using var bgBrush = new SolidBrush(DarkTheme.CardBg);
        using var borderPen = new Pen(OverallScore >= 65 ? Color.FromArgb(130, overallColor) : DarkTheme.CardBorder, 1.2f);

        g.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        using var titleFont = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.5f);
        using var pillFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold);
        using var bigScoreFont = new Font("Segoe UI", 19f, FontStyle.Bold);
        using var barValFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var labelFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

        TextRenderer.DrawText(g, "Lag Score", titleFont, new Rectangle(16, 12, 120, 24), DarkTheme.TextPrimary, TextFormatFlags.Left);

        // Severity pill
        var sevSize = TextRenderer.MeasureText(SeverityText, pillFont);
        var sevRect = new Rectangle(16, 37, Math.Max(60, sevSize.Width + 14), 20);
        using var sevPath = DarkTheme.RoundedRect(sevRect, 6);
        using var sevBrush = new SolidBrush(Color.FromArgb(34, overallColor));
        using var sevPen = new Pen(Color.FromArgb(120, overallColor), 1f);
        g.FillPath(sevBrush, sevPath);
        g.DrawPath(sevPen, sevPath);
        TextRenderer.DrawText(g, SeverityText, pillFont, sevRect, overallColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // Big overall score top right
        string overallStr = $"{OverallScore}/100";
        TextRenderer.DrawText(g, overallStr, bigScoreFont, new Rectangle(Width - 138, 12, 122, 36), overallColor, TextFormatFlags.Right);

        // Draw 5 equalizer columns
        var bars = new (string Label, int Score, bool IsMain)[]
        {
            ("RAM/PF", RamScore, false),
            ("HANDLES", HandlesScore, false),
            ("CPU", CpuScore, false),
            ("SSD/GPU", DiskGpuScore, false),
            ("SCORE", OverallScore, true)
        };

        int startX = 18;
        int availW = Width - 36;
        int colGap = 11;
        int colW = (availW - colGap * 4) / 5;
        int bottomY = Height - 72;
        int maxBarH = Height - 150;

        for (int i = 0; i < bars.Length; i++)
        {
            int x = startX + i * (colW + colGap);
            int barH = bars[i].IsMain ? maxBarH + 12 : maxBarH;
            int topY = bottomY - barH;

            _barHitBoxes[i] = new Rectangle(x, topY - 18, colW, barH + 36);

            // Value above mini bars
            if (!bars[i].IsMain)
            {
                TextRenderer.DrawText(g, bars[i].Score.ToString(), barValFont, new Rectangle(x, topY - 18, colW, 16), DarkTheme.ScoreColor(bars[i].Score), TextFormatFlags.HorizontalCenter);
            }

            // Background container
            var boxRect = new Rectangle(x, topY, colW, barH);
            bool isHover = _hoveredBar == i;
            using var boxPath = DarkTheme.RoundedRect(boxRect, 5);
            using var boxBrush = new SolidBrush(isHover ? Color.FromArgb(22, 31, 46) : Color.FromArgb(15, 21, 31));
            using var boxPen = new Pen(isHover ? DarkTheme.AccentCyan : (bars[i].IsMain ? Color.FromArgb(55, overallColor) : Color.FromArgb(34, 46, 66)), isHover ? 1.3f : 1f);
            g.FillPath(boxBrush, boxPath);
            g.DrawPath(boxPen, boxPath);

            // Segmented equalizer LEDs
            int segments = 12;
            int segGap = 2;
            int innerPad = 4;
            int segH = Math.Max(2, (barH - innerPad * 2 - (segments - 1) * segGap) / segments);
            int litSegments = (int)Math.Round(bars[i].Score / 100.0 * segments);

            for (int s = 0; s < segments; s++)
            {
                int segY = bottomY - innerPad - (s + 1) * segH - s * segGap;
                var segRect = new Rectangle(x + innerPad, segY, colW - innerPad * 2, segH);

                Color segColor;
                if (s < litSegments)
                {
                    double ratio = (double)(s + 1) / segments;
                    segColor = ratio >= 0.80 ? DarkTheme.DangerRed
                             : ratio >= 0.55 ? DarkTheme.WarnAmber
                             : Color.FromArgb(34, 211, 153);
                    if (s == litSegments - 1)
                        segColor = DarkTheme.Blend(segColor, Color.White, 0.2f);
                }
                else
                {
                    segColor = Color.FromArgb(26, 35, 49);
                }

                using var segPath = DarkTheme.RoundedRect(segRect, 2);
                using var segBrush = new SolidBrush(segColor);
                g.FillPath(segBrush, segPath);
            }

            // Label underneath
            TextRenderer.DrawText(g, bars[i].Label, labelFont, new Rectangle(x - 4, bottomY + 5, colW + 8, 16),
                isHover ? DarkTheme.AccentCyan : (bars[i].IsMain ? DarkTheme.TextPrimary : DarkTheme.TextMuted), TextFormatFlags.HorizontalCenter);
        }

        // Bottom hint text
        TextRenderer.DrawText(g, HintText, subFont, new Rectangle(16, Height - 40, Width - 144, 22), DarkTheme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public sealed class ToastBanner : Panel
{
    private readonly System.Windows.Forms.Timer _hideTimer = new();
    private string _message = string.Empty;
    private Color _accent = DarkTheme.GoodGreen;

    public ToastBanner()
    {
        DoubleBuffered = true;
        Visible = false;
        Height = 40;
        Cursor = Cursors.Hand;
        _hideTimer.Interval = 4200;
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Visible = false;
        };
        Click += (_, _) =>
        {
            _hideTimer.Stop();
            Visible = false;
        };
    }

    public void ShowToast(string message, Color accent, int durationMs = 4200)
    {
        _message = message;
        _accent = accent;
        _hideTimer.Stop();
        _hideTimer.Interval = durationMs;
        Visible = true;
        BringToFront();
        Invalidate();
        _hideTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = DarkTheme.RoundedRect(rect, 8);
        using var bgBrush = new SolidBrush(Color.FromArgb(24, 34, 50));
        using var borderPen = new Pen(Color.FromArgb(170, _accent), 1.3f);

        g.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        g.FillPath(bgBrush, path);

        g.SetClip(path);
        using var stripBrush = new SolidBrush(_accent);
        g.FillRectangle(stripBrush, 1, 1, 5, Height - 2);
        g.ResetClip();

        g.DrawPath(borderPen, path);

        using var font = new Font("Segoe UI Semibold", 9f);
        TextRenderer.DrawText(g, _message, font, new Rectangle(14, 2, Width - 40, Height - 4), DarkTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "✕", font, new Rectangle(Width - 28, 2, 22, Height - 4), DarkTheme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hideTimer.Dispose();
        base.Dispose(disposing);
    }
}
