using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The access keys and names of the container group (row B3, design §13.1, "The container group", "Keys") in a headless app: the
// headers of the expander, the accordion's sections, and the group box, whose texts are laid out.
public sealed class ContainerAccessKeyTests
{
    /// <summary>
    /// The access key of an access text in an expander's header opens and closes it, as a button's clicks it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a closed expander whose header is "_Details".
    ///
    /// Steps:
    /// - Alt+D twice, reading the signal after each.
    ///
    /// Expected:
    /// - Open, then closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ExpanderHeader_AccessKey_Toggles()
    {
        var open = Signal.Create(false);
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(start = Box().Width(50).Height(20).Focusable(), Expander(open, AccessText("_Details"), () => Box().Height(10)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.D, KeyModifiers.Alt);
        bool first = open.Get();
        _ = app.Keyboard.Press(Key.D, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (first, open.Get()));
    }

    /// <summary>
    /// The access key of an access text in an accordion section's header opens that section, as a click on the header does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; an accordion that opens one, of the sections "_First" and "_Second", none open.
    ///
    /// Steps:
    /// - Alt+S; read the open key. Alt+S again; read it.
    ///
    /// Expected:
    /// - "_Second"; then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccordionHeader_AccessKey_Toggles()
    {
        var items = Signal.Create<IReadOnlyList<string>>(["_First", "_Second"]);
        var open = Signal.Create<string?>(null);
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(start = Box().Width(50).Height(20).Focusable(), Accordion(items, s => s, open, s => AccessText(s), _ => Box().Height(10)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.S, KeyModifiers.Alt);
        string? first = open.Get();
        _ = app.Keyboard.Press(Key.S, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal(("_Second", (string?)null), (first, open.Get()));
    }

    /// <summary>
    /// A group box takes its name from its header, and an expander's header from its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group box of the header "_Options"; an expander whose header is "Details".
    ///
    /// Steps:
    /// - Read the group box's name and the expander's header's name.
    ///
    /// Expected:
    /// - "Options"; "Details".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupBoxAndExpander_AreNamedByTheirHeaders()
    {
        Element group = default;
        Element header = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                group = GroupBox(AccessText("_Options"), Box().Width(50).Height(20).Focusable()),
                Expander(Signal.Create(false), header = Elements.Text("Details"), () => Box().Height(10))
            )
        );
        _ = app.PumpAndSettle();

        string? button = app.AccessibilityOf(new Element(app.Tree, app.Tree.Nodes.GetRef(header.Node).Parent)).Name;

        Assert.Equal(("Options", "Details"), (app.AccessibilityOf(group).Name, button));
    }

    /// <summary>
    /// The access key of a group box's header gives the focus to the first node of the content in the order of Tab, skipping a disabled one;
    /// with no such node, or with the group box hidden, the key does nothing (design §13.1, "Keys").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a group box "_Options" whose content is a disabled focusable box and two focusable
    ///   boxes; a group box "_Empty" whose content takes no focus; a group box "_Gone" with a focusable box, hidden.
    ///
    /// Steps:
    /// - Alt+O; read the focus. Focus the first box; Alt+E; Alt+G; read the focus and what each press returned.
    ///
    /// Expected:
    /// - The second box of "Options" focused; the first box still focused, Alt+E and Alt+G not taken.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupBoxHeader_AccessKey_FocusesTheFirstNodeOfTheContent()
    {
        Element start = default;
        Element second = default;
        Element hidden = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                GroupBox(
                    AccessText("_Options"),
                    Column(
                        Box().Width(50).Height(20).Focusable().Disabled(),
                        second = Box().Width(50).Height(20).Focusable(),
                        Box().Width(50).Height(20).Focusable()
                    )
                ),
                GroupBox(AccessText("_Empty"), Box().Width(50).Height(20)),
                hidden = GroupBox(AccessText("_Gone"), Box().Width(50).Height(20).Focusable())
            )
        );
        app.Tree.SetStyle(hidden.Node, app.Tree.Nodes.GetRef(hidden.Node).Layout.Style with { Hidden = true });
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.O, KeyModifiers.Alt);
        bool moved = app.Tree.MainWindow.Focus.Focused == second.Node;
        _ = app.Focus(start);
        bool empty = app.Keyboard.Press(Key.E, KeyModifiers.Alt);
        bool gone = app.Keyboard.Press(Key.G, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.True(moved);
        Assert.Equal((false, false, true), (empty, gone, app.Tree.MainWindow.Focus.Focused == start.Node));
    }
}
