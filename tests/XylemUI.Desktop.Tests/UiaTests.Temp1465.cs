using System.Windows.Automation;
using static XylemUI.Elements;
using TreeWalker = System.Windows.Automation.TreeWalker;

namespace XylemUI.Desktop.Tests;

// Temporary (Issue #1465): what UIA finds as the first menu item below a window that has no menu. Removed before the PR is ready.
public sealed partial class UiaTests
{
    /// <summary>
    /// Writes the first menu item UIA finds below a window with no menu, and its ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA temp" of 200 × 200 on WARP holding one box.
    ///
    /// Steps:
    /// - Find the first MenuItem below the window through UIA, and its ancestors in the control view.
    ///
    /// Expected:
    /// - The test fails with what it found, so that the CI's log shows it.
    /// </remarks>
    [Fact]
    public void Temp1465_FirstMenuItem_IsWritten() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(() => Box().Width(20).Height(20), new WindowOptions("UIA temp", 200, 200), useWarp: true);
            nint hwnd = (nint)window.Window.Hwnd;
            string found = ReadByUia(() =>
            {
                AutomationElement? item = AutomationElement
                    .FromHandle(hwnd)
                    .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
                if (item is null)
                {
                    return "none";
                }

                string text = $"{item.Current.ControlType.ProgrammaticName} \"{item.Current.Name}\"";
                for (
                    AutomationElement? at = TreeWalker.ControlViewWalker.GetParent(item);
                    at is not null;
                    at = TreeWalker.ControlViewWalker.GetParent(at)
                )
                {
                    text += $" < {at.Current.ControlType.ProgrammaticName} \"{at.Current.Name}\"";
                    if (at.Current.NativeWindowHandle == (int)hwnd)
                    {
                        break;
                    }
                }

                return text;
            });
            Assert.Fail($"TEMP1465 {found}");
        });
}
