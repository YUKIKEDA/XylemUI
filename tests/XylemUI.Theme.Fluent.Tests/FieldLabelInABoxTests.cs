using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The label of a Field whose control is a part inside a box of the app's own (design §13.1, "Field が関係を付けるノード", Issue
// #2540): each part passes its own node to the field, as Fluent v9's controls take the field's props themselves
// (useFieldControlProps.ts).
public sealed class FieldLabelInABoxTests
{
    private static readonly HsvColor Red = new(0, 1, 1, 1);

    /// <summary>
    /// The parts, with the role of the node that has the label: the node that takes the focus, or the group around it.
    /// </summary>
    public static TheoryData<string, SemanticsRole> Parts
    {
        get
        {
            var parts = new TheoryData<string, SemanticsRole>();
            foreach (ITheoryDataRow row in FluentFieldFocusTests.Parts)
            {
                // An editable label's field is hidden while its button shows (Issue #2058).
                string name = (string)row.GetData()[0]!;
                switch (name)
                {
                    case "EditableLabel":
                        break;
                    case "DateRangePicker":
                        parts.Add(name, SemanticsRole.Group);
                        break;
                    case "TokenField":
                        parts.Add(name, SemanticsRole.ListBox);
                        break;
                    default:
                        parts.Add(name, default);
                        break;
                }
            }

            foreach (string name in Alone)
            {
                parts.Add(name, default);
            }

            foreach (string name in Groups)
            {
                parts.Add(name, SemanticsRole.Group);
            }

            parts.Add("RadioGroup", SemanticsRole.RadioGroup);
            return parts;
        }
    }

    private static string[] Alone =>
        [
            "Primitive.TextField",
            "Primitive.TextField multiline",
            "Primitive.PasswordField",
            "Primitive.NumberBox",
            "Primitive.MaskedTextBox",
            "Primitive.CalendarDatePicker",
            "Primitive.CodeField",
            "ShortcutInput",
            "DatePicker",
            "Select",
            "Fluent.Select",
            "Cascader",
            "TreeSelect with no search",
            "Slider",
            "Fluent.Slider",
            "ColorSlider",
            "ColorArea",
            "Rating",
            "Checkbox",
            "Fluent.Checkbox",
            "Switch",
            "ToggleButton",
        ];

    private static string[] Groups => ["DateTimeField", "TimePicker", "RecurrenceField", "Range slider"];

    /// <summary>
    /// The label of a field is the name of the part in it, also when the app puts the part in a box of its own, which has no role
    /// and is not in the accessibility tree; the label comes before the part's own name, such as a color slider's "Hue" (design
    /// §4.4.1, "Folding on Windows").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a button and a primitive field with the label "Fruit" and the help "Help text", whose control is
    ///   the part alone, or the part in a column.
    ///
    /// Steps:
    /// - Tab twice, to the part; read the node focused, and the nodes around it, until one has the label.
    ///
    /// Expected:
    /// - Both times the node focused has the name "Fruit" and the description "Help text"; for a part of several nodes that take the
    ///   focus, the group of them does, and the node focused does not have the name.
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <param name="group">The role of the group that has the label; none for the node focused.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Field_AroundAPartInABox_NamesThePart(string name, SemanticsRole group)
    {
        string expected = group == default ? "the node focused" : group.ToString();

        Assert.Equal(expected, await Labelled(() => Make(name)));
        Assert.Equal(expected, await Labelled(() => Column(Make(name))));
    }

