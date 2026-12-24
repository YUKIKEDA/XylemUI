using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What a node of a Fluent button holds (design §13.1, "寸法"): the content alone, the content with an icon, an icon alone, a
/// compound button's content, or a split button's part that opens.
/// </summary>
internal enum ButtonKind : byte
{
    /// <summary>Content without an icon.</summary>
    Content,

    /// <summary>Content with an icon, which takes the padding that keeps the button's height with the icon's larger line.</summary>
    ContentWithIcon,

    /// <summary>An icon alone, in a square.</summary>
    IconOnly,

    /// <summary>A compound button's content, with its own padding and text.</summary>
    Compound,

    /// <summary>A split button's part that opens: the chevron with the padding of an icon alone, at least 24 wide.</summary>
    Opener,
}

/// <summary>
/// Where a button stands among the buttons it is joined to (design §13.1, "The button group"): its inner corners are square, and
/// every one but the first has no left border, so that the two borders where they meet are one.
/// </summary>
internal enum ButtonJoin : byte
{
    /// <summary>Joined to none.</summary>
    None,

    /// <summary>The first: its right corners are square.</summary>
    First,

    /// <summary>Between two: its corners are square, and it has no left border.</summary>
    Middle,

    /// <summary>The last: its left corners are square, and it has no left border.</summary>
    Last,
}

/// <summary>
/// The look of one node of a Fluent button, which one effect writes from the theme (design §13.2, "部品がテーマに付いていく形"): the
/// colors at each change of the theme, and the layout's values only when they change, so that a change of the colors lays nothing
/// out again. A value the app set in its <see cref="ButtonStyle"/> wins.
/// </summary>
internal sealed class ButtonDress
{
    // The buttons a button group can join, while they live, in a table of each tree: the tree is a weak key, so that a window
    // whose scopes never cleaned up does not live on in it, and only the tree's UI thread reads and writes its table (PR #1072's
    // review, O2), as the hold buttons' table of Primitives.
    private static readonly ConditionalWeakTable<object, Joinable> _joinable = [];

    private readonly Element _node;
    private readonly Element _text;
    private readonly ButtonAppearance? _appearance;
    private readonly ButtonStyle? _style;
    private readonly ButtonSize _size;
    private readonly ButtonShape _shape;
    private readonly ButtonKind _kind;
    private readonly bool _checks;
    private readonly bool _opens;
    private readonly Signal<ButtonJoin> _join;

    // The compound button's secondary text, or none; and the key of the node, whose hover and press the secondary text and a subtle
    // button's icons follow (design §2.13, "親の状態に従う子の見た目"), or null when nothing follows them.
    private readonly Element _secondary;
    private readonly StateGroup? _group;

    // The colors at rest where the button lies on a part whose fill changes, or null; the effect that writes the look reads it.
    private readonly Func<FluentTheme, PaintStyle?>? _rest;
    private ButtonMetrics? _laid;
    private ButtonJoin _laidJoin;

    private ButtonDress(
        Element node,
        Element text,
        ButtonAppearance? appearance,
        ButtonStyle? style,
        ButtonSize size,
        ButtonShape shape,
        ButtonKind kind,
        bool checks,
        bool opens,
        ButtonJoin join,
        Element secondary,
        Func<FluentTheme, PaintStyle?>? rest
    )
    {
        (_node, _text, _appearance, _style, _size, _shape, _kind) = (node, text, appearance, style, size, shape, kind);
        (_checks, _opens, _secondary, _rest) = (checks, opens, secondary, rest);
        _join = Signal.Create(join);
        if (appearance == ButtonAppearance.Subtle || !secondary.IsNone)
        {
            _group = new StateGroup();
            _ = node.StateGroup(_group);
        }
    }

