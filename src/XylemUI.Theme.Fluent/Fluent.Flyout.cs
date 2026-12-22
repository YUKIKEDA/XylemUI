using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent flyout, popconfirm, and hover card (row B7, design §13.1, "The dialog and flyout group", "Theme"): Fluent v9's
// react-popover values at 1f59fc2. They are called as Fluent.Flyout(anchor, ...), not on the anchor: an extension of the same name
// beside the primitive's would make anchor.Flyout(...) ambiguous where both namespaces are imported (CS0121; the owner's decision,
// Issue #1065).
public static partial class Fluent
{
    // The surface's padding at Fluent v9's default size, medium (usePopoverSurfaceStyles.styles.ts lines 53 to 57; usePopover.ts line
    // 46; PR #1396's question 2), its border, and how far its motion slides (PopoverSurfaceMotion.ts line 21's distance).
    private const float PopoverPadding = 16;
    private const float PopoverBorder = 1;
    private const float PopoverSlide = 10;

    /// <summary>
    /// Opens a flyout against the anchor drawn as Fluent v9's popover (design §13.1, "Theme"): <see cref="Primitive.Flyout"/> with
    /// the content on a surface of colorNeutralBackground1 and colorNeutralForeground1, a border of 1 of colorTransparentStroke, the
    /// corners borderRadiusMedium, shadow16, a padding of 16, and Body1 text. It fades in and slides 10 toward its place from the
    /// anchor's side over 400 ms, and leaves at once.
    /// </summary>
    /// <param name="anchor">The node the popup is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open.</param>
    /// <param name="content">The flyout's content: what the surface holds.</param>
    /// <param name="options">How it shows and where; its motion, where it is <see langword="null"/>, is the theme's.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Flyout(Element anchor, Signal<bool> isOpen, Func<Element> content, FlyoutOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        FlyoutOptions given = options ?? new FlyoutOptions();
        return Primitive.Flyout(
            anchor,
            isOpen,
            () => PopoverSurface(theme, content()),
            given with
            {
                Motion = given.Motion ?? PopoverMotion(given.Placement),
            }
        );
    }

    /// <summary>
    /// Opens a popconfirm against the anchor drawn as a Fluent flyout (<see cref="Flyout"/>): the content above the buttons, 8 apart,
    /// on the popover's surface; the buttons are those of the dialog presenter provided where it is declared (the Fluent presenter
    /// under <see cref="FluentRoot.Wrap"/>), 8 apart at the end of their row.
    /// </summary>
    /// <param name="anchor">The node the popup is placed against.</param>
    /// <param name="isOpen">Whether the popconfirm is open.</param>
    /// <param name="content">The content above the buttons.</param>
    /// <param name="buttons">The buttons.</param>
    /// <param name="onChoose">What choosing a button runs, with its value.</param>
    /// <param name="options">Where it shows; its motion, where it is <see langword="null"/>, is the theme's.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The buttons are not a row a dialog can have (<see cref="Primitive.DialogButtons{T}"/>).</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Popconfirm(
        Element anchor,
        Signal<bool> isOpen,
        Func<Element> content,
        IReadOnlyList<DialogButton<bool>> buttons,
        Action<bool> onChoose,
        PopconfirmOptions? options = null
    )
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        PopconfirmOptions given = options ?? new PopconfirmOptions();
        return Primitive.ThemedPopconfirm(
            anchor,
            isOpen,
            content,
            buttons,
            onChoose,
            given with
            {
                Motion = given.Motion ?? PopoverMotion(given.Placement),
            },
            (above, row) =>
            {
                // Fluent v9 has no popconfirm: the 8 between the content and the buttons is the dialog's DIALOG_GAP (react-dialog's
                // contexts/constants.ts line 4), as between a dialog's body and its actions (the owner's decision, Issue #1065).
                DressDialogButtons(row, null);
                return PopoverSurface(theme, Elements.Column(above, row).Gap(DialogGap));
            }
        );
    }

    /// <summary>
    /// Shows a hover card against the anchor drawn as a Fluent flyout (<see cref="Flyout"/>): <see cref="Primitive.HoverCard"/> with
    /// the content on the popover's surface and its motion.
    /// </summary>
    /// <param name="anchor">The node the popup is placed against.</param>
    /// <param name="content">The card's content: what the surface holds.</param>
    /// <param name="options">When it opens and closes, and where; its motion, where it is <see langword="null"/>, is the theme's.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element HoverCard(Element anchor, Func<Element> content, HoverCardOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        HoverCardOptions given = options ?? new HoverCardOptions();
        return Primitive.HoverCard(
            anchor,
            () => PopoverSurface(theme, content()),
            given with
            {
                Motion = given.Motion ?? PopoverMotion(given.Placement),
            }
        );
    }

    /// <summary>
    /// Returns the popover's motion for a placement: a fade and a slide of 10 from the anchor's side, in over 400 ms along
    /// curveDecelerateMid, and no exit.
    /// </summary>
    /// <param name="placement">The popup's placement.</param>
    /// <returns>The motion.</returns>
    // PopoverSurfaceMotion.ts lines 9 to 10 and 21 to 41; PR #1396's question 3. A popup outside the anchor on an axis (its anchor
    // point and its gravity on the same side) slides along that axis, toward its place, as react-positioning's
    // getPlacementSlideDirections does (usePositioningSlideDirection.ts lines 17 to 28). The placement's flip turns the slide over
    // (design §2.14, "Extending ShowMotion").
    internal static ShowMotion PopoverMotion(PopupPlacement placement)
    {
        (int anchorX, int anchorY) = Sides(placement.Anchor);
        (int gravityX, int gravityY) = Sides(placement.Gravity);
        bool outsideY = anchorY != 0 && anchorY == gravityY;
        bool outsideX = anchorX != 0 && anchorX == gravityX;
        float dx = 0;
        float dy = 0;
        if (outsideY || (!outsideX && gravityY != 0))
        {
            dy = -gravityY * PopoverSlide;
        }
        else
        {
            dx = -gravityX * PopoverSlide;
        }

        return ShowMotion.FadeSlide(dx, dy, FluentMotion.DurationSlower, FluentMotion.CurveDecelerateMid).WithoutExit();
    }

    // The sides of an anchor point or a gravity: -1 for the left or the top, 1 for the right or the bottom.
    private static (int X, int Y) Sides(PopupAnchor anchor) =>
        anchor switch
        {
            PopupAnchor.Top => (0, -1),
            PopupAnchor.Bottom => (0, 1),
            PopupAnchor.Left => (-1, 0),
            PopupAnchor.Right => (1, 0),
            PopupAnchor.TopLeft => (-1, -1),
            PopupAnchor.TopRight => (1, -1),
            PopupAnchor.BottomLeft => (-1, 1),
            PopupAnchor.BottomRight => (1, 1),
            _ => (0, 0),
        };

    // The popover's surface (usePopoverSurfaceStyles.styles.ts lines 25 to 34 and 43 to 57): the box around it casts shadow16's ambient
    // shadow and the surface the key one, as the menu's panel does.
    private static Element PopoverSurface(IReadOnlySignal<FluentTheme> theme, Element content) =>
        PopoverSurface(theme, content, PopoverPadding, static t => t.Typography.Body1);

    // The popover's surface of a padding and a text: the small popover's 12 (usePopoverSurfaceStyles.styles.ts line 53) holds an
    // info button's information in Caption1 (react-infolabel's useInfoButtonStyles.styles.ts lines 99 to 105). An arrow of a height
    // above 0 is drawn from the side the popup was placed on (Fluent.PopoverArrow.cs); 0 draws none.
    private static Element PopoverSurface(
        IReadOnlySignal<FluentTheme> theme,
        Element content,
        float padding,
        Func<FluentTheme, FluentTextStyle> text,
        float arrow = 0
    )
    {
        Element surface = Elements.Box(content).Padding(padding).Border(PopoverBorder, default(Color));
        Element wrap = Elements.Box(surface);
        PopupPlacedSide? placed = arrow > 0 ? PopupPlacedSide.Read() : null;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body = text(t);
            float radius = t.Radii.BorderRadiusMedium;
            if (placed is not null)
            {
                // A new draw function for each theme, which draws the arrow again in the theme's colors.
                _ = wrap.Draw((context, bounds) => DrawArrow(context, bounds, placed, t, arrow));
            }

            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow16.Ambient);
            _ = surface
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow16.Key)
                .FontWeight(body.Weight)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight);
        });
        return wrap;
    }
}
