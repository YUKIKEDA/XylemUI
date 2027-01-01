using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XylemUI.Text.Bidi;

namespace XylemUI.Generators;

/// <summary>
/// Writes the C# of a dictionary (design §4.11, "生成する API"): the abstract base, whose members return the template's texts, and a
/// class for each locale that overrides what it translates, each in a file of its own (<c>MyApp.AppStrings.g.cs</c>,
/// <c>MyApp.AppStrings.Ja.g.cs</c>).
/// </summary>
internal static class MessagesWriter
{
    private const string Generated = "[global::System.CodeDom.Compiler.GeneratedCode(\"XylemUI.Generators\", \"1\")]";
    private const string LocaleData = "global::XylemUI.LocaleData";
    private const string Locale = "global::XylemUI.Locale";
    private const string Writer = "global::XylemUI.NodeTextWriter";
    private const string Category = "global::XylemUI.PluralCategory";
    private const string Rules = "global::XylemUI.PluralRules";

    private const string WriteCall = "global::XylemUI.NodeTextWriterExtensions.Write";
    private const string ValuesClass = "global::XylemUI.MessageValues";
    private const string InlineCall = "global::XylemUI.NodeTextWriterExtensions.Inline";

    /// <summary>
    /// The public and protected members the generator writes in every dictionary's base class, or in one that reads the 24-hour setting.
    /// </summary>
    public static readonly string[] PublicMembers = ["Use", "SupportedLocales", "UntranslatedFor", "Tables", "Use24HourFormat", "Override"];

    // The private ones, apart from the fields of the formats (ClassFormats.FieldName).
    private static readonly string[] PrivateMembers =
    [
        "signals",
        "objects",
        "overrides",
        "templateLocale",
        "objectOf",
        "create",
        "overriddenOf",
        "madeObject",
        "overrideOf",
        "bySettingOf",
        "supportedLocales",
    ];

    /// <summary>
    /// Adds the files of a dictionary to the compilation.
    /// </summary>
    /// <param name="output">Where the files go.</param>
    /// <param name="dictionary">The dictionary.</param>
    public static void Write(GeneratorSink output, MessageDictionary dictionary)
    {
        string hint = dictionary.Namespace is null ? dictionary.Name : dictionary.Namespace + "." + dictionary.Name;
        bool hours = UsesHours(dictionary);
        if (!dictionary.IsTranslations)
        {
            output.AddSource(hint + ".g.cs", Base(dictionary, hours));
        }

        foreach (Bundle bundle in dictionary.Bundles)
        {
            // The template of translations is the other assembly's, whose class is written there.
            if (!dictionary.IsTranslations || !ReferenceEquals(bundle, dictionary.Template))
            {
                output.AddSource(hint + "." + bundle.Locale.Name + ".g.cs", Subclass(dictionary, bundle, hours));
            }
        }
    }