    /// <summary>
    /// Of two parts in a field's box the first has the label; a part that holds another has it instead of the one inside; and a node
    /// an app's own part passes has it instead of the framework's field the part is made of.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Fields with the label "Fruit" around: a row of a check box and a text field; a column of a radio group whose radio holds a
    ///   text field; a column of a check box whose content holds a text field; and an app's part, a focusable group around a
    ///   primitive text field, which passes the group with <see cref="FieldContext.Attach"/>.
    ///
    /// Steps:
    /// - Read the names of the parts.
    ///
    /// Expected:
    /// - "Fruit" is the name of the check box and not of the field beside it; of the radio group and not of its field; of the check
    ///   box and not of the field in it; of the app's group and not of its field. Nothing throws.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_AroundSeveralParts_NamesTheFirstOrTheOneThatHoldsIt()
    {
        var named = new List<Element>();
        var others = new List<Element>();
        Element Other()
        {
            Element field = Primitive.TextField(Signal.Create("text"));
            others.Add(field);
            return field;
        }

        Element Named(Element part)
        {
            named.Add(part);
            return part;
        }

        Element Around(Func<Element> control) => Primitive.Field(Elements.Text("Fruit"), control);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Around(() => Row(Named(Primitive.Checkbox(Elements.Text("Check"), Signal.Create(false))), Other())),
                    Around(() =>
                        Column(Named(Primitive.RadioGroup(Signal.Create<string?>("a"), () => Primitive.Radio("a", Row(Elements.Text("A"), Other())))))
                    ),
                    Around(() => Column(Named(Primitive.Checkbox(Row(Elements.Text("Check"), Other()), Signal.Create(false))))),
                    Around(() =>
                    {
                        FieldContext around = FieldContext.Current.Use()!;
                        Element part = Column(Other()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
                        around.Attach(part);
                        return Column(Named(part));
                    })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.All(named, part => Assert.Equal("Fruit", app.AccessibilityOf(part).Name));
        Assert.All(others, field => Assert.Empty(app.AccessibilityOf(field).LabelledBy));
    }

    /// <summary>
    /// Whatever part comes after the first in a field's box, the first keeps the label: no part takes it over from one beside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the label "Fruit" around a row of a check box "Check" and the case's part, and another around a row of two of
    ///   the case's part.
    ///
    /// Steps:
    /// - Read the check box's name.
    ///
    /// Expected:
    /// - "Fruit". Nothing throws.
    /// </remarks>
    /// <param name="name">The part beside the check box.</param>
    /// <param name="group">Not read: the role of the group the part makes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Field_AroundACheckboxAndAPart_NamesTheCheckbox(string name, SemanticsRole group)
    {
        _ = group;
        Element first = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Primitive.Field(Elements.Text("Fruit"), () =>
                        Row(first = Primitive.Checkbox(Elements.Text("Check"), Signal.Create(false)), Make(name))
                    ),
                    Primitive.Field(Elements.Text("Two"), () => Row(Make(name), Make(name)))
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal("Fruit", app.AccessibilityOf(first).Name);
    }

    /// <summary>
    /// A range slider in a field is a group with the label. A thumb keeps the name the app gives it; one with no name has the group's:
    /// the name the app gives the slider, or else the label, also when the label changes (design §13.1, "Slider", Issue #2540).
    /// Outside a field the slider makes no group, and a thumb with no name has the slider's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range slider from 0.2 to 0.6 in a field whose label is a signal, "Fruit", with the case's names of the thumbs and of the
    ///   slider; and the same slider with no field.
    ///
    /// Steps:
    /// - Read the slider and its two thumbs; set the label to "Price" and read the thumbs again; read the slider with no field.
    ///
    /// Expected:
    /// - The slider in the field is a group with the slider's name, or else the label; the thumbs have the case's names, in which
    ///   "label" is the label as it is. The slider with no field is not in the accessibility tree; its thumbs have their names, or
    ///   else the slider's, or none.
    /// </remarks>
    /// <param name="start">The start thumb's name.</param>
    /// <param name="end">The end thumb's name.</param>
    /// <param name="slider">The name the app gives the slider.</param>
    /// <param name="startRead">The name read on the start thumb in the field.</param>
    /// <param name="endRead">The name read on the end thumb in the field.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("From", "To", null, "From", "To")]
    [InlineData("From", null, null, "From", "label")]
    [InlineData(null, "To", null, "label", "To")]
    [InlineData(null, null, null, "label", "label")]
    [InlineData(null, "To", "Whole", "Whole", "To")]
    public async Task RangeSlider_InAField_IsAGroupOfItsThumbs(string? start, string? end, string? slider, string startRead, string endRead)
    {
        Signal<string> label = Signal.Create("Fruit");
        Element inside = default;
        Element alone = default;
        Element Range()
        {
            var options = new SliderOptions { StartName = NameOf(start), EndName = NameOf(end) };
            Element made = Primitive.Slider(Signal.Create(new SliderRange(0.2, 0.6)), options);
            return slider is null ? made : made.Accessible(new AccessibilityInfo { Name = slider });
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Primitive.Field(Elements.Text(() => label.Get()), () => inside = Range()), alone = Range()),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo group = app.AccessibilityOf(inside);
        Assert.Equal((SemanticsRole.Group, slider ?? "Fruit"), (group.Role, group.Name));
        Assert.Equal(
            [startRead.Replace("label", "Fruit", StringComparison.Ordinal), endRead.Replace("label", "Fruit", StringComparison.Ordinal)],
            ThumbNames(app, inside)
        );

        label.Set("Price");
        _ = app.PumpAndSettle();
        Assert.Equal(
            [startRead.Replace("label", "Price", StringComparison.Ordinal), endRead.Replace("label", "Price", StringComparison.Ordinal)],
            ThumbNames(app, inside)
        );

        Assert.False(TryRead(app, alone.Node, out _));
        Assert.Equal([start ?? slider, end ?? slider], ThumbNames(app, alone));
    }

    private static Func<string>? NameOf(string? name) => name is null ? null : () => name;

    // The names of a range slider's thumbs, its last two children; the first is the track.
    private static string?[] ThumbNames(HeadlessApp app, Element slider)
    {
        NodeHandle first = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(slider.Node).FirstChild).NextSibling;
        NodeHandle second = app.Tree.Nodes.GetRef(first).NextSibling;
        return [app.AccessibilityOf(new Element(app.Tree, first)).Name, app.AccessibilityOf(new Element(app.Tree, second)).Name];
    }

