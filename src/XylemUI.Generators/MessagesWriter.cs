using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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

    /// <summary>
    /// Adds the files of a dictionary to the compilation.
    /// </summary>
    /// <param name="output">Where the files go.</param>
    /// <param name="dictionary">The dictionary.</param>
    public static void Write(SourceProductionContext output, MessageDictionary dictionary)
    {
        string hint = dictionary.Namespace is null ? dictionary.Name : dictionary.Namespace + "." + dictionary.Name;
        output.AddSource(hint + ".g.cs", Base(dictionary));
        foreach (Bundle bundle in dictionary.Bundles)
        {
            output.AddSource(hint + "." + bundle.Locale.Name + ".g.cs", Subclass(dictionary, bundle));
        }
    }

    private static string Base(MessageDictionary dictionary)
    {
        string name = dictionary.Name;
        var text = new StringBuilder();
        var outside = new Outside(dictionary);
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
        string signal = "global::XylemUI.IReadOnlySignal<" + name + ">";
        string signals =
            "global::System.Runtime.CompilerServices.ConditionalWeakTable<global::XylemUI.IReadOnlySignal<" + LocaleData + ">, " + signal + ">";
        Line(text, 2, "private static readonly " + signals + " signals = new();");
        Line(
            text,
            2,
            "private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<" + LocaleData + ", " + name + "> objects = new();"
        );
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(text, 2, "/// Initializes a new instance of the <see cref=\"" + name + "\"/> class with the tables its numbers are written with.");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <param name=\"tables\">The tables of the locale the object is for.</param>");
        Line(text, 2, "protected " + name + "(" + LocaleData + " tables)");
        Line(text, 2, "{");
        Line(text, 3, "global::System.ArgumentNullException.ThrowIfNull(tables);");
        Line(text, 3, "Tables = tables;");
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
        Line(text, 2, "/// Gets the tables the object writes its numbers with: those of the locale it was made for.");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "protected " + LocaleData + " Tables { get; }");
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Returns the object of the tables under <see cref=\"global::XylemUI.Localization.Data\"/>, as a signal that changes with them: the"
        );
        Line(text, 2, "/// messages of the locale's region, script, or language, and of the template for a locale the dictionary does not have.");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <returns>The signal; the same one for the same signal of tables, and the same object for the same tables.</returns>");
        Line(
            text,
            2,
            "/// <exception cref=\"global::System.InvalidOperationException\">No tables are provided, or the calling thread is not the UI thread.</exception>"
        );
        Line(text, 2, "[global::XylemUI.UiThreadOnly]");
        Line(text, 2, "public static " + signal + " Use() =>");
        Line(
            text,
            3,
            "signals.GetValue(global::XylemUI.Localization.Data.Use(), static tables => global::XylemUI.Computed.Create(() => objectOf(tables.Get())));"
        );
        Line(text, 0, string.Empty);
        Line(text, 2, "/// <summary>");
        Line(
            text,
            2,
            "/// Returns the keys that the ARB file of a locale lists in <c>@@x-xylem-untranslated</c>, in the file's order: the messages it falls"
        );
        Line(text, 2, "/// back to the template's text for on purpose. The file is the one <see cref=\"Use\"/> takes the locale's messages from.");
        Line(text, 2, "/// </summary>");
        Line(text, 2, "/// <param name=\"locale\">The locale.</param>");
        Line(text, 2, "/// <returns>The keys; empty when the file lists none.</returns>");
        Line(text, 2, "public static global::System.Collections.Generic.IReadOnlyList<string> UntranslatedFor(" + Locale + " locale) =>");
        Line(text, 3, "bundleOf(locale) switch");
        Line(text, 3, "{");
        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            if (dictionary.Bundles[i].File.Untranslated is { Values.Count: > 0 } && !ReferenceEquals(dictionary.Bundles[i], dictionary.Template))
            {
                Line(text, 4, Number(i) + " => untranslatedKeys.Bundle" + Number(i) + ",");
            }
        }

        Line(text, 4, "_ => global::System.Array.Empty<string>(),");
        Line(text, 3, "};");
        foreach (MessageDefinition message in dictionary.Messages)
        {
            Line(text, 0, string.Empty);
            Member(text, message, message.Parts, "virtual", outside, Overflows(dictionary, message));
        }

        Line(text, 0, string.Empty);
        Line(text, 2, "private static " + name + " objectOf(" + LocaleData + " tables) => objects.GetValue(tables, static t => create(t));");
        Line(text, 0, string.Empty);
        Line(text, 2, "private static " + name + " create(" + LocaleData + " tables) =>");
        Line(text, 3, "bundleOf(tables.Locale) switch");
        Line(text, 3, "{");
        int template = dictionary.Bundles.IndexOf(dictionary.Template);
        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            if (i != template)
            {
                Line(text, 4, Number(i) + " => new " + ClassOf(dictionary, dictionary.Bundles[i]) + "(tables),");
            }
        }

        Line(text, 4, "_ => new " + ClassOf(dictionary, dictionary.Template) + "(tables),");
        Line(text, 3, "};");
        Line(text, 0, string.Empty);
        BundleOf(text, dictionary, template);
        Line(text, 0, string.Empty);
        SupportedList(text, dictionary);
        UntranslatedLists(text, dictionary);
        Line(text, 1, "}");
        OutsideClass(text, outside);
        return text.ToString();
    }

    // The search of a locale's bundle (design §4.11, "束を探す順"): the locale with its likely script, then its region, its script, its
    // language, and the template. A bundle's locale is compared with its own likely script, as the generator found it.
    private static void BundleOf(StringBuilder text, MessageDictionary dictionary, int template)
    {
        Line(text, 2, "private static int bundleOf(" + Locale + " locale)");
        Line(text, 2, "{");
        Line(text, 3, Locale + " likely = locale.WithLikelyScript();");
        Line(text, 3, "string language = likely.Language;");
        Line(text, 3, "string? script = likely.Script;");
        Line(text, 3, "string? region = likely.Region;");
        var steps = new List<(int Index, string Condition)>();
        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            Bundle bundle = dictionary.Bundles[i];
            if (bundle.IsRegion)
            {
                steps.Add(
                    (
                        i,
                        "language == "
                            + Quote(bundle.Key.Language)
                            + " && script == "
                            + QuoteOrNull(bundle.Key.Script)
                            + " && region == "
                            + Quote(bundle.Key.Region!)
                    )
                );
            }
        }

        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            Bundle bundle = dictionary.Bundles[i];
            if (!bundle.IsRegion && !bundle.IsLanguage)
            {
                steps.Add((i, "language == " + Quote(bundle.Key.Language) + " && script == " + Quote(bundle.Key.Script!)));
            }
        }

        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            Bundle bundle = dictionary.Bundles[i];
            if (bundle.IsLanguage)
            {
                steps.Add((i, "language == " + Quote(bundle.Locale.Language)));
            }
        }

        foreach ((int index, string condition) in steps)
        {
            Line(text, 3, "if (" + condition + ")");
            Line(text, 3, "{");
            Line(text, 4, "return " + Number(index) + ";");
            Line(text, 3, "}");
            Line(text, 0, string.Empty);
        }

        Line(text, 3, "return " + Number(template) + ";");
        Line(text, 2, "}");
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

    // The lists of UntranslatedFor, in a class of their own so that they stay in a NativeAOT binary only when it is called.
    private static void UntranslatedLists(StringBuilder text, MessageDictionary dictionary)
    {
        var lines = new List<string>();
        for (int i = 0; i < dictionary.Bundles.Count; i++)
        {
            Bundle bundle = dictionary.Bundles[i];
            if (bundle.File.Untranslated is { Values.Count: > 0 } list && !ReferenceEquals(bundle, dictionary.Template))
            {
                lines.Add(
                    "public static readonly global::System.Collections.ObjectModel.ReadOnlyCollection<string> Bundle"
                        + Number(i)
                        + " = new(new string[] { "
                        + string.Join(", ", list.Values.Select(Quote))
                        + " });"
                );
            }
        }

        if (lines.Count == 0)
        {
            return;
        }

        Line(text, 0, string.Empty);
        Line(text, 2, "private static class untranslatedKeys");
        Line(text, 2, "{");
        foreach (string line in lines)
        {
            Line(text, 3, line);
        }

        Line(text, 2, "}");
    }

    private static string Subclass(MessageDictionary dictionary, Bundle bundle)
    {
        string name = ClassOf(dictionary, bundle);
        string parent = bundle.Parent is null ? dictionary.Name : ClassOf(dictionary, bundle.Parent);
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
        string header =
            "internal " + (bundle.HasChildren ? string.Empty : "sealed ") + "class " + name + "(" + LocaleData + " tables) : " + parent + "(tables)";

        // The template's messages are the base's own; a template of a region or a script derives from its language, and overrides
        // every message back.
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

        if (overrides.Count == 0)
        {
            Line(text, 1, header + ";");
        }
        else
        {
            Line(text, 1, header);
            Line(text, 1, "{");
            for (int i = 0; i < overrides.Count; i++)
            {
                if (i > 0)
                {
                    Line(text, 0, string.Empty);
                }

                Member(text, overrides[i].Message, overrides[i].Parts, "override", outside, []);
            }

            Line(text, 1, "}");
        }

        OutsideClass(text, outside);
        return text.ToString();
    }

    // The members of a message: a property for one with no parameter; else a method that makes a string, and one of the same name
    // that writes into a text node's writer, with the writer first (design §4.11, "書き手の版の名前").
    private static void Member(
        StringBuilder text,
        MessageDefinition message,
        List<MessagePart> parts,
        string modifier,
        Outside outside,
        List<string> overflows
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
        string parameters = string.Join(", ", message.Parameters.Select(static p => p.Type.Type + " " + Identifier(p.Name)));
        if (isBase)
        {
            Summary(text, message);
            Parameters(text, message);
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
        Statements(text, 3, parts, message, new Sink(builder, IsString: true, outside));
        Line(text, 3, "return " + builder + ".ToStringAndClear();");
        Line(text, 2, "}");
        Line(text, 0, string.Empty);
        if (isBase)
        {
            Summary(text, message);
            Line(text, 2, "/// <param name=\"" + writer + "\">The writer of the text node.</param>");
            Parameters(text, message);
            Exception(text, overflows);
        }
        else
        {
            Line(text, 2, "/// <inheritdoc/>");
        }

        Line(text, 2, "public " + modifier + " void " + message.Member + "(ref " + Writer + " " + writer + ", " + parameters + ")");
        Line(text, 2, "{");
        Statements(text, 3, parts, message, new Sink(writer, IsString: false, outside));
        Line(text, 2, "}");
    }

    private static void Statements(StringBuilder text, int depth, List<MessagePart> parts, MessageDefinition message, Sink sink)
    {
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
                    if (parameter.Type.IsNumber)
                    {
                        // A number with no format is written with the locale's decimal format (design §4.11, "書式を書かない数の差し込み").
                        value = "this.Tables.DecimalFormat.Of(" + value + ")";
                    }

                    Line(
                        text,
                        depth,
                        sink.IsString ? sink.Name + ".AppendFormatted(" + value + ");" : WriteCall + "(ref " + sink.Name + ", " + value + ");"
                    );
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
                    Line(
                        text,
                        depth,
                        sink.IsString ? sink.Name + ".AppendFormatted(" + number + ");" : WriteCall + "(ref " + sink.Name + ", " + number + ");"
                    );
                    break;
                case PluralPart plural:
                    Plural(text, depth, plural, message, sink);
                    break;
            }
        }
    }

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

    private static void Parameters(StringBuilder text, MessageDefinition message)
    {
        foreach (MessageParameter parameter in message.Parameters)
        {
            Line(text, 2, "/// <param name=\"" + parameter.Name + "\">The placeholder <c>" + parameter.Name + "</c>.</param>");
        }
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
                    plural.Name == name
                    && plural.Offset != 0
                    && plural.Cases.Any(static c => c.Category is not null && c.Category != "other")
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

    private static string ClassOf(MessageDictionary dictionary, Bundle bundle) => dictionary.Name + bundle.Locale.Name;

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

    // Where a member's statements write: a string handler, or a text node's writer.
    private readonly record struct Sink(string Name, bool IsString, Outside Outside);

    // The file-local class of the differences outside of a long, with a name that no placeholder of the dictionary has (a member's
    // parameter would hide it), and the methods the file's members call.
    private sealed class Outside(MessageDictionary dictionary)
    {
        public string Name { get; } =
            Unique("outsideOfLong", [.. dictionary.Messages.SelectMany(static m => m.Parameters).Select(static p => p.Name)]);

        public HashSet<string> Methods { get; } = new(StringComparer.Ordinal);
    }
}