    // hours: whether a class of the dictionary writes a value with a skeleton with j (UsesHours).
    private static string Base(MessageDictionary dictionary, bool hours)
    {
        string name = dictionary.Name;
        var text = new StringBuilder();
        var outside = new Outside(dictionary);
        var formats = ClassFormats.OfBase(dictionary);
        Open(text, dictionary);
        Line(text, 1, "/// <summary>");
        string summary =
            "/// The messages of the dictionary <c>" + name + "</c>, in the template's locale <c>" + dictionary.Template.Locale.Tag + "</c>";
        Line(text, 1, summary + " (XylemUI.Generators).");
        Line(text, 1, "/// A locale's class overrides what it translates; <see cref=\"Use\"/> returns the object of the resolved locale's tables.");
        Line(text, 1, "/// </summary>");
        Line(text, 1, Generated);
        Line(text, 1, "public abstract partial class " + name);
        Line(text, 1, "{");

        // The private names start with a lower-case letter: a key's member name starts with an upper-case one, so none can be the same.
        // A dictionary with a skeleton of j keeps an object for each of the tables and the 24-hour setting (design §4.11, "24 時間表示の
        // 届け方"): its signals are found by the signal of the tables, then by the signal of the setting.
        // A value of a ConditionalWeakTable is a class of the dictionary whose constructor is not public: the table's TValue keeps
        // the public parameterless constructor of its type for reflection, and a ConditionalWeakTable's own would make NativeAOT
        // keep the generic interfaces of every array of the app (docs/benchmarks/lc4-override-size.md).
        string signal = "global::XylemUI.IReadOnlySignal<" + name + ">";
        string weak = "global::System.Runtime.CompilerServices.ConditionalWeakTable";
        string bySetting = weak + "<global::XylemUI.IReadOnlySignal<bool>, " + signal + ">";
        string signals = weak + "<global::XylemUI.IReadOnlySignal<" + LocaleData + ">, " + (hours ? "bySettingOf" : signal) + ">";
        Line(text, 2, "private static readonly " + signals + " signals = new();");
        Line(text, 2, "private static readonly " + weak + "<" + LocaleData + ", " + (hours ? name + "?[]" : name) + "> objects = new();");

        // An override's signals and objects are found by its function (design §4.11, "読む所"); an object remembers that the function
        // returned null for its tables, so that the function is called once for them.
        string function = "global::System.Func<" + LocaleData + (hours ? ", bool, " : ", ") + name + "?>";
        string made = weak + "<" + LocaleData + ", " + (hours ? "madeObject[]" : "madeObject") + ">";
        Line(text, 2, "private static readonly " + weak + "<" + function + ", overrideOf> overrides = new();");
        Line(text, 2, "private static readonly " + Locale + " templateLocale = " + Locale + ".Parse(" + Quote(dictionary.Template.Locale.Tag) + ");");
        formats.Fields(text);
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Initializes a new instance of the <see cref=\"" + name + "\"/> class with the tables its numbers and dates are written with."
        );
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <param name=\"tables\">The tables of the locale the object is for.</param>");
        if (hours)
        {
            Line(text, 2, "/// <param name=\"use24HourFormat\">Whether a time of a skeleton with j is written in the 24-hour form.</param>");
        }

        Line(text, 2, "protected " + name + "(" + LocaleData + " tables" + (hours ? ", bool use24HourFormat)" : ")"));
        Line(text, 2, "{");
        Line(text, 3, "global::System.ArgumentNullException.ThrowIfNull(tables);");
        Line(text, 3, "Tables = tables;");
        if (hours)
        {
            Line(text, 3, "Use24HourFormat = use24HourFormat;");
        }

        formats.Assignments(text);
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Gets the locales of the dictionary's ARB files, the template's first, as tables of <see cref=\"global::XylemUI.CldrLocales\"/>: give"
        );
        Line(text, 2, "/// them to <c>WindowOptions.SupportedLocales</c>.");
        Line(text, 2, "/// </summary>");
        Line(
            text,
            2,
            "public static global::System.Collections.Generic.IReadOnlyList<" + LocaleData + "> SupportedLocales => supportedLocales.Value;"
        );
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Gets the key of an app's override of the dictionary (design §4.11, \"差し替え\"): a function that makes the object for the tables"
        );
        Line(
            text,
            2,
            "/// " + (hours ? "and the 24-hour setting " : string.Empty) + "from a class that derives from the base or a locale's class, or returns"
        );
        Line(
            text,
            2,
            "/// <see langword=\"null\"/> to keep the dictionary's object for them. <see cref=\"Use\"/> in a subtree that provides a function"
        );
        Line(text, 2, "/// returns its objects, and calls it once for each of the tables" + (hours ? " and settings." : "."));
        Line(text, 2, "/// </summary>");
        Line(text, 2, "public static global::XylemUI.Context<" + function + "> Override { get; } = new();");
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(text, 2, "/// Gets the tables the object writes its numbers with: those of the locale it was made for.");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "protected " + LocaleData + " Tables { get; }");
        Line(text, 0, string.Empty);
        if (hours)
        {
            Line(text, 2, "/// <summary>");
            Line(
                text,
                2,
                "/// Gets a value indicating whether the object writes a time of a skeleton with j in the 24-hour form: the setting it was made for."
            );
            Line(text, 2, "/// </summary>");
            Line(text, 2, "protected bool Use24HourFormat { get; }");
            Line(text, 0, string.Empty);
        }

        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Returns the object of the tables under <see cref=\"global::XylemUI.Localization.Data\"/>, as a signal that changes with them: the"
        );
        Line(text, 2, "/// messages of the locale's region, script, or language, and of the template for a locale the dictionary does not have.");
        if (hours)
        {
            Line(
                text,
                2,
                "/// It also changes with <see cref=\"global::XylemUI.Localization.Use24HourFormat\"/>, which its times of a skeleton with j are written in."
            );
        }

        Line(text, 2, "/// </summary>");
        if (hours)
        {
            Line(
                text,
                2,
                "/// <returns>The signal; the same one for the same signals of tables and of the 24-hour setting, and the same object for the same"
            );
            Line(text, 2, "/// tables and setting.</returns>");
            Line(
                text,
                2,
                "/// <exception cref=\"global::System.InvalidOperationException\">No tables or no 24-hour setting is provided, or the calling thread is not"
            );
            Line(text, 2, "/// the UI thread.</exception>");
        }
        else
        {
            Line(text, 2, "/// <returns>The signal; the same one for the same signal of tables, and the same object for the same tables.</returns>");
            Line(
                text,
                2,
                "/// <exception cref=\"global::System.InvalidOperationException\">No tables are provided, or the calling thread is not the UI thread.</exception>"
            );
        }

        Line(text, 2, "[global::XylemUI.UiThreadOnly]");
        Line(text, 2, "public static " + signal + " Use()");
        Line(text, 2, "{");
        Line(text, 3, "global::XylemUI.IReadOnlySignal<" + LocaleData + "> tables = global::XylemUI.Localization.Data.Use();");
        if (hours)
        {
            Line(text, 3, "global::XylemUI.IReadOnlySignal<bool> setting = global::XylemUI.Localization.Use24HourFormat.Use();");
        }

        Line(text, 3, "_ = Override.TryUse(out " + function + "? function);");
        Line(text, 3, signals + " ofFunction = function is null ? signals : overrides.GetValue(function, static _ => new()).Signals;");
        string read = hours ? "tables.Get(), setting.Get()" : "tables.Get()";
        string make = "function is null ? objectOf(" + read + ") : overriddenOf(function, " + read + ")";
        if (hours)
        {
            Line(text, 3, bySetting + " ofTables = ofFunction.GetValue(tables, static _ => new()).Signals;");
            Line(text, 3, "if (!ofTables.TryGetValue(setting, out " + signal + "? signal))");
            Line(text, 3, "{");
            Line(text, 4, "signal = global::XylemUI.Computed.Create(() => " + make + ");");
            Line(text, 4, "ofTables.Add(setting, signal);");
            Line(text, 3, "}");
        }
        else
        {
            Line(text, 3, "if (!ofFunction.TryGetValue(tables, out " + signal + "? signal))");
            Line(text, 3, "{");
            Line(text, 4, "signal = global::XylemUI.Computed.Create(() => " + make + ");");
            Line(text, 4, "ofFunction.Add(tables, signal);");
            Line(text, 3, "}");
        }

        Line(text, 0, string.Empty);
        Line(text, 3, "return signal;");
        Line(text, 2, "}");

        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Returns the keys that the ARB file of a locale lists in <c>@@x-xylem-untranslated</c>, in the file's order: the messages it falls"
        );
        Line(
            text,
            2,
            "/// back to the template's text for on purpose. The file is the one <see cref=\"Use\"/> takes the locale's messages from, among the"
        );
        Line(text, 2, "/// locales the app adds (<see cref=\"global::XylemUI.MessageBundles\"/>).");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <param name=\"locale\">The locale.</param>");
        Line(text, 2, "/// <returns>The keys; empty when the file lists none.</returns>");
        Line(text, 2, "public static global::System.Collections.Generic.IReadOnlyList<string> UntranslatedFor(" + Locale + " locale) =>");
        Line(text, 3, "global::XylemUI.MessageBundles.UntranslatedFor<" + name + ">(locale, templateLocale);");
        foreach (MessageDefinition message in dictionary.Messages)
        {
            Line(text, 0, string.Empty);
            Member(text, message, message.Parts, "virtual", outside, Overflows(dictionary, message), formats);
        }

        Line(text, 0, string.Empty);
        string arguments = hours ? "(tables, use24HourFormat)" : "(tables)";
        if (hours)
        {
            Line(text, 2, "private static " + name + " objectOf(" + LocaleData + " tables, bool use24HourFormat)");
            Line(text, 2, "{");
            Line(text, 3, name + "?[] pair = objects.GetValue(tables, static _ => new " + name + "?[2]);");
            Line(text, 3, "int index = use24HourFormat ? 1 : 0;");
            Line(text, 3, "if (pair[index] is null)");
            Line(text, 3, "{");

            // As ConditionalWeakTable.GetValue, a race may make two objects, and both callers get the one kept.
            Line(text, 4, "_ = global::System.Threading.Interlocked.CompareExchange(ref pair[index], create(tables, use24HourFormat), null);");
            Line(text, 3, "}");
            Line(text, 0, string.Empty);
            Line(text, 3, "return pair[index]!;");
            Line(text, 2, "}");
            Line(text, 0, string.Empty);
            Line(text, 2, "private static " + name + " create(" + LocaleData + " tables, bool use24HourFormat) =>");
        }
        else
        {
            Line(text, 2, "private static " + name + " objectOf(" + LocaleData + " tables) => objects.GetValue(tables, static t => create(t));");
            Line(text, 0, string.Empty);
            Line(text, 2, "private static " + name + " create(" + LocaleData + " tables) =>");
        }

        // The locale the app added that the tables' locale takes, else the template (design §4.11, "アセンブリをまたぐ辞書").
        string find = "global::XylemUI.MessageBundles.Find<" + name + ">(tables.Locale, templateLocale)";
        Line(text, 3, find + "?.Create(tables, " + (hours ? "use24HourFormat" : "false") + ")");
        Line(text, 3, "?? new " + ClassOf(dictionary, dictionary.Template) + arguments + ";");
        Line(text, 0, string.Empty);
        Overridden(text, name, function, hours, (signals, made, bySetting));
        SupportedList(text, dictionary);
        Line(text, 1, "}");
        OutsideClass(text, outside);
        return text.ToString();
    }

    // The object an override's function makes for the tables, or the dictionary's own where it returns null (design §4.11, "断る"):
    // the function is called once for the tables (and the setting). Only Use()'s Computed calls it, and Computed.Get checks the UI
    // thread (UiThread.VerifyAccess) before it computes, so the object and its mark need no lock. Also the classes the
    // ConditionalWeakTables hold, with constructors that are not public (see Base).
    private static void Overridden(
        StringBuilder text,
        string name,
        string function,
        bool hours,
        (string Signals, string Made, string BySetting) tables
    )
    {
        string parameters = "(" + function + " function, " + LocaleData + " tables" + (hours ? ", bool use24HourFormat)" : ")");
        Line(text, 2, "private static " + name + " overriddenOf" + parameters);
        Line(text, 2, "{");
        if (hours)
        {
            Line(
                text,
                3,
                "madeObject[] pair = overrides.GetValue(function, static _ => new()).Objects.GetValue(tables, static _ => [new(), new()]);"
            );
            Line(text, 3, "madeObject made = pair[use24HourFormat ? 1 : 0];");
        }
        else
        {
            Line(text, 3, "madeObject made = overrides.GetValue(function, static _ => new()).Objects.GetValue(tables, static _ => new());");
        }

        Line(text, 3, "if (!made.Made)");
        Line(text, 3, "{");
        Line(text, 4, "made.Value = " + (hours ? "function(tables, use24HourFormat)" : "function(tables)") + ";");
        Line(text, 4, "made.Made = true;");
        Line(text, 3, "}");
        Line(text, 0, string.Empty);
        Line(text, 3, "return made.Value ?? objectOf(tables" + (hours ? ", use24HourFormat);" : ");"));
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        Line(text, 2, "private sealed class madeObject");
        Line(text, 2, "{");
        Line(text, 3, "public " + name + "? Value;");
        Line(text, 3, "public bool Made;");
        Line(text, 0, string.Empty);
        Line(text, 3, "internal madeObject()");
        Line(text, 3, "{");
        Line(text, 3, "}");
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        Line(text, 2, "private sealed class overrideOf");
        Line(text, 2, "{");
        Line(text, 3, "public readonly " + tables.Signals + " Signals = new();");
        Line(text, 3, "public readonly " + tables.Made + " Objects = new();");
        Line(text, 0, string.Empty);
        Line(text, 3, "internal overrideOf()");
        Line(text, 3, "{");
        Line(text, 3, "}");
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        if (hours)
        {
            Line(text, 2, "private sealed class bySettingOf");
            Line(text, 2, "{");
            Line(text, 3, "public readonly " + tables.BySetting + " Signals = new();");
            Line(text, 0, string.Empty);
            Line(text, 3, "internal bySettingOf()");
            Line(text, 3, "{");
            Line(text, 3, "}");
            Line(text, 2, "}");
            Line(text, 0, string.Empty);
        }
    }

    // The list of SupportedLocales, in a class of its own so that the tables stay in a NativeAOT binary only when it is read. A locale
    // whose entry of CldrLocales has another tag keeps its own under the entry's tables, so that a window that resolves to it finds
    // its bundle; one no entry fits takes the root's tables.
    private static void SupportedList(StringBuilder text, MessageDictionary dictionary)
    {
        Line(text, 2, "private static class supportedLocales");
        Line(text, 2, "{");
        Line(text, 3, "public static readonly global::System.Collections.ObjectModel.ReadOnlyCollection<" + LocaleData + "> Value = new(");
        Line(text, 4, "new " + LocaleData + "[]");
        Line(text, 4, "{");
        IEnumerable<Bundle> ordered = new[] { dictionary.Template }.Concat(
            dictionary.Bundles.Where(b => !ReferenceEquals(b, dictionary.Template)).OrderBy(static b => b.Locale.Tag, StringComparer.Ordinal)
        );
        foreach (Bundle bundle in ordered)
        {
            string tables;
            if (bundle.Entry < 0)
            {
                tables = LocaleData + ".Root.WithLocale(" + Locale + ".Parse(" + Quote(bundle.Locale.Tag) + "))";
            }
            else
            {
                tables = "global::XylemUI.CldrLocales." + CldrLocaleTable.Names[bundle.Entry];
                if (CldrLocaleTable.Tags[bundle.Entry] != bundle.Locale.Tag)
                {
                    tables += ".WithLocale(" + Locale + ".Parse(" + Quote(bundle.Locale.Tag) + "))";
                }
            }

            Line(text, 5, tables + ",");
        }

        Line(text, 4, "}");
        Line(text, 3, ");");
        Line(text, 2, "}");
    }

    private static string Subclass(MessageDictionary dictionary, Bundle bundle, bool hours)
    {
        string name = ClassOf(dictionary, bundle);

        // A locale of translations whose language is the template's derives from the base, which the other assembly's template class
        // is the same as: it overrides nothing.
        bool fromBase = bundle.Parent is null || (dictionary.IsTranslations && ReferenceEquals(bundle.Parent, dictionary.Template));
        string parent = fromBase ? dictionary.Name : ClassOf(dictionary, bundle.Parent!);
        var text = new StringBuilder();
        var outside = new Outside(dictionary);
        Open(text, dictionary);
        Line(text, 1, "/// <summary>");
        Line(
            text,
            1,
            "/// The messages of the locale <c>" + bundle.Locale.Tag + "</c> of the dictionary <c>" + dictionary.Name + "</c> (XylemUI.Generators)."
        );
        Line(text, 1, "/// </summary>");
        Line(text, 1, Generated);

        // Public and not sealed, so that an app's override derives from a locale's class and keeps its other messages (design
        // §4.11, "ロケールの文を残す"); the template's constructor is also internal, as the base makes its object. Partial, as the
        // base is, so that the assembly adds members of its own to a locale (XylemUI.Primitives.Translations' names of the emoji).
        string header = "public partial class " + name + " : " + parent;

        List<(MessageDefinition Message, List<MessagePart> Parts)> overrides = Overrides(dictionary, bundle);

        // Every locale but the template is found among the locales an app adds, through its bundle (design §4.11, "アセンブリをまた
        // ぐ辞書"); the template's class is the one the base falls back to.
        bool added = !ReferenceEquals(bundle, dictionary.Template);

        // The fields of the base are private protected: translations in another assembly keep every format in fields of their own.
        ClassFormats? baseFormats = dictionary.IsTranslations ? null : ClassFormats.OfBase(dictionary);
        var formats = new ClassFormats(dictionary, bundle, overrides, baseFormats);
        Line(text, 1, header);
        Line(text, 1, "{");
        if (formats.Fields(text))
        {
            Line(text, 0, string.Empty);
        }

        Constructor(text, name, hours, added, formats);
        if (overrides.Count > 0 || added)
        {
            Line(text, 0, string.Empty);
        }

        for (int i = 0; i < overrides.Count; i++)
        {
            if (i > 0)
            {
                Line(text, 0, string.Empty);
            }

            Member(text, overrides[i].Message, overrides[i].Parts, "override", outside, [], formats);
        }

        if (added)
        {
            if (overrides.Count > 0)
            {
                Line(text, 0, string.Empty);
            }

            BundleClass(text, dictionary, bundle, hours, !fromBase && !ReferenceEquals(bundle.Parent, dictionary.Template));
        }

        Line(text, 1, "}");
        OutsideClass(text, outside);
        return text.ToString();
    }

    // The constructor of a locale's class: protected, and also internal for the template's, which the base makes.
    private static void Constructor(StringBuilder text, string name, bool hours, bool added, ClassFormats formats)
    {
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Initializes a new instance of the <see cref=\"" + name + "\"/> class with the tables its numbers and dates are written with."
        );
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <param name=\"tables\">The tables of the locale the object is for.</param>");
        if (hours)
        {
            Line(text, 2, "/// <param name=\"use24HourFormat\">Whether a time of a skeleton with j is written in the 24-hour form.</param>");
        }

        string parameters = "(" + LocaleData + " tables" + (hours ? ", bool use24HourFormat)" : ")");
        string arguments = hours ? "(tables, use24HourFormat)" : "(tables)";
        Line(text, 2, (added ? "protected " : "protected internal ") + name + parameters);
        Line(text, 3, ": base" + arguments);
        Line(text, 2, "{");
        formats.Assignments(text);
        Line(text, 2, "}");
    }

    // The bundle of a locale (MessageBundle): what an app adds to find the locale's class, and the keys the locale's file lists in
    // @@x-xylem-untranslated, or that the generator found for translations whose missing keys are untranslated, in a class of their
    // own read through a virtual member, so that they stay in a NativeAOT binary only when UntranslatedFor is called. It is nested
    // in the locale's class with a name no member has (a key's member starts with an upper-case letter), and hides the bundle of the
    // class of the locale's language, which it derives from. Its types are written in full: a key may make a member named as a class.
    private static void BundleClass(StringBuilder text, MessageDictionary dictionary, Bundle bundle, bool hours, bool hides)
    {
        string baseClass = Qualified(dictionary, dictionary.Name);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// The locale <c>" + bundle.Locale.Tag + "</c> of the dictionary, which an app adds to <see cref=\"global::XylemUI.MessageBundles\"/>."
        );
        Line(text, 2, "/// </summary>");
        string modifiers = "internal " + (hides ? "new " : string.Empty) + "sealed class localeBundle()";
        string parse = Locale + ".Parse(" + Quote(bundle.Locale.Tag) + ")";
        Line(text, 2, modifiers + " : global::XylemUI.MessageBundle<" + baseClass + ">(" + parse + ")");
        Line(text, 2, "{");
        Line(text, 3, "/// <inheritdoc/>");
        string made = "new " + Qualified(dictionary, ClassOf(dictionary, bundle)) + (hours ? "(tables, use24HourFormat);" : "(tables);");
        Line(text, 3, "public override " + baseClass + " Create(" + LocaleData + " tables, bool use24HourFormat) => " + made);
        IEnumerable<string> untranslated = bundle.FoundUntranslated ?? (IEnumerable<string>?)bundle.File.Untranslated?.Values ?? [];
        if (untranslated.Any())
        {
            Line(text, 0, string.Empty);
            Line(text, 3, "/// <inheritdoc/>");
            Line(text, 3, "public override global::System.Collections.Generic.IReadOnlyList<string> Untranslated => untranslatedKeys.Value;");
            Line(text, 0, string.Empty);
            Line(text, 3, "private static class untranslatedKeys");
            Line(text, 3, "{");
            string keys = string.Join(", ", untranslated.Select(Quote));
            Line(
                text,
                4,
                "public static readonly global::System.Collections.ObjectModel.ReadOnlyCollection<string> Value = new(new string[] { " + keys + " });"
            );
            Line(text, 3, "}");
        }

        Line(text, 2, "}");
    }

    // A class of the dictionary's namespace, written in full.
    private static string Qualified(MessageDictionary dictionary, string name) =>
        "global::" + (dictionary.Namespace is null ? name : dictionary.Namespace + "." + name);

    // The members of a message: a property for one with no parameter; else a method that makes a string, and one of the same name
    // that writes into a text node's writer, with the writer first (design §4.11, "書き手の版の名前").
    private static void Member(
        StringBuilder text,
        MessageDefinition message,
        List<MessagePart> parts,
        string modifier,
        Outside outside,
        List<string> overflows,
        ClassFormats formats
    )
    {
        bool isBase = modifier == "virtual";
        if (message.Parameters.Count == 0)
        {
            if (isBase)
            {
                Summary(text, message);
            }
            else
            {
                Line(text, 2, "/// <inheritdoc/>");
            }

            string constant = Quote(string.Concat(parts.OfType<TextPart>().Select(static p => p.Text)));
            Line(text, 2, "public " + modifier + " string " + message.Member + " => " + constant + ";");
            return;
        }

        var used = new HashSet<string>(message.Parameters.Select(static p => p.Name), StringComparer.Ordinal);
        string builder = Unique("text", used);
        string writer = Unique("writer", used);

        // An element is a string in the string form and an element in the writer form (design §4.11, "要素の差し込み").
        string parameters = string.Join(", ", message.Parameters.Select(static p => p.Type.StringType + " " + Identifier(p.Name)));
        string writerParameters = string.Join(", ", message.Parameters.Select(static p => p.Type.Type + " " + Identifier(p.Name)));
        if (isBase)
        {
            Summary(text, message);
            Parameters(text, message, isWriter: false);
            Line(text, 2, "/// <returns>The text.</returns>");
            Exception(text, overflows);
        }
        else
        {
            Line(text, 2, "/// <inheritdoc/>");
        }

        Line(text, 2, "public " + modifier + " string " + message.Member + "(" + parameters + ")");
        Line(text, 2, "{");
        (int literal, int formatted) = Counts(parts);
        string handler = "global::System.Runtime.CompilerServices.DefaultInterpolatedStringHandler";
        Line(text, 3, "var " + builder + " = new " + handler + "(" + Number(literal) + ", " + Number(formatted) + ");");
        bool turns = Turns(parts);
        Statements(text, 3, parts, message, new Sink(builder, IsString: true, outside, formats, IsAlone: true, turns));
        Line(text, 3, "return " + builder + ".ToStringAndClear();");
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        if (isBase)
        {
            Summary(text, message);
            Line(text, 2, "/// <param name=\"" + writer + "\">The writer of the text node.</param>");
            Parameters(text, message, isWriter: true);
            Exception(text, overflows);
            ElementExceptions(text, message);
        }
        else
        {
            Line(text, 2, "/// <inheritdoc/>");
        }

        Line(text, 2, "public " + modifier + " void " + message.Member + "(ref " + Writer + " " + writer + ", " + writerParameters + ")");
        Line(text, 2, "{");
        Statements(text, 3, parts, message, new Sink(writer, IsString: false, outside, formats, IsAlone: true, turns));
        Line(text, 2, "}");
    }

    private static void Statements(StringBuilder text, int depth, List<MessagePart> parts, MessageDefinition message, Sink sink)
    {
        sink = sink with { IsAlone = sink.IsAlone && parts.Count == 1 };
        foreach (MessagePart part in parts)
        {
            switch (part)
            {
                case TextPart literal:
                    string written = sink.IsString
                        ? sink.Name + ".AppendLiteral(" + Quote(literal.Text) + ");"
                        : WriteCall + "(ref " + sink.Name + ", " + Quote(literal.Text) + ");";
                    Line(text, depth, written);
                    break;
                case ArgumentPart argument:
                    MessageParameter parameter = message.Parameters.First(p => p.Name == argument.Name);
                    string value = Identifier(parameter.Name);
                    if (parameter.Type == MessageType.Element && !sink.IsString)
                    {
                        // The element is an inline object of the text node at this place (design §4.11, "要素の差し込み", §4.8).
                        Line(text, depth, InlineCall + "(ref " + sink.Name + ", " + value + ");");
                        break;
                    }

                    string? format = sink.Formats.Of(message, parameter);
                    if (format is not null)
                    {
                        // A number or a date in its format, a number with none in the locale's decimal format (design §4.11, "数値の書式",
                        // "日付の書式", "書式を書かない数の差し込み").
                        value = format + ".Of(" + value + ")";
                    }

                    Value(text, depth, value, isString: format is null, sink);
                    break;
                case SelectPart select:
                    Line(text, depth, "switch (" + Identifier(select.Name) + ")");
                    Line(text, depth, "{");
                    foreach (SelectCase item in select.Cases.Where(static c => c.Selector != "other"))
                    {
                        Line(text, depth + 1, "case " + Quote(item.Selector) + ":");
                        Statements(text, depth + 2, item.Message, message, sink);
                        Line(text, depth + 2, "break;");
                    }

                    Line(text, depth + 1, "default:");
                    Statements(text, depth + 2, select.Cases.First(static c => c.Selector == "other").Message, message, sink);
                    Line(text, depth + 2, "break;");
                    Line(text, depth, "}");
                    break;
                case PoundPart pound:
                    // # is the value less the offset, in the locale's decimal format (design §4.11, "#").
                    string number = LessOffset(
                        message,
                        pound.Name,
                        pound.Offset,
                        "this.Tables.DecimalFormat.Of($)",
                        "Of",
                        "this.Tables.DecimalFormat",
                        sink.Outside
                    );
                    Value(text, depth, number, isString: false, sink);
                    break;
                case PluralPart plural:
                    Plural(text, depth, plural, message, sink);
                    break;
            }
        }
    }

    // Writes a value so that its direction does not move the text around it (design §4.2, "文言に差し込む名前や数"). A value that is the
    // whole message is written as it is; one beside text written right to left is always isolated, and the locale and the value tell of
    // the others when they are written (MessageValues).
    private static void Value(StringBuilder text, int depth, string value, bool isString, Sink sink)
    {
        string target = "(ref " + sink.Name + ", this.Tables";
        if (isString && !sink.IsAlone && !sink.Turns)
        {
            Line(text, depth, ValuesClass + ".Write" + target + ", " + value + ");");
            return;
        }

        Around("Open", "\"\\u2068\"");
        Line(text, depth, sink.IsString ? sink.Name + ".AppendFormatted(" + value + ");" : WriteCall + "(ref " + sink.Name + ", " + value + ");");
        Around("Close", "\"\\u2069\"");

        void Around(string method, string mark)
        {
            if (sink.Turns && !sink.IsAlone)
            {
                Line(text, depth, sink.IsString ? sink.Name + ".AppendLiteral(" + mark + ");" : WriteCall + "(ref " + sink.Name + ", " + mark + ");");
            }
            else if (!sink.IsAlone)
            {
                Line(text, depth, ValuesClass + "." + method + target + ");");
            }
        }
    }

    // Whether the text of a message, in any of its branches, has a character written right to left.
    private static bool Turns(List<MessagePart> parts) =>
        parts.Exists(static part =>
            part switch
            {
                TextPart text => text.Text.Any(BidiTurns.CanTurn),
                SelectPart select => select.Cases.Exists(static c => Turns(c.Message)),
                PluralPart plural => plural.Cases.Exists(static c => Turns(c.Message)),
                _ => false,
            }
        );

    // A plural or a selectordinal: the =N equal to the value before the offset first, then the category of the value less the offset
    // (design §4.11, "=N" and "offset:n"). A decimal's category is that of the number the decimal format writes, its Round.
    private static void Plural(StringBuilder text, int depth, PluralPart plural, MessageDefinition message, Sink sink)
    {
        MessageParameter parameter = message.Parameters.First(p => p.Name == plural.Name);
        bool isDecimal = parameter.Type == MessageType.Decimal;
        string value = Identifier(plural.Name);
        string keyword = "if";
        foreach (PluralCase item in plural.Cases.Where(static c => c.Exact is not null))
        {
            decimal exact = item.Exact!.Value;
            bool whole = exact == decimal.Truncate(exact) && exact >= long.MinValue && exact <= long.MaxValue && !isDecimal;
            string literal = whole
                ? decimal.Truncate(exact).ToString(CultureInfo.InvariantCulture) + "L"
                : exact.ToString(CultureInfo.InvariantCulture) + "m";
            Line(text, depth, keyword + " (" + value + " == " + literal + ")");
            Line(text, depth, "{");
            Statements(text, depth + 1, item.Message, message, sink);
            Line(text, depth, "}");
            keyword = "else if";
        }

        int inner = depth;
        if (keyword != "if")
        {
            Line(text, depth, "else");
            Line(text, depth, "{");
            inner = depth + 1;
        }

        // With no category but other, every value the =N leave writes other's message: no category is selected (perf: the frame
        // path does not round or select what it does not read).
        PluralCase other = plural.Cases.First(static c => c.Category == "other");
        List<PluralCase> categories = [.. plural.Cases.Where(static c => c.Category is not null && c.Category != "other")];
        if (categories.Count == 0)
        {
            Statements(text, inner, other.Message, message, sink);
            if (inner != depth)
            {
                Line(text, depth, "}");
            }

            return;
        }

        string method = plural.Ordinal ? "SelectOrdinal" : "Select";
        string select = "this.Tables.Plurals." + method + (isDecimal ? "(this.Tables.DecimalFormat.Round($))" : "($)");
        string category = LessOffset(message, plural.Name, plural.Offset, select, method, "this.Tables.Plurals", sink.Outside);
        Line(text, inner, "switch (" + category + ")");
        Line(text, inner, "{");
        foreach (PluralCase item in categories)
        {
            Line(
                text,
                inner + 1,
                "case global::XylemUI.PluralCategory." + char.ToUpperInvariant(item.Category![0]) + item.Category.Substring(1) + ":"
            );
            Statements(text, inner + 2, item.Message, message, sink);
            Line(text, inner + 2, "break;");
        }

        Line(text, inner + 1, "default:");
        Statements(text, inner + 2, other.Message, message, sink);
        Line(text, inner + 2, "break;");
        Line(text, inner, "}");
        if (inner != depth)
        {
            Line(text, depth, "}");
        }
    }

    // An expression of a placeholder's value less an offset: what makes it of the value itself (no offset), of a decimal's difference,
    // or of a long's. The difference of a long and the offset leaves a long only past a bound known here, and is then a decimal, which
    // a method of the file's outside class makes (perf: the rare path is not inlined).
    private static string LessOffset(MessageDefinition message, string name, long offset, string fast, string method, string owner, Outside outside)
    {
        string value = Identifier(name);
        if (offset == 0)
        {
            return fast.Replace("$", value);
        }

        string constant = offset.ToString(CultureInfo.InvariantCulture);
        if (message.Parameters.First(p => p.Name == name).Type == MessageType.Decimal)
        {
            return fast.Replace("$", value + " - " + constant + "m");
        }

        string inside =
            offset > 0
                ? value + " >= " + (long.MinValue + offset).ToString(CultureInfo.InvariantCulture) + "L"
                : value + " <= " + (long.MaxValue + offset).ToString(CultureInfo.InvariantCulture) + "L";
        _ = outside.Methods.Add(method);
        return "("
            + inside
            + " ? "
            + fast.Replace("$", value + " - " + constant + "L")
            + " : "
            + outside.Name
            + "."
            + method
            + "("
            + owner
            + ", "
            + value
            + ", "
            + constant
            + "L))";
    }

    // The class of the differences outside of a long, when the file's members call it. It is local to the file, so each of the files
    // has its own and no name outside meets it.
    private static void OutsideClass(StringBuilder text, Outside outside)
    {
        if (outside.Methods.Count == 0)
        {
            return;
        }

        Line(text, 0, string.Empty);
        Line(text, 1, "// The differences of a long and an offset that a long does not hold.");
        Line(text, 1, "file static class " + outside.Name);
        Line(text, 1, "{");
        if (outside.Methods.Contains("Select"))
        {
            OutsideMethod(text, Category + " Select(" + Rules + " rules, long value, long offset) =>", "rules.Select((decimal)value - offset);");
        }

        if (outside.Methods.Contains("SelectOrdinal"))
        {
            // SelectOrdinal takes a long. 10^18 plus the remainder by 10^18 selects as the difference does: the sign is not read, every
            // modulus of CLDR's ordinal rules divides 10^18, and both numbers are over every number the rules compare with.
            OutsideMethod(
                text,
                Category + " SelectOrdinal(" + Rules + " rules, long value, long offset) =>",
                "rules.SelectOrdinal(1000000000000000000L + global::System.Math.Abs((long)(((decimal)value - offset) % 1000000000000000000m)));"
            );
        }

        if (outside.Methods.Contains("Of"))
        {
            OutsideMethod(
                text,
                "global::XylemUI.FormattedNumber Of(global::XylemUI.NumberFormatter format, long value, long offset) =>",
                "format.Of((decimal)value - offset);"
            );
        }

        Line(text, 1, "}");
    }

    private static void OutsideMethod(StringBuilder text, string signature, string body)
    {
        Line(text, 2, "[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]");
        Line(text, 2, "internal static " + signature);
        Line(text, 3, body);
    }

    // The lengths a string handler starts with: the characters of every literal, and the number of values, across all branches.
    private static (int Literal, int Formatted) Counts(List<MessagePart> parts)
    {
        int literal = 0;
        int formatted = 0;
        foreach (MessagePart part in parts)
        {
            switch (part)
            {
                case TextPart text:
                    literal += text.Text.Length;
                    break;
                case ArgumentPart:
                    formatted++;
                    break;
                case SelectPart select:
                    foreach (SelectCase item in select.Cases)
                    {
                        (int l, int f) = Counts(item.Message);
                        literal += l;
                        formatted += f;
                    }

                    break;
                case PoundPart:
                    formatted++;
                    break;
                case PluralPart plural:
                    foreach (PluralCase item in plural.Cases)
                    {
                        (int l, int f) = Counts(item.Message);
                        literal += l;
                        formatted += f;
                    }

                    break;
            }
        }

        return (literal, formatted);
    }

    private static void Summary(StringBuilder text, MessageDefinition message)
    {
        Line(text, 2, "/// <summary>");
        Line(text, 2, "/// " + Xml(message.Description ?? message.Text));
        Line(text, 2, "/// </summary>");
    }

    private static void Parameters(StringBuilder text, MessageDefinition message, bool isWriter)
    {
        foreach (MessageParameter parameter in message.Parameters)
        {
            string name = "<c>" + parameter.Name + "</c>";
            string description =
                parameter.Type != MessageType.Element ? "The placeholder " + name + "."
                : isWriter ? "The element the text shows at the placeholder " + name + ", as an inline object."
                : "The text written at the placeholder " + name + ", in the element's place.";
            Line(text, 2, "/// <param name=\"" + parameter.Name + "\">" + description + "</param>");
        }
    }

    // The exceptions of a writer form that places an element: those of NodeTextWriterExtensions.Inline.
    private static void ElementExceptions(StringBuilder text, MessageDefinition message)
    {
        if (message.Parameters.All(static p => p.Type != MessageType.Element))
        {
            return;
        }

        Line(text, 2, "/// <exception cref=\"global::System.ArgumentException\">An element is not of the text node's tree.</exception>");
        Line(
            text,
            2,
            "/// <exception cref=\"global::System.InvalidOperationException\">An element was removed, has another parent, or this write placed it already.</exception>"
        );
    }

    // The exception of a member whose text, the template's or a translation's, takes an offset from a decimal: the difference of a
    // value near decimal.MaxValue and a negative offset, or near decimal.MinValue and a positive one, is outside of a decimal (design
    // §4.11, "offset: の値", decided by the owner).
    private static void Exception(StringBuilder text, List<string> overflows)
    {
        if (overflows.Count == 0)
        {
            return;
        }

        string names = string.Join(", ", overflows.Select(static n => "<c>" + n + "</c>"));
        string line =
            "/// <exception cref=\"global::System.OverflowException\">The value of "
            + names
            + " less its offset is outside of the range of <see cref=\"decimal\"/>.</exception>";
        Line(text, 2, line);
    }

    // The decimal placeholders of a message that a plural or a selectordinal of its texts takes an offset from.
    private static List<string> Overflows(MessageDictionary dictionary, MessageDefinition message)
    {
        var names = new List<string>();
        foreach (MessageParameter parameter in message.Parameters.Where(static p => p.Type == MessageType.Decimal))
        {
            IEnumerable<List<MessagePart>> texts = dictionary
                .Bundles.Select(b => b.Translations.TryGetValue(message.Key, out List<MessagePart>? parts) ? parts : null)
                .OfType<List<MessagePart>>()
                .Prepend(message.Parts);
            if (texts.Any(parts => HasOffset(parts, parameter.Name)))
            {
                names.Add(parameter.Name);
            }
        }

        return names;
    }

    // Whether a text subtracts an offset from the placeholder: to select a category (a plural that writes one besides other), or to
    // write a # (PR #1025's review, R2). A plural with other alone and no # subtracts nothing, so it cannot overflow.
    private static bool HasOffset(List<MessagePart> parts, string name) =>
        parts.Any(part =>
            part switch
            {
                PluralPart plural => (
                    plural.Name == name && plural.Offset != 0 && plural.Cases.Any(static c => c.Category is not null && c.Category != "other")
                ) || plural.Cases.Any(c => HasOffset(c.Message, name)),
                PoundPart pound => pound.Name == name && pound.Offset != 0,
                SelectPart select => select.Cases.Any(c => HasOffset(c.Message, name)),
                _ => false,
            }
        );

    private static void Open(StringBuilder text, MessageDictionary dictionary)
    {
        Line(text, 0, "// <auto-generated/>");
        Line(text, 0, "#nullable enable");
        Line(text, 0, string.Empty);
        if (dictionary.Namespace is not null)
        {
            Line(text, 0, "namespace " + dictionary.Namespace + ";");
            Line(text, 0, string.Empty);
        }
    }

    private static string ClassOf(MessageDictionary dictionary, Bundle bundle) => ClassOf(dictionary.Name, bundle);

    /// <summary>
    /// Returns whether a name is that of a member the generator can write in a dictionary's base class, whatever its messages are.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> for the name of a member.</returns>
    public static bool IsMemberOfBase(string name) =>
        PublicMembers.Contains(name)
        || PrivateMembers.Contains(name)
        || (name.StartsWith("format", StringComparison.Ordinal) && name.Length > 6 && name.Skip(6).All(static c => c is >= '0' and <= '9'));

    /// <summary>
    /// Returns the name of a locale's class.
    /// </summary>
    /// <param name="name">The name of the dictionary's base class.</param>
    /// <param name="bundle">The locale's bundle.</param>
    /// <returns>The name.</returns>
    public static string ClassOf(string name, Bundle bundle) => name + bundle.Locale.Name;

    // A name that no parameter has: the name, or the name with a number after it.
    private static string Unique(string name, HashSet<string> used)
    {
        string unique = name;
        for (int i = 1; used.Contains(unique); i++)
        {
            unique = name + Number(i);
        }

        return unique;
    }

    // A placeholder's name as a parameter's: with an @ when it is a keyword.
    private static string Identifier(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

    private static string QuoteOrNull(string? value) => value is null ? "null" : Quote(value);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // A text for a line of an XML doc comment: the characters C# ends a line at become spaces.
    private static string Xml(string value) =>
        value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Replace("\u0085", " ")
            .Replace("\u2028", " ")
            .Replace("\u2029", " ");

    // A file-scoped namespace leaves the members one level less deep; the depths here are those of a block-scoped one, less one.
    private static void Line(StringBuilder text, int depth, string line)
    {
        if (line.Length > 0)
        {
            _ = text.Append(' ', Math.Max(0, depth - 1) * 4);
        }

        _ = text.Append(line).Append('\n');
    }

    // Where a member's statements write: a string handler, or a text node's writer. IsAlone: whether nothing of the message is before
    // or after what the statements write. Turns: whether the message's own text has a character written right to left.
    private readonly record struct Sink(string Name, bool IsString, Outside Outside, ClassFormats Formats, bool IsAlone, bool Turns);

    // Whether a class of the dictionary, the base or a locale's, makes a format that reads the 24-hour setting: a format of a
    // placeholder that no text writes is not made (ClassFormats), and does not count. Translations of another assembly's dictionary
    // take what its base's constructor takes.
    private static bool UsesHours(MessageDictionary dictionary)
    {
        if (dictionary.BaseHours is { } baseHours)
        {
            return baseHours;
        }

        ClassFormats baseFormats = ClassFormats.OfBase(dictionary);
        return baseFormats.UsesHours || dictionary.Bundles.Any(b => new ClassFormats(dictionary, b, Overrides(dictionary, b), baseFormats).UsesHours);
    }

    // The members a locale's class overrides, with the text it writes each with. The template's messages are the base's own; a
    // template of a region or a script derives from its language, and overrides every message back.
    private static List<(MessageDefinition Message, List<MessagePart> Parts)> Overrides(MessageDictionary dictionary, Bundle bundle)
    {
        bool own = !ReferenceEquals(bundle, dictionary.Template) || bundle.Parent is not null;
        var overrides = new List<(MessageDefinition Message, List<MessagePart> Parts)>();
        foreach (MessageDefinition message in dictionary.Messages)
        {
            if (ReferenceEquals(bundle, dictionary.Template))
            {
                if (own)
                {
                    overrides.Add((message, message.Parts));
                }
            }
            else if (bundle.Translations.TryGetValue(message.Key, out List<MessagePart>? parts))
            {
                overrides.Add((message, parts));
            }
        }

        return overrides;
    }

    // The formats a class writes its members' values with, and the fields it makes them in once, when the object is made (design
    // §4.11, "確保する所"): one field for each format that its members write a value with, however many write with it. A locale's
    // class takes the format its own metadata gives a placeholder, else its language's, else the template's; it reads a format that
    // the base keeps from the base's field, and keeps the others in fields of its own.
    private sealed class ClassFormats
    {
        private readonly MessageDictionary _dictionary;
        private readonly Bundle? _bundle;
        private readonly ClassFormats? _base;
        private readonly List<MessageFormat> _fields = [];

        public ClassFormats(
            MessageDictionary dictionary,
            Bundle? bundle,
            IEnumerable<(MessageDefinition Message, List<MessagePart> Parts)> members,
            ClassFormats? baseFormats = null
        )
        {
            _dictionary = dictionary;
            _bundle = bundle;
            _base = baseFormats;
            foreach ((MessageDefinition message, List<MessagePart> parts) in members)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                Plain(parts, names);
                foreach (MessageParameter parameter in message.Parameters.Where(p => names.Contains(p.Name)))
                {
                    if (
                        FormatOf(message, parameter) is { IsField: true } format
                        && !_fields.Contains(format)
                        && _base?._fields.Contains(format) != true
                    )
                    {
                        _fields.Add(format);
                    }
                }
            }
        }

        // Whether a format the class makes reads the 24-hour setting.
        public bool UsesHours => _fields.Exists(static f => f.UsesHours);

        // The formats of the base: those of the template's messages.
        public static ClassFormats OfBase(MessageDictionary dictionary) =>
            new(dictionary, null, dictionary.Messages.Select(static m => (m, m.Parts)));

        // The expression of the format a member writes a placeholder's value with; null for a string.
        public string? Of(MessageDefinition message, MessageParameter parameter)
        {
            MessageFormat? format = FormatOf(message, parameter);
            if (format is null || !format.IsField)
            {
                return format?.Create;
            }

            int own = _fields.IndexOf(format);
            return own >= 0 ? "this." + FieldName(own) : "this.format" + Number(_base!._fields.IndexOf(format));
        }

        // Declares the fields; returns whether there is one.
        public bool Fields(StringBuilder text)
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                // The base's fields are read by the classes of the locales, which are in the same assembly.
                string access = _bundle is null ? "private protected readonly " : "private readonly ";
                Line(text, 2, access + _fields[i].FieldType + " " + FieldName(i) + ";");
            }

            return _fields.Count > 0;
        }

        // Sets the fields, in the constructor, which takes the tables.
        public void Assignments(StringBuilder text)
        {
            for (int i = 0; i < _fields.Count; i++)
            {
                Line(text, 3, "this." + FieldName(i) + " = " + _fields[i].Create + ";");
            }
        }

        // The base's fields are format0, format1, ...; a locale's class's own, own0, own1, ..., so that none hides the base's.
        private string FieldName(int index) => (_bundle is null ? "format" : "own") + Number(index);

        private MessageFormat? FormatOf(MessageDefinition message, MessageParameter parameter)
        {
            string key = Bundle.FormatKey(message.Key, parameter.Name);
            for (Bundle? bundle = _bundle; bundle is not null && !ReferenceEquals(bundle, _dictionary.Template); bundle = bundle.Parent)
            {
                if (bundle.Formats.TryGetValue(key, out MessageFormat? own))
                {
                    return own;
                }
            }

            return parameter.Format;
        }

        // The placeholders a text writes as they are ({name}), in a select's and a plural's messages too.
        private static void Plain(List<MessagePart> parts, HashSet<string> names)
        {
            foreach (MessagePart part in parts)
            {
                switch (part)
                {
                    case ArgumentPart argument:
                        _ = names.Add(argument.Name);
                        break;
                    case SelectPart select:
                        foreach (SelectCase item in select.Cases)
                        {
                            Plain(item.Message, names);
                        }

                        break;
                    case PluralPart plural:
                        foreach (PluralCase item in plural.Cases)
                        {
                            Plain(item.Message, names);
                        }

                        break;
                }
            }
        }
    }

    // The file-local class of the differences outside of a long, with a name that no placeholder of the dictionary has (a member's
    // parameter would hide it) and that is not the dictionary's, and the methods the file's members call.
    private sealed class Outside(MessageDictionary dictionary)
    {
        public string Name { get; } =
            Unique("outsideOfLong", [dictionary.Name, .. dictionary.Messages.SelectMany(static m => m.Parameters).Select(static p => p.Name)]);

        public HashSet<string> Methods { get; } = new(StringComparer.Ordinal);
    }
}
