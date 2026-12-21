using Microsoft.CodeAnalysis;

namespace XylemUI.Generators;

/// <summary>
/// The diagnostics of the message generator (design §4.11, "診断"). The numbers follow the design's table; XYLEM023 and XYLEM024
/// are the plural categories' warnings.
/// </summary>
internal static class MessageDiagnostics
{
    private const string Category = "XylemUI";

    /// <summary>
    /// The error of an ARB file that cannot be read: its JSON, a message that is not a string, the shape of an <c>@key</c> entry,
    /// or an <c>@@x-xylem-untranslated</c> that is not an array of strings.
    /// </summary>
    public static readonly DiagnosticDescriptor Unreadable = new(
        "XYLEM012",
        "The ARB file cannot be read",
        "The ARB file '{0}' cannot be read: {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of an ARB file whose locale is missing, malformed, or given two ways that differ.
    /// </summary>
    public static readonly DiagnosticDescriptor BadLocale = new(
        "XYLEM013",
        "The ARB file has no locale or a wrong one",
        "The ARB file '{0}' {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a dictionary with two ARB files of one locale.
    /// </summary>
    public static readonly DiagnosticDescriptor TwoFiles = new(
        "XYLEM014",
        "Two ARB files of one locale",
        "The dictionary '{0}' has two ARB files of the locale '{1}': '{2}' and '{3}'{4}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of an ARB file of a region or a script with no file of its language alone.
    /// </summary>
    public static readonly DiagnosticDescriptor NoLanguageFile = new(
        "XYLEM015",
        "The ARB file of a region or a script has no file of its language",
        "The ARB file '{0}' is of the locale '{1}', and the dictionary has no ARB file of the language '{2}' alone, whose class it derives from",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a wrong <c>[assembly: Messages]</c>.
    /// </summary>
    public static readonly DiagnosticDescriptor BadDeclaration = new(
        "XYLEM016",
        "The dictionary's attribute is wrong",
        "[assembly: Messages(\"{0}\")] {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a key that makes no member name, or of two keys that make one.
    /// </summary>
    public static readonly DiagnosticDescriptor BadKey = new(
        "XYLEM017",
        "The message's key makes no member",
        "The message '{0}' {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a message's text that breaks the syntax.
    /// </summary>
    public static readonly DiagnosticDescriptor BadSyntax = new(
        "XYLEM018",
        "The message's text breaks the syntax",
        "The message '{0}' of the locale '{1}' breaks the syntax {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of an argument type the generator does not read.
    /// </summary>
    public static readonly DiagnosticDescriptor UnknownWord = new(
        "XYLEM019",
        "The message has an argument type the generator does not read",
        "The message '{0}' of the locale '{1}', at character {2}: {3}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a placeholder's type that is not in the design's table or cannot be used where it is.
    /// </summary>
    public static readonly DiagnosticDescriptor BadType = new(
        "XYLEM020",
        "The placeholder's type cannot be used",
        "The placeholder '{0}' of the message '{1}' {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a translation whose placeholders differ from the template's.
    /// </summary>
    public static readonly DiagnosticDescriptor Mismatch = new(
        "XYLEM021",
        "The translation's placeholders differ from the template's",
        "The message '{0}' of the locale '{1}' {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a placeholder's format that the generator cannot write.
    /// </summary>
    public static readonly DiagnosticDescriptor BadFormat = new(
        "XYLEM022",
        "The placeholder's format cannot be written",
        "The placeholder '{0}' of the message '{1}' {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of a plural's or a selectordinal's category that the locale's rules never select (English few).
    /// </summary>
    public static readonly DiagnosticDescriptor ExtraCategory = new(
        "XYLEM023",
        "The plural category is not one the locale's rules select",
        "The message '{0}' of the locale '{1}' gives the {2} of '{3}' the category '{4}', which the locale's rules never select (they select {5})",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of a plural's or a selectordinal's category that the locale's rules select and the message leaves out (Polish few).
    /// </summary>
    public static readonly DiagnosticDescriptor MissingCategory = new(
        "XYLEM024",
        "The plural category the locale's rules select is missing",
        "The message '{0}' of the locale '{1}' gives the {2} of '{3}' no category '{4}', which the locale's rules select; its values fall to other",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of a translation's message that the template does not have.
    /// </summary>
    public static readonly DiagnosticDescriptor NotInTemplate = new(
        "XYLEM025",
        "The translation has a message the template does not have",
        "The ARB file of the locale '{0}' {1} '{2}', which the template does not have",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of a message a locale does not translate.
    /// </summary>
    public static readonly DiagnosticDescriptor Untranslated = new(
        "XYLEM026",
        "The locale does not translate the message",
        "The locale '{0}' does not translate the message '{1}', which falls back to the template's text; list it in @@x-xylem-untranslated if it is meant to",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of an ARB's locale that no table of CLDR fits.
    /// </summary>
    public static readonly DiagnosticDescriptor NotCldr = new(
        "XYLEM027",
        "The ARB file's locale is not one of CLDR's",
        "No table of CldrLocales has the language of the locale '{0}'; its numbers are written with the root locale's tables",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a wrong <c>[assembly: MessageTranslations]</c>.
    /// </summary>
    public static readonly DiagnosticDescriptor BadTranslations = new(
        "XYLEM028",
        "The attribute of the translations is wrong",
        "[assembly: MessageTranslations(typeof({0}))] {1}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of a locale of an app's <c>[assembly: MessageLocales]</c> that is not a well-formed tag.
    /// </summary>
    public static readonly DiagnosticDescriptor BadDeclaredLocale = new(
        "XYLEM029",
        "The declared locale is not a well-formed tag",
        "[assembly: MessageLocales] has the locale '{0}', which is not a well-formed language tag",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of two assemblies an app references that give a dictionary the same locale.
    /// </summary>
    public static readonly DiagnosticDescriptor TwoBundles = new(
        "XYLEM030",
        "Two assemblies give a dictionary one locale",
        "The assemblies '{0}' and '{1}' give the dictionary '{2}' the locale '{3}'{4}; the app could not tell which to take",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The error of an element placeholder that a locale's text does not write exactly once at its top level: inside a
    /// <c>plural</c>, a <c>select</c>, or a <c>selectordinal</c>, not at all, or twice or more (design §4.11, "要素の差し込み").
    /// </summary>
    public static readonly DiagnosticDescriptor ElementPlace = new(
        "XYLEM031",
        "The element placeholder is not written once at the message's top level",
        "The message '{0}' of the locale '{1}' {2}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <summary>
    /// The warning of a translation's file that lists keys in <c>@@x-xylem-untranslated</c> where the translations are declared with
    /// <c>MissingKeysAreUntranslated</c>, which finds the keys from the files and does not read the list (design §4.11, "未翻訳の一覧を
    /// 求める").
    /// </summary>
    public static readonly DiagnosticDescriptor ListNotRead = new(
        "XYLEM032",
        "The translation lists untranslated keys that are found from the files",
        "The ARB file of the locale '{0}' lists keys in @@x-xylem-untranslated, which is not read: the translations are declared with MissingKeysAreUntranslated, so the untranslated keys are those the files do not have; remove the list",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );
}
