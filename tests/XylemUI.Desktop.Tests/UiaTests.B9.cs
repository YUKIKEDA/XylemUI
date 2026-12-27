using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;

namespace XylemUI.Desktop.Tests;

// Row B9's number box and password field as a real UIA client reads them in samples/TextInput, the window of the owner's Narrator
// check (design §13.1, "文字の入力の組"; docs/conventions.md: the words of the check come from what this test reads).
public sealed partial class UiaTests
{
    // UIA_SpinnerControlTypeId (UIAutomationClient.h).
    private const int SpinnerControlTypeId = 50016;

    private static readonly string[] TextInputNames = ["Quantity", "Ratio", "Password"];

    /// <summary>
    /// UIA reads samples/TextInput in Japanese as Narrator gets it: each number box a spinner with its range, its value, and its text,
    /// and two buttons named in Japanese; the password field an edit that is a password and gives no value. A number outside the range
    /// read at the focus leaving gives its problem as the full description; text typed from empty into the password field shows the
    /// toggle button that shows the password, off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA text input" on WARP showing <see cref="global::TextInput.TextInputApp.Root"/>, its locales English and Japanese,
    ///   Japanese chosen (the sample declares ja), active.
    ///
    /// Steps:
    /// - On the client's thread, read for the fields "Quantity", "Ratio", and "Password" (each named by its label, a text of the same
    ///   name, which the reads pass over) the name, the control type, whether it is a password, its Value, and
    ///   its RangeValue's minimum, maximum, and value when it has one; and the names of the buttons.
    /// - Press Tab (to "Quantity"), Control+A, type "150", and press Tab (to "Ratio"); read the full description of the first spinner, "Quantity".
    /// - Press Tab (to "Password") and type "pw"; read the control type and the toggle state of the
    ///   element named "パスワードを表示".
    ///
    /// Expected:
    /// - "Quantity": a spinner, 0 to 100 at 5, its Value "5". "Ratio": a spinner at 0.5 with no range given, its Value
    ///   "50%". "Password": an edit that is a password, whose Value is its runs', empty. The buttons are the title bar's three, then
    ///   "増加", "減少", "増加", "減少", and the range of dates' "カレンダーを開く" (Issue #1952).
    /// - "Quantity" is described as 「150 は範囲（0〜100）の外です。」.
    /// - "パスワードを表示" is a button, toggled off. Every value read, with the localized control types, which the OS's language gives
    ///   (スピン ボタン, 編集, and ボタン on a Japanese Windows, English on CI's runners), is in the test's output, for the words of the
    ///   screen reader check.
    /// </remarks>
    [Fact]
    public void TextInputSample_InJapanese_IsReadByUiaAsNarratorGetsIt()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                global::TextInput.TextInputApp.Root,
                new WindowOptions("UIA text input", 560, 480)
                {
                    SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                    ResolveLocale = static (_, supported) => supported[1],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            window.Input.SetActive(true);
            RunAccessibilityStage(window);

            // The localized control types come from the OS's language, not the app's (English on CI's runners): they go to the output
            // only, for the words of the screen reader check.
            (string Line, string Kind)[] read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                return TextInputNames.Select(name => DescribeField(Control(root, name))).ToArray();
            });
            string[] fields = [.. read.Select(field => field.Line)];
            string[] buttons = ReadByUia(() =>
                AutomationElement
                    .FromHandle((nint)hwnd)
                    .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                    .Cast<AutomationElement>()
                    .Select(button => button.Current.Name)
                    .ToArray()
            );

            Press(window, Key.Tab, PhysicalKey.Tab, KeyModifiers.None);
            Press(window, Key.A, PhysicalKey.KeyA, KeyModifiers.Control);
            _ = window.Input.Handle(new TextInput("150", TimeSpan.Zero));
            Press(window, Key.Tab, PhysicalKey.Tab, KeyModifiers.None);
            RunAccessibilityStage(window);
            object? problem = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return client.ReadByControlType(SpinnerControlTypeId, FullDescriptionId);
            });

            Press(window, Key.Tab, PhysicalKey.Tab, KeyModifiers.None);
            _ = window.Input.Handle(new TextInput("pw", TimeSpan.Zero));
            RunAccessibilityStage(window);
            (string reveal, string revealKind) = ReadByUia(() =>
            {
                AutomationElement button = Named(AutomationElement.FromHandle((nint)hwnd), "パスワードを表示");
                var toggle = (TogglePattern)button.GetCurrentPattern(TogglePattern.Pattern);
                return ($"{button.Current.ControlType.ProgrammaticName} {toggle.Current.ToggleState}", button.Current.LocalizedControlType);
            });
            output?.WriteLine(
                string.Join(
                    Environment.NewLine,
                    [
                        .. read.Select(field => $"{field.Line} [{field.Kind}]"),
                        string.Join(", ", buttons),
                        $"problem {problem}",
                        $"{reveal} [{revealKind}]",
                    ]
                )
            );

            Assert.Equal(
                [
                    "Quantity: ControlType.Spinner password False, value \"5\", range 0 to 100 at 5",
                    "Ratio: ControlType.Spinner password False, value \"50%\", range -1.7976931348623157E+308 to 1.7976931348623157E+308 at 0.5",
                    "Password: ControlType.Edit password True, value \"\"",
                ],
                fields
            );
            Assert.Equal(["Minimize", "Maximize", "Close", "増加", "減少", "増加", "減少", "カレンダーを開く"], buttons);
            Assert.Equal("150 は範囲（0〜100）の外です。", problem);
            Assert.Equal("ControlType.Button Off", reveal);
        });
    }

    // The name, the control type, whether it is a password, the Value, and the RangeValue of an element, in one line; and its
    // localized control type, which the OS's language gives.
    private static (string Line, string Kind) DescribeField(AutomationElement element)
    {
        string value = element.TryGetCurrentPattern(ValuePattern.Pattern, out object? text) ? ((ValuePattern)text).Current.Value : "none";
        string range = element.TryGetCurrentPattern(RangeValuePattern.Pattern, out object? pattern)
            ? $", range {((RangeValuePattern)pattern).Current.Minimum.ToString(System.Globalization.CultureInfo.InvariantCulture)} to "
                + $"{((RangeValuePattern)pattern).Current.Maximum.ToString(System.Globalization.CultureInfo.InvariantCulture)} at "
                + ((RangeValuePattern)pattern).Current.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : string.Empty;
        return (
            $"{element.Current.Name}: {element.Current.ControlType.ProgrammaticName} password {element.Current.IsPassword}, value \"{value}\"{range}",
            element.Current.LocalizedControlType
        );
    }

    // The first element of a name that is not a text: a field named by its label passes over the label.
    private static AutomationElement Control(AutomationElement root, string name) =>
        root.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, name),
                new NotCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            )
        ) ?? throw new InvalidOperationException($"UIA found no control named \"{name}\".");

    // Presses a key in the window, down and up, as the keyboard does.
    private static void Press(TestWindow window, Key key, PhysicalKey physical, KeyModifiers modifiers)
    {
        _ = window.Input.Handle(new KeyInput(KeyEventKind.Down, key, physical, default, modifiers, false, TimeSpan.Zero));
        _ = window.Input.Handle(new KeyInput(KeyEventKind.Up, key, physical, default, modifiers, false, TimeSpan.Zero));
    }
}
