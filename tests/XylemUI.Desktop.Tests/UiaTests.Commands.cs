using System.Windows.Automation;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row B8's command bar under the Fluent theme as a real UIA client reads it in Japanese, as Narrator gets it on the owner's machine
// (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads the Fluent command bar of samples/Commands with the design's roles, names, and states, and the app's Japanese name
    /// of the "More" button (design §13.1, "メニューとツールバーの組", "CommandBar", the accessibility of the bar); the "More" menu,
    /// opened through UIA, holds the primary items that do not fit, in the bar's order, then the secondary items, the toggle as a
    /// check box of the menu with its state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA commands" of 640 × 360 on WARP whose locale is Japanese, under the Fluent theme, with the bar of
    ///   samples/Commands: the buttons "Cut", "Copy", and "Paste", a separator, the toggles "Bold" (on) and "Italic" (off), a
    ///   separator, and the buttons "Share" and "Delete"; the secondary toggle "Word wrap" (off) and button "Settings".
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window and describe each element (control type, name, patterns'
    ///   states); write the lines with each element's localized control type to the test's output. Expand the "More" button through
    ///   UIA; walk again once a menu item is there, and write the lines too. The localized control types are the OS's words in its
    ///   own language, so they are written and not checked.
    ///
    /// Expected:
    /// - A ToolBar holds the Buttons "Cut", "Copy", and "Paste", a Separator, the Buttons "Bold" (Toggle On) and "Italic" (Toggle
    ///   Off), and last the Button "その他" Collapsed, the "More" button's Japanese name; "Share", "Delete", and the separator before
    ///   them do not fit in the 592 of the bar and are not in it.
    /// - After the expand: "その他" Expanded, and a Menu of the MenuItems "Share" and "Delete", a Separator, the CheckBox "Word wrap"
    ///   with Toggle Off (UIA's control type of a menu item that checks), and the MenuItem "Settings", in that order.
    /// </remarks>
    [Fact]
    public void Commands_InJapanese_AreReadByUiaAsNarratorGetsThem()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    CommandsTree,
                    new WindowOptions("UIA commands", 640, 360)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                string[] bar = ReadTreeForNarrator(hwnd, output, "The bar:");

                ActByUia(
                    window,
                    root => ((ExpandCollapsePattern)Named(root, "その他").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand(),
                    () => true
                );
                WaitForByUia(hwnd, ControlType.MenuItem);
                string[] menu = ReadTreeForNarrator(hwnd, output, "The menu:");

                int At(string[] read, string line) => Array.FindIndex(read, l => l.TrimStart() == line);
                int cut = At(bar, "Button Cut");
                Assert.True(cut > 0);
                Assert.StartsWith("ToolBar ", bar[cut - 1].TrimStart(), StringComparison.Ordinal);
                Assert.Equal("Button Copy", bar[cut + 1].TrimStart());
                Assert.Equal("Button Paste", bar[cut + 2].TrimStart());
                Assert.StartsWith("Separator", bar[cut + 3].TrimStart(), StringComparison.Ordinal);
                Assert.Equal("Button Bold | Toggle:On", bar[cut + 4].TrimStart());
                Assert.Equal("Button Italic | Toggle:Off", bar[cut + 5].TrimStart());
                Assert.Equal("Button その他 | Expand:Collapsed", bar[cut + 6].TrimStart());
                Assert.DoesNotContain(bar, l => l.TrimStart() is "Button Share" or "Button Delete");
                Assert.True(At(menu, "Button その他 | Expand:Expanded") > 0);
                int list = Array.FindIndex(menu, l => l.TrimStart() == "Menu ");
                Assert.True(list > 0);
                Assert.Equal(
                    ["MenuItem Share", "MenuItem Delete", "Separator ", "CheckBox Word wrap | Toggle:Off", "MenuItem Settings"],
                    menu[(list + 1)..(list + 6)].Select(l => l.TrimStart())
                );
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The bar of samples/Commands, as its root makes it. Keep it the same as CommandsApp.Root in samples/Commands/CommandsApp.cs:
    // the sample is not called, since loading its assembly would run its module initializer, which sets the windows' root wrapper
    // once in a process.
    private static Element CommandsTree()
    {
        static CommandBarButton Command(string label, IconGlyph icon) => new(() => label, static () => { }, () => Primitive.Icon(icon, 20));

        return Column(
                Fluent.CommandBar(
                    [
                        Command("Cut", FluentIcons.Cut20Regular),
                        Command("Copy", FluentIcons.Copy20Regular),
                        Command("Paste", FluentIcons.ClipboardPaste20Regular),
                        new CommandBarSeparator(),
                        new CommandBarToggle(Signal.Create(true), () => "Bold", () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
                        new CommandBarToggle(Signal.Create(false), () => "Italic", () => Primitive.Icon(FluentIcons.TextItalic20Regular, 20)),
                        new CommandBarSeparator(),
                        Command("Share", FluentIcons.Share20Regular),
                        Command("Delete", FluentIcons.Delete20Regular),
                    ],
                    [new CommandBarToggle(Signal.Create(false), () => "Word wrap"), new CommandBarButton(() => "Settings", static () => { })]
                )
            )
            .Padding(24);
    }

    // Waits on the client's thread, while the UI thread runs the loop, until UIA finds an element of the control type below the
    // window, or 3 s pass.
    private static void WaitForByUia(nint hwnd, ControlType type)
    {
        bool found = ReadByUia(() =>
        {
            var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, type);
            DateTime end = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < end)
            {
                if (AutomationElement.FromHandle(hwnd).FindFirst(TreeScope.Descendants, condition) is not null)
                {
                    return true;
                }

                Thread.Sleep(50);
            }

            return false;
        });
        Assert.True(found, $"UIA found no {type.ProgrammaticName} within 3 s.");
    }
}
