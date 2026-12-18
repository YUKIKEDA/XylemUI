using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B6's progress and meter write for Windows (design §13.1, "The status and notification group", "Progress" and "Meter"), as a
// real UIA client reads it.
public sealed partial class UiaTests
{
    private static readonly string[] StatusNames = ["Busy Copy", "Paused Move", "Disk"];

    /// <summary>
    /// UIA reads an indeterminate progress as a progress bar whose name begins with "Busy" and that has no RangeValue pattern; a
    /// paused one at 0.4 as a progress bar whose name begins with "Paused", read-only, at 0.4 of 0 to 1; a meter as a read-only range
    /// at its value (design §13.1, "Progress" and "Meter"; WinUI's ProgressBarAutomationPeer).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA status" whose locale is English whatever the user's languages are, with an indeterminate progress named
    ///   "Copy", a paused progress at 0.4 named "Move", and a meter from 0 to 100 at 40 named "Disk".
    ///
    /// Steps:
    /// - On the client's thread, find each by its name, and read its control type, its localized control type, and its RangeValue
    ///   pattern's value, read-only state, minimum, and maximum, if it has one.
    ///
    /// Expected:
    /// - "Busy Copy" a progress bar with no RangeValue; "Paused Move" a progress bar, read-only, 0.4 of 0 to 1; "Disk" read-only, 40
    ///   of 0 to 100. The control types are recorded in the test's output, for the words of the Narrator check.
    /// </remarks>
    [Fact]
    public void Status_IsReadByUia_WithItsStateAndRange()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Column(
                        Progress(Signal.Create<double?>(null)).Width(100).Height(8).Accessible(new AccessibilityInfo { Name = "Copy" }),
                        Progress(Signal.Create<double?>(0.4), new ProgressOptions { State = Signal.Create(ProgressState.Paused) })
                            .Width(100)
                            .Height(8)
                            .Accessible(new AccessibilityInfo { Name = "Move" }),
                        Meter(Signal.Create(40.0), new MeterOptions { Maximum = 100 })
                            .Width(100)
                            .Height(8)
                            .Accessible(new AccessibilityInfo { Name = "Disk" })
                    ),
                new WindowOptions("UIA status", 300, 200)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            (string Type, string Localized, (double Value, bool ReadOnly, double Min, double Max)? Range)[] read = ReadByUia(() =>
                StatusNames
                    .Select(name =>
                    {
                        AutomationElement element = AutomationElement
                            .FromHandle((nint)hwnd)
                            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
                            ?? throw new InvalidOperationException("UIA found no " + name + ".");
                        (double, bool, double, double)? range = element.TryGetCurrentPattern(RangeValuePattern.Pattern, out object? pattern)
                            ? (
                                ((RangeValuePattern)pattern).Current.Value,
                                ((RangeValuePattern)pattern).Current.IsReadOnly,
                                ((RangeValuePattern)pattern).Current.Minimum,
                                ((RangeValuePattern)pattern).Current.Maximum
                            )
                            : null;
                        return (element.Current.ControlType.ProgrammaticName, element.Current.LocalizedControlType, range);
                    })
                    .ToArray()
            );
            output?.WriteLine(string.Join("; ", read.Select((r, i) => $"{StatusNames[i]}: {r}")));

            Assert.Equal("ControlType.ProgressBar", read[0].Type);
            Assert.Null(read[0].Range);
            Assert.Equal(("ControlType.ProgressBar", (0.4, true, 0.0, 1.0)), (read[1].Type, read[1].Range));
            Assert.Equal((40.0, true, 0.0, 100.0), read[2].Range);
        });
    }
}
