// Writes the ARB files of the primitives' translations from Flutter's (design §4.11, "取り込みの道具"): reads the ARB files of
// material, widgets, and cupertino of Flutter's flutter_localizations at the commit flutter-l10n.lock names, and writes, for each
// locale, the keys that src/XylemUI.Primitives/l10n/primitives_en.arb marks with x-xylem-flutter into
// src/XylemUI.Primitives.Translations/l10n/primitives_<locale>.arb, in the order of the keys' names; the keys written by hand stay as
// they are. The files list no untranslated keys, which the generator finds from them. Copies Flutter's LICENSE to src/XylemUI.Primitives.Translations/LICENSE-Flutter.txt.
//
//   dotnet run --project tools/FlutterArbImport -c Release
//
// Downloads each file into vendor/.cache once, and stops when a file's SHA-256 is not the list's, or when the template marks a key
// that a translation writes by hand. Two runs from the same files write the same bytes. The output is committed; the gate runs the
// tool on a copy of it and stops when the two differ (build.ps1).
//
// The tests run it on files they make:
//
//   FlutterArbImport --source <directory> --lock <flutter-l10n.lock> --out <directory>
//
// --source reads each file of the list by its name from that directory in place of the download (its SHA-256 is checked all the
// same), --lock reads that list, and --out reads the template and writes under that directory, at the same paths relative to it as
// under the repository.
using System.Text;
using XylemUI.Tools.FlutterArbImport;

// A test reads this output through a pipe as UTF-8: without these writers the pipe gets the console's code page.
if (Console.IsOutputRedirected)
{
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
}

if (Console.IsErrorRedirected)
{
    Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
}

try
{
    return await Run(args);
}
catch (InvalidDataException exception)
{
    // A file that is not the pinned one, or a key that the template and a translation both claim: the message names what was found.
    Console.Error.WriteLine("FlutterArbImport: " + exception.Message);
    return 1;
}

static async Task<int> Run(string[] args)
{
    string? sourcePath = null;
    string? lockPath = null;
    string? outRoot = null;
    for (int i = 0; i < args.Length; i += 2)
    {
        string option = args[i];
        if (option is not ("--source" or "--lock" or "--out"))
        {
            throw new InvalidDataException("Usage: FlutterArbImport [--source <directory>] [--lock <flutter-l10n.lock>] [--out <directory>]");
        }

        string value = i + 1 < args.Length ? args[i + 1] : throw new InvalidDataException("The option " + option + " has no value.");
        switch (option)
        {
            case "--source":
                sourcePath = value;
                break;
            case "--lock":
                lockPath = value;
                break;
            default:
                outRoot = value;
                break;
        }
    }

    string? root = sourcePath is null || lockPath is null || outRoot is null ? FindRoot() : null;
    lockPath ??= Path.Combine(root!, "tools", "FlutterArbImport", "flutter-l10n.lock");
    outRoot ??= root!;
    PinList pins = PinList.Read(lockPath);

    var arbs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    byte[]? license = null;
    using var client = new HttpClient();
    string cache = sourcePath ?? Path.Combine(root!, "vendor", ".cache", "flutter-l10n-" + pins.Commit[..8]);
    foreach ((string path, string sha256) in pins.Files)
    {
        string name = Path.GetFileName(path);
        byte[] bytes = sourcePath is null
            ? await Download(client, cache, pins.Commit, path, sha256)
            : await File.ReadAllBytesAsync(Path.Combine(cache, name));
        PinList.Check(path, sha256, bytes);
        if (name == "LICENSE")
        {
            license = bytes;
        }
        else if (name.EndsWith(".arb", StringComparison.Ordinal))
        {
            arbs[name] = bytes;
        }
        else
        {
            throw new InvalidDataException("flutter-l10n.lock pins " + path + ", which is neither an ARB file nor LICENSE.");
        }
    }

    if (license is null)
    {
        throw new InvalidDataException("flutter-l10n.lock does not pin LICENSE.");
    }

    string package = Path.Combine(outRoot, "src", "XylemUI.Primitives.Translations");
    string l10n = Path.Combine(package, "l10n");
    Directory.CreateDirectory(l10n);
    var existing = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    foreach (string file in Directory.EnumerateFiles(l10n, "*.arb"))
    {
        existing[Path.GetFileName(file)] = await File.ReadAllBytesAsync(file);
    }

    byte[] template = await File.ReadAllBytesAsync(Path.Combine(outRoot, "src", "XylemUI.Primitives", "l10n", "primitives_en.arb"));
    (SortedDictionary<string, string> write, List<string> delete) = new Import(template, arbs, existing).Run();
    foreach ((string name, string text) in write)
    {
        await File.WriteAllTextAsync(Path.Combine(l10n, name), text, new UTF8Encoding(false));
    }

    foreach (string name in delete)
    {
        File.Delete(Path.Combine(l10n, name));
    }

    await File.WriteAllBytesAsync(Path.Combine(package, "LICENSE-Flutter.txt"), license);
    Console.WriteLine(
        "Flutter "
            + pins.Commit[..8]
            + ": "
            + arbs.Count
            + " ARB files; wrote "
            + write.Count
            + " files"
            + (delete.Count > 0 ? ", deleted " + string.Join(", ", delete) : string.Empty)
    );
    Console.WriteLine("wrote " + package);
    return 0;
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

// A file of the list, downloaded from raw.githubusercontent.com at the commit into vendor/.cache once (as tools/CldrTableGen keeps
// its zip); a cached file whose SHA-256 is not the list's is downloaded again.
static async Task<byte[]> Download(HttpClient client, string cache, string commit, string path, string sha256)
{
    Directory.CreateDirectory(cache);
    string file = Path.Combine(cache, Path.GetFileName(path));
    if (File.Exists(file))
    {
        byte[] cached = await File.ReadAllBytesAsync(file);
        if (PinList.Matches(sha256, cached))
        {
            return cached;
        }

        File.Delete(file);
    }

    var url = new Uri("https://raw.githubusercontent.com/flutter/flutter/" + commit + "/" + path);
    Console.WriteLine("download " + url);
    byte[] bytes;
    try
    {
        bytes = await client.GetByteArrayAsync(url);
    }
    catch (HttpRequestException exception)
    {
        throw new InvalidDataException("The download of " + url + " failed: " + exception.Message, exception);
    }

    if (PinList.Matches(sha256, bytes))
    {
        await File.WriteAllBytesAsync(file, bytes);
    }

    return bytes;
}
