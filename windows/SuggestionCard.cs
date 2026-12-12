namespace Safetyper.Windows;

internal sealed class SuggestionCard : Form
{
    private readonly RewriteButton accept = new()
    {
        FlatStyle = FlatStyle.Flat,
        TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false,
        Cursor = Cursors.Hand,
        AccessibleDescription = "Tab to accept. Escape to dismiss. Fallback: Ctrl+Alt+Shift+G.",
    };

    public SuggestionCard(Action apply)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Font = new Font("Segoe UI", 10);
        accept.Font = Font;
        accept.Dock = DockStyle.Fill;
        accept.Click += (_, _) => apply();
        Controls.Add(accept);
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

    public void Render(Rectangle anchor, string rewrite)
    {
        var screen = Screen.FromRectangle(anchor).WorkingArea;
        const int gap = 5;
        var maxWidth = Math.Min(440, screen.Width);
        accept.Text = rewrite;
        var size = accept.Measure(maxWidth);
        var width = size.Width;
        var height = Math.Min(screen.Height, size.Height);
        var top = anchor.Bottom + gap + height <= screen.Bottom
            ? anchor.Bottom + gap : anchor.Top - gap - height;
        Bounds = new Rectangle(
            Math.Clamp(anchor.Left, screen.Left, screen.Right - width),
            Math.Clamp(top, screen.Top, screen.Bottom - height), width, height);
        if (!Visible)
            Show();
    }

    private sealed class RewriteButton : Button
    {
        private const int HorizontalPadding = 12;
        private const int VerticalPadding = 7;
        private const TextFormatFlags TextFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;

        public Size Measure(int maxWidth)
        {
            var natural = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFlags | TextFormatFlags.SingleLine);
            var width = Math.Min(maxWidth, Math.Max(110, natural.Width + HorizontalPadding * 2 + 2));
            var wrapWidth = Math.Max(1, width - HorizontalPadding * 2);
            var wrapped = TextRenderer.MeasureText(Text, Font, new Size(wrapWidth, int.MaxValue), TextFlags);
            return new Size(width, wrapped.Height + VerticalPadding * 2);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var hover = ClientRectangle.Contains(PointToClient(MousePosition));
            e.Graphics.Clear(hover ? Color.FromArgb(226, 244, 237) : Color.FromArgb(249, 252, 250));
            using var border = new Pen(Color.FromArgb(100, 132, 124));
            e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            var textBounds = Rectangle.Inflate(ClientRectangle, -HorizontalPadding, -VerticalPadding);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Color.FromArgb(27, 52, 55), TextFlags);
        }
    }
}
