using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The font picker (row B2b, design §13.1, "フォントの選択（FontPicker）") over a headless window whose fonts have the families of the
// test: which families the list has, their names and order, what the box shows, the rows a list of hundreds makes, and its keys. A
// row is a 20 high box with the family's shown name, and the box is 150 wide at (0, 0).
public sealed class FontPickerTests
{
    private static readonly FontFamilyName[] Few =
    [
        new("Verdana", "Verdana", false),
        new("Meiryo", "メイリオ", false),
        new("consolas", "consolas", true),
        new("Arial", "Arial", false),
        new("MS Gothic", "ＭＳ ゴシック", true),
    ];

    /// <summary>
    /// The list has the families the filter keeps, by their names in the window's language in the ordinal order ignoring case; a
    /// choice writes the English name, and the box shows the name of the language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five families out of order, two with Japanese names; a window in Japanese, and one in English that keeps the monospaced
    ///   families. The value Arial, or null; the box focused.
    ///
    /// Steps:
    /// - Open each with Enter and read the rows' names. In the Japanese window press End twice up from the end: End, Up, Enter; read
    ///   the value and the box's name.
    ///
    /// Expected:
    /// - Japanese: Arial, consolas, Verdana, メイリオ, ＭＳ ゴシック. English: consolas, MS Gothic.
    /// - The value Meiryo, the box メイリオ.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_HasTheFamiliesOfTheLanguage_FilteredAndInOrder()
    {
        Signal<string?> value = Signal.Create<string?>("Arial");
        string[] japanese;
        string? shown;
        await using (Picker picker = await Picker.StartAsync(value, Few, "ja"))
        {
            picker.Open();
            japanese = picker.RowNames();
            _ = picker.App.Keyboard.Press(Key.End);
            _ = picker.App.Keyboard.Press(Key.Up);
            _ = picker.App.Keyboard.Press(Key.Enter);
            _ = picker.App.PumpAndSettle();
            shown = picker.BoxName();
        }

        await using Picker english = await Picker.StartAsync(
            Signal.Create<string?>(null),
            Few,
            "en",
            new FontPickerOptions { Filter = family => family.IsMonospace }
        );
        english.Open();

        Assert.Equal(["Arial", "consolas", "Verdana", "メイリオ", "ＭＳ ゴシック"], japanese);
        Assert.Equal(("Meiryo", "メイリオ"), (value.Get(), shown));
        Assert.Equal(["consolas", "MS Gothic"], english.RowNames());
    }

    /// <summary>
    /// The box shows a family the machine does not have, or the filter leaves out, and keeps it as the value; a name in another case
    /// is the family; the placeholder shows for null; and the name follows the window's language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five families in a window in Japanese; the filter leaves the monospaced ones out; a placeholder "font".
    ///
    /// Steps:
    /// - Read the box's name for "No Such Font", "MS Gothic", "meiryo", and null. With "No Such Font", open the list and read the
    ///   focused row and the value after Esc; with "meiryo", open it, read the selected row, and close. Make the language English
    ///   and read the box's name.
    ///
    /// Expected:
    /// - "No Such Font", "ＭＳ ゴシック", "メイリオ", and "font". The first row (Arial) focused, the value kept. The row メイリオ
    ///   selected. Then "Meiryo".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Box_ShowsAValueThatIsNotInTheList_AndFollowsTheLanguage()
    {
        Signal<string?> value = Signal.Create<string?>("No Such Font");
        await using Picker picker = await Picker.StartAsync(
            value,
            Few,
            "ja",
            new FontPickerOptions { Filter = family => !family.IsMonospace, Placeholder = "font" }
        );
        var names = new List<string?> { picker.BoxName() };
        picker.Open();
        string? focused = picker.FocusedName();
        _ = picker.App.Keyboard.Press(Key.Escape);
        _ = picker.App.PumpAndSettle();
        string? kept = value.Get();
        foreach (string? family in new[] { "MS Gothic", null, "meiryo" })
        {
            value.Set(family);
            _ = picker.App.PumpAndSettle();
            names.Add(picker.BoxName());
        }

        picker.Open();
        string[] selected = [.. picker.Rows().Where(row => row.States.HasFlag(SemanticsStates.Selected)).Select(row => row.Name!)];
        _ = picker.App.Keyboard.Press(Key.Escape);
        picker.App.SetSystemLocales(["en"]);
        _ = picker.App.PumpAndSettle();
        names.Add(picker.BoxName());

        Assert.Equal(["No Such Font", "ＭＳ ゴシック", "font", "メイリオ", "Meiryo"], names);
        Assert.Equal(("Arial", "No Such Font"), (focused, kept));
        Assert.Equal(["メイリオ"], selected);
    }

