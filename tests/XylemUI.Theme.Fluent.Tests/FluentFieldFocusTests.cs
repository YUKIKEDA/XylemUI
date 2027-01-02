using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// Focus() on the box a text field's part gives the app, which is a frame around the field that takes the focus (design §7.1,
// "`Element.Focus()` と `IsFocused()`", Issue #1950): the field takes it, as Avalonia's AutoCompleteBox passes its focus to its TextBox
// (AutoCompleteBox.cs lines 753 to 762 at 12.2.2).
public sealed class FluentFieldFocusTests
{
    private static readonly IReadOnlySignal<IReadOnlyList<string>> Fruits = Signal.Create<IReadOnlyList<string>>(["apple", "banana"]);

    /// <summary>
    /// The parts whose box is a frame around their field, by name.
    /// </summary>
    public static TheoryData<string> Parts =>
        [
            "TextField",
            "PasswordField",
            "SearchField",
            "NumberBox",
            "MaskedTextBox",
            "AutoComplete",
            "EditableComboBox",
            "MentionField",
            "TokenField",
            "OtpField",
            "CalendarDatePicker",
            "DateRangePicker",
            "TreeSelect",
            "ColorHexField",
            "EditableLabel",
        ];

    /// <summary>
    /// Focus() on a part's box gives its field the focus and returns true.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a button and the part, the part holding a value where it has one (the token field a chip).
    ///
    /// Steps:
    /// - Read whether the box can take the focus itself; call Focus() on the box; settle.
    ///
    /// Expected:
    /// - The box cannot; Focus() returns true, and the focused node is inside the box and is not a button, except in the
    ///   editable label, whose button is what shows (not the token field's chip either).
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Focus_OnThePartsBox_GivesItsFieldTheFocus(string name)
    {
        Element part = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Primitive.Button(Elements.Text("Before"), static () => { }), part = Make(name)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        bool itself = app.Tree.MainWindow.Focus.CanFocus(part.Node);

        bool took = part.Focus();
        _ = app.PumpAndSettle();

        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        SemanticsRole? role = Focused(app)?.Role;
        Assert.False(itself);
        Assert.True(took);
        Assert.True(IsInside(app, focused, part.Node), $"{role}");
        Assert.NotEqual(part.Node, focused);
        Assert.Equal(name == "EditableLabel", role == SemanticsRole.Button);
        Assert.NotEqual(SemanticsRole.ListItem, role);
    }

    /// <summary>
    /// A field that cannot take the focus keeps Focus() on its box from moving the focus: a disabled field, a field in a hidden
    /// subtree, a field outside the top modal scope, and a box no longer in the tree; a field inside that scope takes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a button, focused, a disabled text field, a text field in a hidden column, a column holding a
    ///   text field, and a text field shown under a switch.
    ///
    /// Steps:
    /// - Call Focus() on the disabled field's box and on the hidden field's box; push a modal scope on the column and call Focus()
    ///   on the last field's box, then on the column's field's box; pop the scope; turn the switch off and on and call Focus() on
    ///   the box made first, then on the one made again.
    ///
    /// Expected:
    /// - false, false, false, each leaving the button focused; then true, with the column's field focused; then false and true,
    ///   with the field made again focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_OnABoxWhoseFieldCannotTakeIt_ReturnsFalseAndKeepsTheFocus()
    {
        Element button = default;
        Element disabled = default;
        Element hidden = default;
        Element column = default;
        Element inside = default;
        var shown = new List<Element>();
        Signal<bool> on = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    button = Primitive.Button(Elements.Text("Before"), static () => { }),
                    disabled = Fluent.TextField(Signal.Create(string.Empty)).Disabled(),
                    Column(hidden = Fluent.TextField(Signal.Create(string.Empty))).Visibility(Visibility.Hidden),
                    column = Column(inside = Fluent.TextField(Signal.Create(string.Empty))),
                    Show(on, () =>
                    {
                        Element made = Fluent.TextField(Signal.Create(string.Empty));
                        shown.Add(made);
                        return made;
                    })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Assert.True(button.Focus());
        _ = app.PumpAndSettle();

        bool[] refused = [disabled.Focus(), hidden.Focus()];
        _ = app.PumpAndSettle();
        NodeHandle afterRefused = app.Tree.MainWindow.Focus.Focused;
        app.Tree.MainWindow.Focus.PushScope(column.Node, modal: true);
        bool outside = shown[0].Focus();
        _ = app.PumpAndSettle();
        NodeHandle afterOutside = app.Tree.MainWindow.Focus.Focused;
        bool inScope = inside.Focus();
        _ = app.PumpAndSettle();
        bool inScopeFocused = IsInside(app, app.Tree.MainWindow.Focus.Focused, inside.Node);
        app.Tree.MainWindow.Focus.PopScope(column.Node);
        _ = app.PumpAndSettle();

        on.Set(false);
        _ = app.PumpAndSettle();
        on.Set(true);
        _ = app.PumpAndSettle();
        bool gone = shown[0].Focus();
        bool again = shown[^1].Focus();
        _ = app.PumpAndSettle();

        Assert.Equal([false, false], refused);
        Assert.Equal(button.Node, afterRefused);
        Assert.False(outside);
        Assert.Equal(button.Node, afterOutside);
        Assert.True(inScope);
        Assert.True(inScopeFocused);
        Assert.Equal(2, shown.Count);
        Assert.False(gone);
        Assert.True(again);
        Assert.True(IsInside(app, app.Tree.MainWindow.Focus.Focused, shown[^1].Node));
    }

