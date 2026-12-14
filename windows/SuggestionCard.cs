using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace Safetyper.Windows;

internal sealed class SuggestionCard : Form
{
    private const int Inset = 4;
    private const int FooterHeight = 34;
    private const TextFormatFlags HintFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

    private readonly Font rewriteFont = new("Segoe UI", 11);
    private readonly Font hintFont = new("Segoe UI", 9);
    private readonly RewriteButton accept = new()
    {
        FlatStyle = FlatStyle.Flat,
        UseMnemonic = false,
        Cursor = Cursors.Hand,
        AccessibleDescription = "Tab to apply. Escape to dismiss. Fallback: Ctrl+Alt+Shift+G.",
    };
    private Palette palette = Palette.Light;
    private bool clickOnly;

    public SuggestionCard(Action apply)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        accept.Font = rewriteFont;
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

    public bool Render(Rectangle anchor, string rewrite, bool clickOnly = false, bool requireFullText = false)
    {
        this.clickOnly = clickOnly;
        accept.AccessibleDescription = clickOnly ? "Click to generate the email. Escape dismisses."
            : "Tab to apply. Escape to dismiss. Fallback: Ctrl+Alt+Shift+G.";
        palette = Palette.FromWindows();
        accept.Colors = palette;
        accept.Text = rewrite;

        var screen = Screen.FromRectangle(anchor).WorkingArea;
        var inset = Scale(Inset);
        var footer = Scale(FooterHeight);
        var gap = Scale(6);
        var maxWidth = Math.Min(Scale(488), screen.Width);
        var width = Math.Min(maxWidth, Math.Max(Scale(216), accept.PreferredWidth() + inset * 2));
        var bodyHeight = accept.MeasureHeight(Math.Max(1, width - inset * 2));
        var requiredHeight = bodyHeight + footer + inset;
        if (requireFullText && requiredHeight > screen.Height)
            return false;
        var height = Math.Min(screen.Height, requiredHeight);
        var top = anchor.Bottom + gap + height <= screen.Bottom
            ? anchor.Bottom + gap : anchor.Top - gap - height;
        Bounds = new Rectangle(
            Math.Clamp(anchor.Left, screen.Left, screen.Right - width),
            Math.Clamp(top, screen.Top, screen.Bottom - height), width, height);
        accept.SetBounds(inset, inset, Math.Max(1, width - inset * 2), Math.Max(1, height - footer - inset));

        Invalidate(true);
        if (!Visible)
            Show();
        return true;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
            return;
        using var outline = Rounded(ClientRectangle, Scale(10));
        var old = Region;
        Region = new Region(outline);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(palette.Surface);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var border = new Pen(palette.Border);
        using var outline = Rounded(Rectangle.Inflate(ClientRectangle, -1, -1), Scale(9));
        e.Graphics.DrawPath(border, outline);

        var dividerY = ClientSize.Height - Scale(FooterHeight);
        e.Graphics.DrawLine(border, Scale(12), dividerY, ClientSize.Width - Scale(12), dividerY);
        var x = Scale(12);
        DrawHint(e.Graphics, ref x, dividerY, clickOnly ? "Click" : "Tab", clickOnly ? "Write" : "Apply");
        x += Scale(10);
        DrawHint(e.Graphics, ref x, dividerY, "Esc", "Dismiss");
    }

    private void DrawHint(Graphics graphics, ref int x, int top, string key, string label)
    {
        var keyHeight = Scale(19);
        var keyWidth = TextRenderer.MeasureText(graphics, key, hintFont, Size.Empty, HintFlags).Width + Scale(10);
        var keyBounds = new Rectangle(x, top + (Scale(FooterHeight) - keyHeight) / 2, keyWidth, keyHeight);
        if (keyBounds.Right > ClientSize.Width)
            return;
        using var keyShape = Rounded(keyBounds, Scale(4));
        using var keyBrush = new SolidBrush(palette.Key);
        graphics.FillPath(keyBrush, keyShape);
        TextRenderer.DrawText(graphics, key, hintFont, keyBounds, palette.Hint,
            HintFlags | TextFormatFlags.HorizontalCenter);
        x = keyBounds.Right + Scale(5);

        var labelWidth = TextRenderer.MeasureText(graphics, label, hintFont, Size.Empty, HintFlags).Width;
        var labelBounds = new Rectangle(x, keyBounds.Top, labelWidth, keyBounds.Height);
        TextRenderer.DrawText(graphics, label, hintFont, labelBounds, palette.Hint, HintFlags);
        x = labelBounds.Right;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            rewriteFont.Dispose();
            hintFont.Dispose();
        }
    }

    private int Scale(int value) => value * DeviceDpi / 96;

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter < 2)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private readonly record struct Palette(Color Surface, Color Hover, Color Border, Color Text, Color Hint, Color Key)
    {
        public static Palette Light => new(Color.White, Color.FromArgb(237, 243, 255),
            Color.FromArgb(202, 212, 228), Color.FromArgb(21, 33, 53), Color.FromArgb(70, 85, 108),
            Color.FromArgb(233, 239, 249));

        public static Palette Dark => new(Color.FromArgb(0x11, 0x12, 0x15), Color.FromArgb(0x18, 0x19, 0x1D),
            Color.FromArgb(0x2A, 0x2D, 0x35), Color.FromArgb(0xF7, 0xF8, 0xF8), Color.FromArgb(0x8A, 0x8F, 0x98),
            Color.FromArgb(0x09, 0x0A, 0x0C));

        public static Palette FromWindows()
        {
            if (SystemInformation.HighContrast)
                return new Palette(SystemColors.Window, SystemColors.Window, SystemColors.WindowText,
                    SystemColors.WindowText, SystemColors.WindowText, SystemColors.Control);

            return Dark;
        }
    }

    private sealed class RewriteButton : Button
    {
        private const TextFormatFlags TextFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
        private int HorizontalPadding => 11 * DeviceDpi / 96;
        private int VerticalPadding => 9 * DeviceDpi / 96;
        public Palette Colors { get; set; } = Palette.Light;

        public int PreferredWidth()
        {
            var natural = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFlags | TextFormatFlags.SingleLine);
            return natural.Width + HorizontalPadding * 2 + 2;
        }

        public int MeasureHeight(int width)
        {
            var wrapWidth = Math.Max(1, width - HorizontalPadding * 2);
            var wrapped = TextRenderer.MeasureText(Text, Font, new Size(wrapWidth, int.MaxValue), TextFlags);
            return wrapped.Height + VerticalPadding * 2;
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
            e.Graphics.Clear(Colors.Surface);
            if (ClientRectangle.Contains(PointToClient(MousePosition)))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var hover = Rounded(ClientRectangle, 6 * DeviceDpi / 96);
                using var brush = new SolidBrush(Colors.Hover);
                e.Graphics.FillPath(brush, hover);
            }
            var textBounds = Rectangle.Inflate(ClientRectangle, -HorizontalPadding, -VerticalPadding);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Colors.Text, TextFlags);
        }
    }
}