    /// <summary>
    /// A list of 300 families makes the rows around its viewport alone, opens at the value's row, moves with a list's keys to rows
    /// it has not made, is as wide as the box, and tells each row's place among the families.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 300 families "F000" to "F299", rows 20 high, the list at most 200 high; the value F150; the box 150 wide.
    ///
    /// Steps:
    /// - Open the list; read the focused row, its place, the list's count, the number of rows made, and the list's box. Press End,
    ///   PageUp, Home, PageDown, settling after each, and read the focused row. Type "f27". Press Enter and read the value.
    ///
    /// Expected:
    /// - F150 focused and in the viewport, the 151st of 300; fewer than 60 rows made; the list 150 × 200.
    /// - F299, F289, F000, F010; F270; the value F270.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_OfHundreds_MakesTheRowsAroundItsViewport_AndMovesToTheOthers()
    {
        Signal<string?> value = Signal.Create<string?>("F150");
        await using Picker picker = await Picker.StartAsync(value, Many(), "en", new FontPickerOptions { MaxDropDownHeight = 200 });
        picker.Open();
        HeadlessApp app = picker.App;
        Element focusedRow = picker.Focused();
        Element list = app.FindByRole(SemanticsRole.ListBox)[0];
        (string? Name, int Place, int Count) opened = (
            picker.FocusedName(),
            app.AccessibilityOf(focusedRow).PositionInSet,
            app.AccessibilityOf(list).SizeOfSet
        );
        int made = picker.Rows().Length;
        Rect box = app.Tree.GetRect(list.Node);
        float top = app.Tree.GetRect(focusedRow.Node).Y - app.Tree.ScrollOffsetOf(list.Node).Y;
        var seen = new List<string?>();
        foreach (Key key in new[] { Key.End, Key.PageUp, Key.Home, Key.PageDown })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            seen.Add(picker.FocusedName());
        }

