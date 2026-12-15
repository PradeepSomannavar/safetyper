using System.Drawing.Drawing2D;

namespace Safetyper.Windows;

internal sealed class VoiceStatusPill : Form
{
    private const int BarCount = 9;

    private string statusText = "Listening";
    private bool isListeningMode = true;
    private float targetLevel;
    private float smoothedLevel;
    private double animPhase;
    private long listeningStartedAt;
    private readonly float[] barHeights = new float[BarCount];
    private readonly System.Windows.Forms.Timer animTimer = new() { Interval = 28 };
    private readonly Font labelFont = new("Segoe UI Semibold", 9.5f, FontStyle.Regular);
    private readonly Font monoFont = new("Cascadia Mono", 8.25f, FontStyle.Regular);
    private readonly Font keyFont = new("Segoe UI Semibold", 7.5f, FontStyle.Regular);

    public event Action? PillClicked;

    public VoiceStatusPill()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(276, 48);
        BackColor = Color.FromArgb(0x09, 0x0A, 0x0D);
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        AccessibleName = "Safetyper voice dictation";
        Click += (_, _) => PillClicked?.Invoke();

        animTimer.Tick += (_, _) => OnAnimTick();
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

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) // WM_MOUSEACTIVATE
        {
            m.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref m);
    }

    public void ShowStatus(string text, float level = 0.25f)
    {
        var clean = text.TrimEnd('…', '.');
        var enteringListen = clean.Contains("Listen", StringComparison.OrdinalIgnoreCase);
        if (enteringListen && (!Visible || !isListeningMode))
            listeningStartedAt = Environment.TickCount64;

        statusText = clean;
        isListeningMode = enteringListen;
        targetLevel = Math.Clamp(level, 0f, 1f);

        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(
            screen.Left + (screen.Width - Width) / 2,
            screen.Bottom - Height - 28);

        if (!Visible)
        {
            Opacity = 0.0;
            smoothedLevel = 0.15f;
            Show();
        }
        if (!animTimer.Enabled)
            animTimer.Start();
        Invalidate();
    }

    public void UpdateLevel(float level)
    {
        targetLevel = Math.Clamp(level, 0f, 1f);
    }

    public new void Hide()
    {
        animTimer.Stop();
        targetLevel = 0f;
        smoothedLevel = 0f;
        base.Hide();
    }

    private void OnAnimTick()
    {
        if (!Visible)
        {
            animTimer.Stop();
            return;
        }

        if (Opacity < 0.97)
            Opacity = Math.Min(0.97, Opacity + 0.16);

        animPhase += isListeningMode ? 0.24 : 0.30;
        smoothedLevel += (targetLevel - smoothedLevel) * 0.32f;
        targetLevel *= 0.86f; // natural decay between audio buffers

        for (var i = 0; i < BarCount; i++)
        {
            var centerWeight = 1f - Math.Abs(i - (BarCount - 1) / 2f) / ((BarCount + 1) / 2f);
            float desired;
            if (isListeningMode)
            {
                var wave = (float)(0.5 + 0.5 * Math.Sin(animPhase + i * 0.78));
                var idle = 0.16f + 0.14f * wave * centerWeight;
                var energy = smoothedLevel * (0.45f + 0.55f * wave) * (0.45f + 0.55f * centerWeight);
                desired = Math.Clamp(idle + energy * 1.15f, 0.14f, 1.0f);
            }
            else
            {
                // Sleek monochrome loading sweep during Transcribing / Cleaning up
                var sweep = (float)(0.5 + 0.5 * Math.Sin(animPhase * 1.35 - i * 0.65));
                desired = 0.18f + 0.52f * sweep * centerWeight;
            }
            barHeights[i] += (desired - barHeights[i]) * 0.36f;
        }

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
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Deep obsidian vertical gradient fill
        using (var bg = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(0x13, 0x15, 0x1A), Color.FromArgb(0x08, 0x09, 0x0C), 90f))
        {
            g.FillRectangle(bg, ClientRectangle);
        }

        // Subtle top inner glass specular highlight
        var sheenRect = new Rectangle(18, 1, Width - 36, 12);
        using (var sheen = new LinearGradientBrush(sheenRect,
            Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
        {
            g.FillRectangle(sheen, sheenRect);
        }

        // Outer crisp monochrome rim
        using (var border = new Pen(Color.FromArgb(0x2F, 0x33, 0x3E), 1.2f))
        using (var outline = Rounded(Rectangle.Inflate(ClientRectangle, -1, -1), (Height - 2) / 2))
        {
            g.DrawPath(border, outline);
        }

        // Left: Live 9-bar dynamic monochrome waveform visualizer
        var waveLeft = 18f;
        var barW = 2.6f;
        var barGap = 3.2f;
        var maxBarH = 22f;
        var midY = Height / 2f;

        for (var i = 0; i < BarCount; i++)
        {
            var h = Math.Max(4f, barHeights[i] * maxBarH);
            var x = waveLeft + i * (barW + barGap);
            var y = midY - h / 2f;
            var alpha = (int)Math.Clamp(115 + barHeights[i] * 140, 115, 255);
            using var barBrush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
            using var barPath = RoundedF(new RectangleF(x, y, barW, h), barW / 2f);
            g.FillPath(barBrush, barPath);
        }

        // Subtle vertical hair-line divider
        var dividerX = (int)(waveLeft + BarCount * (barW + barGap) + 8);
        using (var divPen = new Pen(Color.FromArgb(0x23, 0x26, 0x2F), 1f))
            g.DrawLine(divPen, dividerX, 13, dividerX, Height - 13);

        // Right-side badge: live elapsed timer + ESC keycap while listening
        var rightEdge = Width - 14;
        if (isListeningMode)
        {
            var keyRect = new Rectangle(rightEdge - 32, (Height - 20) / 2, 32, 20);
            using (var keyBg = new SolidBrush(Color.FromArgb(0x16, 0x18, 0x1E)))
            using (var keyBorder = new Pen(Color.FromArgb(0x2E, 0x32, 0x3C), 1f))
            using (var keyPath = Rounded(keyRect, 5))
            {
                g.FillPath(keyBg, keyPath);
                g.DrawPath(keyBorder, keyPath);
            }
            TextRenderer.DrawText(g, "ESC", keyFont, keyRect, Color.FromArgb(0x9A, 0xA0, 0xAC),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            rightEdge = keyRect.Left - 8;

            var elapsedSec = Math.Max(0, (int)((Environment.TickCount64 - listeningStartedAt) / 1000));
            var timeStr = $"{elapsedSec / 60}:{elapsedSec % 60:00}";
            var timeRect = new Rectangle(rightEdge - 36, 0, 36, Height);
            TextRenderer.DrawText(g, timeStr, monoFont, timeRect, Color.FromArgb(0x8F, 0x95, 0xA2),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            rightEdge = timeRect.Left - 4;
        }

        // Center: Status text ("Listening", "Transcribing", "Cleaning up")
        var textBounds = new Rectangle(dividerX + 10, 0, Math.Max(40, rightEdge - (dividerX + 10)), Height);
        TextRenderer.DrawText(g, statusText, labelFont, textBounds, Color.FromArgb(0xFA, 0xFA, 0xFC),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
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

    private static GraphicsPath RoundedF(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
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
        {
            animTimer.Dispose();
            labelFont.Dispose();
            monoFont.Dispose();
            keyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
