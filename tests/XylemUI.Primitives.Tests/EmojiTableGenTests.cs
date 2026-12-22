using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace XylemUI.Primitives.Tests;

// The generator of the emoji picker's tables, tools/EmojiTableGen (row B8, design §13.1, "絵文字の選択"), run on a list of four emoji and
// a small zip of the json-full shape that the tests make: the groups, the skin tones, the names each locale adds to its parent's, and
// what stops it. The tables it wrote from the real files are read in EmojiTableTests and shown in EmojiPickerTests.
public sealed class EmojiTableGenTests : IDisposable
{
    private const string List =
        "# Version: 18.0\n"
        + "# group: Smileys & Emotion\n"
        + "1F600 ; fully-qualified # x E1.0 grinning face\n"
        + "263A FE0F ; fully-qualified # x E0.6 smiling face\n"
        + "263A ; unqualified # x E0.6 smiling face\n"
        + "# group: People & Body\n"
        + "1F44B ; fully-qualified # x E0.6 waving hand\n"
        + "1F44B 1F3FB ; fully-qualified # x E1.0 waving hand: light skin tone\n"
        + "1F44B 1F3FC ; fully-qualified # x E1.0 waving hand: medium-light skin tone\n"
        + "1F44B 1F3FD ; fully-qualified # x E1.0 waving hand: medium skin tone\n"
        + "1F44B 1F3FE ; fully-qualified # x E1.0 waving hand: medium-dark skin tone\n"
        + "1F44B 1F3FF ; fully-qualified # x E1.0 waving hand: dark skin tone\n"
        + "# group: Component\n"
        + "1F3FB ; component # x E1.0 light skin tone\n"
        + "# group: Flags\n"
        + "1F3C1 ; fully-qualified # x E0.6 chequered flag\n";

    private const string EnglishGroups = "smiley or person|animal or nature|food & drink|travel or place|activity|object|symbol|flags";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xylem-emoji-" + Guid.NewGuid().ToString("N"));

    // The zip's files by path. ja names the hand alone; de names the face and the flag; de-CH says de's name of the face again.
    private readonly Dictionary<string, string> _zip = new(StringComparer.Ordinal)
    {
        ["LICENSE"] = "UNICODE LICENSE V3\n",
        ["cldr-core/package.json"] = "{ \"version\": \"49.0.0\" }",
        ["cldr-core/supplemental/parentLocales.json"] = "{ \"supplemental\": { \"parentLocales\": { \"parentLocale\": { } } } }",
        ["cldr-core/supplemental/likelySubtags.json"] =
            "{ \"supplemental\": { \"likelySubtags\": { \"de\": \"de-Latn-DE\", \"ja\": \"ja-Jpan-JP\" } } }",
        ["cldr-core/supplemental/aliases.json"] = "{ \"supplemental\": { \"metadata\": { \"alias\": { \"languageAlias\": { } } } } }",
        [Annotations("en")] = Annotation(
            ("\U0001F600", "grinning face", "face|grin"),
            ("\u263A", "smiling face", "face"),
            ("\U0001F44B", "waving hand", "hand|wave"),
            ("\U0001F3C1", "chequered flag", "racing"),
            ("\U0001F3FB", "light skin tone", string.Empty),
            ("\U0001F3FC", "medium-light skin tone", string.Empty),
            ("\U0001F3FD", "medium skin tone", string.Empty),
            ("\U0001F3FE", "medium-dark skin tone", string.Empty),
            ("\U0001F3FF", "dark skin tone", string.Empty)
        ),
        [Annotations("ja")] = Annotation(("\U0001F44B", "手を振る", "手")),
        [Annotations("de")] = Annotation(("\U0001F600", "grinsendes Gesicht", "lol"), ("\U0001F3C1", "Zielflagge", string.Empty)),
        [Annotations("de-CH")] = Annotation(("\U0001F600", "grinsendes Gesicht", "lol")),
        [Labels("en")] = Label("en", EnglishGroups),
        [Labels("ja")] = Label("ja", "スマイリーと人々|動物と自然|食事と飲み物|旅行と場所|アクティビティ|物|記号|旗"),
        [Labels("de")] = Label("de", EnglishGroups),
        [Labels("de-CH")] = Label("de-CH", EnglishGroups),
    };