    private static async Task<string> Labelled(Func<Element> control)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Primitive.Button(Elements.Text("Before"), static () => { }),
                    Primitive.Field(Elements.Text("Fruit"), control, new FieldOptions { Help = Elements.Text("Help text") })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        string found = "none:";
        for (NodeHandle at = focused; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (!TryRead(app, at, out AccessibilityNodeInfo? info))
            {
                continue;
            }

            // A token field's list has the label after its own name (design §13.1, "チップのキーと a11y"), and its description is its own.
            if (info.Name?.Contains("Fruit", StringComparison.Ordinal) == true)
            {
                return info.Role != SemanticsRole.ListBox && info.Description?.Contains("Help text", StringComparison.Ordinal) != true
                        ? "no help on " + info.Role
                    : at == focused ? "the node focused"
                    : info.Role.ToString();
            }

            found += " " + info.Role + " '" + info.Name + "'";
        }

        return found;
    }

    private static bool TryRead(HeadlessApp app, NodeHandle node, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AccessibilityNodeInfo? info)
    {
        try
        {
            info = app.AccessibilityOf(new Element(app.Tree, node));
            return true;
        }
        catch (InvalidOperationException)
        {
            info = null;
            return false;
        }
    }

    private static Element Make(string name) =>
        name switch
        {
            "Primitive.TextField" => Primitive.TextField(Signal.Create("text")),
            "Primitive.TextField multiline" => Primitive.TextField(Signal.Create("text"), new TextFieldOptions { Multiline = true }),
            "Primitive.PasswordField" => Primitive.PasswordField(Signal.Create("secret")),
            "Primitive.NumberBox" => Primitive.NumberBox(Signal.Create<double?>(1)),
            "Primitive.MaskedTextBox" => Primitive.MaskedTextBox("000-0000", Signal.Create(string.Empty)),
            "Primitive.CalendarDatePicker" => Primitive.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2026, 12, 26))),
            "Primitive.CodeField" => Primitive.CodeField(new TextBuffer("text")),
            "ShortcutInput" => Primitive.ShortcutInput(Signal.Create<IReadOnlyList<Keystroke>>([])),
            "DatePicker" => Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2026, 12, 26))),
            "TimePicker" => Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(9, 0))),
            "DateTimeField" => Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2026, 12, 26, 9, 0, 0))),
            "RecurrenceField" => Fluent.RecurrenceField(Signal.Create<RecurrenceRule?>(null), Signal.Create(new DateOnly(2026, 12, 26))),
            "Select" => Primitive.Select(Signal.Create("apple"), ["apple", "banana"], static item => Elements.Text(item)),
            "Fluent.Select" => Fluent.Select(Signal.Create("apple"), ["apple", "banana"], static item => Elements.Text(item)),
            "Cascader" => Fluent.Cascader(
                Signal.Create<IReadOnlyList<string>>(["Kanto"]),
                static s => s,
                static s => Signal.Create<IReadOnlyList<string>>(s == "Kanto" ? ["Tokyo"] : []),
                static s => s == "Kanto",
                Signal.Create<IReadOnlyList<string>>(["Kanto", "Tokyo"]),
                static s => s,
                static look => Elements.Text(() => look.Item.Get())
            ),
            "TreeSelect with no search" => Fluent.TreeSelect(
                Signal.Create<IReadOnlyList<string>>(["apple", "banana"]),
                static s => s,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => false,
                Signal.Create("apple"),
                static s => s,
                static look => Elements.Text(() => look.Item.Get())
            ),
            "Slider" => Primitive.Slider(Signal.Create(0.5)),
            "Fluent.Slider" => Fluent.Slider(Signal.Create(0.5)),
            "Range slider" => Primitive.Slider(
                Signal.Create(new SliderRange(0.2, 0.6)),
                new SliderOptions { StartName = static () => "From", EndName = static () => "To" }
            ),
            "ColorSlider" => Primitive.ColorSlider(Signal.Create(Red), HsvChannel.Hue),
            "ColorArea" => Primitive.ColorArea(Signal.Create(Red)),
            "Rating" => Primitive.Rating(Signal.Create<double?>(1), static _ => Elements.Text("star")),
            "Checkbox" => Primitive.Checkbox(Elements.Text("Check"), Signal.Create(false)),
            "Fluent.Checkbox" => Fluent.Checkbox(Elements.Text("Check"), Signal.Create(false)),
            "Switch" => Primitive.Switch("On", Signal.Create(false)),
            "ToggleButton" => Primitive.ToggleButton("Bold", Signal.Create(false)),
            "RadioGroup" => Primitive.RadioGroup(Signal.Create<string?>("a"), static () => Primitive.Radio("a", Elements.Text("A"))),
            _ => FluentFieldFocusTests.Make(name),
        };
}