    /// <summary>
    /// Focus() on an editable label's box gives the focus to what shows: the button, and, while it edits, the field, which keeps it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a button, focused, and an editable label of "Name" whose editing the test holds.
    ///
    /// Steps:
    /// - Call Focus() on the label's box; read the focused node's role; start the editing, which focuses the field; call Focus() on
    ///   the box; read the role.
    ///
    /// Expected:
    /// - true and Button; then true and a text field's role (Edit): the hidden button does not take it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_OnAnEditableLabel_FollowsWhatShows()
    {
        Element button = default;
        Element label = default;
        Signal<bool> editing = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    button = Primitive.Button(Elements.Text("Before"), static () => { }),
                    label = Fluent.EditableLabel(Signal.Create("Name"), new EditableLabelOptions { IsEditing = editing })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Assert.True(button.Focus());
        _ = app.PumpAndSettle();

        bool shown = label.Focus();
        _ = app.PumpAndSettle();
        SemanticsRole? before = Focused(app)?.Role;
        editing.Set(true);
        _ = app.PumpAndSettle();
        bool whileEditing = label.Focus();
        _ = app.PumpAndSettle();
        SemanticsRole? after = Focused(app)?.Role;

        Assert.True(shown);
        Assert.Equal(SemanticsRole.Button, before);
        Assert.True(whileEditing);
        Assert.Equal(SemanticsRole.Edit, after);
    }

    internal static Element Make(string name) =>
        name switch
        {
            "TextField" => Fluent.TextField(Signal.Create("text")),
            "PasswordField" => Fluent.PasswordField(Signal.Create("secret")),
            "SearchField" => Fluent.SearchField(Signal.Create("text")),
            "NumberBox" => Fluent.NumberBox(Signal.Create<double?>(1)),
            "MaskedTextBox" => Fluent.MaskedTextBox("000-0000", Signal.Create(string.Empty)),
            "AutoComplete" => Fluent.AutoComplete(Signal.Create(string.Empty), Fruits, Item, static s => s),
            "EditableComboBox" => Fluent.AutoComplete(
                Signal.Create(string.Empty),
                Fruits,
                Item,
                static s => s,
                new AutoCompleteOptions<string> { DropDownButton = true }
            ),
            "MentionField" => Fluent.MentionField(Signal.Create(string.Empty), Fruits, Item, static s => s),
            "TokenField" => Fluent.TokenField(
                Signal.Create<IReadOnlyList<string>>(["apple"]),
                Fruits,
                Item,
                static s => s,
                new TokenFieldOptions<string> { NameOf = static s => s }
            ),
            "OtpField" => Primitive.OtpField(Signal.Create(string.Empty), 4, new OtpFieldOptions { Slot = static s => Fluent.OtpSlot(s) }),
            "CalendarDatePicker" => Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2026, 12, 26))),
            "DateRangePicker" => Fluent.CalendarDatePicker(Signal.Create<DateRange?>(null)),
            "TreeSelect" => Fluent.TreeSelect(
                Signal.Create<IReadOnlyList<string>>(["apple", "banana"]),
                static s => s,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => false,
                Signal.Create("apple"),
                static s => s,
                static look => Item(look.Item),
                new TreeSelectOptions<string, string> { Search = true }
            ),
            "ColorHexField" => Fluent.ColorHexField(Signal.Create(new HsvColor(0, 1, 1, 1))),
            "EditableLabel" => Fluent.EditableLabel(Signal.Create("Name")),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No such part."),
        };

    private static Element Item(IReadOnlySignal<string> item) => Elements.Text(() => item.Get());

    private static AccessibilityNodeInfo? Focused(HeadlessApp app) =>
        app.Tree.MainWindow.Focus.Focused.IsNone ? null : app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));

    private static bool IsInside(HeadlessApp app, NodeHandle node, NodeHandle box)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == box)
            {
                return true;
            }
        }

        return false;
    }
}
