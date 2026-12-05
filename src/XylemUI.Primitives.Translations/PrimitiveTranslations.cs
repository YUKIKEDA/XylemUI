// The translations of the primitives' strings (design §4.11, "部品の文言"): an app that declares a locale gets its translation
// through its own registration, and the locales it does not declare stay out of its NativeAOT binary (row LC3).
[assembly: XylemUI.MessageTranslations(
    typeof(XylemUI.Primitives.PrimitiveStrings),
    Directory = "l10n",
    TemplateDirectory = "../XylemUI.Primitives/l10n"
)]
