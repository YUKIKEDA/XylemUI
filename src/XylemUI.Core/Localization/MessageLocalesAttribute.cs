namespace XylemUI;

/// <summary>
/// Declares locales of an app besides those of the ARB files of its own message dictionaries (design §4.11, "アプリが宣言したロケー
/// ル"): the app's generated module initializer adds the locales of the dictionaries of the assemblies it references that these
/// locales take, as it does for the locales of its files. An app with no dictionary of its own declares its locales here, such as
/// the ones whose texts of the primitives it shows.
/// </summary>
/// <remarks>
/// Only an app's attribute is read; a library's does nothing. Give the same locales to <c>WindowOptions.SupportedLocales</c>. A tag
/// that is not well-formed is the error XYLEM029.
/// </remarks>
/// <param name="locales">The locales' tags, such as <c>ja</c> and <c>zh-TW</c>.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class MessageLocalesAttribute(params string[] locales) : Attribute
{
    /// <summary>
    /// Gets the locales' tags.
    /// </summary>
    public IReadOnlyList<string> Locales { get; } = locales;
}
