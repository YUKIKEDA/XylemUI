using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace XylemUI.Primitives.Tests;

// The import tool of the primitives' translations, tools/FlutterArbImport (row LC4, design §4.11, "取り込みの道具"), run on Flutter
// files that the tests make: it writes the keys the template marks from the marked group, turns $name into {name} and suffixed
// plurals into ICU plurals, keeps the keys written by hand, writes the keys in the order of their names and no
// @@x-xylem-untranslated (the generator finds the untranslated keys, design §4.11, "未翻訳の一覧を求める"), leaves out Pashto's copies
// of the English, writes a region or a script only where it differs, and stops on a file whose SHA-256 is not the list's and on a key written by hand
// that the template marks, unless the key says it replaces Flutter's text. The files it wrote from Flutter 3.47.8 are read by the generator in the build of
// XylemUI.Primitives.Translations, and shown in PrimitiveTranslationsTests.
public sealed class FlutterArbImportTests : IDisposable
{
    private const string Commit = "737ba8f885dc774b53b442759999a312c9461e4e";
    private const string L10n = "packages/flutter_localizations/lib/src/l10n/";

    // The template: copyButtonLabel and the plural rowCount from material, pageInfo from widgets, keyboardKeyEnter written by hand.
    private const string Template =
        "{\n"
        + "  \"copyButtonLabel\": \"Copy\",\n"
        + "  \"@copyButtonLabel\": {\"x-xylem-flutter\": \"material\"},\n"
        + "  \"rowCount\": \"{count, plural, =1 {1 row} other {{count} rows}}\",\n"
        + "  \"@rowCount\": {\"x-xylem-flutter\": \"material\", \"placeholders\": {\"count\": {\"type\": \"int\"}}},\n"
        + "  \"pageInfo\": \"{first} of {total}\",\n"
        + "  \"@pageInfo\": {\"x-xylem-flutter\": \"widgets\"},\n"
        + "  \"keyboardKeyEnter\": \"Enter\"\n"
        + "}\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xylem-flutter-arb-" + Guid.NewGuid().ToString("N"));

    // Flutter's files of the tests, by name: the English, a language with a translation of each kind, Pashto with copies of the
    // English, regions that differ and that do not, and the regions of Chinese that Flutter reads as Hant.
    private readonly Dictionary<string, string> _flutter = new(StringComparer.Ordinal)
    {
        ["material_en.arb"] =
            "{\"copyButtonLabel\": \"Copy\", \"rowCountOne\": \"1 row\", \"rowCountOther\": \"$count rows\", "
            + "\"@rowCount\": {\"description\": \"Rows.\", \"plural\": \"count\"}}",
        ["widgets_en.arb"] = "{\"pageInfo\": \"$first of ${total}\"}",
        ["material_ja.arb"] = "{\"copyButtonLabel\": \"コピー\", \"rowCountOther\": \"$count 行\"}",
        ["widgets_ja.arb"] = "{\"pageInfo\": \"$first/${total}件 'x' {y} # $ 5\"}",
        ["material_ru.arb"] =
            "{\"copyButtonLabel\": \"Копировать\", \"rowCountOne\": \"$count строка\", \"rowCountFew\": \"$count строки\", "
            + "\"rowCountOther\": \"$count строк #\"}",
        ["widgets_ru.arb"] = "{\"pageInfo\": \"$first из $total\"}",
        ["material_ps.arb"] = "{\"copyButtonLabel\": \"Copy\", \"rowCountOne\": \"1 row\", \"rowCountOther\": \"$count rows\"}",
        ["widgets_ps.arb"] = "{\"pageInfo\": \"$first له $total\"}",
        ["material_es.arb"] = "{\"copyButtonLabel\": \"Copiar\", \"rowCountOne\": \"1 fila\", \"rowCountOther\": \"$count filas\"}",
        ["widgets_es.arb"] = "{\"pageInfo\": \"$first de $total\"}",
        ["material_es_AR.arb"] = "{\"copyButtonLabel\": \"Copiá\", \"rowCountOne\": \"1 fila\", \"rowCountOther\": \"$count filas\"}",
        ["widgets_es_AR.arb"] = "{\"pageInfo\": \"$first de $total\"}",
        ["material_es_MX.arb"] = "{\"copyButtonLabel\": \"Copiar\"}",
        ["material_en_GB.arb"] = "{\"copyButtonLabel\": \"Copy\"}",
        ["widgets_en_GB.arb"] = "{\"pageInfo\": \"$first out of $total\"}",
        ["material_zh.arb"] = "{\"copyButtonLabel\": \"复制\"}",
        ["widgets_zh.arb"] = "{\"pageInfo\": \"第 $first 页，共 $total 页\"}",
        ["material_zh_HK.arb"] = "{\"copyButtonLabel\": \"複製\"}",
        ["widgets_zh_HK.arb"] = "{\"pageInfo\": \"第 $first 頁，共 $total 頁\"}",
        ["material_zh_TW.arb"] = "{\"copyButtonLabel\": \"複製\"}",
        ["widgets_zh_TW.arb"] = "{\"pageInfo\": \"第 $first 頁/共 $total 頁\"}",
        ["LICENSE"] = "Copyright 2014 The Flutter Authors. All rights reserved.\n",
    };

    public FlutterArbImportTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "source"));
        Directory.CreateDirectory(Path.Combine(_root, "out", "src", "XylemUI.Primitives", "l10n"));
        Directory.CreateDirectory(Path.Combine(_root, "out", "src", "XylemUI.Primitives.Translations", "l10n"));
        File.WriteAllText(Path.Combine(_root, "out", "src", "XylemUI.Primitives", "l10n", "primitives_en.arb"), Template);
    }

    private string Translations => Path.Combine(_root, "out", "src", "XylemUI.Primitives.Translations");

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>
    /// The tool writes each marked key from its group's file of the locale, in ICU's syntax, keeps the keys written by hand, writes
    /// the keys in the ordinal order of their names, not the template's, and writes no <c>@@x-xylem-untranslated</c>, dropping the
    /// list a file has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Flutter files and the template of this class, whose keys are copyButtonLabel, rowCount, pageInfo, and keyboardKeyEnter in
    ///   that order; primitives_ja.arb with an @@x-xylem-untranslated that an earlier run wrote, keyboardKeyEnter written by hand
    ///   (with its description), and oldKey, which an earlier run took from material.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - It ends with 0. primitives_ja.arb is, byte for byte, in the order of the names: copyButtonLabel コピー with x-xylem-flutter,
    ///   keyboardKeyEnter with its description, pageInfo with $first and ${total} as {first} and {total}, an apostrophe doubled, the
    ///   curly brackets quoted, # and a $ before no name as they are, and rowCount with ja's one category (other), each with
    ///   x-xylem-flutter; no oldKey, and no @@x-xylem-untranslated.
    /// - ru's rowCount has =1 for Flutter's One form, ru's categories one, few, many (with the Other form, which ru's file has no Many
    ///   form for), and other, with # quoted; ru, which does not have keyboardKeyEnter, has no @@x-xylem-untranslated either.
    /// - LICENSE-Flutter.txt is Flutter's LICENSE.
    /// </remarks>
    [Fact]
    public void Tool_WritesTheMarkedKeysAndKeepsTheHandWrittenOnes()
    {
        string before =
            "{\n  \"@@x-xylem-untranslated\": [\"rowCount\"],\n  \"oldKey\": \"x\",\n  \"@oldKey\": {\"x-xylem-flutter\": \"material\"},\n  \"keyboardKeyEnter\": \"Enter\",\n"
            + "  \"@keyboardKeyEnter\": {\"description\": \"By hand.\"}\n}\n";
        string expected =
            "{\n"
            + "  \"copyButtonLabel\": \"コピー\",\n"
            + "  \"@copyButtonLabel\": {\"x-xylem-flutter\": \"material\"},\n"
            + "  \"keyboardKeyEnter\": \"Enter\",\n"
            + "  \"@keyboardKeyEnter\": {\"description\": \"By hand.\"},\n"
            + "  \"pageInfo\": \"{first}/{total}件 ''x'' '{'y'}' # $ 5\",\n"
            + "  \"@pageInfo\": {\"x-xylem-flutter\": \"widgets\"},\n"
            + "  \"rowCount\": \"{count, plural, other {{count} 行}}\",\n"
            + "  \"@rowCount\": {\"x-xylem-flutter\": \"material\"}\n"
            + "}\n";
        File.WriteAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb"), before);

        (int exitCode, string output) = Run();

        Assert.True(exitCode == 0, output);
        Assert.Equal(expected, File.ReadAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb")));
        Dictionary<string, JsonElement> ru = Read("ru");
        Assert.Equal(
            "{count, plural, =1 {{count} строка} one {{count} строка} few {{count} строки} many {{count} строк '#'} other {{count} строк '#'}}",
            ru["rowCount"].GetString()
        );
        Assert.DoesNotContain("@@x-xylem-untranslated", ru.Keys);
        Assert.Equal(_flutter["LICENSE"], File.ReadAllText(Path.Combine(Translations, "LICENSE-Flutter.txt")));
    }

    /// <summary>
    /// Pashto's values that are Flutter's English are no translation: the tool leaves them out, so that they fall back to the English
    /// and the generator finds them untranslated; its other values are taken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - material_ps.arb with copyButtonLabel and both forms of rowCount as in material_en.arb; widgets_ps.arb with its own pageInfo.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - primitives_ps.arb has pageInfo alone, with no @@x-xylem-untranslated.
    /// </remarks>
    [Fact]
    public void Tool_OfPashto_LeavesOutTheCopiesOfTheEnglish()
    {
        (int exitCode, string output) = Run();

        Assert.True(exitCode == 0, output);
        Dictionary<string, JsonElement> ps = Read("ps");
        Assert.Equal(["pageInfo", "@pageInfo"], ps.Keys);
        Assert.Equal("{first} له {total}", ps["pageInfo"].GetString());
    }

    /// <summary>
    /// A region or a script writes the values that differ from its language's, and is not written when it would find the same values
    /// without its file; zh_Hant is made from the first region of Hant, as Flutter's tool makes it. No file lists untranslated keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - es and es_AR (a different copyButtonLabel), es_MX (the same values as es); en_GB (a different pageInfo); zh, zh_HK, and
    ///   zh_TW (a pageInfo different from zh_HK's); a primitives_es_MX.arb that an earlier run wrote.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - The files are those of en_GB, es, es_AR, ja, ps, ru, zh, zh_Hant, and zh_TW; primitives_es_MX.arb is deleted.
    /// - es_AR has copyButtonLabel alone; es's rowCount has es's categories one, many, and other.
    /// - en_GB has pageInfo alone.
    /// - zh_Hant has zh_HK's copyButtonLabel and pageInfo; zh_TW has its copyButtonLabel (which differs from zh's, not from
    ///   zh_Hant's) and its pageInfo.
    /// - No file has @@x-xylem-untranslated.
    /// </remarks>
    [Fact]
    public void Tool_WritesARegionOnlyWhereItDiffers()
    {
        File.WriteAllText(
            Path.Combine(Translations, "l10n", "primitives_es_MX.arb"),
            "{\n  \"copyButtonLabel\": \"Copiar\",\n  \"@copyButtonLabel\": {\"x-xylem-flutter\": \"material\"}\n}\n"
        );

        (int exitCode, string output) = Run();

        Assert.True(exitCode == 0, output);
        Assert.Equal(
            [
                "primitives_en_GB.arb",
                "primitives_es.arb",
                "primitives_es_AR.arb",
                "primitives_ja.arb",
                "primitives_ps.arb",
                "primitives_ru.arb",
                "primitives_zh.arb",
                "primitives_zh_Hant.arb",
                "primitives_zh_TW.arb",
            ],
            Directory.EnumerateFiles(Path.Combine(Translations, "l10n")).Select(Path.GetFileName).Order(StringComparer.Ordinal)
        );
        Dictionary<string, JsonElement> esAr = Read("es_AR");
        Assert.Equal(["copyButtonLabel", "@copyButtonLabel"], esAr.Keys);
        Assert.Equal("{count, plural, =1 {1 fila} one {1 fila} many {{count} filas} other {{count} filas}}", Read("es")["rowCount"].GetString());
        Dictionary<string, JsonElement> enGb = Read("en_GB");
        Assert.Equal(["pageInfo", "@pageInfo"], enGb.Keys);
        Dictionary<string, JsonElement> hant = Read("zh_Hant");
        Assert.Equal("複製", hant["copyButtonLabel"].GetString());
        Assert.Equal("第 {first} 頁，共 {total} 頁", hant["pageInfo"].GetString());
        Dictionary<string, JsonElement> tw = Read("zh_TW");
        Assert.Equal("複製", tw["copyButtonLabel"].GetString());
        Assert.Equal("第 {first} 頁/共 {total} 頁", tw["pageInfo"].GetString());
        Assert.All(Directory.EnumerateFiles(Path.Combine(Translations, "l10n")), file =>
            Assert.DoesNotContain("@@x-xylem-untranslated", File.ReadAllText(file), StringComparison.Ordinal)
        );
    }

    /// <summary>
    /// Two runs write the same bytes: the second keeps what the first wrote by hand and rewrites what it took.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - primitives_ja.arb with keyboardKeyEnter written by hand.
    ///
    /// Steps:
    /// - Run the tool twice.
    ///
    /// Expected:
    /// - Every file is the same after the second run as after the first.
    /// </remarks>
    [Fact]
    public void Tool_RunTwice_WritesTheSameBytes()
    {
        File.WriteAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb"), "{\n  \"keyboardKeyEnter\": \"Enter\"\n}\n");

        Assert.Equal(0, Run().ExitCode);
        Dictionary<string, byte[]> first = Directory
            .EnumerateFiles(Translations, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllBytes);
        Assert.Equal(0, Run().ExitCode);

        Assert.Equal(first.Keys.Order(), Directory.EnumerateFiles(Translations, "*", SearchOption.AllDirectories).Order());
        foreach ((string file, byte[] bytes) in first)
        {
            Assert.Equal(bytes, File.ReadAllBytes(file));
        }
    }

    /// <summary>
    /// A file whose SHA-256 is not the list's stops the tool before it writes anything.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list pins material_ja.arb, and the source has another text in it.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - It ends with 1, naming material_ja.arb and both SHA-256 values; the translations' folder stays empty and no license is
    ///   written.
    /// </remarks>
    [Fact]
    public void Tool_AFileWithAnotherSha256_Stops()
    {
        string list = Pins();
        _flutter["material_ja.arb"] = "{\"copyButtonLabel\": \"複写\"}";
        Write();
        string actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_flutter["material_ja.arb"])));

        (int exitCode, string output) = Tool("--source", Path.Combine(_root, "source"), "--lock", list, "--out", Path.Combine(_root, "out"));

        Assert.Equal(1, exitCode);
        Assert.Contains(L10n + "material_ja.arb has SHA-256 " + actual + ", not ", output, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(Translations, "*", SearchOption.AllDirectories));
    }

    /// <summary>
    /// A key written by hand that the template now takes from Flutter, without x-xylem-replaces-flutter, stops the tool: a person
    /// keeps one of the two, or says why the hand's text replaces Flutter's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - primitives_ja.arb with copyButtonLabel written by hand (no x-xylem-flutter), which the template marks.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - It ends with 1, naming the file and the key; primitives_ja.arb is as it was, and no other file is written.
    /// </remarks>
    [Fact]
    public void Tool_AHandWrittenKeyTheTemplateMarks_Stops()
    {
        const string Hand = "{\n  \"copyButtonLabel\": \"写す\"\n}\n";
        File.WriteAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb"), Hand);

        (int exitCode, string output) = Run();

        Assert.Equal(1, exitCode);
        Assert.Contains("primitives_ja.arb: copyButtonLabel is written by hand", output, StringComparison.Ordinal);
        Assert.Equal(Hand, File.ReadAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb")));
        Assert.Single(Directory.EnumerateFiles(Translations, "*", SearchOption.AllDirectories));
    }

    /// <summary>
    /// A key written by hand in place of Flutter's text, with x-xylem-replaces-flutter, is kept where the template puts it, and the
    /// tool's other keys are written as before: a second run writes the same bytes (fr_CA's Page Up and Page Down, Issue #1058).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - primitives_ja.arb with copyButtonLabel 写す written by hand, with x-xylem-replaces-flutter and its reason, which the template
    ///   marks.
    ///
    /// Steps:
    /// - Run the tool twice.
    ///
    /// Expected:
    /// - Both end with 0. primitives_ja.arb is, byte for byte: copyButtonLabel 写す with its attribute as it was, then pageInfo and
    ///   rowCount from Flutter, in the order of the names; the second run writes the same bytes.
    /// </remarks>
    [Fact]
    public void Tool_AHandWrittenKeyThatReplacesFlutter_IsKept()
    {
        string expected =
            "{\n"
            + "  \"copyButtonLabel\": \"写す\",\n"
            + "  \"@copyButtonLabel\": {\"x-xylem-replaces-flutter\": \"Why.\"},\n"
            + "  \"pageInfo\": \"{first}/{total}件 ''x'' '{'y'}' # $ 5\",\n"
            + "  \"@pageInfo\": {\"x-xylem-flutter\": \"widgets\"},\n"
            + "  \"rowCount\": \"{count, plural, other {{count} 行}}\",\n"
            + "  \"@rowCount\": {\"x-xylem-flutter\": \"material\"}\n"
            + "}\n";
        string path = Path.Combine(Translations, "l10n", "primitives_ja.arb");
        File.WriteAllText(path, "{\n  \"copyButtonLabel\": \"写す\",\n  \"@copyButtonLabel\": {\"x-xylem-replaces-flutter\": \"Why.\"}\n}\n");

        (int first, string output) = Run();
        string once = File.ReadAllText(path);
        (int second, string again) = Run();

        Assert.True(first == 0, output);
        Assert.True(second == 0, again);
        Assert.Equal(expected, once);
        Assert.Equal(expected, File.ReadAllText(path));
    }

    /// <summary>
    /// Where the template says a marked key otherwise than Flutter's English, a region of English does not bring Flutter's English
    /// back: it writes only what Flutter says otherwise in that region (invalidDateRangeLabel, Issue #2094).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template with "Copy it" for copyButtonLabel, which Flutter's English and its en_GB both call "Copy".
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - It ends with 0. primitives_en_GB.arb has pageInfo, which Flutter's en_GB says otherwise, and not copyButtonLabel;
    ///   primitives_ja.arb has copyButtonLabel コピー from Flutter.
    /// </remarks>
    [Fact]
    public void Tool_TheTemplateSaysItOtherwise_ARegionOfEnglishTakesTheTemplates()
    {
        File.WriteAllText(
            Path.Combine(_root, "out", "src", "XylemUI.Primitives", "l10n", "primitives_en.arb"),
            Template.Replace("\"Copy\"", "\"Copy it\"", StringComparison.Ordinal)
        );

        (int exitCode, string output) = Run();

        Assert.True(exitCode == 0, output);
        string british = File.ReadAllText(Path.Combine(Translations, "l10n", "primitives_en_GB.arb"));
        Assert.Contains("pageInfo", british, StringComparison.Ordinal);
        Assert.DoesNotContain("copyButtonLabel", british, StringComparison.Ordinal);
        Assert.Contains("コピー", File.ReadAllText(Path.Combine(Translations, "l10n", "primitives_ja.arb")), StringComparison.Ordinal);
    }

    private static (int ExitCode, string Output) Tool(params string[] arguments)
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        string tool = Path.Combine(RepositoryRoot(), "tools", "FlutterArbImport", "bin", Configuration, "net10.0", "FlutterArbImport.dll");

        // The tool writes UTF-8 to a pipe; without the encodings, the output is read in the console's code page.
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(tool);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }

    // Writes the source files and their list, and runs the tool on them.
    private (int ExitCode, string Output) Run()
    {
        Write();
        return Tool("--source", Path.Combine(_root, "source"), "--lock", Pins(), "--out", Path.Combine(_root, "out"));
    }

    private void Write()
    {
        foreach ((string name, string text) in _flutter)
        {
            File.WriteAllText(Path.Combine(_root, "source", name), text);
        }
    }

    // The list of the files as they are now, at their paths in Flutter's repository.
    private string Pins()
    {
        var text = new StringBuilder("# The files of the tests.\ncommit  " + Commit + "\n");
        foreach ((string name, string content) in _flutter)
        {
            string path = name == "LICENSE" ? name : L10n + name;
            _ = text.Append(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))).Append("  ").Append(path).Append('\n');
        }

        string list = Path.Combine(_root, "flutter-l10n.lock");
        File.WriteAllText(list, text.ToString());
        return list;
    }

    private Dictionary<string, JsonElement> Read(string locale)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Translations, "l10n", "primitives_" + locale + ".arb")));
        return document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());
    }
}
