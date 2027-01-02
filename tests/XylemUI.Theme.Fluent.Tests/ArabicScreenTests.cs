using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The pictures of a screen in Arabic as it is before the layout runs right to left (design §3.5, "途中の段"). The rows P03b1 to P03b8
// and the first PR of P03b9 add the mirroring behind a direction that no locale sets, so not one pixel of these goldens changes until
// the second PR of P03b9, which draws them again.
public sealed class ArabicScreenTests
{
    private const string Marhaba = "\u0645\u0631\u062D\u0628\u0627";
    private const string Salam = "\u0633\u0644\u0627\u0645";

    /// <summary>
    /// A screen in Arabic keeps what follows the locale today (the texts' sides, the vertical bars and their room, the annotated bar,
    /// an avatar's initials) and what does not (the order in rows, grids, and tables, the menu, the submenu's side).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 820 x 560, light, drawn by WARP, whose only locale is "ar", in the Hebrew and the Arabic test fonts.
    /// - At the left: texts at their start, center, and end, a paragraph of digits alone, a text field, a check box, a slider, a row
    ///   that grows, a column with an item at its end, one with absolute children, a grid of three tracks, and a table of three columns.
    /// - At the right: a scroll view with bars that always show on both axes, one with bars that hide, an annotated bar, an avatar, a
    ///   button with a menu, and a cascader whose value is three levels deep.
    ///
    /// Steps:
    /// - Settle; compare the frame. Open the menu and, with the keys, its submenu; compare the frame. Close them, open the cascader,
    ///   and compare the frame.
    ///
    /// Expected:
    /// - The frames match arabic-screen.png, arabic-screen-menu.png, and arabic-screen-cascader.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screen_InArabic_MatchesTheGoldensOfToday()
    {
        var menu = Signal.Create(false);
        Element cascader = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                cascader = Places();
                return Row(
                        Column(Texts(), Fields(), Flexes(), Tracks(), People()).Width(390).Gap(8),
                        Column(Bars(), Row(Avatars(), MenuButton(menu)).Gap(12), cascader).Width(390).Gap(8).AlignItems(AlignItems.Start)
                    )
                    .Padding(10)
                    .Gap(16);
            },
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.Ar],
                Width = 820,
                Height = 560,
                CaretBlink = false,
                Renderer = () => new WarpRenderer(),
                Fonts = () => new BidiTestFonts(),
            }
        );
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync("arabic-screen.png");

        menu.Set(true);
        _ = app.PumpAndSettle();
        app.Keyboard.Press(Key.End);
        app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync("arabic-screen-menu.png");

        menu.Set(false);
        _ = app.PumpAndSettle();
        app.Pointer.Click(cascader);
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync("arabic-screen-cascader.png");
    }

    // The leaves' sides, and a paragraph with no letter that has a direction.
    private static Element Texts() =>
        Column(
                Framed(Elements.Text($"{Marhaba} XylemUI {Salam}.")),
                Framed(Elements.Text(Salam).TextAlignment(TextAlignment.Center)),
                Framed(Elements.Text(Salam).TextAlignment(TextAlignment.End)),
                Framed(Elements.Text("Latin, (12)")),
                Framed(Elements.Text("12 + 34 (56)"))
            )
            .Gap(2);

    private static Element Framed(Element text) => text.Width(240).Border(1, Color.FromRgb(0xC0C0C0));

    private static Element Fields() =>
        Row(
                Fluent.TextField(Signal.Create($"{Marhaba} {Salam}")).Width(150),
                Fluent.Checkbox(Elements.Text(Salam), Signal.Create(true)),
                Fluent.Slider(Signal.Create(25.0)).Width(110)
            )
            .Gap(8);

    // A row that grows, a column that puts an item at its end, and children placed by their edges.
    private static Element Flexes() =>
        Row(
                Row(Part(0xD13438, 20), Part(0x107C10, 10).FlexGrow(1), Part(0x0078D4, 30)).Width(100).Gap(4).AlignItems(AlignItems.Start),
                Column(Part(0xD13438, 20), Part(0x107C10, 20).AlignSelf(AlignItems.End)).Width(60).AlignItems(AlignItems.Start),
                Column(Part(0xD13438, 20).Absolute(left: 4, top: 4), Part(0x0078D4, 20).Absolute(right: 2, bottom: 2)).Width(70).Height(40)
            )
            .Gap(12);

    private static Element Part(uint color, float width) => Box().Width(width).Height(16).Background(Color.FromRgb(color));

    private static Element Tracks() =>
        Grid(
                [Track.Px(60), Track.Fr(1), Track.Auto],
                [Track.Auto, Track.Auto],
                Elements.Text("1"),
                Elements.Text("2"),
                Elements.Text("3"),
                Elements.Text(Marhaba),
                Elements.Text(Salam).GridColumn(2, 2)
            )
            .Width(300)
            .Gap(4)
            .Border(1, Color.FromRgb(0xC0C0C0));

    private static Element People()
    {
        string[] names = ["1", Salam, "abc"];
        return Fluent
            .Table(
                Signal.Create<IReadOnlyList<string>>([Marhaba, "b", "c"]),
                s => s,
                Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
                    .. Enumerable
                        .Range(0, 3)
                        .Select(i => new TableColumn<string, int>(
                            i,
                            () => Elements.Text(names[i]),
                            item => Elements.Text(() => i == 0 ? item.Get() : $"{i}"),
                            Signal.Create(ColumnWidth.Fixed(100))
                        )),
                ]),
                new SelectionModel<string>(SelectionMode.Single)
            )
            .Width(330)
            .Height(150);
    }

    private static Element Bars()
    {
        var state = new ScrollState();
        return Row(
                Scrolled(ScrollBarVisibility.Always),
                Scrolled(ScrollBarVisibility.AutoHide),
                Row(
                        ScrollView(Box().Height(800), state).Width(60).Height(150).Border(1, Color.FromRgb(0xC0C0C0)),
                        Primitive.AnnotatedScrollBar(
                            state,
                            SemanticsOrientation.Vertical,
                            Fluent.AnnotatedScrollBarOptions() with
                            {
                                Labels = Signal.Create<IReadOnlyList<ScrollLabel>>([new(0, "A"), new(400, Salam)]),
                            }
                        )
                    )
                    .Height(150)
            )
            .Gap(8);
    }

    private static Element Scrolled(ScrollBarVisibility visibility) =>
        ScrollView(Box(Elements.Text(Marhaba)).Width(200).Height(400), new ScrollState())
            .Overflow(Overflow.Scroll, Overflow.Scroll)
            .Width(100)
            .Height(150)
            .Border(1, Color.FromRgb(0xC0C0C0))
            .ScrollBars(Fluent.ScrollBarOptions(visibility));

    private static Element Avatars() =>
        Row(
                Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson", IdForColor = "a" }),
                Fluent.Avatar(new AvatarOptions { Name = $"{Marhaba} {Salam}", IdForColor = "b" })
            )
            .Gap(4);

    private static Element MenuButton(Signal<bool> open) =>
        Fluent
            .Button(Elements.Text(Salam), () => { })
            .Menu(open, () =>
                Fluent.MenuList(
                    Fluent.MenuCheckboxItem(Signal.Create(true), Elements.Text(Marhaba)),
                    Fluent.MenuSeparator(),
                    Fluent.MenuItem(Elements.Text("Reset"), () => { }),
                    Fluent.SubmenuItem(Elements.Text(Salam), () => Fluent.MenuList(Fluent.MenuItem(Elements.Text("1"), () => { })))
                )
            );

    private static Element Places()
    {
        var nodes = new Dictionary<string, string[]> { [Marhaba] = ["b", "c"], ["b"] = [Salam, "d"] };
        return Fluent.Cascader(
            Signal.Create<IReadOnlyList<string>>([Marhaba, "a"]),
            s => s,
            s => Signal.Create<IReadOnlyList<string>>(nodes.TryGetValue(s, out string[]? found) ? found : []),
            nodes.ContainsKey,
            Signal.Create<IReadOnlyList<string>>([Marhaba, "b", Salam]),
            s => s,
            look => Elements.Text(() => look.Item.Get())
        );
    }
}
