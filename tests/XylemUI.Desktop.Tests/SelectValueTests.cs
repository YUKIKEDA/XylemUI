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
            NodeHandle before = app.Tree.Focus.Focused;
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            moved += app.Tree.Focus.Focused != before ? 1 : 0;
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
