namespace Safetyper.Windows;

internal sealed class CommandPalette : Form
{
    public CommandPalette(Action<WritingCommand> choose)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(1);
        BackColor = Color.FromArgb(0x2A, 0x2D, 0x35);
        Font = new Font("Segoe UI", 9.5f);
        AccessibleName = "Safetyper writing commands";

        var list = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(0x11, 0x12, 0x15),
            Padding = new Padding(6),
        };
        foreach (var (command, title, caption) in new[]
        {
            (WritingCommand.Polish, "Polish message", "Make the wording clearer and more natural"),
            (WritingCommand.MakeConcise, "Make concise", "Tighten wordy text while keeping every fact"),
            (WritingCommand.MakeProfessional, "More professional", "Elevate casual drafts into polished workplace prose"),
            (WritingCommand.DraftEmail, "Draft email", "Write an email body from your notes"),
            (WritingCommand.ImprovePrompt, "Improve AI prompt", "Clarify the request and keep its constraints"),
            (WritingCommand.OrganizeNotes, "Organize notes", "Group notes into readable bullets"),
        })
        {
            var button = new Button
            {
                Text = $"{title}\n{caption}",
                AutoSize = true,
                MinimumSize = new Size(286, 48),
                Padding = new Padding(10, 4, 10, 4),
                Margin = new Padding(0),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
                BackColor = Color.FromArgb(0x11, 0x12, 0x15),
                ForeColor = Color.FromArgb(0xF7, 0xF8, 0xF8),
                AccessibleName = title,
                AccessibleDescription = caption,
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x1C, 0x1E, 0x24);
            button.Click += (_, _) => choose(command);
            list.Controls.Add(button);
        }
        Controls.Add(list);
    }

    protected override bool ShowWithoutActivation => true;

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0021) // WM_MOUSEACTIVATE
        {
            message.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref message);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    public void OpenAt(Rectangle anchor)
    {
        var screen = Screen.FromRectangle(anchor).WorkingArea;
        var size = GetPreferredSize(Size.Empty);
        const int gap = 6;
        var top = anchor.Bottom + gap + size.Height <= screen.Bottom ? anchor.Bottom + gap : anchor.Top - gap - size.Height;
        Location = new Point(
            Math.Clamp(anchor.Left, screen.Left, Math.Max(screen.Left, screen.Right - size.Width)),
            Math.Clamp(top, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height)));
        Show();
    }
}
