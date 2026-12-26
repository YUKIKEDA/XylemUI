using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

// The Fluent command palette (row B8, design §13.1, "コマンドパレット", question 13-10). Fluent v9 has no palette: each part takes the
// values of the v9 part that does the same work, at microsoft/fluentui f9720c35. D is react-dialog's
// DialogSurface/useDialogSurfaceStyles.styles.ts, V is react-divider's Divider/useDividerStyles.styles.ts, O is react-combobox's
// Option/useOptionStyles.styles.ts, and M is react-menu's MenuItem/useMenuItemStyles.styles.ts. The field is the search field's
// (InputDress).
public static partial class Fluent
{
    // The content of a row's option, which the text of the keys follows in high contrast (M lines 71 to 82).
    private static readonly StateGroup PaletteRowGroup = new();

    /// <summary>
    /// Makes a command palette (<see cref="Primitive.CommandPalette"/>) drawn with Fluent v9's values (design §13.1, "The command
    /// palette", question 13-10): on the surface, the backdrop, and the motions of the Fluent dialog, 600 wide, or as wide as a
    /// window of at most 480, a field with the look of the medium underline <see cref="SearchField"/> and no button that clears it, a
    /// line of <see cref="FluentColors.ColorNeutralStroke2"/>, and the rows of Fluent's candidate list. A row shows the title, on one
    /// line, with the characters the typed text matched in the weight of <see cref="FluentTypography.Body1Strong"/>, and at its end
    /// the keys, in <see cref="FluentTypography.Caption1"/> and <see cref="FluentColors.ColorNeutralForeground3"/>.
    /// </summary>
    /// <param name="isOpen">Whether the palette is open, written both ways.</param>
    /// <param name="options">The hidden and the used actions, and the look; the defaults when <see langword="null"/>. A look the app
    /// gives takes the place of the theme's: a <see cref="CommandPaletteOptions.Row"/> of the whole row, a
    /// <see cref="CommandPaletteOptions.Field"/> of the field's box, a <see cref="CommandPaletteOptions.Panel"/> of the surface, and
    /// a <see cref="CommandPaletteOptions.Motion"/> of the surface's motion.</param>
    /// <returns>A node of no size, out of its parent's flow, which the palette's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is no
    /// current scope.</exception>
    [UiThreadOnly]
    public static Element CommandPalette(Signal<bool> isOpen, CommandPaletteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        CommandPaletteOptions given = options ?? new CommandPaletteOptions();
        IReadOnlySignal<Size>? window = FluentRoot.WindowSize();
        Computed<bool> narrow = Computed.Create(() => window?.Get().Width is > 0 and <= NarrowWindow);
        float Sides() => narrow.Get() ? 0 : DialogPadding;

        // The look of one opening's field and rows, which the ring of the selected row joins: made with the field, which the palette
        // makes before its rows at each opening.
        CandidateLook look = null!;
        void DressField(Element frame, Element input, Element placeholder)
        {
            look = new CandidateLook(theme);
            if (given.Field is null)
            {
                var dress = new InputDress(
                    theme,
                    InputAppearance.Underline,
                    InputDress.Shape.Line,
                    InputSize.Medium,
                    leading: true,
                    trailing: false,
                    field: null,
                    invalid: null
                )
                {
                    SearchBox = true,
                };
                dress.Dress(frame, input, placeholder);
            }

            look.Attach(frame);
        }

        return Primitive.CommandPalette(
            isOpen,
            given with
            {
                Row = given.Row ?? (row => PaletteRow(theme, look, row)),
                Panel = given.Panel ?? (column => PaletteSurface(theme, column)),
                Dress = new CommandPaletteDress
                {
                    Field = DressField,
                    Leading = given.Field is null ? static () => Primitive.Icon(SearchGlyph(InputSize.Medium)) : null,
                    Separator = () => PaletteLine(theme),
                    Empty = text => PaletteEmpty(theme, text),
                    ScrollBars = ScrollBarOptions(),
                    Dialog = dialog => DialogLook(theme.Get(), dialog) with { Sides = Sides },
                },
            }
        );
    }

    // The dialog's surface (D), with the candidate list's room at the sides widened to the surface's larger corners. Each node between
    // it and the column may be lower than its content, so that the list shrinks in a low window (CommandPaletteOptions.Panel).
    private static Element PaletteSurface(IReadOnlySignal<FluentTheme> theme, Element column)
    {
        Element padded = ThemeLayout.ShrinkingColumn(Elements.Box(column));
        _ = Effect.Create(() =>
        {
            FluentSpacing s = theme.Get().Spacing;
            _ = padded.Padding(s.SpacingHorizontalS, s.SpacingVerticalS);
        });
        return DialogSurfaceBox(theme, padded, padding: 0);
    }

