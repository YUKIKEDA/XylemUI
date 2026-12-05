using XylemUI;
using XylemUI.Fixtures;

// The app declares en and ja with its own files, and, in the variant all, every locale of the fixtures. It reads the title of both
// dictionaries under the ja tables, so that the dictionaries and the locales the initializer adds stay in the binary.
[assembly: Messages("MessagesRegistration.AppStrings", Template = "en", Directory = "l10n")]

#if ALL
[assembly: MessageLocales("fr", "de", "zh", "zh-TW", "en-GB")]
#endif

UiThread.Initialize();
string text = string.Empty;
ScopeHandle root = Scope.Create(() => _ = Localization.Provide(Signal.Create(CldrLocales.Ja), () =>
    {
        text = MessagesRegistration.AppStrings.Use().Get().Title + " " + LibraryStrings.Use().Get().Title;
        return default;
    }));
Scope.Dispose(root);
Console.WriteLine(text);
#if UNTRANSLATED
Console.WriteLine(string.Join(",", LibraryStrings.UntranslatedFor(Locale.Parse("ja"))));
#endif
