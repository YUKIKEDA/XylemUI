using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The font picker (design §13.1, "フォントの選択（FontPicker）").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a font picker (design §13.1, "フォントの選択（FontPicker）"; Qt's <c>QFontComboBox</c>): a
    /// <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?)"/> of the families of the OS's fonts,
    /// with a select's keys. The list shows the families' names in the window's language, in the ordinal order of those names
    /// ignoring case, and typing finds a family by that name; the value is a family's English name, which
    /// <see cref="ElementExtensions.FontFamily"/> takes, and is compared ignoring case. A family that is not in the list, such as one
    /// that is not installed, stays the value, and the box shows its name. The fonts an app registered are not listed. The list makes
    /// only the rows in and around its viewport, and is as wide as the box. The font picker has no look of its own.
    /// </summary>
    /// <param name="family">The English name of the family chosen, written both ways; <see langword="null"/> for none.</param>
    /// <param name="row">Makes the look of a family: in the box for the value, and each row of the list. The name is drawn in the
    /// text's font unless the look gives it the family's (<see cref="ElementExtensions.FontFamily"/>).</param>
    /// <param name="options">Which families are listed, and the list's look and height; the defaults when <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope; or the window
    /// has no fonts.</exception>
    public static Element FontPicker(Signal<string?> family, Func<FontFamilyName, Element> row, FontPickerOptions? options = null) =>
        FontPicker(family, row, options, dress: null);

    /// <summary>
    /// Makes a font picker whose select a theme dresses.
    /// </summary>
    /// <param name="family">The English name of the family chosen, written both ways.</param>
    /// <param name="row">Makes the look of a family.</param>
    /// <param name="options">Which families are listed, and the list's look and height.</param>
    /// <param name="dress">Gives the select's options the theme's look; <see langword="null"/> for none.</param>
    /// <returns>The box.</returns>
    internal static Element FontPicker(
        Signal<string?> family,
        Func<FontFamilyName, Element> row,
        FontPickerOptions? options,
        Func<SelectOptions<string?>, SelectOptions<string?>>? dress
    )
    {
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(FontPicker));
        options ??= new FontPickerOptions();
        TextContext text = UiWindow.Current?.Tree.Text ?? throw new InvalidOperationException("The font picker is in a window with fonts.");
        IFontProvider fonts = text.Fonts;
        IReadOnlySignal<Locale>? locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;

        // The families are read again when the OS's fonts change, also while the list is open (design §4.5, "OS のフォントの変化").
        IReadOnlySignal<int> changes = text.FontChanges.Changes;
        Computed<FontList> list = Computed.Create(() =>
        {
            _ = changes.Get();
            return FontList.Read(fonts, locale?.Get(), options.Filter);
        });
        var select = new SelectOptions<string?>
        {
            TextOf = name => list.Get().Of(name!).DisplayName,
            Placeholder = options.Placeholder,
            Panel = options.Panel,
            IsVirtual = true,
            FollowsOptionsWhileOpen = true,
            Comparer = StringComparer.OrdinalIgnoreCase,

            // The box's name follows the window's language; the open list keeps the names it opened with.
            BoxItem = name =>
                name is null
                    ? Box()
                    : Box()
                        .For(
                            Computed.Create<IReadOnlyList<FontFamilyName>>(() => [list.Get().Of(name)]),
                            static shown => shown,
                            shown => row(shown.Get())
                        ),
        };

        // A theme gives its own height to a list the app gave none; with no theme, it is the options' default.
        if (options.HasMaxDropDownHeight || dress is null)
        {
            select = select with { MaxDropDownHeight = options.MaxDropDownHeight };
        }

        return new SelectState<string?>(
            family,
            Computed.Create<IReadOnlyList<string?>>(() => list.Get().Names),
            name => row(list.Get().Of(name!)),
            dress?.Invoke(select) ?? select
        ).Build();
    }

    // The families of the fonts of the OS in one language: the names of those the filter keeps, in the order of the list, and each
    // family by its name, those the filter leaves out included.
    private sealed class FontList(string[] names, Dictionary<string, FontFamilyName> families)
    {
        public string[] Names => names;

        public static FontList Read(IFontProvider fonts, Locale? locale, Func<FontFamilyName, bool>? filter)
        {
            IReadOnlyList<FontFamilyName> all = fonts.FontFamilies(TextLanguage.FromTag(locale?.ToLanguageTag() ?? "und"));
            var families = new Dictionary<string, FontFamilyName>(all.Count, StringComparer.OrdinalIgnoreCase);
            var kept = new List<FontFamilyName>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                if (families.TryAdd(all[i].Name, all[i]) && (filter?.Invoke(all[i]) ?? true))
                {
                    kept.Add(all[i]);
                }
            }

            kept.Sort(
                static (a, b) =>
                    string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase) is int order and not 0
                        ? order
                        : string.CompareOrdinal(a.Name, b.Name)
            );
            var names = new string[kept.Count];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = kept[i].Name;
            }

            return new FontList(names, families);
        }

        // The family of a name; a name the OS does not have is its own shown name.
        public FontFamilyName Of(string name) =>
            families.TryGetValue(name, out FontFamilyName family) ? family : new FontFamilyName(name, name, IsMonospace: false);
    }
}
