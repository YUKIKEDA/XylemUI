using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B5's Core changes write for Windows (design §4.4.1, "Row exceptions", and §13.1, "The navigation group"): the current
// item of a set, as AccessKit's node holds it and as a real UIA client reads it in AriaProperties.
public sealed unsafe partial class UiaTests
{
    // The items CurrentItems_AreReadByUia_InAriaProperties reads, in order: one of each value of SemanticsCurrent but None, then one
    // that gives none.
    private static readonly string[] CurrentNames = ["Any", "Home", "Second", "Here", "Today", "Now", "Other"];

    /// <summary>
    /// The provider writes AccessKit's aria-current from each value of <see cref="SemanticsCurrent"/>, and nothing for None.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "AccessKit current" and its provider; a node of the role ListItem for each of the seven values.
    ///
    /// Steps:
    /// - Make each node's AccessKit node; read its aria-current back; free it.
    ///
    /// Expected:
    /// - Not set for None; for True, Page, Step, Location, Date, and Time, AccessKit's values 1 to 6 (accesskit.h lines 157 to 163).
    /// </remarks>
    [Fact]
    public void MakeNode_WritesAriaCurrent_AndNothingForNone() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit current", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree());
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

            Assert.Equal([null, (byte)1, (byte)2, (byte)3, (byte)4, (byte)5, (byte)6], written);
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
