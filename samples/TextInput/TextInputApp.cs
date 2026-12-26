using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace TextInput;

/// <summary>
/// The app of the real-machine check of row B9's third implementation PR (design §13.1, "文字の入力の組"): a number box from 0 to 100
/// in a form field, a number box in the percent format, and a password field, with a line of text that says the values, so that what
/// a screen reader reads can be compared; then the token field of the fifth (PR #1499), with the chips Apple and Banana, and the
/// one-time code field of the fourth (PR #1507), whose description is the count of the characters left (question 76). Last, the two
/// selects of row B2b that search a tree, whose text for a search with no match is read as it appears (Issue #1742), and two
/// auto-complete fields of fruits, whose "No results found" is read as it appears and whose loading row is not (Issue #1776): Fruit
/// never loads, and Food always does; and an auto-complete field that selects no first candidate (Issue #1975), Search, whose
/// candidates are read only once an arrow key selects one. Last of all, a search field and a range of dates with no label, each
/// named and described only by the app's accessibility information on the box the part returns (Issue #1952). The fields are plain
/// boxes: the parts have no look of their own.
/// </summary>
public static class TextInputApp
{
    private static readonly Color Edge = Color.FromRgb(0x8A8A8A);

    private static readonly string[] FruitNames = ["Apple", "Banana", "Cherry"];

    private static readonly Place[] Places = [new("Japan", [new("Tokyo", []), new("Osaka", [])]), new("France", [new("Paris", [])])];

    /// <summary>
    /// Makes the root: the line of the values, then the ten fields, each with its label, and the search field and the range of dates.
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
        var home = Signal.Create("Tokyo");
        var trip = Signal.Create<IReadOnlyList<string>>(["France", "Paris"]);
        var fruit = Signal.Create(string.Empty);
        var food = Signal.Create(string.Empty);
        var search = Signal.Create(string.Empty);
        var fruitSearch = Signal.Create(string.Empty);
        var dates = Signal.Create<DateRange?>(null);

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
                Field(Text("Code"), () => OtpField(code, 6, new OtpFieldOptions { Slot = Slot })),
                Field(Text("Home"), () =>
                    Framed(
                        TreeSelect(
                            Signal.Create<IReadOnlyList<Place>>(Places),
                            static place => place.Name,
                            static place => Signal.Create<IReadOnlyList<Place>>(place.Parts),
                            static place => place.Parts.Length > 0,
                            home,
                            static place => place.Name,
                            PlaceRow,
                            new TreeSelectOptions<Place, string> { Search = true, Panel = List }
                        )
                    )
                ),
                Field(Text("Trip"), () =>
                    Framed(
                        Cascader(
                            Signal.Create<IReadOnlyList<Place>>(Places),
                            static place => place.Name,
                            static place => Signal.Create<IReadOnlyList<Place>>(place.Parts),
                            static place => place.Parts.Length > 0,
                            trip,
                            static place => place.Name,
                            PlaceRow,
                            new CascaderOptions<Place> { Search = true, Panel = List }
                        )
                    )
                ),
                Field(Text("Fruit"), () => Framed(FruitField(fruit, null))),
                Field(Text("Food"), () => Framed(FruitField(food, Signal.Create(true)))),
                Field(Text("Search"), () => Framed(FruitField(search, null, selectsFirst: false))),
                Framed(SearchField(fruitSearch))
                    .Accessible(new AccessibilityInfo { Name = "Fruit search", Description = "Type the start of a fruit" }),
                CalendarDatePicker(dates, new CalendarDatePickerOptions { Field = Framed })
                    .Accessible(new AccessibilityInfo { Name = "Trip dates", Description = "The first and the last day" })
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // An auto-complete field of the fruits filtered by their start, which loads while the signal says so, and selects its first
    // candidate as it opens unless told not to.
    private static Element FruitField(Signal<string> text, IReadOnlySignal<bool>? loading, bool selectsFirst = true) =>
        AutoComplete(
            text,
            Signal.Create<IReadOnlyList<string>>(FruitNames),
            static fruit => Text(fruit.Get).Padding(4),
            static fruit => fruit,
            new AutoCompleteOptions<string>
            {
                Filter = static (typed, fruit) => fruit.StartsWith(typed, StringComparison.OrdinalIgnoreCase),
                Loading = loading,
                Panel = List,
                SelectsFirst = selectsFirst,
            }
        );

    // A field 240 wide with a thin border, so that it can be seen.
    private static Element Framed(Element field) => field.Width(240).Padding(4).Border(1, Edge);

    private static Element PlaceRow(TreeRowLook<Place> look) => Text(() => look.Item.Get().Name).Padding(4);

    // An open list, on white with the fields' border.
    private static Element List(Element content) => Box(content).Background(Color.FromRgb(0xFFFFFF)).Border(1, Edge);

    // A slot of the code: a box 28 by 28 with its character, its border thicker while it is the active one.
    private static Element Slot(OtpSlot slot) =>
        Box(Text(slot.Char?.ToString() ?? string.Empty)).Width(28).Height(28).Padding(4).Border(slot.IsActive ? 2 : 1, Edge);

    private sealed record Place(string Name, Place[] Parts);
}
