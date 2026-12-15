using System.Drawing.Drawing2D;

namespace Safetyper.Windows;

internal sealed class QuickDraftBar : Form
{
    private readonly TextBox promptBox;
    private readonly Label hintLabel;
    private readonly Button submitButton;
    private readonly Action<string> onSubmit;
    private readonly Action onCancel;

    public QuickDraftBar(Action<string> onSubmit, Action onCancel)
    {
        this.onSubmit = onSubmit;
        this.onCancel = onCancel;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(0x11, 0x12, 0x15);
        ForeColor = Color.FromArgb(0xF7, 0xF8, 0xF8);
        Size = new Size(460, 88);
        Padding = new Padding(12);
        DoubleBuffered = true;
        AccessibleName = "Safetyper quick draft";

        promptBox = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(0x09, 0x0A, 0x0C),
            ForeColor = Color.FromArgb(0xF7, 0xF8, 0xF8),
            Font = new Font("Segoe UI", 10.5f),
            PlaceholderText = "Ask Safetyper to write or reply…",
            Location = new Point(12, 12),
            Size = new Size(348, 30),
        };
        promptBox.KeyDown += PromptBox_KeyDown;

        submitButton = new Button
        {
            Text = "Draft",
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(0x08, 0x09, 0x0A),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Location = new Point(368, 12),
            Size = new Size(80, 30),
        };
        submitButton.FlatAppearance.BorderSize = 0;
        submitButton.Click += (_, _) => Submit();

        hintLabel = new Label
        {
            Text = "Enter to draft · Esc to close · Uses your Voice Profile & App Tone",
            ForeColor = Color.FromArgb(0x8A, 0x8F, 0x98),
            Font = new Font("Segoe UI", 8.5f),
            AutoSize = false,
            Location = new Point(12, 52),
            Size = new Size(436, 22),
        };

        Controls.Add(promptBox);
        Controls.Add(submitButton);
        Controls.Add(hintLabel);

        Deactivate += (_, _) =>
        {
            if (Visible && !submitting)
            {
                Hide();
                onCancel();
            }
        };
    }

    public void OpenAt(Rectangle anchor, string contextLabel)
    {
        hintLabel.Text = $"Enter to draft · Esc to close · {contextLabel}";
        promptBox.Clear();
        var screen = Screen.FromRectangle(anchor).WorkingArea;
        const int gap = 8;
        var top = anchor.Bottom + gap + Height <= screen.Bottom
            ? anchor.Bottom + gap
            : Math.Max(screen.Top, anchor.Top - gap - Height);
        Location = new Point(
            Math.Clamp(anchor.Left, screen.Left, Math.Max(screen.Left, screen.Right - Width)),
            Math.Clamp(top, screen.Top, Math.Max(screen.Top, screen.Bottom - Height)));
        Show();
        Activate();
        promptBox.Focus();
    }

    private void PromptBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            Submit();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            Hide();
            onCancel();
        }
    }

    private bool submitting;

    private void Submit()
    {
        var text = promptBox.Text.Trim();
        submitting = true;
        try
        {
            Hide();
            if (string.IsNullOrWhiteSpace(text))
                onCancel();
            else
                onSubmit(text);
        }
        finally
        {
            submitting = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Color.FromArgb(0x32, 0x35, 0x3E), 1);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
