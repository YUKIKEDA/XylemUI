namespace XylemUI;

/// <summary>
/// Declares a message dictionary of the assembly (design §4.11, "メッセージの辞書"): the source generator of <c>XylemUI.Generators</c>
/// reads the ARB files of <see cref="Directory"/>, one for each locale, and writes the dictionary's class. The class is abstract, its
/// members return the texts of the <see cref="Template"/> locale, a class for each other locale overrides what that locale translates,
/// and <c>Use()</c> returns the object of the resolved locale's tables through a signal.
/// </summary>
/// <remarks>
/// <para>
/// An ARB file is part of the dictionary when it is one of the project's AdditionalFiles (<c>&lt;AdditionalFiles
/// Include="l10n\*.arb" /&gt;</c>) and sits in the folder <see cref="Directory"/> names. Its locale is its <c>@@locale</c>, or else
/// the end of its name after an underscore (<c>app_zh_TW.arb</c>).
/// </para>
/// <para>
/// An assembly may declare several dictionaries; their names differ. The generator reports what is wrong as the diagnostics XYLEM012
/// to XYLEM030.
/// </para>
/// <para>
/// An app adds every locale of its own dictionaries in a generated module initializer. A library names its locales with
/// <see cref="MessageBundleAttribute"/>, and an app that references it adds those that the locales it declares take: the locales of
/// its own ARB files and of <see cref="MessageLocalesAttribute"/> (design §4.11, "アセンブリをまたぐ辞書"). Another assembly
/// translates the dictionary with <see cref="MessageTranslationsAttribute"/>.
/// </para>
/// </remarks>
/// <param name="name">The name of the generated class, such as <c>AppStrings</c>; with a namespace before its last dot
/// (<c>MyApp.Strings.AppStrings</c>), the class is in that namespace, and without one, in the project's root namespace.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class MessagesAttribute(string name) : Attribute
{
    /// <summary>
    /// Gets the name of the generated class, with its namespace when one is written.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets or sets the language tag of the template locale, such as <c>en</c>: its ARB gives the members, their parameters, and the
    /// texts a locale that does not translate a message falls back to. The dictionary needs it and an ARB of that locale.
    /// </summary>
    public string? Template { get; set; }

    /// <summary>
    /// Gets or sets the folder of the dictionary's ARB files, relative to the project's folder (the folder of the <c>.csproj</c>),
    /// such as <c>l10n</c>. The dictionary needs it.
    /// </summary>
    public string? Directory { get; set; }
}
