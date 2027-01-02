using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The accessibility information the app gives the box a text field's part returns, a frame with no role around the field (design
// §4.4.1, "枠に付けた情報", Issue #1952): the field takes it, as WinUI's AutoSuggestBox gives its name to its TextBox
// (AutoSuggestBox_Partial.cpp lines 277 to 283).
public sealed class FluentFieldAccessibilityTests
{
    private const string Name = "Fruit finder";
    private const string Description = "Finds a fruit by its start";

    private static readonly AccessibilityInfo Info = new() { Name = Name, Description = Description };

    /// <summary>
    /// The parts whose box is a frame around their field, by name, as <see cref="FluentFieldFocusTests.Parts"/> gives them.
    /// </summary>
    public static TheoryData<string> Parts => FluentFieldFocusTests.Parts;

    /// <summary>
    /// The same parts but the editable label: a form field relates the label's text field, which is hidden while its button shows,
    /// so the button has no label, help, or error of the form field to order the app's name and description with.
    /// </summary>
    public static TheoryData<string> PartsInAField =>
        [.. FluentFieldFocusTests.Parts.Select(static row => row.Data).Where(static part => part != "EditableLabel")];

    /// <summary>
    /// The name and the description the app gives a part's box reach the field the box holds, and the box stays out of the
    /// accessibility tree; a date range's go to the group of its two fields, whose start keeps its own name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a button and the part, the part holding a value where it has one, with the name "Fruit finder" and
    ///   the description "Finds a fruit by its start" given to its box with <c>Accessible</c>.
    ///
    /// Steps:
    /// - Call Focus() on the box; settle; read the node of the accessibility tree that is named: the focused node's, or for the date
    ///   range its group's.
    ///
    /// Expected:
    /// - That node has the name and the description, and it is not a node of the box; the box is not in the accessibility tree,
    ///   except for the date range, whose box is its group. The start field of the range keeps its name "Start Date".
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Accessible_OnThePartsBox_NamesAndDescribesItsField(string name)
    {
        Element part = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Primitive.Button(Elements.Text("Before"), static () => { }), part = FluentFieldFocusTests.Make(name).Accessible(Info)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Assert.True(part.Focus());
        _ = app.PumpAndSettle();

        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        NodeHandle named = name == "DateRangePicker" ? Group(app, focused) : focused;
        AccessibilityNodeInfo info = app.AccessibilityOf(new Element(app.Tree, named));

        Assert.Equal((NameOf(name), Description), (info.Name, info.Description));
        if (name == "DateRangePicker")
        {
            Assert.Equal(SemanticsRole.Group, info.Role);
            Assert.Equal("Start Date", app.AccessibilityOf(new Element(app.Tree, focused)).Name);
        }
        else
        {
            Assert.NotEqual(part.Node, named);
            Assert.False(InAccessibilityTree(app, part), "The box is a node of the accessibility tree.");
        }
    }