    /// <summary>
    /// Gives a node the look of a Fluent button, which follows the theme.
    /// </summary>
    /// <param name="theme">The theme provided where the button is made.</param>
    /// <param name="node">The node that takes the button's states.</param>
    /// <param name="text">The node the text style goes on; <see langword="default"/> for none.</param>
    /// <param name="appearance">The appearance; <see langword="null"/> for the hyperlink button's look.</param>
    /// <param name="style">The values of the look the app sets.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <param name="kind">What the node holds.</param>
    /// <param name="checks">Whether the node takes the checked look.</param>
    /// <param name="opens">Whether the node takes the open look.</param>
    /// <param name="join">Where the node stands among the parts it is joined to.</param>
    /// <param name="joinable">Whether a button group can join the node.</param>
    /// <param name="secondary">A compound button's secondary text, which takes its colors from the button's state; <see
    /// langword="default"/> for none.</param>
    /// <param name="rest">Returns the background, border, and foreground that take the place of the appearance's at rest, or <see
    /// langword="null"/> while those stay. The signals it reads write the look again.</param>
    public static void Dress(
        IReadOnlySignal<FluentTheme> theme,
        Element node,
        Element text,
        ButtonAppearance? appearance,
        ButtonStyle? style,
        ButtonSize size,
        ButtonShape shape,
        ButtonKind kind,
        bool checks = false,
        bool opens = false,
        ButtonJoin join = ButtonJoin.None,
        bool joinable = true,
        Element secondary = default,
        Func<FluentTheme, PaintStyle?>? rest = null
    )
    {
        var dress = new ButtonDress(node, text, appearance, style, size, shape, kind, checks, opens, join, secondary, rest);
        _ = Effect.Create(() => dress.Apply(theme.Get()));
        if (joinable)
        {
            Dictionary<Element, ButtonDress> table = _joinable.GetValue(Primitive.TreeKey(node), static _ => new Joinable()).Buttons;
            table[node] = dress;
            Scope.OnCleanup(() => table.Remove(node));
        }
    }

    /// <summary>
    /// Joins a Fluent button to the ones beside it.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="join">Where it stands.</param>
    /// <returns>Whether the node is a Fluent button a group can join.</returns>
    public static bool TryJoin(Element button, ButtonJoin join)
    {
        if (
            button.IsNone
            || !_joinable.TryGetValue(Primitive.TreeKey(button), out Joinable? joinable)
            || !joinable.Buttons.TryGetValue(button, out ButtonDress? dress)
        )
        {
            return false;
        }

        dress._join.Set(join);
        return true;
    }

    /// <summary>
    /// Returns the radius of a shape's corners in a theme.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The radius.</returns>
    public static float RadiusOf(FluentTheme theme, ButtonShape shape) =>
        shape switch
        {
            ButtonShape.Circular => theme.Radii.BorderRadiusCircular,
            ButtonShape.Square => theme.Radii.BorderRadiusNone,
            _ => theme.Radii.BorderRadiusMedium,
        };

    /// <summary>
    /// Returns a radius on the corners a join leaves round.
    /// </summary>
    /// <param name="radius">The radius.</param>
    /// <param name="join">Where the node stands.</param>
    /// <returns>The corners.</returns>
    public static CornerRadii Corners(float radius, ButtonJoin join) =>
        join switch
        {
            ButtonJoin.First => new CornerRadii(radius, 0, 0, radius),
            ButtonJoin.Middle => default,
            ButtonJoin.Last => new CornerRadii(0, radius, radius, 0),
            _ => new CornerRadii(radius),
        };

