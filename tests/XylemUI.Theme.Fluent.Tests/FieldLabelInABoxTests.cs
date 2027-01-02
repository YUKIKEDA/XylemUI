using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The label of a Field whose control is a part inside a box of the app's own (design §13.1, "Field が関係を付けるノード").
public sealed class FieldLabelInABoxTests
{
    public static TheoryData<string> Parts =>
        [
            .. FluentFieldFocusTests.Parts.Select(static row => row.Data),
            "Primitive.TextField",
            "Primitive.TextField multiline",
            "Primitive.PasswordField",
            "Primitive.NumberBox",
            "Primitive.MaskedTextBox",
            "Primitive.CalendarDatePicker",
            "Primitive.CodeField",
            "DatePicker",
            "TimePicker",
            "DateTimeField",
            "ShortcutInput",
            "Select",
            "Slider",
            "Checkbox",
            "Switch",
            "RadioGroup",
            "Rating",
            "ColorArea",
            "ColorSlider",
            "RecurrenceField",
        ];

    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Field_AroundAPartInABox_NamesTheNodeThatTakesTheFocus(string name)
    {
        string direct = await Named(name, static part => part);
        string boxed = await Named(name, static part => Column(part));
        Assert.Equal("label", direct + (boxed == direct ? string.Empty : " / in a box: " + boxed));
    }

    private static async Task<string> Named(string name, Func<Element, Element> box)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Primitive.Button(Elements.Text("Before"), static () => { }), Field(Elements.Text("Fruit"), () => box(Make(name)))),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        string found = string.Empty;
        for (NodeHandle at = focused; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            AccessibilityNodeInfo info;
            try
            {
                info = app.AccessibilityOf(new Element(app.Tree, at));
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            if (info.Name?.Contains("Fruit", StringComparison.Ordinal) == true)
            {
                return at == focused ? "label" : "label on " + info.Role + " around " + found;
            }

            found += info.Role + " '" + info.Name + "', ";
        }

        return "none: " + found;
    }

    private static Element Field(Element label, Func<Element> control) => Primitive.Field(label, control);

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
            "DatePicker" => Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2026, 12, 26))),
            "TimePicker" => Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(9, 0))),
            "DateTimeField" => Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2026, 12, 26, 9, 0, 0))),
            "ShortcutInput" => Primitive.ShortcutInput(Signal.Create<IReadOnlyList<Keystroke>>([])),
            "Select" => Primitive.Select(Signal.Create("apple"), ["apple", "banana"], static item => Elements.Text(item)),
            "Slider" => Primitive.Slider(Signal.Create(0.5)),
            "Checkbox" => Primitive.Checkbox(Elements.Text("Check"), Signal.Create(false)),
            "Switch" => Primitive.Switch("On", Signal.Create(false)),
            "RadioGroup" => Primitive.RadioGroup(Signal.Create<string?>("a"), static () => Primitive.Radio("a", Elements.Text("A"))),
            "Rating" => Primitive.Rating(Signal.Create<double?>(1), static _ => Elements.Text("star")),
            "ColorArea" => Primitive.ColorArea(Signal.Create(new HsvColor(0, 1, 1, 1))),
            "ColorSlider" => Primitive.ColorSlider(Signal.Create(new HsvColor(0, 1, 1, 1)), HsvChannel.Hue),
            "RecurrenceField" => Fluent.RecurrenceField(Signal.Create<RecurrenceRule?>(null), Signal.Create(new DateOnly(2026, 12, 26))),
            _ => FluentFieldFocusTests.Make(name),
        };
}
