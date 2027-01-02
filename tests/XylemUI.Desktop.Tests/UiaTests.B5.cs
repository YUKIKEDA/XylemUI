using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B5's Core changes write for Windows (design §4.4.1, "Row exceptions", and §13.1, "The navigation group"): the current
// item of a set, as AccessKit's node holds it and as a real UIA client reads it in AriaProperties, on a stepper's selected step too.
public sealed unsafe partial class UiaTests
{
    // The items CurrentItems_AreReadByUia_InAriaProperties reads, in order: one of each value of SemanticsCurrent but None, then one
    // that gives none.
    private static readonly string[] CurrentNames = ["Any", "Home", "Second", "Here", "Today", "Now", "Other"];

    // The steps Stepper_SelectedStep_IsReadByUiaAsTheCurrentStep reads before and after the new selection.
    private static readonly string[] StepIds = ["s0", "s1", "s2"];
    private static readonly string[] MovedStepIds = ["s1", "s2"];

    // The items NavigationView_SelectedItem_IsReadByUiaAsTheCurrentPage reads.
    private static readonly string[] NavigationIds = ["home", "music"];

    /// <summary>
    /// The provider writes AccessKit's aria-current from each value of <see cref="SemanticsCurrent"/>, and nothing for None.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "AccessKit current" and its provider; a node of the role ListItem for each of the seven values; and a node of the
    ///   role ListItem with the orientation Vertical, which gives it the side object, and None.
    ///
    /// Steps:
    /// - Make each node's AccessKit node; read its aria-current back; free it.
    ///
    /// Expected:
    /// - Not set for None; for True, Page, Step, Location, Date, and Time, AccessKit's values 1 to 6 (accesskit.h lines 157 to 163).
    ///   Not set for the node with the side object and None.
    /// </remarks>
    [Fact]
    public void MakeNode_WritesAriaCurrent_AndNothingForNone() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit current", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree().MainWindow);
            var written = new List<byte?>();
            foreach (SemanticsCurrent current in Enum.GetValues<SemanticsCurrent>())
            {
                nint made = provider.MakeNode(
                    new AccessibilityNode(new AccessibilityNodeId(2), default) { Role = SemanticsRole.ListItem, Current = current }
                );
                try
                {
                    AccessKit.OptionalByte value = AccessKit.NodeAriaCurrent(made);
                    written.Add(value.HasValue ? value.Value : null);
                }
                finally
                {
                    AccessKit.NodeFree(made);
                }
            }

            // A node with its side object, from its orientation, takes the path that writes the values the side object holds.
            nint kept = provider.MakeNode(
                new AccessibilityNode(new AccessibilityNodeId(3), default)
                {
                    Role = SemanticsRole.ListItem,
                    Orientation = SemanticsOrientation.Vertical,
                    Current = SemanticsCurrent.None,
                }
            );
            bool keptWritten;
            try
            {
                keptWritten = AccessKit.NodeAriaCurrent(kept).HasValue;
            }
            finally
            {
                AccessKit.NodeFree(kept);
            }

