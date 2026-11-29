using System;

namespace XylemUI.Generators;

/// <summary>
/// A locale as the message generator reads it from an ARB file (design §4.11, "生成器の中でタグを読む"): the language, the script, and
/// the region of a BCP 47 tag, read by the rules of XylemUI.Core's <c>Locale.Parse</c>, which the generator cannot call.
/// </summary>
/// <param name="Language">The language subtag in lower case, or <c>und</c>.</param>
/// <param name="Script">The script subtag with its first letter in upper case, or <see langword="null"/>.</param>
/// <param name="Region">The region subtag in upper case or as 3 digits, or <see langword="null"/>.</param>
internal sealed record LocaleTag(string Language, string? Script, string? Region)
{
    /// <summary>
    /// Gets the language tag of the three fields, such as <c>zh-Hant-TW</c>.
    /// </summary>
    public string Tag => Language + (Script is null ? string.Empty : "-" + Script) + (Region is null ? string.Empty : "-" + Region);

    /// <summary>
    /// Gets the name of the locale in a C# identifier: its subtags joined, the language's first letter in upper case (<c>ZhHantTW</c>,
    /// <c>Es419</c>), as the properties of <c>CldrLocales</c> are named.
    /// </summary>
    public string Name => char.ToUpperInvariant(Language[0]) + Language.Substring(1) + (Script ?? string.Empty) + (Region ?? string.Empty);

    /// <summary>
    /// Reads a locale from a BCP 47 language tag, as <c>Locale.TryParse</c> does.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The locale, or <see langword="null"/> when the tag is not well-formed.</returns>
    public static LocaleTag? TryParse(string tag)
    {
        if (!HasSubtagShape(tag))
        {
            return null;
        }

        string? replacement = LocaleSubtags.TagReplacement(tag.ToLowerInvariant());
        if (replacement is not null)
        {
            return TryParseLangtag(replacement);
        }

        int end = EndOfLanguageRange(tag);
        if (end < tag.Length && LocaleSubtags.TagReplacement(tag.Substring(0, end).ToLowerInvariant()) is { } cut)
        {
            string[] rest = tag.Substring(end + 1).Split('-');
            int position = 0;
            return TryReadExtensionsAndPrivateUse(rest, ref position) ? TryParseLangtag(cut) : null;
        }

        return TryParseLangtag(tag);
    }

    /// <inheritdoc/>
    public override string ToString() => Tag;

    // The length of a tag up to its first extension or private use: the first subtag of one character after the first subtag.
    private static int EndOfLanguageRange(string tag)
    {
        for (int i = tag.IndexOf('-'); i >= 0 && i + 1 < tag.Length; )
        {
            int next = tag.IndexOf('-', i + 1);
            int length = (next < 0 ? tag.Length : next) - i - 1;
            if (length == 1)
            {
                return i;
            }

            if (next < 0)
            {
                break;
            }

            i = next;
        }

        return tag.Length;
    }

    // Every subtag is 1 to 8 ASCII letters or digits, joined by single hyphens (RFC 5646 §2.1).
    private static bool HasSubtagShape(string tag)
    {
        int run = 0;
        foreach (char c in tag)
        {
            if (c == '-')
            {
                if (run == 0)
                {
                    return false;
                }

                run = 0;
            }
            else if (!IsAsciiLetterOrDigit(c) || ++run > 8)
            {
                return false;
            }
        }

        return run > 0;
    }

    // Reads the langtag production of RFC 5646 §2.1, as Locale.TryParseLangtag does.
    private static LocaleTag? TryParseLangtag(string tag)
    {
        string[] subtags = tag.Split('-');
        int position = 0;
        string language = subtags[position++];
        if (language.Length < 2 || !IsAlpha(language))
        {
            return null;
        }

        string subtag = Next(subtags, ref position);
        string? extlang = null;
        if (language.Length <= 3)
        {
            for (int count = 0; count < 3 && subtag.Length == 3 && IsAlpha(subtag); count++)
            {
                if (count == 0)
                {
                    extlang = subtag;
                }

                subtag = Next(subtags, ref position);
            }
        }

        string? script = null;
        if (subtag.Length == 4 && IsAlpha(subtag))
        {
            script = subtag;
            subtag = Next(subtags, ref position);
        }

        string? region = null;
        if ((subtag.Length == 2 && IsAlpha(subtag)) || (subtag.Length == 3 && IsDigits(subtag)))
        {
            region = subtag;
            subtag = Next(subtags, ref position);
        }

        while (subtag.Length >= 5 || (subtag.Length == 4 && subtag[0] >= '0' && subtag[0] <= '9'))
        {
            subtag = Next(subtags, ref position);
        }

        if (subtag.Length > 0)
        {
            position--;
        }

        return TryReadExtensionsAndPrivateUse(subtags, ref position) ? Canonicalize(language, extlang, script, region) : null;
    }

    // Reads the extensions and the private use from a position, which are dropped; false when they are malformed or something else
    // follows.
    private static bool TryReadExtensionsAndPrivateUse(string[] subtags, ref int position)
    {
        string subtag = Next(subtags, ref position);
        while (subtag.Length == 1 && subtag[0] is not ('x' or 'X'))
        {
            subtag = Next(subtags, ref position);
            if (subtag.Length < 2)
            {
                return false;
            }

            while (subtag.Length >= 2)
            {
                subtag = Next(subtags, ref position);
            }
        }

        if (subtag.Length == 1)
        {
            return Next(subtags, ref position).Length > 0;
        }

        return subtag.Length == 0;
    }

    private static LocaleTag Canonicalize(string language, string? extlang, string? script, string? region)
    {
        string lowerLanguage = language.ToLowerInvariant();
        if (extlang is not null)
        {
            string lowerExtlang = extlang.ToLowerInvariant();
            if (LocaleSubtags.ExtlangPrefix(lowerExtlang) == lowerLanguage)
            {
                lowerLanguage = lowerExtlang;
            }
        }

        lowerLanguage = LocaleSubtags.LanguageReplacement(lowerLanguage) ?? lowerLanguage;
        string? scriptValue = script is null ? null : char.ToUpperInvariant(script[0]) + script.Substring(1).ToLowerInvariant();
        string? regionValue = null;
        if (region is not null)
        {
            string upper = region.ToUpperInvariant();
            regionValue = LocaleSubtags.RegionReplacement(upper) ?? upper;
        }

        return new LocaleTag(lowerLanguage, scriptValue, regionValue);
    }

    // The subtag at a position, moving past it; empty at the end.
    private static string Next(string[] subtags, ref int position) => position < subtags.Length ? subtags[position++] : string.Empty;

    private static bool IsAlpha(string subtag)
    {
        foreach (char c in subtag)
        {
            if (!IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigits(string subtag)
    {
        foreach (char c in subtag)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

    private static bool IsAsciiLetterOrDigit(char c) => IsAsciiLetter(c) || c is >= '0' and <= '9';
}
