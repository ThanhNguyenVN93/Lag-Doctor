using frm_lag_doctor.Core;

namespace frm_lag_doctor.UI;

public sealed class FixDialog : Form
{
    private readonly List<FixRecommendation> _recommendations;
    private readonly List<CheckBox> _checkBoxes = new();
    private readonly bool _isEnglish;

    public List<string> ExecutionResults { get; } = new();

    public FixDialog(List<FixRecommendation> recommendations, bool isEnglish)
    {
        _recommendations = recommendations;
        _isEnglish = isEnglish;

        Text = isEnglish ? "LagDoctor - Targeted Fixes" : "LagDoctor - Xử lý nguyên nhân gây lag";
        Size = new Size(560, 420);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.TextPrimary;

        BuildUi();
    }

    private void BuildUi()
    {
        var lblHeader = new Label
        {
            Text = _isEnglish
                ? "Select safe, targeted fixes based on current machine evidence:"
                : "Chọn các tác vụ xử lý trực tiếp theo bằng chứng hiện tại:",
            Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Location = new Point(18, 14),
            Size = new Size(510, 24)
        };
        Controls.Add(lblHeader);

        var scroll = new Panel
        {
            Location = new Point(18, 46),
            Size = new Size(508, 275),
            AutoScroll = true,
            BackColor = DarkTheme.CardBg
        };
        Controls.Add(scroll);

        if (_recommendations.Count == 0)
        {
            var lblEmpty = new Label
            {
                Text = _isEnglish
                    ? "Your system is currently healthy! No urgent lag bottleneck detected."
                    : "Hệ thống đang ổn định! Chưa phát hiện nút cổ chai nghiêm trọng nào.",
                ForeColor = DarkTheme.GoodGreen,
                Font = new Font("Segoe UI", 10f),
                Location = new Point(16, 20),
                Size = new Size(460, 40)
            };
            scroll.Controls.Add(lblEmpty);
        }
        else
        {
            int y = 12;
            foreach (var rec in _recommendations)
            {
                var chk = new CheckBox
                {
                    Text = rec.Title,
                    Checked = rec.Selected,
                    ForeColor = DarkTheme.TextPrimary,
                    Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                    Location = new Point(14, y),
                    Size = new Size(465, 24),
                    Tag = rec
                };
                _checkBoxes.Add(chk);
                scroll.Controls.Add(chk);

                var lblDesc = new Label
                {
                    Text = rec.Description,
                    ForeColor = DarkTheme.TextSecondary,
                    Font = new Font("Segoe UI", 8.5f),
                    Location = new Point(34, y + 24),
                    Size = new Size(445, 32)
                };
                scroll.Controls.Add(lblDesc);
                y += 62;
            }
        }

        var btnCancel = new RoundedButton
        {
            Text = _isEnglish ? "Close" : "Đóng",
            Location = new Point(316, 336),
            Size = new Size(96, 34),
            BackColor = DarkTheme.CardBgAlt,
            ForeColor = DarkTheme.TextPrimary
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        var btnApply = new RoundedButton
        {
            Text = _isEnglish ? "Apply Fix" : "Thực thi Fix",
            Location = new Point(422, 336),
            Size = new Size(104, 34),
            BackColor = DarkTheme.AccentGreen,
            ForeColor = Color.FromArgb(14, 22, 10),
            BorderColor = DarkTheme.AccentGreen,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            Enabled = _recommendations.Count > 0
        };
        btnApply.Click += (_, _) =>
        {
            foreach (var chk in _checkBoxes)
            {
                if (chk.Tag is FixRecommendation rec)
                    rec.Selected = chk.Checked;
            }

            var results = FixEngine.ExecuteFixes(_recommendations, _isEnglish);
            ExecutionResults.AddRange(results);
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnApply);
    }
}
