using PublicHwpFormatter.Core.Formatting;

namespace PublicHwpFormatter.WinForms;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _fontTextBox;
    private readonly CheckBox _alwaysOnTopCheckBox;
    private readonly List<RuleControls> _rules = [];

    public SettingsForm(FormatterSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);

        Text = "변환 설정";
        ClientSize = new Size(485, 280);
        MinimumSize = new Size(485, 280);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Malgun Gothic", 9F);

        var main = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 3,
        };
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var fontPanel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 2, Dock = DockStyle.Top };
        fontPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fontPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fontPanel.Controls.Add(new Label { Text = "글꼴", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        _fontTextBox = new TextBox { Text = current.FontFamily, Dock = DockStyle.Fill };
        fontPanel.Controls.Add(_fontTextBox, 1, 0);
        _alwaysOnTopCheckBox = new CheckBox
        {
            Text = "실행창을 다른 창보다 항상 위에 표시",
            Checked = current.AlwaysOnTop,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 7, 0, 0),
        };
        fontPanel.Controls.Add(_alwaysOnTopCheckBox, 1, 1);

        var rulesTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoScroll = true };
        rulesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        rulesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        rulesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        rulesTable.Controls.Add(Header("선행 공백 수"), 0, 0);
        rulesTable.Controls.Add(Header("기호"), 1, 0);
        rulesTable.Controls.Add(Header("글자 크기 (pt)"), 2, 0);

        var rulesHint = new Label
        {
            Text = "공백 수는 각 행마다 서로 다르게 지정해야 합니다.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Dock = DockStyle.Bottom,
            Padding = new Padding(0, 4, 0, 0),
        };

        var row = 1;
        foreach (var level in current.Levels.OrderBy(x => x.LeadingSpaces))
        {
            var count = new NumericUpDown { Minimum = 0, Maximum = 99, Value = level.LeadingSpaces, Dock = DockStyle.Fill };
            var marker = new TextBox { Text = level.Marker, Dock = DockStyle.Fill };
            var pointSize = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 409.6M,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Value = (decimal)level.PointSize,
                Dock = DockStyle.Fill,
            };
            rulesTable.Controls.Add(count, 0, row);
            rulesTable.Controls.Add(marker, 1, row);
            rulesTable.Controls.Add(pointSize, 2, row);
            _rules.Add(new RuleControls(count, marker, pointSize));
            row++;
        }

        var saveButton = new Button { Text = "저장", DialogResult = DialogResult.None, AutoSize = true };
        var cancelButton = new Button { Text = "취소", DialogResult = DialogResult.Cancel, AutoSize = true };
        saveButton.Click += (_, _) => SaveAndClose();
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancelButton);
        buttons.Controls.Add(saveButton);

        main.Controls.Add(fontPanel, 0, 0);
        var rulesPanel = new Panel { Dock = DockStyle.Fill };
        rulesPanel.Controls.Add(rulesTable);
        rulesPanel.Controls.Add(rulesHint);
        main.Controls.Add(rulesPanel, 0, 1);
        main.Controls.Add(buttons, 0, 2);
        Controls.Add(main);
        AcceptButton = saveButton;
        CancelButton = cancelButton;
    }

    public FormatterSettings? Value { get; private set; }

    private void SaveAndClose()
    {
        var value = new FormatterSettings
        {
            FontFamily = _fontTextBox.Text.Trim(),
            AlwaysOnTop = _alwaysOnTopCheckBox.Checked,
            Levels = _rules.Select(x => new FormatLevel
            {
                LeadingSpaces = Decimal.ToInt32(x.LeadingSpaces.Value),
                Marker = x.Marker.Text,
                PointSize = Decimal.ToDouble(x.PointSize.Value),
            }).ToList(),
        };

        try
        {
            value.Validate();
            Value = value;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static Label Header(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Malgun Gothic", 8.5F, FontStyle.Bold),
        Padding = new Padding(0, 8, 0, 4),
    };

    private sealed record RuleControls(NumericUpDown LeadingSpaces, TextBox Marker, NumericUpDown PointSize);
}
