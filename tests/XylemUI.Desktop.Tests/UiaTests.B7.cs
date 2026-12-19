using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B7's dialogs write for Windows (design §13.1, "The dialog and flyout group", the accessibility table, and spike S1), as a
// real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// UIA reads a dialog in the window as a modal Window, named by its title and described by its description; an alert dialog with
    /// no title as a modal Window named "Alert" (design §13.1, "The dialog and flyout group", and §4.4.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two hidden windows, "UIA dialog" and "UIA alert", whose locale is English whatever the user's languages are, each with an
    ///   open dialog with a row of one button "OK": the first a dialog with the title "Remove the item?" and the description "It
    ///   cannot be brought back."; the second an alert dialog with no title.
    ///
    /// Steps:
    /// - On the client's thread, find the first descendant of each window whose control type is Window, and read its name, its
    ///   FullDescription, its localized control type, and its Window pattern's IsModal.
    ///
    /// Expected:
    /// - ("Remove the item?", "It cannot be brought back.", modal) and ("Alert", no description, modal); the localized control types
    ///   are recorded in the test's output.
    /// </remarks>
    [Fact]
    public void Dialog_IsReadByUia_AsAModalWindow_NamedAndDescribed()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            (string Name, object? Description, string Type, bool Modal) titled = ReadDialog(
                "UIA dialog",
                () =>
                    Column(
                        DialogTitle(Elements.Text("Remove the item?")),
                        DialogDescription(Elements.Text("It cannot be brought back.")),
                        DialogButtons<int>([new("OK", 0)], static _ => { })
                    ),
                DialogKind.Dialog
            );
            (string Name, object? Description, string Type, bool Modal) alert = ReadDialog(
                "UIA alert",
                () => DialogButtons<int>([new("OK", 0)], static _ => { }),
                DialogKind.Alert
            );
            output?.WriteLine($"Dialog: {titled}; alert: {alert}.");

            Assert.Equal(("Remove the item?", (object?)"It cannot be brought back.", true), (titled.Name, titled.Description, titled.Modal));
            Assert.Equal(("Alert", true), (alert.Name, alert.Modal));
            Assert.True(string.IsNullOrEmpty(alert.Description as string));
        });
    }

    // Opens a dialog of the kind in a hidden window and reads the UIA element of its surface.
    private static (string Name, object? Description, string Type, bool Modal) ReadDialog(string title, Func<Element> content, DialogKind kind)
    {
        var open = Signal.Create(true);
        using var window = new TestWindow(
            () => Column(Dialog(open, content, new DialogOptions { Kind = kind })),
            new WindowOptions(title, 300, 200) { SupportedLocales = [CldrLocales.En], ResolveLocale = static (_, supported) => supported[0] },
            useWarp: true
        );
        HWND hwnd = window.Window.Hwnd;
        return ReadByUia(() =>
        {
            AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
            AutomationElement dialog = root.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)
            ) ?? throw new InvalidOperationException("UIA found no Window under the window.");
            bool modal = dialog.TryGetCurrentPattern(WindowPattern.Pattern, out object? pattern) && ((WindowPattern)pattern).Current.IsModal;
            using var client = new UiaComClient((nint)hwnd);
            string name = dialog.Current.Name;
            return (name, client.ReadByName(name, FullDescriptionId), dialog.Current.LocalizedControlType, modal);
        });
    }
}
