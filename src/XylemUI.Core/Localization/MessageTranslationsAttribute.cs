namespace XylemUI;

/// <summary>
/// Declares translations of a message dictionary of another assembly (design §4.11, "アセンブリをまたぐ辞書"): the source generator of
/// <c>XylemUI.Generators</c> reads the ARB files of <see cref="Directory"/>, one for each locale, and writes a class for each that
/// derives from the dictionary's base and overrides what the locale translates. An app adds the locales it declares, as it adds
/// those of the dictionary's own assembly.
/// </summary>
/// <remarks>
/// <para>
/// The files are read as those of the dictionary's own assembly are (<see cref="MessagesAttribute"/>), against the dictionary's
/// template, which is the ARB file of the template's locale in <see cref="TemplateDirectory"/>. Both folders' files are among the
/// project's AdditionalFiles. A file of a region or a script needs the file of its language among the translations, or the template
/// of that language alone.
/// </para>
/// <para>
/// The generator reports what is wrong as the diagnostics of the dictionary's own files, and a wrong attribute as XYLEM028.
/// </para>
/// </remarks>
/// <param name="dictionary">The dictionary's base class, which <see cref="MessagesAttribute"/> of another assembly declares.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class MessageTranslationsAttribute(Type dictionary) : Attribute
{
    /// <summary>
    /// Gets the dictionary's base class.
    /// </summary>
    public Type Dictionary { get; } = dictionary;

    /// <summary>
    /// Gets or sets the folder of the translations' ARB files, relative to the project's folder, such as <c>l10n</c>. It is needed.
    /// </summary>
    public string? Directory { get; set; }

    /// <summary>
    /// Gets or sets the folder of the dictionary's template ARB file, relative to the project's folder, such as
    /// <c>../MyLibrary/l10n</c>. It is needed.
    /// </summary>
    public string? TemplateDirectory { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every message a locale's file does not have is meant to fall back (design §4.11,
    /// "未翻訳の一覧を求める"): the generator then finds the keys <c>UntranslatedFor</c> gives from the files, as Flutter's gen-l10n
    /// finds its untranslated messages, and reports none of them as untranslated. The keys are the template's that the file does not
    /// have and, for a region or a script, that the file of its language does not have either; a locale of the template's language
    /// has none. A file that still lists keys in <c>@@x-xylem-untranslated</c> is warned of (XYLEM032). The default is
    /// <see langword="false"/>: the files list the keys they mean to leave in the template's text.
    /// </summary>
    public bool MissingKeysAreUntranslated { get; set; }
}
