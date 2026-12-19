using System.Numerics;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent accordion.
public static partial class Fluent
{
    // react-accordion's collapse (the owner's decision of row B3's question 4): the height alone, durationNormal along
    // curveEasyEaseMax both ways (Collapse.ts lines 30 to 43).
    private static readonly ExpandMotion FluentCollapseMotion = new(
        FluentMotion.DurationNormal,
        FluentMotion.CurveEasyEaseMax,
        FluentMotion.DurationNormal,
        FluentMotion.CurveEasyEaseMax
    );

    // CSS's ease-out, cubic-bezier(0, 0, 0.58, 1): the turn of the chevron (useAccordionHeader.tsx line 47).
    private static readonly Curve EaseOut = Curve.CubicBezier(0, 0, 0.58f, 1);

    private static readonly AccordionOptions DefaultAccordion = new();

    /// <summary>
    /// Makes an accordion that opens one section at a time (<see cref="Primitive.Accordion{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey?}, Func{T, Element}, Func{IReadOnlySignal{T}, Element}, AccordionOptions?)"/>)
    /// with Fluent v9's look (design §13.1, "Accordion" in "値の表" and "Accordion の値"; the owner's decisions of row B3's questions 3
    /// and 4 on Issue #1089): each header is a transparent row at least 44 high (32 when small) with a chevron of 20 before its
    /// content or at its end, which turns a quarter turn (half a turn at the end) over 200 ms as the section opens or closes; each
    /// content lies 12 in from both sides. Unless the options give one, the motion is react-accordion's: the height alone over
    /// 200 ms. The density changes none of the sizes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, a value type.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The key of the open section; <see langword="null"/> for none.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level, whether the open section closes, and the motion; the defaults, with Fluent's
    /// motion, when <see langword="null"/>. An app's own <see cref="AccordionOptions.Motion"/> is kept.</param>
    /// <param name="size">The headers' size.</param>
    /// <param name="expandIconPosition">Where the chevron lies in each header.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    [UiThreadOnly]
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey?> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null,
        AccordionSize size = AccordionSize.Medium,
        ExpandIconPosition expandIconPosition = ExpandIconPosition.Start
    )
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.Accordion(
            items,
            key,
            expanded,
            header,
            item => AccordionPanel(theme, content(item)),
            AccordionLook(theme, options, size, expandIconPosition)
        );
    }

    /// <summary>
    /// Makes an accordion that opens one section at a time, as the overload for a key of a value type does, for a key of a
    /// reference type (design §13.1, "Accordion の値").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, a reference type.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The key of the open section; <see langword="null"/> for none.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level, whether the open section closes, and the motion; the defaults, with Fluent's
    /// motion, when <see langword="null"/>. An app's own <see cref="AccordionOptions.Motion"/> is kept.</param>
    /// <param name="size">The headers' size.</param>
    /// <param name="expandIconPosition">Where the chevron lies in each header.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    [UiThreadOnly]
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey?> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null,
        AccordionSize size = AccordionSize.Medium,
        ExpandIconPosition expandIconPosition = ExpandIconPosition.Start
    )
        where TKey : class
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.Accordion(
            items,
            key,
            expanded,
            header,
            item => AccordionPanel(theme, content(item)),
            AccordionLook(theme, options, size, expandIconPosition)
        );
    }

    /// <summary>
    /// Makes an accordion whose sections open and close each by itself, with the look of the accordion that opens one section
    /// (design §13.1, "Accordion の値").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The keys of the open sections.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level and the motion; the defaults, with Fluent's motion, when <see langword="null"/>.
    /// An app's own <see cref="AccordionOptions.Motion"/> is kept.</param>
    /// <param name="size">The headers' size.</param>
    /// <param name="expandIconPosition">Where the chevron lies in each header.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    [UiThreadOnly]
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<IReadOnlySet<TKey>> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null,
        AccordionSize size = AccordionSize.Medium,
        ExpandIconPosition expandIconPosition = ExpandIconPosition.Start
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.Accordion(
            items,
            key,
            expanded,
            header,
            item => AccordionPanel(theme, content(item)),
            AccordionLook(theme, options, size, expandIconPosition)
        );
    }

    // The options with the theme's motion, unless the app gave one, and the frame of each header.
    private static AccordionOptions AccordionLook(
        IReadOnlySignal<FluentTheme> theme,
        AccordionOptions? options,
        AccordionSize size,
        ExpandIconPosition position
    )
    {
        if (size > AccordionSize.ExtraLarge)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is a value of AccordionSize.");
        }

        if (position > ExpandIconPosition.End)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "The position is a value of ExpandIconPosition.");
        }

        options ??= DefaultAccordion;
        return options with { Motion = options.Motion ?? FluentCollapseMotion, Frame = parts => AccordionHeaderFrame(theme, parts, size, position) };
    }

    // A section's content, 12 in from both sides (spacingHorizontalM; useAccordionPanelStyles.styles.ts lines 17 to 19).
    private static Element AccordionPanel(IReadOnlySignal<FluentTheme> theme, Element content)
    {
        Element panel = Box(content);
        float laid = -1;
        _ = Effect.Create(() =>
        {
            float margin = theme.Get().Spacing.SpacingHorizontalM;
            if (laid != margin)
            {
                laid = margin;
                _ = panel.Margin(margin, 0, margin, 0);
            }
        });
        return panel;
    }

    // A header's frame (useAccordionHeaderStyles.styles.ts, H): the chevron's box and the header in a row at least as high as the
    // size's, centered across; the button's padding, text, color, corners, and focus ring. The chevron turns over durationNormal
    // along CSS's ease-out (useAccordionHeader.tsx lines 32 to 48), apart from the content's motion.
    private static Element AccordionHeaderFrame(
        IReadOnlySignal<FluentTheme> theme,
        DisclosureParts parts,
        AccordionSize size,
        ExpandIconPosition position
    )
    {
        bool end = position == ExpandIconPosition.End;
        Element chevron = Primitive.Icon(FluentIcons.ChevronRight20Regular, AccordionSizes.Chevron);
        Element chevronBox = Row(chevron).AlignItems(AlignItems.Center).LineHeight(AccordionSizes.ChevronLine).HitTestVisible(false);
        Element frame = (end ? Row(parts.Header, chevronBox).JustifyContent(JustifyContent.SpaceBetween) : Row(chevronBox, parts.Header))
            .AlignItems(AlignItems.Center)
            .MinHeight(size == AccordionSize.Small ? AccordionSizes.SmallHeight : AccordionSizes.Height);
        Element button = parts.Button;
        (float fontSize, float lineHeight) = size switch
        {
            AccordionSize.Small => (AccordionSizes.SmallFont, AccordionSizes.Line),
            AccordionSize.Large => (AccordionSizes.LargeFont, AccordionSizes.LargeLine),
            AccordionSize.ExtraLarge => (AccordionSizes.ExtraLargeFont, AccordionSizes.ExtraLargeLine),
            _ => (AccordionSizes.Font, AccordionSizes.Line),
        };
        _ = button.FontSize(fontSize).LineHeight(lineHeight);

        // The chevron points to the end while closed and down while open at the start, and down while closed and up while open at
        // the end (useAccordionHeader.tsx lines 34 to 40).
        float closed = end ? MathF.PI / 2 : 0;
        float open = end ? -MathF.PI / 2 : MathF.PI / 2;
        IReadOnlySignal<bool> isOpen = parts.IsOpen;
        Animation turn = Animation.Create(FluentMotion.DurationNormal, EaseOut);
        bool first = true;
        _ = Effect.Create(() =>
        {
            bool now = isOpen.Get();
            if (first)
            {
                // The section starts where it is, with no turn.
                first = false;
                turn.Set(now ? 1 : 0);
            }
            else if (now)
            {
                turn.Forward();
            }
            else
            {
                turn.Reverse();
            }
        });
        _ = Effect.Create(() =>
        {
            float t = turn.Value.Get();
            _ = chevron.Transform(Matrix3x2.CreateRotation(closed + ((open - closed) * t)));
        });

        IReadOnlySignal<bool>? stays = parts.Stays;
        FluentTheme? laidTheme = null;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            bool kept = stays?.Get() ?? false;
            FluentColors c = t.Colors;
            if (!ReferenceEquals(laidTheme, t))
            {
                laidTheme = t;
                FluentSpacing s = t.Spacing;

                // H lines 48 and 71 to 76: M after and MNudge before; at the end, M before and MNudge after. The chevron is S from the
                // content (H lines 87 to 97).
                float before = end ? s.SpacingHorizontalM : s.SpacingHorizontalMNudge;
                float after = end ? s.SpacingHorizontalMNudge : s.SpacingHorizontalM;
                _ = button.Padding(before, 0, after, 0);
                _ = end ? chevronBox.Padding(s.SpacingHorizontalS, 0, 0, 0) : chevronBox.Padding(0, 0, s.SpacingHorizontalS, 0);
                _ = button
                    .Background(c.ColorTransparentBackground)
                    .Foreground(c.ColorNeutralForeground1)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            }

            // An open section that cannot close is disabled by the primitive but keeps its color: Fluent gives it disabledFocusable
            // and not rootDisabled's color (useAccordionHeader.tsx line 74, H line 115). A header disabled otherwise takes
            // colorNeutralForegroundDisabled (H lines 37 to 40).
            _ = button.Disabled(kept ? default : new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled });
        });
        return frame;
    }

    // react-accordion's header sizes (useAccordionHeaderStyles.styles.ts, H). The density changes none of them (design §13.1,
    // round 2's question 11).
    private static class AccordionSizes
    {
        // H line 49: the least height; H line 57: the small one.
        public const float Height = 44;

        public const float SmallHeight = 32;

        // H line 53: body1, 14 on 20; H line 58: the small text, fontSizeBase200 on body1's line.
        public const float Font = 14;

        public const float Line = 20;

        public const float SmallFont = 12;

        // H lines 61 to 62: fontSizeBase400 on lineHeightBase400.
        public const float LargeFont = 16;

        public const float LargeLine = 22;

        // H lines 65 to 66: fontSizeBase500 on lineHeightBase500.
        public const float ExtraLargeFont = 20;

        public const float ExtraLargeLine = 28;

        // H lines 84 to 85: the chevron's fontSizeBase500 on lineHeightBase500.
        public const float Chevron = 20;

        public const float ChevronLine = 28;
    }
}
