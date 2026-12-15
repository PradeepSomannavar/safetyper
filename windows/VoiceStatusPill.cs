using System.Drawing.Drawing2D;

namespace Safetyper.Windows;

internal sealed class VoiceStatusPill : Form
{
    private string statusText = "Listening…";
    private float audioLevel;
    private readonly Font labelFont = new("Segoe UI", 9.5f, FontStyle.Bold);

    public event Action? PillClicked;

    public VoiceStatusPill()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(210, 38);
        BackColor = Color.FromArgb(0x11, 0x12, 0x15);
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        AccessibleName = "Safetyper voice dictation";
        Click += (_, _) => PillClicked?.Invoke();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) // WM_MOUSEACTIVATE
        {
            m.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref m);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }

    public void ShowStatus(string text, float level = 0.25f)
    {
        statusText = text;
        audioLevel = Math.Clamp(level, 0f, 1f);
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(
            screen.Left + (screen.Width - Width) / 2,
            screen.Bottom - Height - 26);
        if (!Visible)
            Show();
        Invalidate();
    }

    public void UpdateLevel(float level)
    {
        audioLevel = Math.Clamp(level, 0f, 1f);
        if (Visible)
            Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
            return;
        using var path = Rounded(ClientRectangle, Height / 2);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(0x11, 0x12, 0x15));

        using var border = new Pen(Color.FromArgb(0x36, 0x39, 0x44), 1);
        using var outline = Rounded(Rectangle.Inflate(ClientRectangle, -1, -1), (Height - 2) / 2);
        g.DrawPath(border, outline);

        // Live monochrome audio pulse dot
        var dotSize = 7f + audioLevel * 5f;
        var cx = 22f;
        var cy = Height / 2f;
        using var glow = new SolidBrush(Color.FromArgb((int)(50 + audioLevel * 90), 255, 255, 255));
        g.FillEllipse(glow, cx - dotSize, cy - dotSize, dotSize * 2, dotSize * 2);
        using var dot = new SolidBrush(Color.White);
        g.FillEllipse(dot, cx - 4f, cy - 4f, 8f, 8f);

        var textBounds = new Rectangle(38, 0, Width - 48, Height);
        TextRenderer.DrawText(g, statusText, labelFont, textBounds, Color.FromArgb(0xF7, 0xF8, 0xF8),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            labelFont.Dispose();
        base.Dispose(disposing);
    }
}
