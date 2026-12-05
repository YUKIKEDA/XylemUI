using System.ComponentModel;

namespace XylemUI;

/// <summary>
/// A locale of a message dictionary (design §4.11, "アセンブリをまたぐ辞書"): it makes the object of the locale's class, and gives the
/// keys its ARB file lists in <c>@@x-xylem-untranslated</c>. The source generator of <c>XylemUI.Generators</c> writes one for each
/// locale of a dictionary but its template, and an app's generated module initializer adds those of the locales the app declares to
/// <see cref="MessageBundles"/>; code does not write one.
/// </summary>
/// <remarks>
/// A locale that is not added is not referenced, so a NativeAOT build leaves out its class and its texts. The keys are read through
/// a virtual member, so an app that never calls a dictionary's <c>UntranslatedFor</c> keeps no list either.
/// </remarks>
/// <typeparam name="TDictionary">The dictionary's base class.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class MessageBundle<TDictionary>
    where TDictionary : class
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MessageBundle{TDictionary}"/> class for the locale of an ARB file.
    /// </summary>
    /// <param name="locale">The locale the file gives, which the bundle is found by.</param>
    protected MessageBundle(Locale locale)
    {
        Locale = locale;
        Key = locale.WithLikelyScript();
    }

    /// <summary>
    /// Gets the locale of the ARB file: <c>zh-TW</c> for <c>app_zh_TW.arb</c>.
    /// </summary>
    public Locale Locale { get; }

    /// <summary>
    /// Gets the keys the ARB file lists in <c>@@x-xylem-untranslated</c>, in the file's order: the messages the locale falls back to
    /// the template's text for on purpose.
    /// </summary>
    public virtual IReadOnlyList<string> Untranslated => [];

    /// <summary>
    /// Gets the locale with its likely script, which a locale of a region or a script is compared by (design §4.11, "束を探す順").
    /// </summary>
    internal Locale Key { get; }

    /// <summary>
    /// Makes the object of the locale's class for the tables of a resolved locale.
    /// </summary>
    /// <param name="tables">The tables the object writes its numbers and dates with.</param>
    /// <param name="use24HourFormat">Whether a time of a skeleton with <c>j</c> is written in the 24-hour form; a dictionary with no
    /// such skeleton does not read it.</param>
    /// <returns>The object.</returns>
    public abstract TDictionary Create(LocaleData tables, bool use24HourFormat);
}