        _ = app.Keyboard.Type("f27");
        _ = app.PumpAndSettle();
        seen.Add(picker.FocusedName());
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal(("F150", 151, 300), opened);
        Assert.InRange(made, 10, 59);
        Assert.Equal((150f, 200f), (box.Width, box.Height));
        Assert.InRange(top, 0, 180);
        Assert.Equal(["F299", "F289", "F000", "F010", "F270"], seen);
        Assert.Equal("F270", value.Get());
    }

    /// <summary>
    /// PageUp moves by as many rows as PageDown in a list whose height is no whole number of rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 300 families "F000" to "F299", rows 20 high, the list at most 210 high (ten rows and a half); the value F150.
    ///
    /// Steps:
    /// - Open the list; press PageDown, then PageUp, then PageUp again, settling after each, and read the focused row.
    ///
    /// Expected:
    /// - F160, F150, F140.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pages_OfAListWithARowCut_MoveByTheRowsThatFit()
    {
        await using Picker picker = await Picker.StartAsync(
            Signal.Create<string?>("F150"),
            Many(),
            "en",
            new FontPickerOptions { MaxDropDownHeight = 210 }
        );
        picker.Open();
        var seen = new List<string?>();
        foreach (Key key in new[] { Key.PageDown, Key.PageUp, Key.PageUp })
        {
            _ = picker.App.Keyboard.Press(key);
            _ = picker.App.PumpAndSettle();
            seen.Add(picker.FocusedName());
        }

        Assert.Equal(["F160", "F150", "F140"], seen);
    }

    /// <summary>
    /// With the list open, a frame that changes nothing, and the keys that move among the rows made, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 300 families, the value F150, the list open; warmed up.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down or Up by the iteration's number, settle,
    ///   and pump one more frame.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_KeysInTheList_AllocateNothing()
    {
        await using Picker picker = await Picker.StartAsync(Signal.Create<string?>("F150"), Many(), "en");
        picker.Open();
        void Step(int i)
        {
            _ = picker.App.Keyboard.Press((i & 1) == 0 ? Key.Down : Key.Up);
            _ = picker.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A list with no family takes the keys all the same: none goes on to the nodes behind it, and Esc and Tab close it, as those of
    /// a select do (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A font picker of 300 families whose filter keeps none, focused, in a node that counts the downs of keys that come to it; a
    ///   focusable box after the picker.
    ///
    /// Steps:
    /// - Enter, which opens the list. Down, Up, Home, End, PageDown, PageUp, Enter, Space; settle; read the count, the popups, and the
    ///   value. Esc; read the popups and the focus. Enter, then Tab; read the popups and the focus.
    ///
    /// Expected:
    /// - No down came to the node behind while the list was open; one popup; the value kept. After Esc, no popup and the picker
    ///   focused. After Tab, no popup and the box after it focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_WithNoFamily_KeepsTheKeys()
    {
        Signal<string?> value = Signal.Create<string?>("F150");
        int behind = 0;
        Element box = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        box = FontPicker(
                                value,
                                family => Elements.Text(family.DisplayName).Height(20),
                                new FontPickerOptions { Filter = static _ => false }
                            )
                            .Width(150),
                        after = Box().Width(300).Height(30).Focusable()
                    )
                    .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => behind++),
            new HeadlessOptions { Fonts = static () => new ListedFonts(Many()) }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(box));

        Press(Key.Enter);
        behind = 0;
        foreach (Key key in new[] { Key.Down, Key.Up, Key.Home, Key.End, Key.PageDown, Key.PageUp, Key.Enter, Key.Space })
        {
            Press(key);
        }

        (int Behind, int Popups, string? Value) opened = (behind, app.Popups.Count, value.Peek());
        Press(Key.Escape);
        (int Popups, NodeHandle Focused) escaped = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused);
        Press(Key.Enter);
        Press(Key.Tab);

        Assert.Equal((0, 1, "F150"), opened);
        Assert.Equal((0, box.Node), escaped);
        Assert.Equal((0, after.Node), (app.Popups.Count, app.Tree.MainWindow.Focus.Focused));

        void Press(Key key)
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// When the OS's fonts change, the list has the families again: a closed list when it next opens, and an open one at once, which
    /// stays open with the focus on the same family; the value stays when its family is gone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five families in a window in Japanese, whose fonts the test changes; the value Verdana; the box focused.
    ///
    /// Steps:
    /// - Closed: take Verdana out, add Calibri, and raise the change; open the list and read its rows and the box's name.
    /// - Open: press Down to consolas, the third row; add Bahnschrift and Cambria and take Arial out, and raise the change, which
    ///   moves consolas to the fourth row; read the rows, the open lists, and the focused row.
    ///
    /// Expected:
    /// - After the first change: Arial, Calibri, consolas, メイリオ, ＭＳ ゴシック; the box still Verdana.
    /// - After the second: Bahnschrift, Calibri, Cambria, consolas, メイリオ, ＭＳ ゴシック, one list open, and the focus on consolas, not
    ///   on Cambria, the third row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FontsChanged_ListsTheFamiliesAgain_AlsoWhileOpen()
    {
        Signal<string?> value = Signal.Create<string?>("Verdana");

        // The app disposes the fonts it was given.
        var fonts = new ListedFonts(Few);
        await using Picker picker = await Picker.StartAsync(value, Few, "ja", fonts: fonts);

        fonts.Families = [.. Few.Where(family => family.Name != "Verdana"), new("Calibri", "Calibri", false)];
        fonts.RaiseFontsChanged();
        _ = picker.App.PumpAndSettle();
        picker.Open();
        string[] closed = picker.RowNames();
        string? box = picker.BoxName();

        _ = picker.App.Keyboard.Press(Key.Down);
        _ = picker.App.Keyboard.Press(Key.Down);
        _ = picker.App.PumpAndSettle();
        string? before = picker.FocusedName();
        fonts.Families =
        [
            .. fonts.Families.Where(family => family.Name != "Arial"),
            new("Bahnschrift", "Bahnschrift", false),
            new("Cambria", "Cambria", false),
        ];
        fonts.RaiseFontsChanged();
        _ = picker.App.PumpAndSettle();

        Assert.Equal(["Arial", "Calibri", "consolas", "メイリオ", "ＭＳ ゴシック"], closed);
        Assert.Equal("Verdana", box);
        Assert.Equal("consolas", before);
        Assert.Equal(["Bahnschrift", "Calibri", "Cambria", "consolas", "メイリオ", "ＭＳ ゴシック"], picker.RowNames());
        Assert.Equal((1, "consolas"), (picker.App.Popups.Count, picker.FocusedName()));
    }

    private static FontFamilyName[] Many() =>
        [
            .. Enumerable
                .Range(0, 300)
                .Select(i => "F" + i.ToString("000", CultureInfo.InvariantCulture))
                .Select(name => new FontFamilyName(name, name, false)),
        ];

    // A font picker 150 wide in a window with the families and a language, settled, with the picker focused.
    private sealed class Picker : IAsyncDisposable
    {
        private readonly Element _box;

        private Picker(HeadlessApp app, Element box) => (App, _box) = (app, box);

        public HeadlessApp App { get; }

        public static async Task<Picker> StartAsync(
            Signal<string?> value,
            FontFamilyName[] families,
            string language,
            FontPickerOptions? options = null,
            ListedFonts? fonts = null
        )
        {
            Element box = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(box = FontPicker(value, family => Elements.Text(family.DisplayName).Height(20), options).Width(150)),
                new HeadlessOptions
                {
                    Fonts = () => fonts ?? new ListedFonts(families),
                    SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                    SystemLocales = [language],
                }
            );
            _ = app.PumpAndSettle();
            _ = app.Focus(box);
            _ = app.PumpAndSettle();
            return new Picker(app, box);
        }

        public void Open()
        {
            _ = App.Keyboard.Press(Key.Enter);
            _ = App.PumpAndSettle();
        }

        public Element Focused() => new(App.Tree, App.Tree.MainWindow.Focus.Focused);

        public string? FocusedName() => App.AccessibilityOf(Focused()).Name;

        public string? BoxName() => App.AccessibilityOf(_box).Name;

        public AccessibilityNodeInfo[] Rows() => [.. App.FindByRole(SemanticsRole.ListBoxItem).Select(App.AccessibilityOf)];

        public string[] RowNames() => [.. Rows().Select(row => row.Name!)];

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
