using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace TextInput;

/// <summary>
/// The app of the real-machine check of row B9's third implementation PR (design §13.1, "文字の入力の組"): a number box from 0 to 100
/// in a form field, a number box in the percent format, and a password field, with a line of text that says the values, so that what
/// a screen reader reads can be compared; then the token field of the fifth (PR #1499), with the chips Apple and Banana, and the
/// one-time code field of the fourth (PR #1507), whose description is the count of the characters left (question 76). The fields
/// are plain boxes: the parts have no look of their own.
/// </summary>
public static class TextInputApp
{
    private static readonly Color Edge = Color.FromRgb(0x8A8A8A);

    private static readonly string[] FruitNames = ["Apple", "Banana", "Cherry"];

    /// <summary>
    /// Makes the root: the line of the values, then the five fields, each with its label.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var quantity = Signal.Create<double?>(5);
        var ratio = Signal.Create<double?>(0.5);
        var password = Signal.Create(string.Empty);
        var fruits = Signal.Create<IReadOnlyList<string>>(["Apple", "Banana"]);
        var candidates = Signal.Create<IReadOnlyList<string>>(FruitNames);
        var code = Signal.Create(string.Empty);

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write($"quantity {quantity.Get()?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, ");
                        text.Write($"ratio {ratio.Get()?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, ");
                        text.Write($"password {password.Get().Length} characters, ");
                        text.Write($"code {code.Get()}");
                    }
                ),
                Field(Text("Quantity"), () => Framed(NumberBox(quantity, new NumberBoxOptions { Min = 0, Max = 100 }))),
                Field(Text("Ratio"), () =>
                    Framed(NumberBox(ratio, new NumberBoxOptions { Step = 0.01, Formatter = NumberFormatter.Percent(CldrLocales.En) }))
                ),
                Field(Text("Password"), () => Framed(PasswordField(password))),
                Field(Text("Fruits"), () =>
                    Framed(
                        TokenField(
                            fruits,
                            candidates,
                            static fruit => Text(fruit.Get),
                            static fruit => fruit,
                            new TokenFieldOptions<string> { NameOf = static fruit => fruit }
                        )
                    )
                ),
                Field(Text("Code"), () => OtpField(code, 6, new OtpFieldOptions { Slot = Slot }))
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // A field 240 wide with a thin border, so that it can be seen.
    private static Element Framed(Element field) => field.Width(240).Padding(4).Border(1, Edge);

    // A slot of the code: a box 28 by 28 with its character, its border thicker while it is the active one.
    private static Element Slot(OtpSlot slot) =>
        Box(Text(slot.Char?.ToString() ?? string.Empty)).Width(28).Height(28).Padding(4).Border(slot.IsActive ? 2 : 1, Edge);
}
