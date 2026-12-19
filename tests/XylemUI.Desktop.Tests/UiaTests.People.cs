using System.Windows.Automation;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row B11's people parts under the Fluent theme as a real UIA client reads them in Japanese, as Narrator gets them on the owner's
// machine (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through UIA).
public sealed partial class UiaTests
{
    private static readonly string[] PeopleNames =
    [
        "Kat Larrson",
        "Ada Lovelace",
        "Grace Hopper",
        "Mona Kane",
        "Alan Turing",
        "Edsger Dijkstra",
        "Barbara Liskov",
    ];

    /// <summary>
    /// UIA reads the Fluent people parts of row B11, as samples/People puts them, with the design's roles and the app's Japanese
    /// words that Narrator speaks (design §13.1, "そのほかの組"): an avatar is an image named by the name, the presence, and the
    /// activity; a badge alone by its presence; an avatar group is a group of its people's images and the "+N" button, which opens
    /// a dialog named "残りの項目" that holds a list of the other people.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA people" on WARP whose locale is Japanese, under the Fluent theme, with the parts of samples/People: an
    ///   avatar "Mona Kane" available and active; a presence badge alone of do not disturb; a persona "Kat Larrson", away, with the
    ///   secondary text "Designer"; a spread avatar group of the seven names.
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window, leaving out the OS's title bar and the texts that hold
    ///   no other element, and describe each element: its control type, name, and patterns' states; write the lines with each
    ///   element's localized control type to the test's output, for the words of the Narrator check. Then call the "+N" button's
    ///   Expand from the client's thread, run the loop until the list opened, run the accessibility stage, and walk again. The
    ///   localized control types are the OS's words in its own language, so they are written and not checked.
    ///
    /// Expected:
    /// - The Images "Mona Kane 連絡可能 アクティブ", "応答不可", and "Kat Larrson 退席中"; a Group whose elements are the Images "Mona
    ///   Kane", "Alan Turing", "Edsger Dijkstra", and "Barbara Liskov", in order, and the Button "さらに 3 人を表示" collapsed.
    /// - Once open: the button expanded; a Window named "残りの項目" that holds a List of three ListItems, not selected, each named
    ///   by and holding the Image of "Kat Larrson", "Ada Lovelace", and "Grace Hopper".
    /// </remarks>
    [Fact]
    public void People_InJapanese_AreReadByUiaAsNarratorGetsThem()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    PeopleTree,
                    new WindowOptions("UIA people", 560, 560)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                string[] closed = ReadPeople(hwnd, output, "closed");

                int At(string[] read, string line) => Array.FindIndex(read, l => l.TrimStart() == line);
                int Depth(string[] read, int index) => read[index].Length - read[index].TrimStart().Length;

                Assert.True(At(closed, "Image Mona Kane 連絡可能 アクティブ") >= 0);
                Assert.True(At(closed, "Image 応答不可") >= 0);
                Assert.True(At(closed, "Image Kat Larrson 退席中") >= 0);
                int group = At(closed, "Group ");
                Assert.True(group >= 0);
                int end = group + 1;
                while (end < closed.Length && Depth(closed, end) > Depth(closed, group))
                {
                    end++;
                }

                string[] members = [.. closed[(group + 1)..end].Select(l => l.TrimStart())];
                Assert.Equal(
                    [
                        "Image Mona Kane",
                        "Image Alan Turing",
                        "Image Edsger Dijkstra",
                        "Image Barbara Liskov",
                        "Button さらに 3 人を表示 | Expand:Collapsed",
                    ],
                    members.Where(l => l.StartsWith("Image", StringComparison.Ordinal) || l.StartsWith("Button", StringComparison.Ordinal))
                );

                // The "+N" button, the group's last part, is marked open while its list is.
                var button = window.Tree.Nodes.GetRef(peopleGroup.Node).LastChild;
                ActByUia(
                    window,
                    root => ((ExpandCollapsePattern)Named(root, "さらに 3 人を表示").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand(),
                    () => (window.Tree.Nodes.GetRef(button).Pseudo & PseudoState.Open) != 0
                );
                RunAccessibilityStage(window);
                string[] open = ReadPeople(hwnd, output, "open");

                Assert.True(At(open, "Button さらに 3 人を表示 | Expand:Expanded") >= 0);
                int dialog = At(open, "Window 残りの項目");
                Assert.True(dialog >= 0);
                int list = Array.FindIndex(open, dialog, l => l.TrimStart().StartsWith("List ", StringComparison.Ordinal));
                Assert.True(list > dialog);
                string[] items = [.. open.Skip(list + 1).Select(l => l.TrimStart())];

                // A list item is given a selection state whether it can be selected or not (Win32Accessibility, WinUI's
                // TabViewItemAutomationPeer.cpp lines 20 to 28).
                Assert.Equal(
                    [
                        "ListItem Kat Larrson | Selected:False",
                        "Image Kat Larrson",
                        "ListItem Ada Lovelace | Selected:False",
                        "Image Ada Lovelace",
                        "ListItem Grace Hopper | Selected:False",
                        "Image Grace Hopper",
                    ],
                    items.Take(6)
                );
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // Walks the window's tree through UIA and writes what it read, with the OS's localized control types, under the heading.
    private static string[] ReadPeople(nint hwnd, ITestOutputHelper? output, string heading)
    {
        (string[] read, string[] kinds) = ReadByUia(() =>
        {
            using var client = new UiaComClient(hwnd);
            return DescribeForNarrator(AutomationElement.FromHandle(hwnd), client);
        });
        output?.WriteLine($"-- {heading}");
        for (int i = 0; i < read.Length; i++)
        {
            output?.WriteLine($"{read[i]}  ({kinds[i]})");
        }

        return read;
    }

    // The avatar group of the last tree made, for the "+N" button.
    private static Element peopleGroup;

    // The parts of samples/People, as its root makes them, without the buttons and with one group.
    private static Element PeopleTree() =>
        Column(
            Fluent.Avatar(
                new AvatarOptions
                {
                    Name = "Mona Kane",
                    Size = 48,
                    Color = AvatarColor.Colorful,
                    Presence = Signal.Create(PresenceStatus.Available),
                    Activity = Signal.Create(AvatarActivity.Active),
                }
            ),
            Fluent.PresenceBadge(Signal.Create(PresenceStatus.DoNotDisturb)),
            Fluent.Persona(
                new PersonaOptions
                {
                    Name = "Kat Larrson",
                    SecondaryText = "Designer",
                    Presence = Signal.Create(PresenceStatus.Away),
                }
            ),
            peopleGroup = Fluent.AvatarGroup([.. PeopleNames.Select(static name => new AvatarOptions { Name = name })])
        );
}
