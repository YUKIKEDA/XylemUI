// The translations of the primitives' strings (design §4.11, "部品の文言"): an app that declares a locale gets its translation
// through its own registration, and the locales it does not declare stay out of its NativeAOT binary (row LC3). The files list no untranslated keys: the generator finds them as the keys a file does
// not have (design §4.11, "未翻訳の一覧を求める"), so that two pull requests that add keys do not change the same lines of every file.
[assembly: XylemUI.MessageTranslations(
    typeof(XylemUI.Primitives.PrimitiveStrings),
    Directory = "l10n",
    TemplateDirectory = "../XylemUI.Primitives/l10n",
    MissingKeysAreUntranslated = true
)]
