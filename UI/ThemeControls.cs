using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace frm_lag_doctor.UI;

internal static class DarkTheme
{
    public static readonly Color BgMain = Color.FromArgb(13, 18, 28);
    public static readonly Color BgHeader = Color.FromArgb(17, 23, 35);
    public static readonly Color CardBg = Color.FromArgb(21, 28, 40);
    public static readonly Color CardBgAlt = Color.FromArgb(26, 35, 50);
    public static readonly Color CardBorder = Color.FromArgb(38, 50, 70);
    public static readonly Color AccentBlue = Color.FromArgb(28, 134, 238);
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

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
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

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = DarkTheme.RoundedRect(rect, CornerRadius);
        using var bgBrush = new SolidBrush(BackColor);
        using var borderPen = new Pen(IsActive ? DarkTheme.AccentBlue : BorderColor, 1f);

        e.Graphics.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        e.Graphics.FillPath(bgBrush, path);
        e.Graphics.DrawPath(borderPen, path);

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            rect,
            ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public sealed class MetricCardPanel : Panel
{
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
    public bool IsSelected { get; set; }

    public MetricCardPanel()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Padding = new Padding(14);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        Color accent = DarkTheme.ScoreColor(Score);
        Color cardBg = Score >= 65
            ? Color.FromArgb(42, 34, 24)
            : DarkTheme.CardBg;
        Color borderColor = IsSelected ? DarkTheme.AccentBlue : (Score >= 65 ? Color.FromArgb(140, accent) : DarkTheme.CardBorder);

        using var path = DarkTheme.RoundedRect(rect, 10);
        using var bgBrush = new SolidBrush(cardBg);
        using var borderPen = new Pen(borderColor, IsSelected ? 1.8f : 1.1f);

        g.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        // Title
        using var titleFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        using var scoreFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        using var smallFont = new Font("Segoe UI", 8.5f);
        using var descFont = new Font("Segoe UI", 8.5f);
        using var bottomFont = new Font("Segoe UI Semibold", 8.5f);

        TextRenderer.DrawText(g, Title, titleFont, new Rectangle(14, 12, Width - 95, 22), DarkTheme.TextPrimary, TextFormatFlags.Left);

        // Score top right
        string scoreStr = $"{Score}/100";
        TextRenderer.DrawText(g, scoreStr, scoreFont, new Rectangle(Width - 88, 10, 74, 22), accent, TextFormatFlags.Right);
        TextRenderer.DrawText(g, SeverityLabel, smallFont, new Rectangle(Width - 108, 31, 94, 18), accent, TextFormatFlags.Right);

        // Description
        TextRenderer.DrawText(g, Description, descFont, new Rectangle(14, 38, Width - 115, 36), DarkTheme.TextSecondary, TextFormatFlags.WordBreak);

        // Progress bar
        int barY = Height - 44;
        var barBgRect = new Rectangle(14, barY, Width - 28, 6);
        using var barBgPath = DarkTheme.RoundedRect(barBgRect, 3);
        using var barBgBrush = new SolidBrush(Color.FromArgb(35, 45, 62));
        g.FillPath(barBgBrush, barBgPath);

        int fillW = Math.Max(6, (int)((Width - 28) * Math.Clamp(Score, 0, 100) / 100.0));
        var barFillRect = new Rectangle(14, barY, fillW, 6);
        using var barFillPath = DarkTheme.RoundedRect(barFillRect, 3);
        using var barFillBrush = new SolidBrush(accent);
        g.FillPath(barFillBrush, barFillPath);

        // Bottom metrics
        TextRenderer.DrawText(g, BottomLeftText, bottomFont, new Rectangle(14, Height - 30, (Width - 28) / 2 + 20, 20), DarkTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, BottomRightText, smallFont, new Rectangle(Width / 2, Height - 30, Width / 2 - 14, 20), DarkTheme.TextSecondary, TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
    }
}

public sealed class LagScoreEqualizerPanel : Panel
{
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
    public string HintText { get; set; } = "Nhấn thẻ để xem tổng hợp";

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
            Size = new Size(106, 32),
            CornerRadius = 7
        };
        Controls.Add(FixNowButton);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        FixNowButton.Location = new Point(Width - FixNowButton.Width - 16, Height - FixNowButton.Height - 14);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = DarkTheme.RoundedRect(rect, 10);
        using var bgBrush = new SolidBrush(DarkTheme.CardBg);
        using var borderPen = new Pen(DarkTheme.CardBorder, 1.1f);

        g.Clear(Parent?.BackColor ?? DarkTheme.BgMain);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        using var titleFont = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.5f);
        using var bigScoreFont = new Font("Segoe UI", 18f, FontStyle.Bold);
        using var barValFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        using var labelFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

        TextRenderer.DrawText(g, "Lag Score", titleFont, new Rectangle(16, 12, 150, 24), DarkTheme.TextPrimary, TextFormatFlags.Left);
        TextRenderer.DrawText(g, SeverityText, subFont, new Rectangle(16, 34, 150, 18), DarkTheme.ScoreColor(OverallScore), TextFormatFlags.Left);

        // Big overall score above the SCORE bar
        string overallStr = $"{OverallScore}/100";
        TextRenderer.DrawText(g, overallStr, bigScoreFont, new Rectangle(Width - 135, 32, 118, 34), DarkTheme.ScoreColor(OverallScore), TextFormatFlags.Right);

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
        int colGap = 12;
        int colW = (availW - colGap * 4) / 5;
        int bottomY = Height - 74;
        int maxBarH = Height - 145;

        for (int i = 0; i < bars.Length; i++)
        {
            int x = startX + i * (colW + colGap);
            int barH = bars[i].IsMain ? maxBarH + 14 : maxBarH;
            int topY = bottomY - barH;

            // Value above mini bars
            if (!bars[i].IsMain)
            {
                TextRenderer.DrawText(g, bars[i].Score.ToString(), barValFont, new Rectangle(x, topY - 18, colW, 16), DarkTheme.ScoreColor(bars[i].Score), TextFormatFlags.HorizontalCenter);
            }

            // Background container
            var boxRect = new Rectangle(x, topY, colW, barH);
            using var boxPath = DarkTheme.RoundedRect(boxRect, 4);
            using var boxBrush = new SolidBrush(Color.FromArgb(16, 22, 32));
            using var boxPen = new Pen(Color.FromArgb(34, 46, 66), 1f);
            g.FillPath(boxBrush, boxPath);
            g.DrawPath(boxPen, boxPath);

            // Segmented equalizer ticks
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
                }
                else
                {
                    segColor = Color.FromArgb(28, 37, 52);
                }

                using var segBrush = new SolidBrush(segColor);
                g.FillRectangle(segBrush, segRect);
            }

            // Label underneath
            TextRenderer.DrawText(g, bars[i].Label, labelFont, new Rectangle(x - 4, bottomY + 4, colW + 8, 16),
                bars[i].IsMain ? DarkTheme.TextPrimary : DarkTheme.TextMuted, TextFormatFlags.HorizontalCenter);
        }

        // Bottom hint text
        TextRenderer.DrawText(g, HintText, subFont, new Rectangle(16, Height - 40, Width - 140, 22), DarkTheme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}
