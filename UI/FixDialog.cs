using System.Drawing.Drawing2D;
using frm_lag_doctor.Core;

namespace frm_lag_doctor.UI;

public sealed class FixDialog : Form
{
    private readonly List<FixRecommendation> _recommendations;
    private readonly List<FixCardControl> _cards = new();
    private readonly bool _isEnglish;

    public List<string> ExecutionResults { get; } = new();

    public FixDialog(List<FixRecommendation> recommendations, bool isEnglish)
    {
        _recommendations = recommendations;
        _isEnglish = isEnglish;

        Text = isEnglish ? "LagDoctor - Targeted Fixes" : "LagDoctor - Xử lý nguyên nhân gây lag";
        Size = new Size(600, 460);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        HandleCreated += (_, _) => NativeInterop.EnableDarkTitleBar(Handle);

        BuildUi();
    }

    private void BuildUi()
    {
        var lblHeader = new Label
        {
            Text = _isEnglish
                ? "Select safe, targeted fixes backed by live telemetry:"
                : "Chọn các tác vụ xử lý trực tiếp theo bằng chứng hiện tại:",
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(20, 16),
            Size = new Size(548, 24)
        };
        Controls.Add(lblHeader);

        var lblSub = new Label
        {
            Text = _isEnglish
                ? "Click any card to toggle. No blind cleaners or registry tweaks."
                : "Nhấn vào từng thẻ để bật/tắt. Không dọn rác mù hay tắt service.",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = DarkTheme.TextSecondary,
            Location = new Point(20, 40),
            Size = new Size(548, 18)
        };
        Controls.Add(lblSub);

        var scroll = new Panel
        {
            Location = new Point(20, 66),
            Size = new Size(546, 294),
            AutoScroll = true,
            BackColor = DarkTheme.BgMain
        };
        Controls.Add(scroll);

        if (_recommendations.Count == 0)
        {
            var emptyCard = new Panel
            {
                Location = new Point(0, 4),
                Size = new Size(542, 86),
                BackColor = DarkTheme.CardBg
            };
            emptyCard.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = DarkTheme.RoundedRect(new Rectangle(1, 1, emptyCard.Width - 3, emptyCard.Height - 3), 10);
                using var bg = new SolidBrush(DarkTheme.CardBg);
                using var pen = new Pen(Color.FromArgb(100, DarkTheme.GoodGreen), 1.2f);
                e.Graphics.Clear(DarkTheme.BgMain);
                e.Graphics.FillPath(bg, path);
                e.Graphics.DrawPath(pen, path);
            };

            var lblEmpty = new Label
            {
                Text = _isEnglish
                    ? "Your system is currently healthy!\nNo urgent lag bottleneck detected."
                    : "Hệ thống đang ổn định!\nChưa phát hiện nút cổ chai nghiêm trọng nào.",
                ForeColor = DarkTheme.GoodGreen,
                Font = new Font("Segoe UI Semibold", 10f),
                Location = new Point(18, 18),
                Size = new Size(500, 48)
            };
            emptyCard.Controls.Add(lblEmpty);
            scroll.Controls.Add(emptyCard);
        }
        else
        {
            int y = 4;
            int cardW = _recommendations.Count > 3 ? 524 : 542;
            foreach (var rec in _recommendations)
            {
                var card = new FixCardControl(rec)
                {
                    Location = new Point(0, y),
                    Size = new Size(cardW, 84)
                };
                _cards.Add(card);
                scroll.Controls.Add(card);
                y += 92;
            }
        }

        var btnCancel = new RoundedButton
        {
            Text = _isEnglish ? "Close" : "Đóng",
            Location = new Point(342, 374),
            Size = new Size(102, 36),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextPrimary
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnApply = new RoundedButton
        {
            Text = _isEnglish ? "Apply Fix" : "Thực thi Fix",
            Location = new Point(454, 374),
            Size = new Size(112, 36),
            BackColor = DarkTheme.AccentGreen,
            ForeColor = Color.FromArgb(14, 22, 10),
            BorderColor = DarkTheme.AccentGreen,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            Enabled = _recommendations.Count > 0
        };
        btnApply.Click += (_, _) =>
        {
            foreach (var card in _cards)
                card.Recommendation.Selected = card.IsChecked;

            var results = FixEngine.ExecuteFixes(_recommendations, _isEnglish);
            ExecutionResults.AddRange(results);
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnApply);
    }

    private sealed class FixCardControl : Panel
    {
        private bool _isHovered;

        public FixRecommendation Recommendation { get; }
        public bool IsChecked { get; private set; }

        public FixCardControl(FixRecommendation rec)
        {
            Recommendation = rec;
            IsChecked = rec.Selected;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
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
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                IsChecked = !IsChecked;
                Invalidate();
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(1, 1, Width - 3, Height - 3);
            Color accent = Recommendation.ActionType == FixActionType.KillHeavyApp
                ? DarkTheme.DangerRed
                : DarkTheme.ScoreColor(Recommendation.SeverityScore);

            Color bg = _isHovered ? DarkTheme.CardHover : DarkTheme.CardBg;
            Color border = IsChecked ? DarkTheme.AccentBlue : DarkTheme.CardBorder;

            using var path = DarkTheme.RoundedRect(rect, 10);
            using var bgBrush = new SolidBrush(bg);
            using var borderPen = new Pen(border, IsChecked ? 1.5f : 1f);

            g.Clear(DarkTheme.BgMain);
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);

            // Custom Checkbox
            var chkRect = new Rectangle(14, 16, 18, 18);
            using var chkPath = DarkTheme.RoundedRect(chkRect, 4);
            using var chkFill = new SolidBrush(IsChecked ? DarkTheme.AccentGreen : DarkTheme.BgMain);
            using var chkPen = new Pen(IsChecked ? DarkTheme.AccentGreen : DarkTheme.TextMuted, 1.4f);
            g.FillPath(chkFill, chkPath);
            g.DrawPath(chkPen, chkPath);

            if (IsChecked)
            {
                using var tickPen = new Pen(Color.FromArgb(14, 22, 10), 2.2f);
                g.DrawLines(tickPen, new[]
                {
                    new Point(chkRect.X + 4, chkRect.Y + 9),
                    new Point(chkRect.X + 8, chkRect.Y + 13),
                    new Point(chkRect.X + 14, chkRect.Y + 5)
                });
            }

            using var titleFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            using var descFont = new Font("Segoe UI", 8.5f);
            using var badgeFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

            // Severity badge top right
            string badge = Recommendation.ActionType.ToString();
            var badgeRect = new Rectangle(Width - 134, 13, 118, 20);
            using var badgePath = DarkTheme.RoundedRect(badgeRect, 5);
            using var badgeBrush = new SolidBrush(Color.FromArgb(32, accent));
            g.FillPath(badgeBrush, badgePath);
            TextRenderer.DrawText(g, badge, badgeFont, badgeRect, accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(g, Recommendation.Title, titleFont, new Rectangle(42, 14, Width - 184, 22), DarkTheme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Recommendation.Description, descFont, new Rectangle(42, 40, Width - 58, 36), DarkTheme.TextSecondary, TextFormatFlags.WordBreak);
        }
    }
}
