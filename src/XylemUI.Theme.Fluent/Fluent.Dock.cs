using System.Numerics;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent dock (design §13.1, "ドッキング", "見た目").
public static partial class Fluent
{
    /// <summary>
    /// Makes a dock (<see cref="Primitive.Dock"/>) with Fluent's look: the groups of the documents have document tabs
    /// (<see cref="DocumentTabs{T, TKey}"/>) and a button that gives a group the whole dock, and those of the tools have underline tabs
    /// (<see cref="Tabs{T, TKey}"/>) and the buttons Auto Hide, More, and Close. The mark of the selected tab has the brand's color in
    /// the group the focus is in, and is gray in the others. The names of the tools folded to the left and the right edge run down.
    /// </summary>
    /// <remarks>
    /// A panel's content gets the size of its group (design §13.1, "中身の大きさ"). A column or a row in it that needs more shrinks its
    /// children, those with a set size too; put it in a <see cref="Elements.ScrollView"/>, or give the children that must keep their size
    /// a <see cref="ElementExtensions.FlexShrink(Element, float)"/> of 0, which are then cut off at the group's edge.
    /// </remarks>
    /// <param name="layout">The layout, which the dock reads and writes.</param>
    /// <param name="options">What the dock asks the app; the defaults when <see langword="null"/>.</param>
    /// <returns>The dock. It has no size of its own: the parent stretches it, or the app gives it one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Dock(Signal<DockLayout> layout, DockOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return Primitive.ThemedDock(
            layout,
            options,
            new DockDress(
                group => group.IsDocuments ? DockDocuments(theme, strings, group) : DockTools(theme, strings, group),
                (panel, side, open) => DockFoldedName(theme, panel, side, open),
                look => SplitterLine(theme, look),
                () => DockDropFace(theme),
                MenuBarKit,
                (side, strip) => DressFoldedNames(theme, side, strip),
                new DockSlideDress(
                    tool => DockTitleRow(theme, strings, tool),
                    (side, box) => DressSlide(theme, side, box),
                    static side =>
                    {
                        (float fx, float fy) = side switch
                        {
                            DockSide.Left => (-1f, 0f),
                            DockSide.Top => (0f, -1f),
                            DockSide.Right => (1f, 0f),
                            _ => (0f, 1f),
                        };

                        // The time and the curves of Fluent's small drawer (Fluent.DrawerLook), which comes in from an edge as the tool does.
                        return ShowMotion
                            .FadeSlideBySize(fx, fy, FluentMotion.DurationGentle, FluentMotion.CurveDecelerateMid)
                            .Exit(FluentMotion.DurationGentle, FluentMotion.CurveAccelerateMin);
                    }
                )
            )
        );
    }

    // A group of the documents: document tabs, with the button that gives the group the whole dock at the strip's end.
    private static DockGroupDress DockDocuments(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<PrimitiveStrings> strings, DockGroupLook group)
    {
        DocumentTabDress<string, string>? dress = null;
        return new DockGroupDress(
            look => dress!.Tab(look),
            options =>
            {
                dress = new DocumentTabDress<string, string>(
                    group.Panels,
                    static id => id,
                    group.Selected,
                    look => DockLabel(group.PanelOf(look.Item.Get())),
                    options with
                    {
                        Trailing = () =>
                            DockButtons(
                                DockButton(
                                    theme,
                                    () =>
                                        Show(
                                            group.IsZoomed,
                                            static () => Primitive.Icon(FluentIcons.SquareMultiple16Regular, DockSizes.Glyph),
                                            static () => Primitive.Icon(FluentIcons.Maximize16Regular, DockSizes.Glyph)
                                        ),
                                    () => group.IsZoomed.Get() ? strings.Get().RestoreButtonLabel : strings.Get().DockMaximizeLabel,
                                    group.ToggleZoom
                                )
                            ),
                    },
                    TabWidthMode.SizeToContent,
                    group.IsActive
                );
                return dress.Options;
            },
            root => DocumentTabDress<string, string>.Clip(root)
        );
    }

    // A group of tools: underline tabs, with the buttons that act on the selected one at the strip's end.
    private static DockGroupDress DockTools(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<PrimitiveStrings> strings, DockGroupLook group)
    {
        TabStripDress dress = TabStripDress.Make(TabListAppearance.Transparent, TabSize.Small, false).Following(group.IsActive);
        return new DockGroupDress(
            look => dress.Tab(look, tab => DockLabel(group.PanelOf(tab.Item.Get()))),
            options => dress.Spaced(options) with { Trailing = () => DockToolButtons(theme, strings, group.Tool) }
        );
    }

    // What a tab shows: the panel's icon and its title.
    private static Element DockLabel(DockPanelLook panel)
    {
        Element title = Elements.Text(() => panel.Title.Get());
        return panel.Icon is { } icon ? Row(icon(), title).AlignItems(AlignItems.Center) : title;
    }

    // The row over the content of a tool slid out: its title, and the buttons of a group of tools.
    private static Element DockTitleRow(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<PrimitiveStrings> strings, DockToolLook tool)
    {
        Element label = DockLabel(tool.Panel!).MinWidth(0);
        Element row = Row(
                Row(label).AlignItems(AlignItems.Center).Overflow(Overflow.Clip, Overflow.Visible).MinWidth(0).TextTrimming(TextTrimming.End),
                DockToolButtons(theme, strings, tool)
            )
            .AlignItems(AlignItems.Center)
            .MinHeight(DockSizes.Title);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle text = t.Typography.Body1Strong;
            float line = t.Sizes.StrokeWidths.StrokeWidthThin;

            // As much room above as the line takes below, so that the buttons are as high as those of a strip beside the row.
            _ = row.Padding(t.Spacing.SpacingHorizontalMNudge, line, 0, 0)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight)
                .FontWeight(text.Weight)
                .Border(new BorderWidths(0, 0, 0, line), DockLooks.Of(t).Line);
            Primitive.GapIcons(label, t.Spacing.SpacingHorizontalSNudge);
        });
        return row;
    }

    // The buttons of a tool: Auto Hide, More, and Close, those the tool does not allow left out (the owner's answer, Issue #2060). Auto
    // Hide is a toggle, on while the tool is folded, as the item of the menu is.
    private static Element DockToolButtons(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<PrimitiveStrings> strings, DockToolLook tool)
    {
        bool folded = tool.IsFolded;
        Signal<bool> open = Signal.Create(false);
        return DockButtons(
            Show(tool.CanFold, () =>
                DockButton(
                    theme,
                    () =>
                    {
                        // The pin lies on its side while the tool is folded, as in AvalonDock (generic.xaml lines 362 to 368).
                        Element pin = Primitive.Icon(FluentIcons.Pin16Regular, DockSizes.Glyph);
                        return folded ? pin.Transform(Matrix3x2.CreateRotation(MathF.PI / 2)) : pin;
                    },
                    () => strings.Get().DockAutoHideLabel,
                    tool.ToggleFold,
                    folded ? Roles.CheckedToggleButton : Roles.ToggleButton
                )
            ),
            DockButton(
                    theme,
                    static () => Primitive.Icon(FluentIcons.MoreHorizontal16Regular, DockSizes.Glyph),
                    () => strings.Get().MoreButtonTooltip,
                    () => open.Set(!open.Get())
                )
                .Menu(open, tool.Menu),
            Show(tool.CanClose, () =>
                DockButton(
                    theme,
                    static () => Primitive.Icon(FluentIcons.Dismiss16Regular, DockSizes.Glyph),
                    () => strings.Get().CloseButtonLabel,
                    tool.Close
                )
            )
        );
    }

    // The buttons at the end of a strip or a title row.
    private static Element DockButtons(params ReadOnlySpan<Element> buttons) =>
        Row(buttons)
            .FlexGrow(1)
            .FlexShrink(0)
            .Gap(DockSizes.ButtonGap)
            .Padding(DockSizes.ButtonsPadding, 0)
            .AlignItems(AlignItems.Center)
            .JustifyContent(JustifyContent.FlexEnd);

    // A small transparent button of an icon, named, also by its tooltip, in the language of the window.
    private static Element DockButton(
        IReadOnlySignal<FluentTheme> theme,
        Func<Element> icon,
        Func<string> name,
        Action onClick,
        AccessibilityInfo? role = null
    )
    {
        Element button = Primitive.Button(Centered(icon()), onClick);
        ButtonDress.Dress(theme, button, default, ButtonAppearance.Subtle, null, ButtonSize.Small, ButtonShape.Rounded, ButtonKind.IconOnly);
        AccessibilityInfo info = role ?? Roles.Button;
        return Tooltip(button.Accessible(Computed.Create(() => info with { Name = name() })), () => Elements.Text(name));
    }

    // The name of a tool folded to an edge, which runs down at the left and the right one; its icon stays upright.
    private static Element DockFoldedName(IReadOnlySignal<FluentTheme> theme, DockPanelLook panel, DockSide side, IReadOnlySignal<bool> open)
    {
        bool down = side is DockSide.Left or DockSide.Right;
        Element title = Elements.Text(() => panel.Title.Get());
        Element name = down ? Turned(title) : title;
        Element[] parts = panel.Icon is { } icon ? [icon(), name] : [name];
        Element face = (down ? Column(parts) : Row(parts)).AlignItems(AlignItems.Center);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            bool on = open.Get();
            ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
            FluentTextStyle text = t.Typography.Body1;
            _ = face.Background(on ? t.Colors.ColorSubtleBackgroundSelected : t.Colors.ColorSubtleBackground)
                .Foreground(on ? t.Colors.ColorNeutralForeground2Selected : t.Colors.ColorNeutralForeground2)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight)
                .Gap(t.Spacing.SpacingHorizontalSNudge)
                .Padding(down ? DockSizes.NameAcross : DockSizes.NameAlong, down ? DockSizes.NameAlong : DockSizes.NameAcross);
        });
        return face;
    }

    // An element turned by a quarter to the right, in a box as wide as it is high. The size is known after the layout, which runs again
    // in the same frame.
    private static Element Turned(Element content)
    {
        var size = new LayoutSizeState();
        Element inner = Row(content.LayoutSize(size)).Transform(Matrix3x2.CreateRotation(MathF.PI / 2)).FlexShrink(0);
        Element box = Box(inner);
        _ = Effect.Create(() =>
        {
            Size laid = size.Size.Get();
            float shift = (laid.Height - laid.Width) / 2;
            _ = inner.Absolute(left: shift, top: -shift);
            _ = box.Width(laid.Height).Height(laid.Width);
        });
        return box;
    }

    // The box of the names folded to an edge, with a line toward the content.
    private static void DressFoldedNames(IReadOnlySignal<FluentTheme> theme, DockSide side, Element strip)
    {
        _ = strip.Padding(DockSizes.StripPadding).Gap(DockSizes.StripPadding);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            DockLooks looks = DockLooks.Of(t);
            _ = strip.Background(looks.Strip).Border(InnerLine(side, t.Sizes.StrokeWidths.StrokeWidthThin), looks.Line);
        });
    }

    // A tool slid out: a surface over the content, with a line and a shadow at its inner side.
    private static void DressSlide(IReadOnlySignal<FluentTheme> theme, DockSide side, Element box) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            DockLooks looks = DockLooks.Of(t);
            _ = box.Background(looks.Surface)
                .Border(InnerLine(side, t.Sizes.StrokeWidths.StrokeWidthThin), looks.Line)
                .Shadow(t.Shadows.Shadow16.Key);
        });

    private static BorderWidths InnerLine(DockSide side, float width) =>
        side switch
        {
            DockSide.Left => new BorderWidths(0, 0, width, 0),
            DockSide.Top => new BorderWidths(0, 0, 0, width),
            DockSide.Right => new BorderWidths(width, 0, 0, 0),
            _ => new BorderWidths(0, width, 0, 0),
        };

    // The face that shows where a dragged tab will be.
    private static Element DockDropFace(IReadOnlySignal<FluentTheme> theme)
    {
        Element face = Box();
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            DockLooks looks = DockLooks.Of(t);
            _ = face.Background(looks.Face).Border(looks.FaceWidth, looks.FaceBorder).CornerRadius(t.Radii.BorderRadiusMedium);
        });
        return face;
    }

    // The sizes of the dock's own parts.
    private static class DockSizes
    {
        public const float Glyph = 16;

        // The title row of a tool slid out is as high as a small strip of tabs: a line of 20 with 6 above and below.
        public const float Title = 32;

        public const float ButtonGap = 2;
        public const float ButtonsPadding = 4;

        // The padding of a folded name along its text and across it, and the room around the names.
        public const float NameAlong = 8;
        public const float NameAcross = 4;
        public const float StripPadding = 2;
    }
}
