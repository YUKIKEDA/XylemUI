using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent avatar group (design §13.1, "重ねたアバター", "「+N」の一覧"): Fluent v9's react-avatar AvatarGroup, AvatarGroupItem,
// AvatarGroupPopover, and utils/partitionAvatarGroupItems.ts at microsoft/fluentui 1f59fc2, with the popover's surface of react-popover's
// usePopoverSurfaceStyles.styles.ts.
public static partial class Fluent
{
    // The overflow list's surface (useAvatarGroupPopoverStyles.styles.ts lines 35 to 43): 220 wide, from 80 to 220 high, its content
    // box's, as CSS's default content-box sizes it; its avatars are 24 (useAvatarGroupPopoverContextValues.ts line 13).
    private const float OverflowWidth = 220;
    private const float OverflowMinHeight = 80;
    private const float OverflowMaxHeight = 220;
    private const int OverflowAvatarSize = 24;

    // The most a "+N" button counts before it reads "99+" (useAvatarGroupPopover.tsx line 93).
    private const int MostCounted = 99;

    // Where the list opens: above the button, centered on it, as Fluent's Popover places its surface (react-popover's usePopover.ts
    // lines 267 and 268); AvatarGroupPopover gives no positioning of its own (useAvatarGroupPopover.tsx lines 109 to 120).
    private static readonly OverflowListOptions ListOptions = new() { Placement = new PopupPlacement(PopupAnchor.Top, PopupAnchor.Top) };

    /// <summary>
    /// Makes an avatar group drawn as Fluent v9's (design §13.1, "重ねたアバター"): the people's avatars (<see cref="Avatar"/>) at the
    /// group's size, colorful unless a person's settings give a color, spread in a row, stacked each over the one before it with a
    /// ring of <c>colorNeutralBackground2</c>, or cut into the slices of a pie. With more people than <see
    /// cref="AvatarGroupOptions.MaxInline"/>, the spread and the stack show the last ones, one fewer than it, and a "+N" button after
    /// them that counts the others, "99+" above 99, and shows an ellipsis icon below the size 24; the pie shows the first three and
    /// is itself the button, with every person in its list. The button opens the list of those people in a flyout
    /// (<see cref="Primitive.OverflowList(Element, Signal{bool}, Func{Element}, OverflowListOptions?)"/>), each an avatar of 24 and
    /// the name that takes the focus and shows it with the button's ring, and is named, with a tooltip of the same text, "View N more people" in the window's language. To assistive
    /// technology the group is a group of the avatars' images and the button, and each item of the list is named by its avatar.
    /// </summary>
    /// <param name="people">The people, in the order they are listed.</param>
    /// <param name="options">The settings; <see langword="null"/> for the default ones.</param>
    /// <returns>The group.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="people"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A person is <see langword="null"/>, or a person's settings give a size or the square
    /// shape: the group's size and shape are every person's (Fluent's AvatarGroupItem.types.ts line 23).</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not one of Fluent's 14, <see cref="AvatarGroupOptions.MaxInline"/>
    /// is below 1, or an enum's value of the options or of a person's settings is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme or no locale is provided here; or no window's root function is running,
    /// or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element AvatarGroup(IReadOnlyList<AvatarOptions> people, AvatarGroupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(people);
        AvatarGroupOptions settings = options ?? new AvatarGroupOptions();
        CheckAvatarGroup(people, settings);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        (int start, int shown, int hidden) = PartitionAvatarGroup(people.Count, settings.Layout, settings.MaxInline);
        var group = new AvatarGroupParts(theme, strings, people, settings.Size, hidden);
        Element root = settings.Layout == AvatarGroupLayout.Pie ? group.Pie(shown) : group.Row(start, shown, settings.Layout);

