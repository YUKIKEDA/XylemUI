using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a box that shows the option chosen gives assistive technology (Issue #1660, design §4.4.1, "The value of a select"): its
// content is its name while nothing else names it, and its value when the app or a label does. In a headless window of "en".
public sealed class SelectValueTests
{
    private static readonly string[] Fruits = ["apple", "banana", "cherry"];
    private static readonly string?[] Drinks = ["tea", "coffee"];

    /// <summary>
    /// A select with no name is named by the option chosen and has no value, so that it is read once; one the app names, or a label,
    /// has the option as its value, and a new option is the new value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Selects of three fruits at "apple": with no name, named "Fruit" by the app, labelled by the text "Label", and in a field
    ///   labelled "Field".
    ///
    /// Steps:
    /// - Read each name and value; choose "banana" in all of them; read again.
    ///
    /// Expected:
    /// - "apple" and no value; "Fruit", "Label", and "Field", with the value "apple". Then "banana" in the place of "apple".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Select_NamedByTheAppOrALabel_HasTheOptionAsItsValue()
    {
        var value = Signal.Create("apple");
        var boxes = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element Make(int at) => boxes[at] = Select(value, Fruits, item => Elements.Text(item));
            Element label = Elements.Text("Label");
            return Column(
                Make(0),
                Make(1).Accessible(new AccessibilityInfo { Name = "Fruit" }),
                label,
                Make(2).LabelledBy(label),
                Field(Elements.Text("Field"), () => Make(3))
            );
        });
        _ = app.PumpAndSettle();
        (string?, string?)[] first = Read(app, boxes);

        value.Set("banana");
        _ = app.PumpAndSettle();

        Assert.Equal([("apple", null), ("Fruit", "apple"), ("Label", "apple"), ("Field", "apple")], first);
        Assert.Equal([("banana", null), ("Fruit", "banana"), ("Label", "banana"), ("Field", "banana")], Read(app, boxes));
    }

    /// <summary>
    /// A select with nothing chosen gives its placeholder in the option's place: its value when the app names it, its name when
    /// nothing does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Selects of two drinks with nothing chosen: with the placeholder "Choose" and no name; with it, named "Drink"; and with no
    ///   placeholder, named "Drink".
    ///
    /// Steps:
    /// - Read each name and value; choose "tea"; read again.
    ///
    /// Expected:
    /// - "Choose" and no value; "Drink" and "Choose"; "Drink" and no value. Then "tea" and no value; "Drink" and "tea", twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Select_NothingChosen_GivesThePlaceholder()
    {
        var value = Signal.Create<string?>(null);
        var boxes = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var options = new SelectOptions<string?> { Placeholder = "Choose" };
            Element Make(int at, SelectOptions<string?>? given) =>
                boxes[at] = Select(value, Drinks, item => Elements.Text(item ?? string.Empty), given);
            var name = new AccessibilityInfo { Name = "Drink" };
            return Column(Make(0, options), Make(1, options).Accessible(name), Make(2, null).Accessible(name));
        });
        _ = app.PumpAndSettle();
        (string?, string?)[] first = Read(app, boxes);

        value.Set("tea");
        _ = app.PumpAndSettle();

        Assert.Equal([("Choose", null), ("Drink", "Choose"), ("Drink", null)], first);
        Assert.Equal([("tea", null), ("Drink", "tea"), ("Drink", "tea")], Read(app, boxes));
    }

    /// <summary>
    /// Any combo box gives its content as its value the same way, a cascader's joined path among them, and a value the app gives
    /// stands.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A cascader at a, a1, named "Place"; a box with the role ComboBox around the text "content", named "Own"; the same with the
    ///   value "given".
    ///
    /// Steps:
    /// - Read each name and value.
    ///
    /// Expected:
    /// - "Place" and "a / a1"; "Own" and "content"; "Own" and "given".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnyComboBox_GivesItsContent_UnlessTheAppGivesAValue()
    {
        var boxes = new Element[3];
        var leaves = Signal.Create<IReadOnlyList<string>>([]);
        var children = Signal.Create<IReadOnlyList<string>>(["a1"]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var own = new AccessibilityInfo { Role = SemanticsRole.ComboBox, Name = "Own" };
            return Column(
                boxes[0] = Cascader(
                        Signal.Create<IReadOnlyList<string>>(["a"]),
                        item => item,
                        item => item == "a" ? children : leaves,
                        item => item == "a",
                        Signal.Create<IReadOnlyList<string>>(["a", "a1"]),
                        item => item,
                        look => Elements.Text(() => look.Item.Get())
                    )
                    .Accessible(new AccessibilityInfo { Name = "Place" }),
                boxes[1] = Box(Elements.Text("content")).Accessible(own),
                boxes[2] = Box(Elements.Text("content")).Accessible(own with { Value = "given" })
            );
        });
        _ = app.PumpAndSettle();

        Assert.Equal([("Place", "a / a1"), ("Own", "content"), ("Own", "given")], Read(app, boxes));
    }

    /// <summary>
    /// The box of a select from a tree gives the node chosen the same way: its name while nothing names it, and its value when the
    /// app does; a select of many gives the text of the nodes checked, whatever its tags draw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Selects from the tree a (a1, a2), without a search: two of one at "a1", with no name and named "Place"; one of many with a1
    ///   and a2 checked, whose tags are boxes with no text, named "Places".
    ///
    /// Steps:
    /// - Read each name and value; choose "a2" and leave a1 alone checked; read again.
    ///
    /// Expected:
    /// - "a1" and no value; "Place" and "a1"; "Places" and "a1 a2". Then "a2" and no value; "Place" and "a2"; "Places" and "a1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TreeSelect_GivesTheNodeChosen()
    {
        var boxes = new Element[3];
        var roots = Signal.Create<IReadOnlyList<string>>(["a"]);
        var children = Signal.Create<IReadOnlyList<string>>(["a1", "a2"]);
        var value = Signal.Create("a1");
        var set = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1", "a2" });
        var options = new TreeSelectOptions<string, string> { Search = false };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element One() => TreeSelect(roots, k => k, _ => children, k => k == "a", value, k => k, Row, options);
            boxes[0] = One();
            boxes[1] = One().Accessible(new AccessibilityInfo { Name = "Place" });
            boxes[2] = TreeMultiSelect(roots, k => k, _ => children, k => k == "a", set, k => k, Row, _ => Box().Width(9), options)
                .Accessible(new AccessibilityInfo { Name = "Places" });
            return Column(boxes[0], boxes[1], boxes[2]);
        });
        _ = app.PumpAndSettle();
        (string?, string?)[] first = Read(app, boxes);

        value.Set("a2");
        set.Set(new HashSet<string> { "a1" });
        _ = app.PumpAndSettle();

        Assert.Equal([("a1", null), ("Place", "a1"), ("Places", "a1 a2")], first);
        Assert.Equal([("a2", null), ("Place", "a2"), ("Places", "a1")], Read(app, boxes));

        static Element Row(TreeRowLook<string> look) => Elements.Text(() => look.Item.Get());
    }

    /// <summary>
    /// A select from a tree that takes a search adds what is chosen to its field's name, after the label, and the field's value stays
    /// the text typed; with nothing chosen the name is the label alone (the owner's decision on Issue #1660).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Selects from the tree a (a1, a2, a3) that take the search: one of one at "a1" in a field labelled "Place"; the same with a
    ///   box in the place of the text; one of many with a1, a2, and a3 checked, at most two tags, each a box, in a field labelled
    ///   "Places"; and one of many at nothing with no label.
    ///
    /// Steps:
    /// - Read each combo box's name and value; type "a" in the first and read it; empty it, choose "a2", check nothing in the third
    ///   and a1 in the fourth; read all again.
    ///
    /// Expected:
    /// - "Place a1", "Place a1", "Places a1 a2 +1", and no name, with no text as the values; "Place a1" and "a"; then "Place a2",
    ///   "Place a2", "Places", and "a1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TreeSelect_WithASearch_AddsTheNodesChosenToTheFieldsName()
    {
        var roots = Signal.Create<IReadOnlyList<string>>(["a"]);
        var children = Signal.Create<IReadOnlyList<string>>(["a1", "a2", "a3"]);
        var value = Signal.Create("a1");
        var many = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1", "a2", "a3" });
        var none = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        var search = new TreeSelectOptions<string, string> { Search = true };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element One(TreeSelectOptions<string, string> options) =>
                    TreeSelect(roots, k => k, _ => children, k => k == "a", value, k => k, Row, options);
                Element Many(Signal<IReadOnlySet<string>> set) =>
                    TreeMultiSelect(roots, k => k, _ => children, k => k == "a", set, k => k, Row, _ => Box().Width(9), search with { MaxTags = 2 });
                return Column(
                    Field(Elements.Text("Place"), () => One(search)),
                    Field(Elements.Text("Place"), () => One(search with { Label = _ => Box().Width(9) })),
                    Field(Elements.Text("Places"), () => Many(many)),
                    Many(none)
                );
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.En] }
        );
        _ = app.PumpAndSettle();
        Element[] boxes = [.. app.FindByRole(SemanticsRole.ComboBox)];
        (string, string)[] first = Texts();
        Assert.True(app.Focus(boxes[0]));
        _ = app.Keyboard.Type("a");
        _ = app.PumpAndSettle();
        (string, string) typing = Texts()[0];
        _ = app.Keyboard.Press(Key.Back);
        _ = app.Keyboard.Press(Key.Escape);
        value.Set("a2");
        many.Set(new HashSet<string>());
        none.Set(new HashSet<string> { "a1" });
        _ = app.PumpAndSettle();

        Assert.Equal(
            [("Place a1", string.Empty), ("Place a1", string.Empty), ("Places a1 a2 +1", string.Empty), (string.Empty, string.Empty)],
            first
        );
        Assert.Equal(("Place a1", "a"), typing);
        Assert.Equal([("Place a2", string.Empty), ("Place a2", string.Empty), ("Places", string.Empty), ("a1", string.Empty)], Texts());

        (string, string)[] Texts() => [.. Read(app, boxes).Select(read => (read.Name ?? string.Empty, read.Value ?? string.Empty))];
        static Element Row(TreeRowLook<string> look) => Elements.Text(() => look.Item.Get());
    }

    /// <summary>
    /// A frame that moves the focus between two tree selects that take the search allocates nothing with the accessibility tree made:
    /// the field's name, its label and what is chosen, is built in the tree's buffer and keeps its string while it reads the same
    /// (design §4.4.1, "The buffer of a name"; PR #1700's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one at "a1" in a field labelled "Place", and one of many with a1 and a2 checked in a field labelled "Places", both
    ///   from the tree a (a1, a2) and taking the search; the accessibility tree made.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 200 to warm up: focus the other field and settle.
    /// - Read the names.
    ///
    /// Expected:
    /// - No allocation; each run moved the focus; "Place a1" and "Places a1 a2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TreeSelect_WithASearch_FocusMovesAllocateNothing()
    {
        var roots = Signal.Create<IReadOnlyList<string>>(["a"]);
        var children = Signal.Create<IReadOnlyList<string>>(["a1", "a2"]);
        var value = Signal.Create("a1");
        var set = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1", "a2" });
        var search = new TreeSelectOptions<string, string> { Search = true };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Field(Elements.Text("Place"), () => TreeSelect(roots, k => k, _ => children, k => k == "a", value, k => k, Row, search)),
                Field(Elements.Text("Places"), () =>
                    TreeMultiSelect(roots, k => k, _ => children, k => k == "a", set, k => k, Row, _ => Box().Width(9), search)
                )
            )
        );
        _ = app.PumpAndSettle();
        Element[] boxes = [.. app.FindByRole(SemanticsRole.ComboBox)];
        int moved = 0;

        void Move(int i)
        {
            NodeHandle before = app.Tree.MainWindow.Focus.Focused;
            Assert.True(app.Focus(boxes[i & 1]));
            _ = app.PumpAndSettle();
            moved += app.Tree.MainWindow.Focus.Focused != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        moved = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Move);
        Assert.Equal(runs, moved);
        Assert.Equal(["Place a1", "Places a1 a2"], Read(app, boxes).Select(read => read.Name));

        static Element Row(TreeRowLook<string> look) => Elements.Text(() => look.Item.Get());
    }

    /// <summary>
    /// The accessibility tree writes a named combo box's node again with the same value without an allocation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes the app gives the role ComboBox and a name, the accessibility tree made; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Tab, which moves the focus from one to the other, and settle. Count the moves.
    ///
    /// Expected:
    /// - No allocation; each press moved the focus; the value is still "apple".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusMoves_BetweenNamedComboBoxes_AllocateNothing()
    {
        var boxes = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            // Named by the app's information alone: a part's information under the app's makes one of both at each write.
            Element Make(int at, string name) =>
                boxes[at] = Box(Elements.Text("apple")).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.ComboBox, Name = name });

            return Column(Make(0, "First"), Make(1, "Second"));
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        int moved = 0;

        void Move(int i)
        {
            NodeHandle before = app.Tree.MainWindow.Focus.Focused;
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            moved += app.Tree.MainWindow.Focus.Focused != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        moved = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Move);
        Assert.Equal(runs, moved);
        Assert.Equal("apple", app.AccessibilityOf(boxes[0]).Value);
    }

    private static (string? Name, string? Value)[] Read(HeadlessApp app, Element[] boxes) => Array.ConvertAll(boxes, box =>
        {
            AccessibilityNodeInfo read = app.AccessibilityOf(box);
            return (read.Name, read.Value);
        });
}
