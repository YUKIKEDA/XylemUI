// Generates the tables of the emoji picker (design §13.1, "絵文字の選択", row B8): the emoji of Unicode's emoji-test.txt with their
// groups and skin tones, and the names and search words CLDR gives them in English and in the locales of the primitives' strings
// (row LC4). The versions, the SHA-256s, and the URLs are the emoji-test and cldr-json lines of vendor/versions.lock.
//
//   dotnet run --project tools/EmojiTableGen -c Release
//
// Downloads each file into vendor/.cache once, and stops when its SHA-256 is not the lock's. Writes src/XylemUI.Primitives/Emoji/*.g.cs,
// src/XylemUI.Primitives.Translations/Emoji/*.g.cs (the ones there before are deleted), and LICENSE-Unicode.txt beside both projects.
// Two runs from the same files write the same bytes. The output is committed; the gate does not run this tool. It runs again when the
// lock's lines change, and when a locale is added to the primitives' translations.
//
// The tests run it on files they make:
//
//   EmojiTableGen --list <emoji-test.txt> --zip <zip> --lock <versions.lock> --arb <directory> --out <directory>
using System.Globalization;
using System.Text;
using XylemUI.Tools.EmojiTableGen;

try
{
    return await Run(args);
}
catch (InvalidDataException exception)
{
    // A file that is not the pinned one, or data the tool does not know how to read: the message names what was found.
    await Console.Error.WriteLineAsync("EmojiTableGen: " + exception.Message);
    return 1;
}

static async Task<int> Run(string[] args)
{
    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (int i = 0; i < args.Length; i += 2)
    {
        if (args[i] is not ("--list" or "--zip" or "--lock" or "--arb" or "--out") || i + 1 == args.Length)
        {
            throw new InvalidDataException(
                "Usage: EmojiTableGen [--list <emoji-test.txt>] [--zip <zip>] [--lock <versions.lock>] [--arb <directory>] [--out <directory>]"
            );
        }

        options[args[i]] = args[i + 1];
    }

    string root = options.Count == 5 ? string.Empty : FindRoot();
    string lockPath = options.GetValueOrDefault("--lock") ?? Path.Combine(root, "vendor", "versions.lock");
    string arbFolder = options.GetValueOrDefault("--arb") ?? Path.Combine(root, "src", "XylemUI.Primitives.Translations", "l10n");
    string cache = Path.Combine(root, "vendor", ".cache");
    var list = PinnedFile.Read(lockPath, "emoji-test");
    var cldr = PinnedFile.Read(lockPath, "cldr-json");
    byte[] listBytes = await list.Load(options.GetValueOrDefault("--list"), Path.Combine(cache, "emoji-test-" + list.Version + ".txt"));
    byte[] zipBytes = await cldr.Load(options.GetValueOrDefault("--zip"), Path.Combine(cache, "cldr-json-" + cldr.Version + ".zip"));

    var emoji = EmojiList.Read(Encoding.UTF8.GetString(listBytes));
    using var annotations = new CldrAnnotations(zipBytes);
    if (!list.Version.StartsWith(emoji.Version, StringComparison.Ordinal) || annotations.Version != cldr.Version)
    {
        throw new InvalidDataException("The files state the versions " + emoji.Version + " and " + annotations.Version + ", not the lock's.");
    }

    var tables = new SortedDictionary<string, NameTable>(StringComparer.Ordinal);
    NameTable english = Add("en", null) ?? throw new InvalidDataException("CLDR has no English names.");
    int unnamed = Items().Count(item => annotations.Of("en", item) is null);
    if (unnamed > 0)
    {
        throw new InvalidDataException(unnamed.ToString(CultureInfo.InvariantCulture) + " emoji have no English name.");
    }

    var strings = new List<(string StringsClass, string Tag)>();
    var without = new List<string>();
    foreach (string path in Directory.EnumerateFiles(arbFolder, "primitives_*.arb").Order(StringComparer.Ordinal))
    {
        string name = Path.GetFileNameWithoutExtension(path)["primitives_".Length..];

        // The nearest locale that says something its parent does not; the English of XylemUI.Primitives when there is none.
        string? tag = null;
        foreach (string at in annotations.ChainOf(name.Replace('_', '-')).Reverse())
        {
            if (tables.ContainsKey(at) || Add(at, tag) is not null)
            {
                tag = at;
            }
        }

        if (tag is null or "en")
        {
            without.Add(name);
        }
        else
        {
            strings.Add(("PrimitiveStrings" + string.Concat(name.Split('_').Select(static s => char.ToUpperInvariant(s[0]) + s[1..])), tag));
        }
    }

    _ = tables.Remove("en");
    new Output(list, cldr, annotations.License).Write(options.GetValueOrDefault("--out") ?? root, emoji, english, [.. tables.Values], strings);
    Console.WriteLine(
        "emoji: "
            + Number(emoji.Emoji.Count)
            + " in "
            + Number(emoji.Groups.Count)
            + " groups, "
            + Number(emoji.Emoji.Count(static e => e.Tones != EmojiList.NoTones))
            + " with skin tones; names: English and "
            + Number(tables.Count)
            + " tables for "
            + Number(strings.Count)
            + " locales; English alone: "
            + string.Join(", ", without)
    );
    return 0;

    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    IEnumerable<string> Items() => emoji.Emoji.Select(static e => e.Text).Concat(EmojiList.SkinTones);

    // Makes the table of a locale under its parent's, or none when it says nothing its parent does not.
    NameTable? Add(string tag, string? parent)
    {
        IReadOnlyList<string> inherited = parent is null ? [] : annotations.ChainOf(parent);
        Annotation?[] said =
        [
            .. Items()
                .Select(item =>
                {
                    Annotation? own = annotations.Of(tag, item);
                    Annotation? above = inherited.Select(from => annotations.Of(from, item)).FirstOrDefault(static found => found is not null);
                    return own is null || (above is not null && own.Same(above)) ? null : own;
                }),
        ];
        if (Array.TrueForAll(said, static annotation => annotation is null))
        {
            return null;
        }

        string pattern = annotations.TonePattern(tag);
        if (!pattern.StartsWith("{0}", StringComparison.Ordinal) || !pattern.EndsWith("{1}", StringComparison.Ordinal))
        {
            throw new InvalidDataException(tag + " joins a name and its skin tone with \"" + pattern + "\", which the table cannot hold.");
        }

        // The English headings are the list's, for every English: CLDR's are such as "animal or nature". CLDR gives the English ones to
        // a language it has no translation for, which takes the list's too.
        IReadOnlyList<string> groups =
            tag == "en" ? emoji.Groups
            : tag.StartsWith("en-", StringComparison.Ordinal) ? []
            : annotations.GroupsOf(tag);
        if (tag != "en" && groups.Count > 0 && groups.SequenceEqual(annotations.GroupsOf(parent ?? "en")))
        {
            groups = [];
        }

        var table = NameTable.Make(tag, parent, pattern[3..^3], groups, said);
        tables.Add(tag, table);
        return table;
    }
}

static string FindRoot()
{
    for (string? directory = Directory.GetCurrentDirectory(); directory is not null; directory = Path.GetDirectoryName(directory))
    {
        if (File.Exists(Path.Combine(directory, "XylemUI.slnx")))
        {
            return directory;
        }
    }

    throw new InvalidDataException("Run the tool inside the repository: no XylemUI.slnx above the current directory.");
}