    public EmojiTableGenTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_root, "arb"));
        foreach (string locale in (string[])["de", "de_CH", "ja", "xx"])
        {
            File.WriteAllText(Path.Combine(_root, "arb", "primitives_" + locale + ".arb"), "{ }");
        }
    }

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>
    /// The table has the fully qualified emoji with no skin tone, in the file's order, the first two groups in one, and where the
    /// skin tones go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the tests: two faces, a hand with its five skin tones, and a flag.
    ///
    /// Steps:
    /// - Run the tool; read EmojiTable.g.cs.
    ///
    /// Expected:
    /// - Four emoji in two groups, the first from 0 to 3; the starts 0, 2, 4, and 6 times 4, the hand's with 1 for a tone after its
    ///   first scalar, and the end, 8 times 4.
    /// </remarks>
    [Fact]
    public void Tool_WritesTheList()
    {
        (int exitCode, string output) = Run();
        string table = Generated("XylemUI.Primitives/Emoji/EmojiTable.g.cs");

        Assert.True(exitCode == 0, output);
        Assert.Contains("public const int Count = 4;", table, StringComparison.Ordinal);
        Assert.Contains("GroupStarts => [0, 3, 4];", table, StringComparison.Ordinal);
        Assert.Contains("        \"\U0001F600\u263A\uFE0F\U0001F44B\" +\n        \"\U0001F3C1\";\n", table, StringComparison.Ordinal);
        Assert.Contains("        0, 8, 17, 24, 32,\n", table, StringComparison.Ordinal);
    }

    /// <summary>
    /// A locale's table has what the locale says and marks the rest inherited; a locale that says nothing its parent does not takes
    /// its parent's table, and one CLDR has nothing for takes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The zip of the tests; the locales de, de_CH, ja, and xx of the primitives' strings.
    ///
    /// Steps:
    /// - Run the tool; read the files of the translations.
    ///
    /// Expected:
    /// - EmojiNamesDe, EmojiNamesJa, and the strings' file alone. The strings of de and de-CH return de's names, ja's return ja's,
    ///   and xx's are not in the file. ja's names are 0 (inherited) but for the third emoji's, whose word is the second; its search
    ///   words are inherited but for the third's one, the first word. ja's groups have its names, and de's, which are CLDR's English
    ///   ones, are inherited.
    /// </remarks>
    [Fact]
    public void Tool_WritesWhatEachLocaleSays()
    {
        (int exitCode, string output) = Run();
        string folder = Path.Combine(_root, "out", "src", "XylemUI.Primitives.Translations", "Emoji");
        string strings = Generated("XylemUI.Primitives.Translations/Emoji/PrimitiveStrings.EmojiNames.g.cs");
        string ja = Generated("XylemUI.Primitives.Translations/Emoji/EmojiNamesJa.g.cs");

        Assert.True(exitCode == 0, output);
        Assert.Equal(
            ["EmojiNamesDe.g.cs", "EmojiNamesJa.g.cs", "PrimitiveStrings.EmojiNames.g.cs"],
            Directory.EnumerateFiles(folder).Select(static path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)
        );
        Assert.Contains(Override("PrimitiveStringsDe", "EmojiNamesDe"), strings, StringComparison.Ordinal);
        Assert.Contains(Override("PrimitiveStringsDeCH", "EmojiNamesDe"), strings, StringComparison.Ordinal);
        Assert.Contains(Override("PrimitiveStringsJa", "EmojiNamesJa"), strings, StringComparison.Ordinal);
        Assert.DoesNotContain("PrimitiveStringsXx", strings, StringComparison.Ordinal);
        Assert.Contains("        \"     \\\"            \"u8;\n", ja, StringComparison.Ordinal);
        Assert.Contains("        \"~~!  ~\"u8;\n", ja, StringComparison.Ordinal);
        Assert.Contains("        \"\"\"\n        手\n        手を振る\n        \"\"\"u8;\n", ja, StringComparison.Ordinal);
        Assert.Contains("\"スマイリーと人々|動物と自然|", ja, StringComparison.Ordinal);
        Assert.Contains("Groups => \"\"u8;", Generated("XylemUI.Primitives.Translations/Emoji/EmojiNamesDe.g.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Both projects get the data's license, and a second run writes the same bytes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of the tests.
    ///
    /// Steps:
    /// - Run the tool twice; read every file after each run.
    ///
    /// Expected:
    /// - LICENSE-Unicode.txt beside both projects with the zip's LICENSE; the same files and bytes after both.
    /// </remarks>
    [Fact]
    public void Tool_WritesTheLicenseAndTheSameBytesAgain()
    {
        (int first, string output) = Run();
        (string, string)[] once = All();
        (int second, string again) = Run();

        Assert.True(first == 0, output);
        Assert.True(second == 0, again);
        Assert.Equal("UNICODE LICENSE V3\n", Generated("XylemUI.Primitives/LICENSE-Unicode.txt"));
        Assert.Equal("UNICODE LICENSE V3\n", Generated("XylemUI.Primitives.Translations/LICENSE-Unicode.txt"));
        Assert.Equal(once, All());

        (string, string)[] All() =>
            [
                .. Directory
                    .EnumerateFiles(Path.Combine(_root, "out"), "*", SearchOption.AllDirectories)
                    .Order(StringComparer.Ordinal)
                    .Select(static path => (path, File.ReadAllText(path))),
            ];
    }

    /// <summary>
    /// The tool stops, and writes nothing, on a file that is not the lock's, on an emoji with no English name, and on a skin tone in a
    /// place it does not know.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of the tests, with the change of the case.
    ///
    /// Steps:
    /// - Run the tool.
    ///
    /// Expected:
    /// - Exit code 1, a message that names the trouble, and no output folder.
    /// </remarks>
    /// <param name="change">What differs.</param>
    /// <param name="message">What the message has.</param>
    [Theory]
    [InlineData("another file", "(the emoji-test line)")]
    [InlineData("no name", "1 emoji have no English name")]
    [InlineData("a tone elsewhere", "go to a place the tool does not know")]
    public void Tool_StopsOnDataItDoesNotKnow(string change, string message)
    {
        string list = change switch
        {
            "no name" => List + "1F3F4 ; fully-qualified # x E1.0 black flag\n",
            "a tone elsewhere" => List + "1F3C1 1F3FB ; fully-qualified # x E1.0 x\n",
            _ => List,
        };

        (int exitCode, string output) = Run(list, change == "another file");

        Assert.Equal(1, exitCode);
        Assert.Contains(message, output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
    }

    private static string Annotations(string tag) => "cldr-annotations-full/annotations/" + tag + "/annotations.json";

    private static string Labels(string tag) => "cldr-misc-full/main/" + tag + "/characterLabels.json";

    private static string Annotation(params (string Emoji, string Name, string Words)[] entries) =>
        "{ \"annotations\": { \"annotations\": { "
        + string.Join(
            ", ",
            entries.Select(static e =>
                "\""
                + e.Emoji
                + "\": { \"default\": ["
                + string.Join(", ", e.Words.Split('|').Select(static w => "\"" + w + "\""))
                + "], \"tts\": [\""
                + e.Name
                + "\"] }"
            )
        )
        + " } } }";

    private static string Label(string tag, string groups)
    {
        string[] keys = ["smileys_people", "animals_nature", "food_drink", "travel_places", "activities", "objects", "symbols", "flags"];
        return "{ \"main\": { \""
            + tag
            + "\": { \"characterLabelPatterns\": { \"category-list\": \"{0}: {1}\" }, \"characterLabels\": { "
            + string.Join(", ", keys.Zip(groups.Split('|'), static (key, name) => "\"" + key + "\": \"" + name + "\""))
            + " } } } }";
    }

    private static string Override(string strings, string names) =>
        "public partial class " + strings + "\n{\n    /// <inheritdoc/>\n    internal override EmojiNames EmojiNames => " + names + ".Instance;\n}\n";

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

    private string Generated(string path) => File.ReadAllText(Path.Combine(_root, "out", "src", path));

    // Writes the list, the zip, and the lock of both, and runs the tool on them; other: the lock pins another list.
    private (int ExitCode, string Output) Run(string list = List, bool other = false)
    {
        string listPath = Path.Combine(_root, "emoji-test.txt");
        string zipPath = Path.Combine(_root, "cldr.zip");
        string lockPath = Path.Combine(_root, "versions.lock");
        File.WriteAllText(listPath, list);
        File.Delete(zipPath);
        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach ((string path, string text) in _zip)
            {
                ZipArchiveEntry entry = zip.CreateEntry(path);

                // The same bytes in each run: the tool writes the zip's hash into the tables.
                entry.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(text);
            }
        }

        string listHash = other ? new string('0', 64) : Hash(listPath);
        File.WriteAllText(
            lockPath,
            "emoji-test 18.0.0 " + listHash + " https://example.invalid/a\ncldr-json 49.0.0 " + Hash(zipPath) + " https://example.invalid/b\n"
        );
        return Tool(
            "--list",
            listPath,
            "--zip",
            zipPath,
            "--lock",
            lockPath,
            "--arb",
            Path.Combine(_root, "arb"),
            "--out",
            Path.Combine(_root, "out")
        );

        static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    }

    private static (int ExitCode, string Output) Tool(params string[] arguments)
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(Path.Combine(RepositoryRoot(), "tools", "EmojiTableGen", "bin", Configuration, "net10.0", "EmojiTableGen.dll"));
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
}
