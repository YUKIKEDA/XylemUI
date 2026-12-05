using System.ComponentModel;

namespace XylemUI;

/// <summary>
/// The locales the message dictionaries have in a running app (design §4.11, "アセンブリをまたぐ辞書"): an app's generated module
/// initializer adds the locales it declares, of its own dictionaries and of those of the assemblies it references, and a
/// dictionary's generated <c>Use()</c> finds the one of the resolved locale here. Code does not call it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class MessageBundles
{
    /// <summary>
    /// Adds a locale of a dictionary. The generated module initializer of an app calls it before the app's code runs. It can be
    /// called from any thread. Adding a bundle of the same class for the same locale again does nothing, as two executables that
    /// declare the same locale of a dictionary each add it (a test project that references an app).
    /// </summary>
    /// <param name="bundle">The locale.</param>
    /// <typeparam name="TDictionary">The dictionary's base class.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="bundle"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The dictionary has a locale found by the same locales already, of another class or another tag: one of the same tag, or, for a
    /// locale of a region, one that is the same with its likely script (<c>zh-TW</c> and <c>zh-Hant-TW</c>).
    /// </exception>
    public static void Add<TDictionary>(MessageBundle<TDictionary> bundle)
        where TDictionary : class
    {
        ArgumentNullException.ThrowIfNull(bundle);
        lock (Store<TDictionary>.Lock)
        {
            foreach (MessageBundle<TDictionary> added in Store<TDictionary>.Bundles)
            {
                if (bundle.Locale.Region is null ? added.Locale == bundle.Locale : added.Locale.Region is not null && added.Key == bundle.Key)
                {
                    if (added.GetType() == bundle.GetType() && added.Locale == bundle.Locale)
                    {
                        return;
                    }

                    throw new ArgumentException(
                        $"The dictionary has the locale {added.Locale} already, which is found where the locale {bundle.Locale} would be.",
                        nameof(bundle)
                    );
                }
            }

            Volatile.Write(ref Store<TDictionary>.Bundles, [.. Store<TDictionary>.Bundles, bundle]);
        }
    }

    /// <summary>
    /// Returns the locale of a dictionary whose messages a locale takes (design §4.11, "束を探す順"): with the locale's likely script
    /// filled in, the added locale of its region, then of its script, then of its language; the template's locale is one of them,
    /// and comes first at its step.
    /// </summary>
    /// <param name="locale">The locale, such as the one of the resolved tables.</param>
    /// <param name="template">The locale of the dictionary's template.</param>
    /// <typeparam name="TDictionary">The dictionary's base class.</typeparam>
    /// <returns>The added locale; <see langword="null"/> for the template's and for a locale that none fits, which take the
    /// template's messages.</returns>
    public static MessageBundle<TDictionary>? Find<TDictionary>(Locale locale, Locale template)
        where TDictionary : class
    {
        Locale likely = Likely(ref Store<TDictionary>.LastLocale, locale);
        MessageBundle<TDictionary>[] bundles = Volatile.Read(ref Store<TDictionary>.Bundles);
        Locale templateKey = template.Region is null && template.Script is null ? template : Likely(ref Store<TDictionary>.LastTemplate, template);
        if (template.Region is not null && templateKey == likely)
        {
            return null;
        }

        foreach (MessageBundle<TDictionary> bundle in bundles)
        {
            if (bundle.Locale.Region is not null && bundle.Key == likely)
            {
                return bundle;
            }
        }

        if (template.Region is null && template.Script is not null && SameScript(templateKey, likely))
        {
            return null;
        }

        foreach (MessageBundle<TDictionary> bundle in bundles)
        {
            if (bundle.Locale.Region is null && bundle.Locale.Script is not null && SameScript(bundle.Key, likely))
            {
                return bundle;
            }
        }

        if (template.Region is null && template.Script is null && template.Language == likely.Language)
        {
            return null;
        }

        foreach (MessageBundle<TDictionary> bundle in bundles)
        {
            if (bundle.Locale.Region is null && bundle.Locale.Script is null && bundle.Locale.Language == likely.Language)
            {
                return bundle;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the keys that the ARB file of the locale <see cref="Find"/> gives lists in <c>@@x-xylem-untranslated</c>.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <param name="template">The locale of the dictionary's template.</param>
    /// <typeparam name="TDictionary">The dictionary's base class.</typeparam>
    /// <returns>The keys; empty for the template's locale, for a locale that none fits, and for a file that lists none.</returns>
    public static IReadOnlyList<string> UntranslatedFor<TDictionary>(Locale locale, Locale template)
        where TDictionary : class => Find<TDictionary>(locale, template)?.Untranslated ?? [];

    // The locale with its likely script, kept for the locale last asked: filling in a script makes a string, and a dictionary is
    // asked for the same resolved locale and the same template until the locale changes.
    private static Locale Likely(ref LikelyLocale? last, Locale locale)
    {
        LikelyLocale? known = Volatile.Read(ref last);
        if (known is not null && known.Locale == locale)
        {
            return known.Likely;
        }

        Locale likely = locale.WithLikelyScript();
        Volatile.Write(ref last, new LikelyLocale(locale, likely));
        return likely;
    }

    private static bool SameScript(Locale bundle, Locale likely) =>
        bundle.Language == likely.Language && string.Equals(bundle.Script, likely.Script, StringComparison.Ordinal);

    // The locales of one dictionary, replaced as a whole when one is added, so that Find reads them without the lock.
    private static class Store<TDictionary>
        where TDictionary : class
    {
        public static readonly object Lock = new();

        public static MessageBundle<TDictionary>[] Bundles = [];

        public static LikelyLocale? LastLocale;

        public static LikelyLocale? LastTemplate;
    }

    private sealed class LikelyLocale(Locale locale, Locale likely)
    {
        public Locale Locale { get; } = locale;

        public Locale Likely { get; } = likely;
    }
}
