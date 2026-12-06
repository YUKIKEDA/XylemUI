using XylemUI;
using XylemUI.Primitives;

// The app writes keys with the primitives' strings under the ja tables, so that the strings and the locales the initializer adds stay
// in the binary. It declares ja in the variant ja, and every locale of the translations in the variant all. The variant hours also
// writes a time with a dictionary of its own whose message has a skeleton of j (l10n-hours).
#if HOURS
[assembly: Messages("PrimitiveTranslationsSize.HoursStrings", Template = "en", Directory = "l10n-hours")]
#endif
#if JA
[assembly: MessageLocales("ja")]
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

UiThread.Initialize();
string text = string.Empty;
ScopeHandle root = Scope.Create(() => _ = Localization.Provide(Signal.Create(CldrLocales.Ja), () =>
    {
        PrimitiveStrings strings = PrimitiveStrings.Use().Get();
        text =
            new Keystroke(Key.Left, KeyModifiers.Control | KeyModifiers.Shift).ToDisplayString(strings)
            + " "
            + new Keystroke(Key.NumPad1).ToDisplayString(strings);
#if HOURS
        return Localization.Use24HourFormat.Provide(Signal.Create(false), () =>
        {
            text += " " + PrimitiveTranslationsSize.HoursStrings.Use().Get().Time(new(13, 5));
            return default;
        });
#else
        return default;
#endif
    }));
Scope.Dispose(root);
Console.WriteLine(text);
