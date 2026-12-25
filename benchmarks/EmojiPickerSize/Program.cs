// A window with an emoji picker, or with the parts the picker is made of (EmojiPickerSize.csproj).
using XylemUI;
using XylemUI.Primitives;
using static XylemUI.Elements;

#if JA
[assembly: MessageLocales("ja")]
#elif TEN
[assembly: MessageLocales("ar", "de", "es", "fr", "hi", "ja", "ko", "pt", "ru", "zh")]
#elif ALL
[assembly: MessageLocales(
    "af",
    "am",
    "ar",
    "as",
    "az",
    "be",
    "bg",
    "bn",
    "bo",
    "bs",
    "ca",
    "cs",
    "cy",
    "da",
    "de",
    "el",
    "es",
    "es-419",
    "es-AR",
    "es-BO",
    "es-CL",
    "es-CO",
    "es-CR",
    "es-DO",
    "es-EC",
    "es-GT",
    "es-HN",
    "es-MX",
    "es-NI",
    "es-PA",
    "es-PE",
    "es-PR",
    "es-PY",
    "es-SV",
    "es-US",
    "es-UY",
    "es-VE",
    "et",
    "eu",
    "fa",
    "fi",
    "fil",
    "fr",
    "fr-CA",
    "ga",
    "gl",
    "gsw",
    "gu",
    "he",
    "hi",
    "hr",
    "hu",
    "hy",
    "id",
    "is",
    "it",
    "ja",
    "ka",
    "kk",
    "km",
    "kn",
    "ko",
    "ky",
    "lo",
    "lt",
    "lv",
    "mk",
    "ml",
    "mn",
    "mr",
    "ms",
    "my",
    "nb",
    "ne",
    "nl",
    "no",
    "or",
    "pa",
    "pl",
    "ps",
    "pt",
    "pt-PT",
    "ro",
    "ru",
    "si",
    "sk",
    "sl",
    "sq",
    "sr",
    "sr-Latn",
    "sv",
    "sw",
    "ta",
    "te",
    "th",
    "tl",
    "tr",
    "ug",
    "uk",
    "ur",
    "uz",
    "vi",
    "zh",
    "zh-Hant",
    "zh-TW",
    "zu"
)]
#endif

namespace EmojiPickerSize;

internal static class Program
{
    [STAThread]
    private static int Main() => XylemApp.Run(View, new WindowOptions("EmojiPickerSize", 420, 360));

#if NONE
    private static Element View() =>
        Column(
            Primitive.SearchField(Signal.Create(string.Empty)),
            Primitive.GridView(
                Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 2_000)]),
                static i => i,
                new SelectionModel<int>(SelectionMode.None),
                static look =>
                    Box(Text(() => look.Item.Get().ToString(System.Globalization.CultureInfo.InvariantCulture)))
                        .Flyout(Signal.Create(false), static () => Box()),
                static i => i / 200,
                static group => Text(group.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new TileLayout { MinTileExtent = 40, TileExtent = 40 },
                new ListBoxOptions<int, int> { OnInvoke = static _ => { } }
            )
        );
#else
    private static Element View() => Primitive.EmojiPicker(static _ => { });
#endif
}