    private void Apply(FluentTheme theme)
    {
        ButtonLooks looks = ButtonLooks.Of(theme, _appearance);
        ButtonMetrics metrics = ButtonMetrics.Of(theme, _size);
        ButtonJoin join = _join.Get();
        ButtonStyle? style = _style;

        // The text the text leaves of the content take where they set none of their own (design §13.2, "文字のスタイル"). The same
        // values after a change of the colors change nothing.
        if (!_text.IsNone)
        {
            FluentTextStyle text = _kind == ButtonKind.Compound ? metrics.CompoundText : metrics.Text;
            _ = _text.FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
        }

        PaintStyle? rest = _rest?.Invoke(theme);
        Paint border = style?.Border ?? rest?.BorderPaint ?? looks.Border;
        _ = _node
            .Background(style?.Background ?? rest?.Background ?? looks.Background)
            .BorderPaint(border)
            .Foreground(style?.Foreground ?? rest?.Foreground ?? looks.Foreground)
            .CornerRadius(Corners(style?.Radius ?? RadiusOf(theme, _shape), join))
            .Hovered(style?.Hovered ?? looks.Hovered)
            .Pressed(style?.Pressed ?? looks.Pressed)
            .FocusVisible(looks.FocusVisible)
            .Disabled(style?.Disabled ?? looks.Disabled);
        if (_checks)
        {
            _ = _node.Checked(style?.Checked ?? looks.Checked);
        }

        if (_opens)
        {
            _ = _node.Open(looks.Open);
        }

        if (_group is { } group)
        {
            // A subtle button's icons follow its hover and press; an icon the content makes later is dressed when it is made.
            if (_appearance == ButtonAppearance.Subtle)
            {
                _ = Primitive.IconsMade(_node);
                Primitive.GroupColorIcons(_node, group, looks.IconHovered, looks.IconPressed);
            }

            if (!_secondary.IsNone)
            {
                _ = _secondary
                    .Foreground(looks.Secondary)
                    .GroupHovered(group, new PaintStyle { Foreground = looks.SecondaryHovered })
                    .GroupPressed(group, new PaintStyle { Foreground = looks.SecondaryPressed })
                    .Disabled(new PaintStyle { Foreground = looks.SecondaryDisabled });
            }
        }

        // The values of the layout are compared with those the part wrote last, not with the node's: the button is the element the
        // app receives, and ButtonStyle has no size, so a padding or a smallest width the app chained on it stays at a light and dark
        // switch (PR #1573's review). A change of the density that changes a value writes the theme's.
        if (ReferenceEquals(_laid, metrics) && _laidJoin == join)
        {
            return;
        }

        if (_laid is null || !SameLayout(_laid, metrics))
        {
            Lay(metrics);
        }

        if (_laid is null || _laidJoin != join || _laid.BorderWidth != metrics.BorderWidth)
        {
            float width = metrics.BorderWidth;
            float left = join is ButtonJoin.Middle or ButtonJoin.Last ? 0 : width;
            _ = _node.Border(new BorderWidths(left, width, width, width), border);
        }

        (_laid, _laidJoin) = (metrics, join);
    }

    private void Lay(ButtonMetrics metrics)
    {
        // The space between the content's children, in the row the part made for them: the icon and the text, a compound button's
        // icon and its texts, or a menu button's content and its chevron. Other content has no such row.
        float? gap = _kind switch
        {
            ButtonKind.ContentWithIcon => metrics.IconGap,
            ButtonKind.Compound => metrics.CompoundIconGap,
            _ when _opens => metrics.ChevronGap,
            _ => null,
        };
        if (gap is { } space)
        {
            _ = _text.Gap(space);
        }

        switch (_kind)
        {
            case ButtonKind.IconOnly:
                _ = _node.Padding(metrics.IconOnlyPadding).MinWidth(metrics.IconOnly).Width(metrics.IconOnly);
                break;
            case ButtonKind.Opener:
                // Fluent's split button keeps its menu part at least 24 wide, WCAG's smallest target beside another
                // (useSplitButtonStyles.styles.ts, MIN_TARGET_SIZE).
                _ = _node.Padding(metrics.IconOnlyPadding).MinWidth(24);
                break;
            case ButtonKind.Compound:
                ButtonMetrics.Edges e = metrics.Compound;
                _ = _node.Padding(e.Left, e.Top, e.Right, e.Bottom).MinWidth(metrics.MinWidth);
                break;
            case ButtonKind.ContentWithIcon:
                _ = _node.Padding(metrics.PaddingX, metrics.PaddingYWithIcon).MinWidth(metrics.MinWidth);
                break;
            default:
                _ = _node.Padding(metrics.PaddingX, metrics.PaddingY).MinWidth(metrics.MinWidth);
                break;
        }
    }

    // Whether two themes' dimensions lay the node out alike: the densities share them, so a change of the colors or of the density
    // gives the same values.
    private static bool SameLayout(ButtonMetrics a, ButtonMetrics b) =>
        a.PaddingX == b.PaddingX
        && a.PaddingY == b.PaddingY
        && a.PaddingYWithIcon == b.PaddingYWithIcon
        && a.MinWidth == b.MinWidth
        && a.IconOnly == b.IconOnly
        && a.IconOnlyPadding == b.IconOnlyPadding
        && a.Compound == b.Compound
        && a.IconGap == b.IconGap
        && a.ChevronGap == b.ChevronGap
        && a.CompoundIconGap == b.CompoundIconGap
        && a.BorderWidth == b.BorderWidth;

    // The joinable buttons of one tree. A value of a ConditionalWeakTable is a class of our own whose constructor is not public: the
    // table keeps the public parameterless constructor of its value's type for reflection, and a Dictionary's would keep what it
    // drags in (.cursor/rules/aot.mdc).
    private sealed class Joinable
    {
        internal Joinable() { }

        internal Dictionary<Element, ButtonDress> Buttons { get; } = [];
    }
}
