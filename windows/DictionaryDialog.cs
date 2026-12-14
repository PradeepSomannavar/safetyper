namespace Safetyper.Windows;

internal sealed class DictionaryDialog : Form
{
    private readonly TextBox entries = new()
    {
        Multiline = true,
        Dock = DockStyle.Fill,
        ScrollBars = ScrollBars.Vertical,
        AcceptsReturn = true,
        AccessibleName = "Protected terms, one per line",
    };

    public DictionaryDialog(IReadOnlyList<string> terms)
    {
        Text = "Safetyper personal dictionary";
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        MinimumSize = new Size(410, 320);
        ClientSize = new Size(470, 350);
        Font = SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            RowCount = 3,
            ColumnCount = 1,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "Add one name, acronym, or phrase per line.",
            AutoSize = true,
            Margin = new Padding(3, 0, 3, 8),
        });
        entries.Lines = terms.ToArray();
        layout.Controls.Add(entries);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
        };
        var save = new Button { AutoSize = true, Text = "Save" };
        var cancel = new Button { AutoSize = true, Text = "Cancel", DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            if (!ProtectedTerms.TryParse(entries.Text, out var parsed))
            {
                MessageBox.Show(this, $"Use up to {ProtectedTerms.MaxEntries} entries and {ProtectedTerms.MaxLength} characters per entry. Remove any tabs or control characters.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Terms = parsed;
            DialogResult = DialogResult.OK;
        };
        buttons.Controls.AddRange([cancel, save]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        CancelButton = cancel;
    }

    public string[] Terms { get; private set; } = [];
}
