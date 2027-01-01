using XylemUI.Text;
using XylemUI.Theme.Fluent;

namespace XylemUI.E2E;

// The windows of the widget scenarios (row M1b, Issue #1769) for the measurements from outside the process (`external`,
// `input-latency`), as XylemApp.Run opens an app's window, with the Fluent theme as the root wrapper. Each window is 1,860 x 980
// logical pixels, which fits a 1,920 x 1,080 panel at 100 % with the title bar and the taskbar, and starts with the marker of
// M1a's scene: a box of 40 x 40 at the client area's top left in #3366CC, which the space key switches to #CC6633 and back. The
// scene's own key (T or C) switches the marker too, in the same handler as its change, so that `input-latency --key` times the
// key to the first present of the frame that shows the change.
//
//   app --buttons  1,000 Fluent.Buttons of the small size (64 x 24, Fluent v9's smallest button) over their numbers 000 to 999
//                  in Segoe UI,
//                  in rows of 28 with a gap of 2 under the marker, so that every button is on the screen. The theme is the light
//                  one, asked for the window; the T key switches it to the dark one and back (the theme switch of design §11.3).
//   app --texts    10,000 text leaves in 100 rows of 100 under the marker, the tree of resize-text with a text of its own for each
//                  leaf ("日本語の文字" and its number in kanji digits, 〇 to 九) in Yu Gothic UI at 14 px. Every character is an
//                  ideograph or a kana with a break opportunity before it (UAX #14, ID), and one fits the leaf, so every framework
//                  breaks after every character: a run of ASCII digits has none inside, and the frameworks differ on a run wider than
//                  its line (some break it, some let it overflow). Each leaf is 1 % of its row wide (18.6 px), so
//                  that every framework gives it the same width (a share of the row, not its content's minimum), and wraps. The C
//                  key changes every leaf's text at once to another text of the same length and back.
//
// The comparison apps (benchmarks/compare) show the same trees in the same window size.
internal static class WidgetApps
{
    private const float Width = 1_860;
    private const float Height = 980;
    private const int ButtonCount = 1_000;
    private const int ButtonsPerRow = 28;
    private const int TextRows = 100;
    private const int TextColumns = 100;

    private static readonly Color Marker = Color.FromRgb(0x3366CC);
    private static readonly Color Switched = Color.FromRgb(0xCC6633);

    public static int Buttons(string? trace) => Run(ButtonsRoot, "XylemUI E2E buttons", trace);

    public static int Texts(string? trace) => Run(TextsRoot, "XylemUI E2E texts", trace);

    private static int Run(Func<Element> root, string title, string? trace)
    {
        if (trace is not null)
        {
            WidgetTrace.Start(trace);
        }

        WindowRoot.SetWrapper(FluentRoot.Wrap);
        return StaThread.Run(() => XylemApp.Run(root, new WindowOptions(title, Width, Height)));
    }

    private static Element ButtonsRoot() => ButtonsTree(Signal.Create(false), Signal.Create(false));

    // The tree of `app --buttons`, with the signals of the marker and of the dark theme given, so that a scene with no window can
    // switch them as the keys do (TextsMarkerCost.RunButtons).
    internal static Element ButtonsTree(Signal<bool> marked, Signal<bool> isDark)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, accent: null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, accent: null);
        FluentTheme.RequestForWindow(Computed.Create(() => isDark.Get() ? dark : light));

        int rowCount = (ButtonCount + ButtonsPerRow - 1) / ButtonsPerRow;
        var rows = new Element[rowCount + 1];
        rows[0] = MarkerBox(marked);
        for (int r = 0; r < rowCount; r++)
        {
            int count = Math.Min(ButtonsPerRow, ButtonCount - (r * ButtonsPerRow));
            var cells = new Element[count];
            for (int c = 0; c < count; c++)
            {
                int index = (r * ButtonsPerRow) + c;
                cells[c] = Fluent.Button(
                    Elements.Text(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)),
                    static () => { },
                    size: ButtonSize.Small
                );
            }

            rows[r + 1] = Elements.Row(cells).Gap(2);
        }

        // Segoe UI in every app: the OS's UI font, which XylemUI takes when no family is asked for, is Yu Gothic UI on a Japanese
        // Windows.
        return Keys(Elements.Column(rows).Gap(2).FontFamily("Segoe UI"), marked, Key.T, () => isDark.Set(!isDark.Get()));
    }

    private static Element TextsRoot() => TextsTree(language: true, Signal.Create(false), Signal.Create(false));

    // The tree of `app --texts`, with the signals of the marker and of the texts given, so that a scene with no window can switch
    // them as the keys do (TextsMarkerCost); without `language`, the leaves take no language of their own.
    internal static Element TextsTree(bool language, Signal<bool> marked, Signal<bool> other) => TextsTree(language, marked, other, other);

    // The same tree whose first leaf reads `first` and the others `other` (#2053's measurement: a frame that changes one text).
    internal static Element TextsTree(bool language, Signal<bool> marked, Signal<bool> other, Signal<bool> firstLeaf)
    {
        TextLanguage japanese = TextLanguage.FromTag("ja");
        var rows = new Element[TextRows + 1];
        rows[0] = MarkerBox(marked);
        for (int r = 0; r < TextRows; r++)
        {
            var cells = new Element[TextColumns];
            for (int c = 0; c < TextColumns; c++)
            {
                int index = (r * TextColumns) + c;
                string first = "日本語の文字" + KanjiDigits(index);
                string second = "日本語の言葉" + KanjiDigits(index);
                Signal<bool> reads = index == 0 ? firstLeaf : other;
                Element leaf = Elements.Text(() => reads.Get() ? second : first).WidthFraction(0.01f);
                cells[c] = language ? leaf.Language(japanese) : leaf;
            }

            rows[r + 1] = Elements.Row(cells);
        }

        // The language is a text node's own (UiTree.SetTextLanguage throws for any other node), so each leaf takes it; the family and
        // the size are inherited from the column.
        Element column = Elements.Column(rows).FontFamily("Yu Gothic UI").FontSize(14);
        return Keys(column, marked, Key.C, () => other.Set(!other.Get()));
    }

    // The number in five kanji digits, 〇〇〇〇〇 to 九九九九九.
    private static string KanjiDigits(int number)
    {
        const string digits = "〇一二三四五六七八九";
        Span<char> text = stackalloc char[5];
        for (int i = 4; i >= 0; i--)
        {
            text[i] = digits[number % 10];
            number /= 10;
        }

        return new string(text);
    }

    // The marker of M1a's scene, at the client area's top left.
    private static Element MarkerBox(Signal<bool> marked) =>
        Elements.Box().Width(40).Height(40).Background(Computed.Create<Paint>(() => marked.Get() ? Switched : Marker));

    // The space key switches the marker, and the scene's key runs its change; the keys are read in the capture phase, so that a
    // focused button does not hide them.
    private static Element Keys(Element root, Signal<bool> marked, Key key, Action change) =>
        root.On(KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) =>
        {
            if (e.IsRepeat)
            {
                return;
            }

            WidgetTrace.Current?.KeyTaken();

            if (e.Key == Key.Space)
            {
                marked.Set(!marked.Get());
            }
            else if (e.Key == key)
            {
                change();
                marked.Set(!marked.Get());
            }
        });
}
