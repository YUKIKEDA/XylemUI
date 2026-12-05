// The primitives' dictionary of strings, in English (design §4.11, "部品の文言"): the names of the keys a menu or a tooltip shows
// (design §7, "キーの表示"). Each part's row adds its own strings. The parts read the object of the window's locale with
// PrimitiveStrings.Use(), as an app reads its own dictionary.
[assembly: XylemUI.Messages("XylemUI.Primitives.PrimitiveStrings", Template = "en", Directory = "l10n")]
