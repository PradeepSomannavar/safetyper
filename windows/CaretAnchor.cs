using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Safetyper.Windows;

internal static class CaretAnchor
{
    public static Rectangle Get(AutomationElement element, IntPtr window)
    {
        try
        {
            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) &&
                pattern is TextPattern text && text.GetSelection() is [var selection])
            {
                var caret = selection.Clone();
                caret.MoveEndpointByRange(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End);
                var bounds = caret.GetBoundingRectangles();
                if (bounds.Length == 0 &&
                    caret.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1) != 0)
                {
                    bounds = caret.GetBoundingRectangles();
                    if (bounds.Length == 1 && !bounds[0].IsEmpty)
                        return Rectangle.Ceiling(new RectangleF(
                            (float)bounds[0].Right, (float)bounds[0].Top, 1, (float)bounds[0].Height));
                }
                if (bounds.Length == 1 && !bounds[0].IsEmpty)
                    return Rectangle.Ceiling(new RectangleF(
                        (float)bounds[0].Left, (float)bounds[0].Top, 1, (float)bounds[0].Height));
            }
        }
        catch (Exception ex) when (CorrectionContext.IsAutomationError(ex))
        {
            // Some providers expose text without reporting a selection rectangle.
        }

        var thread = GetWindowThreadProcessId(window, IntPtr.Zero);
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (thread != 0 && GetGUIThreadInfo(thread, ref info) && info.Caret != IntPtr.Zero)
        {
            var point = new NativePoint { X = info.Bounds.Left, Y = info.Bounds.Top };
            if (ClientToScreen(info.Caret, ref point))
                return new Rectangle(point.X, point.Y, 1, Math.Max(1, info.Bounds.Bottom - info.Bounds.Top));
        }

        try
        {
            var bounds = element.Current.BoundingRectangle;
            if (!bounds.IsEmpty)
                return new Rectangle((int)bounds.Left, (int)bounds.Top, 1, Math.Min(28, (int)bounds.Height));
        }
        catch (Exception ex) when (CorrectionContext.IsAutomationError(ex))
        {
            // The editor closed while the result was arriving.
        }
        return Rectangle.Empty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public NativeRect Bounds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
}
