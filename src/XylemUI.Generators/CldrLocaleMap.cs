using System;
using System.Collections.Generic;

namespace XylemUI.Generators;

/// <summary>
/// Puts the locale of an ARB on an entry of <c>CldrLocales</c> (design §4.11, "ARB のロケールと CldrLocales"), with the steps of
/// <c>Localization.Resolve</c> for one preferred locale, and finds likely scripts as XylemUI.Core's <c>LikelyScripts.Infer</c> does.
/// The tables are <see cref="CldrLocaleTable"/>'s.
/// </summary>
internal static class CldrLocaleMap
{
    private static readonly Lazy<Dictionary<string, string>> Likely = new(static () =>
    {
        var likely = new Dictionary<string, string>(CldrLocaleTable.LikelyKeys.Length, StringComparer.Ordinal);
        for (int i = 0; i < CldrLocaleTable.LikelyKeys.Length; i++)
        {
            likely.Add(CldrLocaleTable.LikelyKeys[i], CldrLocaleTable.LikelyValues[i]);
        }

        return likely;
    });

    private static readonly Lazy<LocaleTag[]> Entries = new(static () =>
    {
        var entries = new LocaleTag[CldrLocaleTable.Tags.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i] =
                LocaleTag.TryParse(CldrLocaleTable.Tags[i])
                ?? throw new InvalidOperationException("The CLDR tag " + CldrLocaleTable.Tags[i] + " is not well-formed.");
        }

        return entries;
    });

    /// <summary>
    /// Returns whether CLDR's likely subtags have a key of a language: the languages a file name's end is looked for in.
    /// </summary>
    /// <param name="language">The language subtag, in lower case.</param>
    /// <returns><see langword="true"/> when the table has the language alone as a key.</returns>
    public static bool IsKnownLanguage(string language) => Likely.Value.ContainsKey(language);

    /// <summary>
    /// Returns the script a locale writes, or else the likely script of its language and region, then of its language alone.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The script, or <see langword="null"/> when the locale writes none and the table has none for it.</returns>
    public static string? LikelyScript(LocaleTag locale)
    {
        if (locale.Script is not null && locale.Script != "Zzzz")
        {
            return locale.Script;
        }

        if (locale.Region is not null && Likely.Value.TryGetValue(locale.Language + "-" + locale.Region, out string? found))
        {
            return found;
        }

        return Likely.Value.TryGetValue(locale.Language, out found) ? found : null;
    }

    /// <summary>
    /// Returns the locale with its likely script filled in, as XylemUI.Core's <c>Locale.WithLikelyScript</c> does.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The locale with a script, or the locale itself when none is found.</returns>
    public static LocaleTag WithLikelyScript(LocaleTag locale)
    {
        string? script = LikelyScript(locale);
        return script is null || script == locale.Script ? locale : locale with { Script = script };
    }

    /// <summary>
    /// Returns the entry of <c>CldrLocales</c> that <c>Localization.Resolve</c> chooses for a locale, among the entries that share
    /// its language: one equal in all three fields; then equal in language and script, when the locale has a script; then equal in
    /// language and region with the same likely script, when it has a region; then equal in language with the same likely script;
    /// then equal in language and region; then equal in language. A match of the region alone, and the first entry that
    /// <c>Resolve</c> returns when nothing fits, are not taken: the locale is not CLDR's (XYLEM027).
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The index of the entry in <see cref="CldrLocaleTable.Tags"/>, or -1 when no entry has its language.</returns>
    public static int Map(LocaleTag locale)
    {
        LocaleTag[] entries = Entries.Value;
        string? script = LikelyScript(locale);
        int found = First(entries, e => e == locale);
        if (found < 0 && locale.Script is not null)
        {
            found = First(entries, e => e.Language == locale.Language && e.Script == locale.Script);
        }

        if (found < 0 && locale.Region is not null && script is not null)
        {
            found = First(entries, e => e.Language == locale.Language && e.Region == locale.Region && LikelyScript(e) == script);
        }

        int sameScript = script is null ? -1 : First(entries, e => e.Language == locale.Language && LikelyScript(e) == script);
        if (found < 0 && sameScript < 0 && locale.Region is not null)
        {
            found = First(entries, e => e.Language == locale.Language && e.Region == locale.Region);
        }

        if (found < 0)
        {
            found = sameScript >= 0 ? sameScript : First(entries, e => e.Language == locale.Language);
        }

        return found;
    }

    private static int First(LocaleTag[] entries, Func<LocaleTag, bool> fits)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            if (fits(entries[i]))
            {
                return i;
            }
        }

        return -1;
    }
}