            Assert.Equal([null, (byte)1, (byte)2, (byte)3, (byte)4, (byte)5, (byte)6], written);
            Assert.False(keptWritten);
        });

    /// <summary>
    /// A real UIA client reads each current item in the <c>current</c> of its AriaProperties, and none on an item that gives none;
    /// an item whose value goes back to None loses it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA current" with seven list items: "Any" True, "Home" Page from a signal, "Second" Step, "Here" Location,
    ///   "Today" Date, "Now" Time, and "Other" with none.
    ///
    /// Steps:
    /// - On the client's thread, read each item's AriaProperties. Set the signal to an item with none; run the accessibility stage;
    ///   read "Home"'s AriaProperties again.
    ///
    /// Expected:
    /// - "current=true", "current=page", "current=step", "current=location", "current=date", and "current=time" among the items'
    ///   properties; no "current" in "Other"'s. Then no "current" in "Home"'s.
    /// </remarks>
    [Fact]
    public void CurrentItems_AreReadByUia_InAriaProperties() =>
        ui.Invoke(() =>
        {
            var home = new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = "Home" };
            var homeInfo = Signal.Create(home with { Current = SemanticsCurrent.Page });
            using var window = new TestWindow(
                () =>
                    Column(
                            CurrentItem("Any", SemanticsCurrent.True),
                            Box().Width(50).Height(10).Accessible(homeInfo),
                            CurrentItem("Second", SemanticsCurrent.Step),
                            CurrentItem("Here", SemanticsCurrent.Location),
                            CurrentItem("Today", SemanticsCurrent.Date),
                            CurrentItem("Now", SemanticsCurrent.Time),
                            CurrentItem("Other", SemanticsCurrent.None)
                        )
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.List }),
                new WindowOptions("UIA current", 200, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string[] before = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return CurrentNames.Select(name => client.ReadByName(name, AriaPropertiesId) as string ?? string.Empty).ToArray();
            });
            homeInfo.Set(home);
            RunAccessibilityStage(window);
            string after = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return client.ReadByName("Home", AriaPropertiesId) as string ?? string.Empty;
            });

            string[] expected = ["current=true", "current=page", "current=step", "current=location", "current=date", "current=time"];
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Contains(expected[i], before[i], StringComparison.Ordinal);
            }

            Assert.DoesNotContain("current", before[^1], StringComparison.Ordinal);
            Assert.DoesNotContain("current", after, StringComparison.Ordinal);
        });

    /// <summary>
    /// A real UIA client reads a stepper's selected step as the current step, <c>current=step</c> in its AriaProperties, and the
    /// other steps with no current item; the mark moves with the selection (design §13.1, the table of roles; row B5's Q17).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA current step" with a stepper in any order of the steps "s0", "s1", and "s2", "s1" selected.
    ///
    /// Steps:
    /// - On the client's thread, read each step's AriaProperties by its automation id. Select "s2"; run the accessibility stage;
    ///   read "s1"'s and "s2"'s again.
    ///
    /// Expected:
    /// - "current=step" in "s1"'s only. Then in "s2"'s, and no "current" in "s1"'s.
    /// </remarks>
    [Fact]
    public void Stepper_SelectedStep_IsReadByUiaAsTheCurrentStep() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(StepIds);
            var selected = Signal.Create("s1");
            using var window = new TestWindow(
                () =>
                    Stepper(
                        items,
                        s => s,
                        selected,
                        look => Box().Width(40).Height(20).TestId(look.Item.Get()),
                        _ => Box().Width(50).Height(20),
                        new StepperOptions<string> { IsLinear = false }
                    ),
                new WindowOptions("UIA current step", 300, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string[] before = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return StepIds.Select(id => client.ReadById(id, AriaPropertiesId) as string ?? string.Empty).ToArray();
            });
            selected.Set("s2");
            RunAccessibilityStage(window);
            string[] after = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return MovedStepIds.Select(id => client.ReadById(id, AriaPropertiesId) as string ?? string.Empty).ToArray();
            });

            Assert.Contains("current=step", before[1], StringComparison.Ordinal);
            Assert.DoesNotContain("current", before[0], StringComparison.Ordinal);
            Assert.DoesNotContain("current", before[2], StringComparison.Ordinal);
            Assert.DoesNotContain("current", after[0], StringComparison.Ordinal);
            Assert.Contains("current=step", after[1], StringComparison.Ordinal);
        });

    /// <summary>
    /// A real UIA client reads a navigation view's selected item as the current page, <c>current=page</c> in its AriaProperties, and
    /// the other items with no current item; the mark moves with the selection (design §13.1, "NavigationView", the table of roles).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA current page" of 1,100 × 300 with a navigation view of the items "home" and "music", "home" selected.
    ///
    /// Steps:
    /// - On the client's thread, read each item's AriaProperties by its automation id. Select "music"; run the accessibility stage;
    ///   read both again.
    ///
    /// Expected:
    /// - "current=page" in "home"'s only. Then in "music"'s only.
    /// </remarks>
    [Fact]
    public void NavigationView_SelectedItem_IsReadByUiaAsTheCurrentPage() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(NavigationIds);
            var selected = Signal.Create<string?>("home");
            using var window = new TestWindow(
                () =>
                    NavigationView(
                        items,
                        s => s,
                        _ => Signal.Create<IReadOnlyList<string>>([]),
                        _ => false,
                        selected,
                        look => Box().Width(200).Height(40).TestId(look.Item.Get()),
                        _ => Box().Width(50).Height(20)
                    ),
                new WindowOptions("UIA current page", 1100, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string[] Read() =>
                ReadByUia(() =>
                {
                    using var client = new UiaComClient((nint)hwnd);
                    return NavigationIds.Select(id => client.ReadById(id, AriaPropertiesId) as string ?? string.Empty).ToArray();
                });

            string[] before = Read();
            selected.Set("music");
            RunAccessibilityStage(window);
            string[] after = Read();

            Assert.Contains("current=page", before[0], StringComparison.Ordinal);
            Assert.DoesNotContain("current", before[1], StringComparison.Ordinal);
            Assert.DoesNotContain("current", after[0], StringComparison.Ordinal);
            Assert.Contains("current=page", after[1], StringComparison.Ordinal);
        });

    // A box 10 high of the role ListItem, a name, and a current item.
    private static Element CurrentItem(string name, SemanticsCurrent current) =>
        Box()
            .Width(50)
            .Height(10)
            .Accessible(
                new AccessibilityInfo
                {
                    Role = SemanticsRole.ListItem,
                    Name = name,
                    Current = current,
                }
            );
}