    /// <summary>
    /// In a Fluent field with a label, a help text, and an error, the name the app gives a part's box comes before the label, and the
    /// description is the error, the app's description, and the help, as on a text field with no frame (design §4.4.1, "Folding on
    /// Windows").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of two Fluent fields with the label "Fruit", the help "Help text", and the error "This is wrong.": one
    ///   holds the part, the other a primitive text field, which is its field itself; each control is given the name and the
    ///   description with <c>Accessible</c>.
    ///
    /// Steps:
    /// - Call Focus() on each control; read the named node as above.
    ///
    /// Expected:
    /// - Both read "Fruit finder" and "This is wrong. Finds a fruit by its start Help text".
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(PartsInAField))]
    public async Task Accessible_OnThePartsBoxInAField_ComesBeforeTheLabel_AsOnAFieldWithNoFrame(string name)
    {
        Element part = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.Field(Elements.Text("Fruit"), () => part = FluentFieldFocusTests.Make(name).Accessible(Info), WithHelpAndError()),
                    Fluent.Field(
                        Elements.Text("Fruit"),
                        () => plain = Primitive.TextField(Signal.Create("text")).Accessible(Info),
                        WithHelpAndError()
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (string? Name, string? Description) framed = Read(app, part, name);
        (string? Name, string? Description) bare = Read(app, plain, "TextField");

        Assert.Equal((Name, "This is wrong. " + Description + " Help text"), bare);
        Assert.Equal((NameOf(name), bare.Description), framed);
    }

    /// <summary>
    /// The field follows what the app gives the box and where the box sends the focus: a change of the information, an editable
    /// label's button and field, a box made again, the field's own information, a box in a box, and a box the app gives a role.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of: a search field whose box takes its information from a signal; an editable label named "Label" on
    ///   its box; a text field shown under a switch and named "Shown" on its box; a text field named "Outer" and described "Outer
    ///   description" on its box; a text field named "Near" on its box, inside a box named "Far" and described "Far description"
    ///   that the test makes pass its focus to the inner box; a text field the app gives the role Group and the name "Box".
    /// - Once the app is up, the app names the field inside "Outer" "Inner".
    ///
    /// Steps:
    /// - Read the search field's name; set the signal to the name "Changed"; read it again.
    /// - Read the editable label's button; start the editing; read its field and its button.
    /// - Turn the switch off and on; read the field made again.
    /// - Read the field named "Inner"; read the field inside the two boxes; read the box with the role and its field.
    ///
    /// Expected:
    /// - "Search" first, then "Changed".
    /// - The button is "Label"; while editing, the field is "Label" and the hidden button is not in the tree.
    /// - The field made again is "Shown".
    /// - The field's own "Inner" comes before its box's "Outer", and the box's description still reaches it. The field inside the
    ///   two boxes reads "Near", the nearer box's name, and "Far description", which the nearer box leaves to the far one. The box
    ///   with the role is its own node named "Box", and its field is not named "Box".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessible_OnABox_FollowsItsChangesAndItsTarget()
    {
        Signal<AccessibilityInfo> searchInfo = Signal.Create(new AccessibilityInfo { Name = "Search" });
        Signal<bool> editing = Signal.Create(false);
        Signal<bool> on = Signal.Create(true);
        Element search = default;
        Element label = default;
        Element outer = default;
        Element box = default;
        Element near = default;
        Element far = default;
        var shown = new List<Element>();
        Element Root()
        {
            search = Fluent.SearchField(Signal.Create(string.Empty)).Accessible(searchInfo);
            var labelOptions = new EditableLabelOptions { IsEditing = editing };
            label = Fluent.EditableLabel(Signal.Create("Name"), labelOptions).Accessible(new AccessibilityInfo { Name = "Label" });
            Element switched = Show(on, () =>
            {
                Element made = Fluent.TextField(Signal.Create(string.Empty)).Accessible(new AccessibilityInfo { Name = "Shown" });
                shown.Add(made);
                return made;
            });
            outer = Fluent
                .TextField(Signal.Create(string.Empty))
                .Accessible(new AccessibilityInfo { Name = "Outer", Description = "Outer description" });
            near = Fluent.TextField(Signal.Create(string.Empty)).Accessible(new AccessibilityInfo { Name = "Near" });
            far = Box(near).Accessible(new AccessibilityInfo { Name = "Far", Description = "Far description" });
            box = Fluent.TextField(Signal.Create(string.Empty)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Box" });
            return Column(search, label, switched, outer, far, box);
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(Root, Options(Light));
        app.Tree.SetFocusTarget(far.Node, near.Node);
        _ = app.PumpAndSettle();
        Element inner = new(app.Tree, Target(app, outer));
        _ = inner.Accessible(new AccessibilityInfo { Name = "Inner" });
        _ = app.PumpAndSettle();

        string? searchFirst = NameOfTarget(app, search);
        searchInfo.Set(new AccessibilityInfo { Name = "Changed" });
        _ = app.PumpAndSettle();
        string? searchChanged = NameOfTarget(app, search);

        NodeHandle button = Target(app, label);
        string? buttonName = app.AccessibilityOf(new Element(app.Tree, button)).Name;
        editing.Set(true);
        _ = app.PumpAndSettle();
        string? fieldName = NameOfTarget(app, label);
        bool buttonShown = InAccessibilityTree(app, new Element(app.Tree, button));

        on.Set(false);
        _ = app.PumpAndSettle();
        on.Set(true);
        _ = app.PumpAndSettle();
        string? again = NameOfTarget(app, shown[^1]);

        AccessibilityNodeInfo innerInfo = app.AccessibilityOf(inner);
        AccessibilityNodeInfo nearInfo = app.AccessibilityOf(new Element(app.Tree, Target(app, far)));
        AccessibilityNodeInfo boxInfo = app.AccessibilityOf(box);
        string? boxFieldName = NameOfTarget(app, box);

        Assert.Equal(("Search", "Changed"), (searchFirst, searchChanged));
        Assert.Equal(("Label", "Label", false), (buttonName, fieldName, buttonShown));
        Assert.Equal(2, shown.Count);
        Assert.Equal("Shown", again);
        Assert.NotEqual(outer.Node, inner.Node);
        Assert.Equal(("Inner", "Outer description"), (innerInfo.Name, innerInfo.Description));
        Assert.Equal(("Near", "Far description"), (nearInfo.Name, nearInfo.Description));
        Assert.Equal((SemanticsRole.Group, "Box"), (boxInfo.Role, boxInfo.Name));
        Assert.NotEqual("Box", boxFieldName);
    }

    // The name the named node reads: the app's, and after it what a combo box the user types in has chosen (design §4.4.1, "選択の
    // 箱の値"), which the tree select holds.
    private static string NameOf(string part) => part == "TreeSelect" ? Name + " apple" : Name;

    private static FieldOptions WithHelpAndError() =>
        new()
        {
            Help = Elements.Text("Help text"),
            Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "This is wrong.")),
        };

    // The name and the description of the node a part's box names: the node its focus goes to, or a date range's group.
    private static (string? Name, string? Description) Read(HeadlessApp app, Element part, string name)
    {
        NodeHandle target = Target(app, part);
        NodeHandle named = name == "DateRangePicker" ? Group(app, target) : target;
        AccessibilityNodeInfo info = app.AccessibilityOf(new Element(app.Tree, named));
        return (info.Name, info.Description);
    }

    // The node a box gives the focus to, read by giving it the focus.
    private static NodeHandle Target(HeadlessApp app, Element box)
    {
        Assert.True(box.Focus());
        _ = app.PumpAndSettle();
        return app.Tree.MainWindow.Focus.Focused;
    }

    private static string? NameOfTarget(HeadlessApp app, Element box) => app.AccessibilityOf(new Element(app.Tree, Target(app, box))).Name;

    // The nearest node above a node that is a group of the accessibility tree.
    private static NodeHandle Group(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = app.Tree.Nodes.GetRef(node).Parent; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (InAccessibilityTree(app, new Element(app.Tree, at)) && app.AccessibilityOf(new Element(app.Tree, at)).Role == SemanticsRole.Group)
            {
                return at;
            }
        }

        throw new InvalidOperationException("No group is above the node.");
    }

    private static bool InAccessibilityTree(HeadlessApp app, Element element)
    {
        try
        {
            _ = app.AccessibilityOf(element);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
