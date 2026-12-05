// Row LC3's measurement 3 (design §4.11, "決める前に測ること"): how much of a 116-locale dictionary a NativeAOT executable keeps
// when every locale is registered, and when only the declared ones are. Implementation PR 4 registers a dictionary of another
// assembly through a module initializer; this program stands in for that registration: each locale is a factory added to a table
// by a module initializer, the form the PR's two choices share (the library registers every locale, or the app's generator only
// the declared ones). One assembly holds it all, since ILC keeps what is reachable whatever assembly it is in.
//
// The variant (MessagesSize.csproj, -p:Variant=...) decides what is registered: none, en, en-ja, ten, or all (Material.g.cs, which
// convert_material.py writes). Every registered locale's object is made and each of its messages read; the writer forms are called
// only with --write, which no run passes, so that they stay in the executable without a writer to write into.

using System.Runtime.CompilerServices;
using XylemUI;

[assembly: Messages("MaterialStrings", Template = "en", Directory = "l10n")]

namespace MessagesSize;

/// <summary>The stand-in for the table a cross-assembly dictionary registers its locales in.</summary>
internal static class Registry
{
    private static readonly List<(string Tag, Func<LocaleData, MaterialStrings> Create)> Factories = [];

    /// <summary>Gets the registered locales, in the order they were added.</summary>
    public static IReadOnlyList<(string Tag, Func<LocaleData, MaterialStrings> Create)> All => Factories;

    /// <summary>Adds a locale's factory.</summary>
    /// <param name="tag">The locale's tag.</param>
    /// <param name="create">Makes the locale's object from the tables of the resolved locale.</param>
    public static void Add(string tag, Func<LocaleData, MaterialStrings> create) => Factories.Add((tag, create));
}

/// <summary>The registrations of the declared locales, and the run.</summary>
internal static partial class Material
{
    // The messages of the converted template: Flutter's 150 keys, with the 3 groups of 3 plural keys made one message each.
    private const int MessageCount = 144;

    private static int characters;

#if VARIANT_EN || VARIANT_EN_JA || VARIANT_TEN
    [ModuleInitializer]
    internal static void RegisterDeclared()
    {
        Registry.Add("en", static tables => new MaterialStringsEn(tables));
#if VARIANT_EN_JA || VARIANT_TEN
        Registry.Add("ja", static tables => new MaterialStringsJa(tables));
#endif
#if VARIANT_TEN
        // The ten locales of row LC2's size measurement (docs/benchmarks/lc2-cldr-size.md), by Material's files: zh for zh-Hans,
        // zh_TW for zh-Hant.
        Registry.Add("zh", static tables => new MaterialStringsZh(tables));
        Registry.Add("zh_TW", static tables => new MaterialStringsZhTW(tables));
        Registry.Add("de", static tables => new MaterialStringsDe(tables));
        Registry.Add("fr", static tables => new MaterialStringsFr(tables));
        Registry.Add("es", static tables => new MaterialStringsEs(tables));
        Registry.Add("ko", static tables => new MaterialStringsKo(tables));
        Registry.Add("ar", static tables => new MaterialStringsAr(tables));
        Registry.Add("ru", static tables => new MaterialStringsRu(tables));
#endif
    }
#endif

    private static int Main(string[] args)
    {
#if VARIANT_NONE
        const int expected = 0;
#elif VARIANT_EN
        const int expected = 1;
#elif VARIANT_EN_JA
        const int expected = 2;
#elif VARIANT_TEN
        const int expected = 10;
#else
        const int expected = 116;
#endif

        // The same tables for every locale: the tables a window resolves are not what the registration keeps.
        LocaleData tables = LocaleData.Root;
        int messages = 0;
        foreach ((string _, Func<LocaleData, MaterialStrings> create) in Registry.All)
        {
            MaterialStrings strings = create(tables);
            messages += ReadAll(strings);
            if (args is ["--write"])
            {
                NodeTextWriter writer = default;
                WriteAll(strings, ref writer);
            }
        }

        Console.WriteLine($"locales {Registry.All.Count}, messages read {messages}, characters {characters}");
        return Registry.All.Count == expected && messages == expected * MessageCount ? 0 : 1;
    }

    // Counts one message read and its characters (Flutter's ps leaves deleteButtonTooltip empty, so a message may be).
    private static int Check(string message)
    {
        characters += message.Length;
        return 1;
    }
}
