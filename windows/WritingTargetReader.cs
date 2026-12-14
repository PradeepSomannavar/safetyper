using System.Diagnostics;
using System.Windows.Automation;

namespace Safetyper.Windows;

internal sealed class WritingTargetReader
{
    private uint cachedProcess;
    private string? app;
    private IntPtr cachedBrowser;
    private AutomationElement? addressBar;
    private long retryAddressAt;

    public WritingTarget? Read(IntPtr window, uint processId)
    {
        if (cachedProcess != processId)
        {
            cachedProcess = processId;
            app = null;
            try
            {
                using var process = Process.GetProcessById((int)processId);
                app = process.ProcessName.ToLowerInvariant();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }
        if (app is null)
            return null;

        var target = new WritingTarget(window, app, null);
        return target.IsBrowser ? target with { Site = ReadSite(window) } : target;
    }

    private string? ReadSite(IntPtr window)
    {
        if (window != cachedBrowser)
        {
            cachedBrowser = window;
            addressBar = null;
            retryAddressAt = 0;
        }
        try
        {
            if (addressBar is null && Environment.TickCount64 >= retryAddressAt)
            {
                retryAddressAt = Environment.TickCount64 + 1000;
                addressBar = AutomationElement.FromHandle(window)?.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "view_1012"),
                        new PropertyCondition(AutomationElement.AutomationIdProperty, "addressEditBox"))));
            }
            return addressBar is not null && !addressBar.Current.HasKeyboardFocus &&
                addressBar.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && pattern is ValuePattern value
                ? WritingModes.ParseSite(value.Current.Value) : null;
        }
        catch (Exception ex) when (CorrectionContext.IsAutomationError(ex))
        {
            addressBar = null;
            return null;
        }
    }
}