        // useAvatarGroup.tsx line 45: role group.
        return root.PartAccessible(new AccessibilityInfo { Role = SemanticsRole.Group });
    }

    /// <summary>
    /// Returns which people an avatar group shows and how many go into its list (<c>partitionAvatarGroupItems.ts</c> lines 19 to
    /// 40): the pie shows the first three and lists everyone; the spread and the stack show everyone up to <paramref name="maxInline"/>,
    /// and above it the last ones, one fewer, listing the first ones.
    /// </summary>
    /// <param name="count">The number of people.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="maxInline">The most shown, the button counting as one.</param>
    /// <returns>The first person shown, how many are shown, and how many are listed, from the first person.</returns>
    internal static (int Start, int Shown, int Hidden) PartitionAvatarGroup(int count, AvatarGroupLayout layout, int maxInline)
    {
        if (layout == AvatarGroupLayout.Pie)
        {
            return (0, Math.Min(3, count), count);
        }

        if (count <= maxInline)
        {
            return (0, count, 0);
        }

        int shown = maxInline - 1;
        return (count - shown, shown, count - shown);
    }

    // A person's settings in a group: the group's size, and colorful unless a color is given (useAvatarGroupItem.ts lines 30 to 42).
    private static AvatarOptions Member(AvatarOptions person, int size) => person with { Size = size, Color = person.Color ?? AvatarColor.Colorful };

    // The width of a stack's ring, of the line between a pie's slices (useAvatarGroupItemStyles.styles.ts lines 155 to 157 and 237 to
    // 243), and of a "+N" button's border above the size 36 (useAvatarGroupPopoverStyles.styles.ts lines 130 to 138).
    private static float GroupStroke(int size, FluentStrokeWidths widths) =>
        size switch
        {
            < 56 => widths.StrokeWidthThick,
            < 72 => widths.StrokeWidthThicker,
            _ => widths.StrokeWidthThickest,
        };

    private static void CheckAvatarGroup(IReadOnlyList<AvatarOptions> people, AvatarGroupOptions settings)
    {
        if (settings.Size is not (16 or 20 or 24 or 28 or 32 or 36 or 40 or 48 or 56 or 64 or 72 or 96 or 120 or 128))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Size, "The group's size is not one of Fluent's 14 sizes.");
        }

        if (settings.Layout is < AvatarGroupLayout.Spread or > AvatarGroupLayout.Pie)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Layout, "The layout is not a value of AvatarGroupLayout.");
        }

        if (settings.MaxInline < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.MaxInline, "The group shows at least one part.");
        }

        foreach (AvatarOptions? person in people)
        {
            if (person is null)
            {
                throw new ArgumentException("A person of the group is null.", nameof(people));
            }

            if (person.Size is not null || person.Shape == AvatarShape.Square)
            {
                throw new ArgumentException("A person of a group takes the group's size and shape: give neither.", nameof(people));
            }

            CheckAvatar(person);
        }
    }

    // The parts of one avatar group: its avatars, its "+N" button, and the list the button opens.
    private sealed class AvatarGroupParts(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<PrimitiveStrings> strings,
        IReadOnlyList<AvatarOptions> people,
        int size,
        int hidden
    )
    {
        // The spread and the stack (useAvatarGroupItemStyles.styles.ts lines 23 to 83 and 226 to 268): a row centered across, each
        // part after the first moved from the one before by the layout's room, or back over it in the stack, where every part has a
        // ring of colorNeutralBackground2 out from its circle; the button takes the same room and ring.
        public Element Row(int start, int shown, AvatarGroupLayout layout)
        {
            var parts = new Element[shown + (hidden > 0 ? 1 : 0)];
            for (int i = 0; i < shown; i++)
            {
                parts[i] = Elements.Box(AvatarCore(Member(people[start + i], size), cornerless: false)).CornerRadius(size / 2f);
            }

            if (hidden > 0)
            {
                parts[shown] = Button(pie: false);
            }

            Element row = Elements.Row(parts).AlignItems(AlignItems.Center);
            bool stack = layout == AvatarGroupLayout.Stack;
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                FluentSpacing s = current.Spacing;
                float overlap = size switch
                {
                    < 24 => s.SpacingHorizontalXXS,
                    < 48 => s.SpacingHorizontalXS,
                    < 96 => s.SpacingHorizontalS,
                    _ => s.SpacingHorizontalL,
                };
                float room = stack
                    ? -overlap
                    : size switch
                    {
                        < 20 => s.SpacingHorizontalS,
                        < 32 => s.SpacingHorizontalMNudge,
                        < 64 => s.SpacingHorizontalL,
                        _ => s.SpacingHorizontalXL,
                    };
                BoxShadow ring = new(current.Colors.ColorNeutralBackground2, Vector2.Zero, 0, GroupStroke(size, current.Sizes.StrokeWidths));
                for (int i = 0; i < parts.Length; i++)
                {
                    _ = parts[i].Margin(i == 0 ? 0 : room, 0, 0, 0);
                    if (stack)
                    {
                        _ = parts[i].Shadow(ring);
                    }
                }
            });
            return row;
        }

        // The pie (useAvatarGroupStyles.styles.ts lines 21 to 27, useAvatarGroupItemStyles.styles.ts lines 88 to 158): a circle of the
        // size on colorTransparentStroke, which shows as the lines between the slices; one person fills it, two take a half each, and
        // three a half and two quarters at half the size, each square, the slices apart by the line's width. The button covers it
        // all, over the slices.
        public Element Pie(int shown)
        {
            var slices = new Element[shown];
            var faces = new Element[shown];
            for (int i = 0; i < shown; i++)
            {
                faces[i] = Elements.Box(AvatarCore(Member(people[i], size), cornerless: true)).Width(size).Height(size);
                if (shown == 3 && i > 0)
                {
                    _ = faces[i].Transform(Matrix3x2.CreateScale(0.5f));
                }

                slices[i] = Elements.Box(faces[i]).Overflow(Overflow.Clip, Overflow.Clip);
            }

            Element[] layers = hidden > 0 ? [.. slices, Button(pie: true).Absolute(0, 0, 0, 0)] : slices;
            Element pie = Elements.Column(layers).Width(size).Height(size).Overflow(Overflow.Clip, Overflow.Clip).CornerRadius(size / 2f);
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                float d = GroupStroke(size, current.Sizes.StrokeWidths);
                _ = pie.Background(current.Colors.ColorTransparentStroke);
                float s = size;
                float half = (s / 2) - (d / 2);
                for (int i = 0; i < shown; i++)
                {
                    // The slice's box in the circle, and where the face lies in it before its scale about its center: a face at half
                    // the size whose box starts at (x, y) is laid out a quarter of the size up and to the left of that.
                    (float x, float y, float w, float h, float fx, float fy) = (shown, i) switch
                    {
                        (1, _) => (0f, 0f, s, s, 0f, 0f),
                        (_, 0) => (0f, 0f, half, s, -s / 4, 0f),
                        (2, _) => ((s / 2) + (d / 2), 0f, half, s, (-s / 4) - (d / 2), 0f),
                        (_, 1) => ((s / 2) + (d / 2), 0f, half, half, (-s / 4) - (d / 2), -s / 4),
                        _ => ((s / 2) + (d / 2), (s / 2) + (d / 2), half, half, (-s / 4) - (d / 2), (-s / 4) - (d / 2)),
                    };
                    _ = slices[i].Absolute(left: x, top: y).Width(w).Height(h);
                    _ = faces[i].Absolute(left: fx, top: fy);
                }
            });
            return pie;
        }

        // The "+N" button (useAvatarGroupPopover.tsx lines 29, 36 to 42, 89 to 94, 121 to 147; useAvatarGroupPopoverStyles.styles.ts
        // lines 48 to 184): a circle of the size, the count in the text of the size, or the ellipsis icon below the size 24, on
        // colorNeutralBackground1 inside a border of colorNeutralStroke1, with Fluent's hovered, pressed, and open looks; the pie's is
        // transparent and empty. Its focus draws a ring of colorStrokeFocus2.
        private Element Button(bool pie)
        {
            int count = hidden;
            Element button;
            if (pie)
            {
                button = Elements.Box();
            }
            else
            {
                Element content =
                    size < 24 ? Primitive.Icon(FluentIcons.MoreHorizontal16Regular, size <= 16 ? 12 : 16)
                    : count > MostCounted ? Elements.Text(() => strings.Get().AvatarGroupCountOverLabel(MostCounted))
                    : Elements.Text(() => strings.Get().AvatarGroupCountLabel(count));
                button = Elements.Row(content).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center).Width(size).Height(size);
            }

            _ = button
                .OverflowList(Signal.Create(false), List, ListOptions, dress: Dress)
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().AvatarGroupMoreLabel(count) }))
                .Tooltip(() => Elements.Text(() => strings.Get().AvatarGroupMoreLabel(count)));
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                FluentColors c = current.Colors;
                FluentStrokeWidths widths = current.Sizes.StrokeWidths;
                float border = size < 36 ? widths.StrokeWidthThin : GroupStroke(size, widths);
                _ = button
                    .CornerRadius(size / 2f)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, widths.StrokeWidthThick) });
                if (pie)
                {
                    _ = button.Border(border, c.ColorTransparentStroke).Background(c.ColorTransparentBackground);
                    return;
                }

                FluentTextStyle text = size switch
                {
                    <= 24 => current.Typography.Caption2Strong,
                    <= 28 => current.Typography.Caption1Strong,
                    <= 40 => current.Typography.Body1Strong,
                    <= 56 => current.Typography.Subtitle2,
                    <= 96 => current.Typography.Subtitle1,
                    _ => current.Typography.Title3,
                };
                _ = button
                    .Border(border, c.ColorNeutralStroke1)
                    .Background(c.ColorNeutralBackground1)
                    .Foreground(c.ColorNeutralForeground1)
                    .FontSize(text.FontSize)
                    .LineHeight(text.LineHeight)
                    .FontWeight(text.Weight)
                    .Hovered(
                        new PaintStyle
                        {
                            Background = c.ColorNeutralBackground1Hover,
                            Foreground = c.ColorNeutralForeground1Hover,
                            BorderPaint = c.ColorNeutralStroke1Hover,
                        }
                    )
                    .Pressed(
                        new PaintStyle
                        {
                            Background = c.ColorNeutralBackground1Pressed,
                            Foreground = c.ColorNeutralForeground1Pressed,
                            BorderPaint = c.ColorNeutralStroke1Pressed,
                        }
                    )
                    .Open(
                        new PaintStyle
                        {
                            Background = c.ColorNeutralBackground1Selected,
                            Foreground = c.ColorNeutralForeground1Selected,
                            BorderPaint = c.ColorNeutralStroke1Selected,
                        }
                    );
            });
            return button;
        }

        // The list of the people the group does not show (useAvatarGroupPopoverStyles.styles.ts lines 22 to 43, renderAvatarGroupItem.tsx,
        // useAvatarGroupItemStyles.styles.ts lines 30 and 47 to 53): each an avatar of 24 and the name in body1 8 after it, 4 around
        // both; the name is left out for assistive technology, which reads it in the avatar (useAvatarGroupItem.ts lines 95 to 102).
        // The row, the list's item, is named by its avatar: AccessKit names a node by its label and the nodes that label it only
        // (accesskit_consumer's node.rs, write_label), and a list item takes the text of its content, which here is left out; WinUI
        // names an item with no name by its content (ItemAutomationPeer_Partial.cpp lines 578 to 581).
        // Each row takes the focus (Primitive.OverflowList), and shows it with the "+N" button's ring, colorStrokeFocus2 of
        // strokeWidthThick inside it: Fluent's items take no focus and have no look of it (design §13.1, "「+N」の一覧", Issue #1462's
        // question 2).
        // The list is the popover's surface: colorNeutralForeground1 on colorNeutralBackground1 in a border of 1 colorTransparentStroke,
        // corners borderRadiusMedium, the key shadow of shadow16, 8 inside, scrolling down past its height.
        private Element List()
        {
            var rows = new Element[hidden];
            var names = new Element?[hidden];
            for (int i = 0; i < hidden; i++)
            {
                Element avatar = AvatarCore(Member(people[i], OverflowAvatarSize), cornerless: false);
                if (people[i].Name is { } name)
                {
                    names[i] = Elements.Text(name).Accessible(new AccessibilityInfo { Excluded = true });
                    rows[i] = Elements.Row(avatar, names[i]!.Value).AlignItems(AlignItems.Center);
                }
                else
                {
                    rows[i] = Elements.Row(avatar).AlignItems(AlignItems.Center);
                }

                _ = rows[i].LabelledBy(avatar);
            }

            Element list = Elements.Column(rows).Overflow(Overflow.Clip, Overflow.Scroll).ScrollBars(ScrollBarOptions());
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                FluentColors c = current.Colors;
                FluentSpacing s = current.Spacing;
                FluentTextStyle body = current.Typography.Body1;
                float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;
                float across = (2 * s.SpacingHorizontalS) + (2 * stroke);
                float down = (2 * s.SpacingVerticalS) + (2 * stroke);
                _ = list.Width(OverflowWidth + across)
                    .MinHeight(OverflowMinHeight + down)
                    .MaxHeight(OverflowMaxHeight + down)
                    .Padding(s.SpacingHorizontalS, s.SpacingVerticalS)
                    .Border(stroke, c.ColorTransparentStroke)
                    .CornerRadius(current.Radii.BorderRadiusMedium)
                    .Background(c.ColorNeutralBackground1)
                    .Foreground(c.ColorNeutralForeground1)
                    .Shadow(current.Shadows.Shadow16.Key)
                    .FontSize(body.FontSize)
                    .LineHeight(body.LineHeight)
                    .FontWeight(body.Weight);
                var focused = new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, current.Sizes.StrokeWidths.StrokeWidthThick) };
                for (int i = 0; i < rows.Length; i++)
                {
                    _ = rows[i].Padding(s.SpacingHorizontalXS, s.SpacingVerticalXS).FocusVisible(focused);
                    if (names[i] is { } name)
                    {
                        _ = name.Margin(s.SpacingHorizontalS, 0, 0, 0);
                    }
                }
            });
            return list;
        }

        // The flyout's box, around the list: the ambient shadow of shadow16, as Fluent's menu casts it (Fluent.MenuList).
        private void Dress(Element surface) =>
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                _ = surface.CornerRadius(current.Radii.BorderRadiusMedium).Shadow(current.Shadows.Shadow16.Ambient);
            });
    }
}
