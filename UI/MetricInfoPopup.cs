using System.Drawing.Drawing2D;

namespace frm_lag_doctor.UI;

public sealed class MetricInfoSection
{
    public string Heading { get; }
    public string Body { get; }

    public MetricInfoSection(string heading, string body)
    {
        Heading = heading;
        Body = body;
    }
}

public sealed class MetricInfoPopup : Panel
{
    private const int Pad = 16;
    private readonly Label _lblTitle;
    private readonly RoundedButton _btnClose;
    private readonly List<Control> _sectionControls = new();

    public event Action? CloseRequested;

    public MetricInfoPopup()
    {
        DoubleBuffered = true;
        Visible = false;
        Width = 400;
        BackColor = DarkTheme.BgMain;

        _lblTitle = new Label
        {
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(34, 14),
            Size = new Size(Width - 130, 32),
            AutoEllipsis = true,
            UseMnemonic = false
        };
        Controls.Add(_lblTitle);

        _btnClose = new RoundedButton
        {
            Size = new Size(68, 26),
            Location = new Point(Width - 84, 10),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _btnClose.Click += (_, _) => CloseRequested?.Invoke();
        Controls.Add(_btnClose);
    }

    public void SetContent(string title, string closeText, IReadOnlyList<MetricInfoSection> sections)
    {
        _lblTitle.Text = title;
        _btnClose.Text = closeText;

        foreach (var c in _sectionControls)
        {
            Controls.Remove(c);
            c.Dispose();
        }
        _sectionControls.Clear();

        int y = 46;
        int contentWidth = Width - Pad * 2;
        using var headingFont = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
        using var bodyFont = new Font("Segoe UI", 8.5f);

        foreach (var section in sections)
        {
            var heading = new Label
            {
                Text = section.Heading,
                Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold),
                ForeColor = DarkTheme.WarnAmber,
                Location = new Point(Pad, y),
                Size = new Size(contentWidth, 18),
                AutoEllipsis = true,
                UseMnemonic = false
            };
            Controls.Add(heading);
            _sectionControls.Add(heading);
            y += heading.Height + 3;

            var measured = TextRenderer.MeasureText(section.Body, bodyFont, new Size(contentWidth, int.MaxValue), TextFormatFlags.WordBreak);
            var body = new Label
            {
                Text = section.Body,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = DarkTheme.TextSecondary,
                Location = new Point(Pad, y),
                Size = new Size(contentWidth, measured.Height + 2),
                UseMnemonic = false
            };
            Controls.Add(body);
            _sectionControls.Add(body);
            y += body.Height + 12;
        }

        Height = y + Pad;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = DarkTheme.RoundedRect(rect, 10);
        using var bgBrush = new SolidBrush(Color.FromArgb(250, 18, 24, 34));
        using var borderPen = new Pen(DarkTheme.AccentCyan, 1.2f);

        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        // Small "i" glyph before the title
        var glyphRect = new Rectangle(14, 14, 16, 16);
        using var glyphPen = new Pen(DarkTheme.AccentCyan, 1.3f);
        g.DrawEllipse(glyphPen, glyphRect);
        using var glyphFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        TextRenderer.DrawText(g, "i", glyphFont, glyphRect, DarkTheme.AccentCyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
