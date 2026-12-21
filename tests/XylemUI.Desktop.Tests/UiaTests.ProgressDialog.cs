using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B6's progress dialog writes for Windows (design §13.1, "The status and notification group", "The progress dialog"), as
// a real UIA client reads it.
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads the progress dialog as a modal Window named by its title and described by its message, holding a progress bar
    /// with no RangeValue pattern until the work reports, and the button "Cancel".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA progress dialog" whose locale is English whatever the user's languages are, made under the loop's
    ///   context, whose root takes a dialog host; a work that does not end while the test reads.
    ///
    /// Steps:
    /// - Start the progress dialog "Copying" with the message "3 files", run the accessibility stage; on the client's thread, read
    ///   the window's tree as Narrator walks it, and the Window under it: its name, FullDescription, and IsModal.
    ///
    /// Expected:
    /// - "Copying | 3 files | modal:True"; a progress bar whose line has no range, and "Button Cancel", below the Window's line. The
    ///   lines are recorded in the test's output, for the words of the Narrator check.
    /// </remarks>
    [Fact]
    public void ProgressDialog_IsReadByUia_AsAModalWindowWithAProgressBar()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            // The window is made under the loop's context, as XylemApp.Run makes an app's: the dialog posts the work's reports and its
            // end to it.
            SynchronizationContext? session = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(Win32MessageLoop.Dispatcher.SynchronizationContext);
            try
            {
                DialogHost? host = null;
                using var window = new TestWindow(
                    () =>
                    {
                        host = Dialogs.Use();
                        return Box();
                    },
                    new WindowOptions("UIA progress dialog", 500, 400)
                    {
                        SupportedLocales = [CldrLocales.En],
                        ResolveLocale = static (_, supported) => supported[0],
                    },
                    useWarp: true
                );
                var never = new TaskCompletionSource();
                _ = host!.ProgressAsync("Copying", (_, _) => never.Task, new ProgressDialogOptions { Message = "3 files" });
                RunAccessibilityStage(window);
                HWND hwnd = window.Window.Hwnd;
                (string[] read, string dialog) = ReadByUia(() =>
                {
                    using var client = new UiaComClient((nint)hwnd);
                    AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                    (string[] lines, string[] kinds) = DescribeForNarrator(root, client);
                    AutomationElement found = root.FindFirst(
                        TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)
                    ) ?? throw new InvalidOperationException("UIA found no Window.");
                    bool modal = found.TryGetCurrentPattern(WindowPattern.Pattern, out object? pattern) && ((WindowPattern)pattern).Current.IsModal;
                    string name = found.Current.Name;
                    return (
                        lines.Zip(kinds, static (line, kind) => $"{line}  ({kind})").ToArray(),
                        $"{name} | {client.ReadByName(name, FullDescriptionId)} | modal:{modal}"
                    );
                });
                foreach (string line in read)
                {
                    output?.WriteLine(line);
                }

                output?.WriteLine("Window: " + dialog);

                int At(Func<string, bool> match) => Array.FindIndex(read, l => match(l.TrimStart()));
                int window0 = At(static l => l.StartsWith("Window Copying", StringComparison.Ordinal));
                int bar = At(static l => l.StartsWith("ProgressBar ", StringComparison.Ordinal));
                int cancel = At(static l => l.StartsWith("Button Cancel  (", StringComparison.Ordinal));

                Assert.Equal("Copying | 3 files | modal:True", dialog);
                Assert.True(window0 >= 0 && bar > window0 && cancel > window0, string.Join(Environment.NewLine, read));
                Assert.DoesNotContain("Range:", read[bar], StringComparison.Ordinal);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(session);
            }
        });
    }
}