    // The line between the field and the list: V's color and thickness (V lines 92 to 101).
    private static Element PaletteLine(IReadOnlySignal<FluentTheme> theme)
    {
        Element line = Elements.Box().PixelThickness(LineAxis.Height);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = line.Height(t.Sizes.StrokeWidths.StrokeWidthThin).Margin(0, t.Spacing.SpacingVerticalS).Background(t.Colors.ColorNeutralStroke2);
        });
        return line;
    }

    // The text that nothing matches, in the color of the property grid's.
    private static Element PaletteEmpty(IReadOnlySignal<FluentTheme> theme, Element text)
    {
        Element empty = Elements.Box(text);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle body = t.Typography.Body1;
            _ = empty
                .Padding(t.Spacing.SpacingHorizontalM, t.Spacing.SpacingVerticalM)
                .Foreground(t.Colors.ColorNeutralForeground3)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight)
                .FontWeight(body.Weight);
        });
        return empty;
    }

    // A row: O's option (CandidateLook), with the title, which takes the room the keys leave and is clipped to it, and the keys as M's
    // secondary content (M lines 96 to 108): Caption1 on a line of lineHeightBase300, 2 beside it, colorNeutralForeground3, and
    // colorNeutralForeground3Hover under the pointer. In high contrast the hover of the whole item colors it (M lines 71 to 82).
    private static Element PaletteRow(IReadOnlySignal<FluentTheme> theme, CandidateLook look, CommandPaletteRow row)
    {
        // The box clips and does not scroll, so that it is no scroll viewer.
        Element title = Elements.Row(ThemeLayout.Keep(EmphasizedTitle(theme, row))).Overflow(Overflow.Clip, Overflow.Visible);
        Element keys = Elements.Box(ThemeLayout.Keep(Elements.Text(() => row.KeysText!.Get() ?? string.Empty))).Padding(2, 0);
        Element content = Elements.Row(title.FlexGrow(1).MinWidth(0), ThemeLayout.Keep(keys)).AlignItems(AlignItems.Center).FlexGrow(1).MinWidth(0);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle caption = t.Typography.Caption1;
            PaintStyle? inItem = t.Variant == ThemeVariant.HighContrast ? new PaintStyle { Foreground = c.ColorNeutralForeground3Hover } : null;
            _ = content.Gap(t.Spacing.SpacingHorizontalXS);
            _ = keys.FontSize(caption.FontSize)
                .FontWeight(caption.Weight)
                .LineHeight(t.Typography.Body1.LineHeight)
                .Foreground(c.ColorNeutralForeground3)
                .Hovered(new PaintStyle { Foreground = c.ColorNeutralForeground3Hover });
            Primitive.GroupHoveredAndPressed(keys, PaletteRowGroup, inItem, inItem);
        });
        return look.Row(content, PaletteRowGroup);
    }

    // The title with its matched characters in Body1Strong's weight alone: neither their color nor their line changes, so a keystroke
    // moves no other part of the row. It is written into the text's own buffer, which allocates nothing at a keystroke.
    private static Element EmphasizedTitle(IReadOnlySignal<FluentTheme> theme, CommandPaletteRow row)
    {
        Element title = default;
        title = Elements.Text(
            (ref NodeTextWriter text) =>
            {
                ReadOnlySpan<char> all = row.Title.Get();
                IReadOnlyList<int> matches = row.Matches.Get();
                FontWeight strong = theme.Get().Typography.Body1Strong.Weight;
                if (matches.Count == 0)
                {
                    // A range with no style of its own: a text that gets and loses its ranges makes them again each time
                    // (TextLeaf.TakeRanges), at the first character typed and at the last one erased.
                    using (text.Style(default))
                    {
                        text.Write(all);
                    }

                    return;
                }

                // The first write runs before there is a node; the palette gives a row its positions once the row is in the list.
                FontRequest font = title.IsNone ? FontRequest.Default : ThemeLayout.FontOf(title);
                var style = new SpanStyle(Font: font with { Weight = strong });
                int written = 0;
                int i = 0;
                while (i < matches.Count)
                {
                    int start = Math.Max(written, ClusterStart(all, matches[i]));
                    int end = ClusterEnd(all, matches[i]);
                    for (i++; i < matches.Count && matches[i] <= end; i++)
                    {
                        end = ClusterEnd(all, matches[i]);
                    }

                    text.Write(all[written..start]);
                    using (text.Style(style))
                    {
                        text.Write(all[start..end]);
                    }

                    written = end;
                }

                text.Write(all[written..]);
            }
        );
        return title;
    }

    // A matched code unit takes the rest of its surrogate pair, and the marks after it, so that no range cuts a character.
    private static int ClusterStart(ReadOnlySpan<char> text, int at) => at > 0 && char.IsLowSurrogate(text[at]) ? at - 1 : at;

    private static int ClusterEnd(ReadOnlySpan<char> text, int at)
    {
        int end = at + 1;
        while (
            end < text.Length
            && (
                char.IsLowSurrogate(text[end])
                || char.GetUnicodeCategory(text[end])
                    is UnicodeCategory.NonSpacingMark
                        or UnicodeCategory.SpacingCombiningMark
                        or UnicodeCategory.EnclosingMark
            )
        )
        {
            end++;
        }

        return end;
    }
}
