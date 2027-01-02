using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The values of the layout and the look that the developer tools can try (design §12.6, "動いているアプリの値を変えて試す"), each with the name
/// of the chain's method that writes it.
/// </summary>
internal static class StyleValues
{
    private const string LengthText = "a number from 0";
    private const string ColorText = "a color, #RRGGBB or #RRGGBBAA";
    private const string Lengths = "one, two (horizontal, vertical), or four (left, top, right, bottom) numbers from 0";
    private const string Margins = "one, two (horizontal, vertical), or four (left, top, right, bottom) numbers";
    private const string BorderText = "a width or four (left, top, right, bottom), then " + ColorText;
    private const string RadiusText = "one or four (top left, top right, bottom right, bottom left) numbers from 0";
    private const string ShadowText = ColorText + ", then x, y, and the blur, and after them the spread, and then true for an inset one";
    private const string OpacityText = "a number from 0 to 1";
    private const string FontSizeText = "a number above 0";
    private const string FontWeightText = "a whole number from 1 to 999";

    private static readonly StylePart<LayoutStyle> Layout = new(
        StyleSlot.Layout,
        static (tree, node) => tree.WrittenStyleOf(node),
        static (tree, node, style) => tree.SetStyle(node, style)
    );

    private static readonly StylePart<Paint?> BorderPaint = new(
        StyleSlot.BorderPaint,
        static (tree, node) => tree.Nodes.GetRef(node).Visual?.BorderPaint,
        static (tree, node, paint) => tree.SetBorderPaint(node, paint)
    );

    /// <summary>
    /// Gets the values of a node, in the order the tools list them.
    /// </summary>
    public static IReadOnlyList<StyleValue> All { get; } =
    [
        Sides("Padding", static style => style.Padding, static (style, value) => style with { Padding = value }),
        new PartValue<LayoutStyle>(
            "Margin",
            Layout,
            static style => StyleText.OfSides(Of(style.Margin.Left), Of(style.Margin.Top), Of(style.Margin.Right), Of(style.Margin.Bottom)),
            static (text, _) =>
            {
                (float left, float top, float right, float bottom) = ReadSides(text, Margins, float.MinValue);
                var margin = EdgeInsets.Margin(left, top, right, bottom);
                return style => style with { Margin = margin };
            },
            static text => ".Margin(" + text.Numbers() + ")"
        ),
        new PartValue<LayoutStyle>("Gap", Layout, static style => GapOf(style.Algorithm), ReadGap, static text => ".Gap(" + text.Numbers() + ")"),
        Length("Width", static style => style.Width, static (style, value) => style with { Width = value }),
        Length("Height", static style => style.Height, static (style, value) => style with { Height = value }),
        Length("MinWidth", static style => style.MinWidth, static (style, value) => style with { MinWidth = value }),
        Length("MinHeight", static style => style.MinHeight, static (style, value) => style with { MinHeight = value }),
        Length("MaxWidth", static style => style.MaxWidth, static (style, value) => style with { MaxWidth = value }),
        Length("MaxHeight", static style => style.MaxHeight, static (style, value) => style with { MaxHeight = value }),
        Fraction("WidthFraction", static style => style.Width, static (style, value) => style with { Width = value }),
        Fraction("HeightFraction", static style => style.Height, static (style, value) => style with { Height = value }),
        Factor("FlexGrow", static style => style.FlexGrow, static (style, value) => style with { FlexGrow = value }),
        Factor("FlexShrink", static style => style.FlexShrink, static (style, value) => style with { FlexShrink = value }),
        new PartValue<LayoutStyle>(
            "FlexBasis",
            Layout,
            static style => PixelsOf(style.FlexBasis),
            static (text, _) =>
            {
                const string Wanted = LengthText + ", or null";
                text.CheckCount(Wanted, 1);
                Length basis = text.IsNull ? XylemUI.Length.Auto : XylemUI.Length.Px(text.Number(0, Wanted));
                return style => style with { FlexBasis = basis };
            },
            static text => ".FlexBasis(" + (text.IsNull ? "null" : text.Numbers()) + ")"
        ),
        new PartValue<LayoutStyle>("Direction", Layout, static style => DirectionOf(style.Algorithm)?.ToString(), ReadDirection, DirectionCode),
        Container(
            "AlignItems",
            static algorithm =>
                algorithm switch
                {
                    LayoutAlgorithm.Flex { Props: var flex } => Of(flex.AlignItems),
                    LayoutAlgorithm.Grid { Props: var grid } => Of(grid.AlignItems),
                    _ => null,
                },
            static text => new ContainerAlignment(AlignItems: ReadItem(text)),
            "AlignItems"
        ),
        Own("AlignSelf", static style => style.AlignSelf, static (style, value) => style with { AlignSelf = value }),
        Container(
            "AlignContent",
            static algorithm =>
                algorithm switch
                {
                    LayoutAlgorithm.Flex { Props: var flex } => Of(flex.AlignContent),
                    LayoutAlgorithm.Grid { Props: var grid } => Of(grid.AlignContent),
                    LayoutAlgorithm.Block { Props: var block } => Of(block.AlignContent),
                    _ => null,
                },
            static text => new ContainerAlignment(AlignContent: ReadContent(text)),
            "JustifyContent"
        ),
        Container(
            "JustifyContent",
            static algorithm =>
                algorithm switch
                {
                    LayoutAlgorithm.Flex { Props: var flex } => Of(flex.JustifyContent),
                    LayoutAlgorithm.Grid { Props: var grid } => Of(grid.JustifyContent),
                    _ => null,
                },
            static text => new ContainerAlignment(JustifyContent: ReadContent(text)),
            "JustifyContent"
        ),
        Container(
            "JustifyItems",
            static algorithm =>
                algorithm switch
                {
                    LayoutAlgorithm.Grid { Props: var grid } => Of(grid.JustifyItems),
                    LayoutAlgorithm.Block { Props: var block } => Of(block.JustifyItems),
                    _ => null,
                },
            static text => new ContainerAlignment(JustifyItems: ReadItem(text)),
            "AlignItems"
        ),
        Own("JustifySelf", static style => style.JustifySelf, static (style, value) => style with { JustifySelf = value }),
        OnePaint(
            "Background",
            new(
                StyleSlot.Background,
                static (tree, node) => tree.Nodes.GetRef(node).Visual?.Background,
                static (tree, node, paint) => tree.SetBackground(node, paint)
            )
        ),
        new PartValue<Color?>(
            "Foreground",
            new(StyleSlot.Foreground, static (tree, node) => ForegroundOf(tree, node), WriteForeground),
            static color => color is { } value ? StyleText.Of(value) : null,
            static (text, _) =>
            {
                Color color = ReadColor(text);
                return _ => color;
            },
            static text => ".Foreground(" + text.ColorCode(0) + ")"
        ),
        new BorderStyleValue(Layout, BorderPaint),
        OnePaint("BorderPaint", BorderPaint),
        new PartValue<CornerRadii>(
            "CornerRadius",
            new(
                StyleSlot.CornerRadius,
                static (tree, node) => tree.Nodes.GetRef(node).Visual?.Radii ?? default,
                static (tree, node, radii) => tree.SetCornerRadii(node, radii)
            ),
            static radii =>
                radii == new CornerRadii(radii.TopLeft)
                    ? StyleText.Of(radii.TopLeft)
                    : string.Join(
                        ", ",
                        StyleText.Of(radii.TopLeft),
                        StyleText.Of(radii.TopRight),
                        StyleText.Of(radii.BottomRight),
                        StyleText.Of(radii.BottomLeft)
                    ),
            static (text, _) =>
            {
                text.CheckCount(RadiusText, 1, 4);
                float first = text.Number(0, RadiusText);
                CornerRadii radii =
                    text.Count == 1
                        ? new CornerRadii(first)
                        : new CornerRadii(first, text.Number(1, RadiusText), text.Number(2, RadiusText), text.Number(3, RadiusText));
                return _ => radii;
            },
            static text => text.Count == 1 ? ".CornerRadius(" + text.Numbers() + ")" : ".CornerRadius(new CornerRadii(" + text.Numbers() + "))"
        ),
        new PartValue<BoxShadow?>(
            "Shadow",
            new(
                StyleSlot.Shadow,
                static (tree, node) => tree.Nodes.GetRef(node).Visual?.Shadow,
                static (tree, node, shadow) => tree.SetShadow(node, shadow)
            ),
            static shadow => shadow is { } value ? Of(value) : null,
            static (text, _) =>
            {
                BoxShadow shadow = ReadShadow(text);
                return _ => shadow;
            },
            ShadowCode
        ),
        new PartValue<float>(
            "Opacity",
            new(
                StyleSlot.Opacity,
                static (tree, node) => tree.Nodes.GetRef(node).Visual?.Opacity ?? 1,
                static (tree, node, opacity) => tree.SetOpacity(node, opacity)
            ),
            StyleText.Of,
            static (text, _) =>
            {
                float opacity = ReadOpacity(text);
                return _ => opacity;
            },
            static text => ".Opacity(" + text.Numbers() + ")"
        ),
        new PartValue<float?>(
            "FontSize",
            new(
                StyleSlot.FontSize,
                static (tree, node) => tree.OwnTextStyleOf(node, TextStyleFields.Size) is { Fields: not TextStyleFields.None } own ? own.Size : null,
                static (tree, node, size) =>
                    tree.WriteTextStyleField(
                        node,
                        TextStyleFields.Size,
                        size is { } value ? new() { Fields = TextStyleFields.Size, Size = value } : default
                    )
            ),
            static size => size is { } value ? StyleText.Of(value) : null,
            static (text, _) =>
            {
                text.CheckCount(FontSizeText, 1);
                float size = text.Number(0, FontSizeText, float.Epsilon);
                return _ => size;
            },
            static text => ".FontSize(" + text.Numbers() + ")"
        ),
        new PartValue<FontWeight?>(
            "FontWeight",
            new(
                StyleSlot.FontWeight,
                static (tree, node) =>
                    tree.OwnTextStyleOf(node, TextStyleFields.Weight) is { Fields: not TextStyleFields.None } own ? own.Weight : null,
                static (tree, node, weight) =>
                    tree.WriteTextStyleField(
                        node,
                        TextStyleFields.Weight,
                        weight is { } value ? new() { Fields = TextStyleFields.Weight, Weight = value } : default
                    )
            ),
            static weight => weight is { } value ? StyleText.Of(value.Value) : null,
            static (text, _) =>
            {
                text.CheckCount(FontWeightText, 1);
                float weight = text.Number(0, FontWeightText, 1, 999);
                if (weight != MathF.Truncate(weight))
                {
                    throw text.Wrong(FontWeightText);
                }

                var value = new FontWeight((int)weight);
                return _ => value;
            },
            static text => ".FontWeight(new FontWeight(" + text.Numbers() + "))"
        ),
    ];

    /// <summary>
    /// Gets the values of a node's look in a state.
    /// </summary>
    public static IReadOnlyList<(PseudoState State, IReadOnlyList<StyleValue> Values)> OfStates { get; } =
    [
        (
            PseudoState.Hovered,
            OfState(
                nameof(PseudoState.Hovered),
                new(
                    StyleSlot.Hovered,
                    static (tree, node) => tree.Nodes.GetRef(node).Visual?.States?.Hovered,
                    static (tree, node, style) => tree.SetHoveredStyle(node, style)
                )
            )
        ),
        (
            PseudoState.Pressed,
            OfState(
                nameof(PseudoState.Pressed),
                new(
                    StyleSlot.Pressed,
                    static (tree, node) => tree.Nodes.GetRef(node).Visual?.States?.Pressed,
                    static (tree, node, style) => tree.SetPressedStyle(node, style)
                )
            )
        ),
    ];

    /// <summary>
    /// Returns the values of a node's look in a state, or its own.
    /// </summary>
    /// <param name="state">The state, one of <see cref="OfStates"/>, or none.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<StyleValue> Of(PseudoState state) =>
        state == PseudoState.None ? All : OfStates.First(look => look.State == state).Values;

    /// <summary>
    /// Returns a paint as the tools write one.
    /// </summary>
    /// <param name="paint">The paint.</param>
    /// <returns>Its color, or the word for a gradient, which the tools show and do not try.</returns>
    public static string Of(Paint paint) => paint.Gradient is null ? StyleText.Of(paint.Color) : "Gradient";

    private static PartValue<LayoutStyle> Sides(
        string name,
        Func<LayoutStyle, EdgeInsets<LengthPercentage>> read,
        Func<LayoutStyle, EdgeInsets<LengthPercentage>, LayoutStyle> write
    ) =>
        new(
            name,
            Layout,
            style =>
            {
                EdgeInsets<LengthPercentage> sides = read(style);
                return StyleText.OfSides(Of(sides.Left), Of(sides.Top), Of(sides.Right), Of(sides.Bottom));
            },
            (text, _) =>
            {
                (float left, float top, float right, float bottom) = ReadSides(text, Lengths, 0);
                var sides = EdgeInsets.Px(left, top, right, bottom);
                return style => write(style, sides);
            },
            text => "." + name + "(" + text.Numbers() + ")"
        );

    private static PartValue<LayoutStyle> Length(string name, Func<LayoutStyle, Length> read, Func<LayoutStyle, Length, LayoutStyle> write) =>
        new(
            name,
            Layout,
            style => PixelsOf(read(style)),
            (text, _) =>
            {
                text.CheckCount(LengthText, 1);
                Length length = XylemUI.Length.Px(text.Number(0, LengthText));
                return style => write(style, length);
            },
            text => "." + name + "(" + text.Numbers() + ")"
        );

    private static PartValue<LayoutStyle> Fraction(string name, Func<LayoutStyle, Length> read, Func<LayoutStyle, Length, LayoutStyle> write) =>
        new(
            name,
            Layout,
            style => read(style) is { IsPercent: true } length ? StyleText.Of(length.Value) : null,
            (text, _) =>
            {
                text.CheckCount(LengthText, 1);
                Length length = XylemUI.Length.Percent(text.Number(0, LengthText));
                return style => write(style, length);
            },
            text => "." + name + "(" + text.Numbers() + ")"
        );

    private static PartValue<LayoutStyle> Factor(string name, Func<LayoutStyle, float> read, Func<LayoutStyle, float, LayoutStyle> write) =>
        new(
            name,
            Layout,
            style => StyleText.Of(read(style)),
            (text, _) =>
            {
                text.CheckCount(LengthText, 1);
                float factor = text.Number(0, LengthText);
                return style => write(style, factor);
            },
            text => "." + name + "(" + text.Numbers() + ")"
        );

    private static PartValue<LayoutStyle> Container(
        string name,
        Func<LayoutAlgorithm, string?> read,
        Func<StyleText, ContainerAlignment> parse,
        string type
    ) =>
        new(
            name,
            Layout,
            style => read(style.Algorithm),
            (text, app) =>
            {
                ContainerAlignment alignment = parse(text);
                return app.Algorithm.WithContainerAlignment(alignment) is null
                    ? throw NotTaken(name)
                    : style => style with { Algorithm = style.Algorithm.WithContainerAlignment(alignment) ?? style.Algorithm };
            },
            text => "." + name + "(" + AlignmentCode(text, type) + ")"
        );

    private static PartValue<LayoutStyle> Own(
        string name,
        Func<LayoutStyle, ItemAlignment?> read,
        Func<LayoutStyle, ItemAlignment?, LayoutStyle> write
    ) =>
        new(
            name,
            Layout,
            style => read(style) is { } own ? Of(own) : null,
            (text, _) =>
            {
                ItemAlignment? own = text.IsNull ? null : ReadItem(text);
                return style => write(style, own);
            },
            text => "." + name + "(" + (text.IsNull ? "null" : AlignmentCode(text, "AlignItems")) + ")"
        );

    private static PartValue<Paint?> OnePaint(string name, StylePart<Paint?> part) =>
        new(
            name,
            part,
            static paint => paint is { } value ? Of(value) : null,
            static (text, _) =>
            {
                Color color = ReadColor(text);
                return _ => color;
            },
            text => "." + name + "(" + text.ColorCode(0) + ")"
        );

    private static PartValue<PaintStyle?>[] OfState(string state, StylePart<PaintStyle?> part)
    {
        return
        [
            Value(
                "Background",
                static style => style.Background is { } paint ? Of(paint) : null,
                static text =>
                {
                    Color color = ReadColor(text);
                    return style => style with { Background = color };
                },
                static text => text.ColorCode(0)
            ),
            Value(
                "Foreground",
                static style => style.Foreground is { } color ? StyleText.Of(color) : null,
                static text =>
                {
                    Color color = ReadColor(text);
                    return style => style with { Foreground = color };
                },
                static text => text.ColorCode(0)
            ),
            Value(
                "BorderPaint",
                static style => style.BorderPaint is { } paint ? Of(paint) : null,
                static text =>
                {
                    Color color = ReadColor(text);
                    return style => style with { BorderPaint = color };
                },
                static text => text.ColorCode(0)
            ),
            Value(
                "Opacity",
                static style => style.Opacity is { } opacity ? StyleText.Of(opacity) : null,
                static text =>
                {
                    float opacity = ReadOpacity(text);
                    return style => style with { Opacity = opacity };
                },
                static text => text.Numbers()
            ),
        ];

        PartValue<PaintStyle?> Value(
            string name,
            Func<PaintStyle, string?> format,
            Func<StyleText, Func<PaintStyle, PaintStyle>> parse,
            Func<StyleText, string> code
        ) =>
            new(
                name,
                part,
                style => style is { } look ? format(look) : null,
                (text, _) =>
                {
                    Func<PaintStyle, PaintStyle> change = parse(text);
                    return style => change(style ?? default);
                },
                text => "." + state + "(new PaintStyle { " + name + " = " + code(text) + " })"
            );
    }

    private static DevToolsException NotTaken(string name) =>
        new(DevToolsError.BadRequest, "The node's layout has no " + name + ": the kind of its container does not take it.");

    private static string Of(LengthPercentage length) => length.IsPercent ? StyleText.Of(length.Value * 100) + "%" : StyleText.Of(length.Value);

    private static string Of(LengthPercentageAuto length) =>
        length.IsAuto ? "auto"
        : length.IsPercent ? StyleText.Of(length.Value * 100) + "%"
        : StyleText.Of(length.Value);

    private static string Of(ItemAlignment alignment) => alignment.Safe ? alignment.Keyword + ", Safe" : alignment.Keyword.ToString();

    private static string Of(ContentAlignment alignment) => alignment.Safe ? alignment.Keyword + ", Safe" : alignment.Keyword.ToString();

    private static string Of(BoxShadow shadow)
    {
        string text = string.Join(
            ", ",
            StyleText.Of(shadow.Color),
            StyleText.Of(shadow.Offset.X),
            StyleText.Of(shadow.Offset.Y),
            StyleText.Of(shadow.BlurRadius)
        );
        return shadow.Inset ? text + ", " + StyleText.Of(shadow.Spread) + ", true"
            : shadow.Spread != 0 ? text + ", " + StyleText.Of(shadow.Spread)
            : text;
    }

    // A size the chain's method for pixels does not write shows as its keyword; a share of the parent's is the fraction's.
    private static string? PixelsOf(Length length) =>
        length.IsPx ? StyleText.Of(length.Value)
        : length.IsAuto || length.IsPercent ? null
        : length.Kind.ToString();

    private static string? GapOf(LayoutAlgorithm algorithm) =>
        algorithm switch
        {
            LayoutAlgorithm.Flex { Props: var flex } => Pair(flex.RowGap, flex.ColumnGap),
            LayoutAlgorithm.Grid { Props: var grid } => Pair(grid.RowGap ?? default, grid.ColumnGap ?? default),
            LayoutAlgorithm.Virtual { Props: var list } => Of(list.Gap),
            _ => null,
        };

    // The method gives both one gap; a theme can give two, which show as the rows' and the columns'.
    private static string Pair(LengthPercentage rows, LengthPercentage columns) => rows == columns ? Of(rows) : Of(rows) + ", " + Of(columns);

    private static FlexDirection? DirectionOf(LayoutAlgorithm algorithm) =>
        algorithm is LayoutAlgorithm.Flex { Props: var flex } ? flex.Direction : null;

    private static Func<LayoutStyle, LayoutStyle> ReadGap(StyleText text, LayoutStyle app)
    {
        text.CheckCount(LengthText, 1);
        var gap = LengthPercentage.Px(text.Number(0, LengthText));
        if (app.Algorithm is LayoutAlgorithm.Virtual { Props.Tiles: true } || app.Algorithm.WithGap(gap) is null)
        {
            throw NotTaken("Gap");
        }

        return style =>
            style.Algorithm is LayoutAlgorithm.Virtual { Props.Tiles: true }
                ? style
                : style with
                {
                    Algorithm = style.Algorithm.WithGap(gap) ?? style.Algorithm,
                };
    }

    private static Func<LayoutStyle, LayoutStyle> ReadDirection(StyleText text, LayoutStyle app)
    {
        text.CheckCount("one of " + string.Join(", ", Enum.GetNames<FlexDirection>()), 1);
        FlexDirection direction = text.Name<FlexDirection>(0);
        return DirectionOf(app.Algorithm) is null
            ? throw NotTaken("Direction")
            : style =>
                style.Algorithm is LayoutAlgorithm.Flex { Props: var flex }
                    ? style with
                    {
                        Algorithm = new LayoutAlgorithm.Flex(flex with { Direction = direction }),
                    }
                    : style;
    }

    private static string DirectionCode(StyleText text) =>
        text.Name<FlexDirection>(0) switch
        {
            FlexDirection.Row => "Row",
            FlexDirection.RowReverse => "Row, .Reverse()",
            FlexDirection.Column => "Column",
            _ => "Column, .Reverse()",
        };

    private static (float Left, float Top, float Right, float Bottom) ReadSides(StyleText text, string wanted, float min)
    {
        text.CheckCount(wanted, 1, 2, 4);
        float first = text.Number(0, wanted, min);
        if (text.Count == 1)
        {
            return (first, first, first, first);
        }

        float second = text.Number(1, wanted, min);
        return text.Count == 2 ? (first, second, first, second) : (first, second, text.Number(2, wanted, min), text.Number(3, wanted, min));
    }

    private static Color ReadColor(StyleText text)
    {
        text.CheckCount(ColorText, 1);
        return text.Color(0, ColorText);
    }

    private static float ReadOpacity(StyleText text)
    {
        text.CheckCount(OpacityText, 1);
        return text.Number(0, OpacityText, 0, 1);
    }

    private static BoxShadow ReadShadow(StyleText text)
    {
        text.CheckCount(ShadowText, 4, 5, 6);
        bool inset = false;
        if (text.Count == 6 && !bool.TryParse(text.Part(5), out inset))
        {
            throw text.Wrong(ShadowText);
        }

        return new BoxShadow(
            text.Color(0, ShadowText),
            new Vector2(text.Number(1, ShadowText, float.MinValue), text.Number(2, ShadowText, float.MinValue)),
            text.Number(3, ShadowText),
            text.Count > 4 ? text.Number(4, ShadowText, float.MinValue) : 0,
            inset
        );
    }

    private static string ShadowCode(StyleText text)
    {
        string code =
            ".Shadow(new BoxShadow("
            + text.ColorCode(0)
            + ", new Vector2("
            + text.NumberCode(1)
            + ", "
            + text.NumberCode(2)
            + "), "
            + text.NumberCode(3);
        return code + (text.Count > 4 ? ", " + text.NumberCode(4) : string.Empty) + (text.Count > 5 ? ", " + text.Part(5) : string.Empty) + "))";
    }

    private static ItemAlignment ReadItem(StyleText text)
    {
        AlignItems value = text.Name<AlignItems>(0);
        return new ItemAlignment(
            (AlignItemsKeyword)value,
            ReadSafe(text, value is (>= AlignItems.Start and <= AlignItems.Center) or >= AlignItems.SelfStart)
        );
    }

    private static ContentAlignment ReadContent(StyleText text)
    {
        JustifyContent value = text.Name<JustifyContent>(0);
        return new ContentAlignment((AlignContentKeyword)value, ReadSafe(text, value is >= JustifyContent.Start and <= JustifyContent.Center));
    }

    // Safe goes with a position only, as in the chain's methods.
    private static bool ReadSafe(StyleText text, bool isPosition)
    {
        const string Wanted = "an alignment, and after Start, End, FlexStart, FlexEnd, Center, SelfStart, or SelfEnd also Safe";
        text.CheckCount(Wanted, 1, 2);
        bool safe = text.Count == 2 && text.Name<OverflowAlignment>(1) == OverflowAlignment.Safe;
        return safe && !isPosition ? throw text.Wrong(Wanted) : safe;
    }

    private static string AlignmentCode(StyleText text, string type) =>
        type + "." + text.Part(0) + (text.Count > 1 ? ", OverflowAlignment." + text.Part(1) : string.Empty);

    private static Color? ForegroundOf(UiTree tree, NodeHandle node)
    {
        ref UiNode n = ref tree.Nodes.GetRef(node);
        return n.Text is { } leaf ? leaf.Color : n.Visual?.Foreground;
    }

    private static void WriteForeground(UiTree tree, NodeHandle node, Color? color)
    {
        if (tree.Nodes.GetRef(node).Text is null)
        {
            tree.SetForeground(node, color);
        }
        else
        {
            tree.SetTextColor(node, color);
        }
    }

    // The width of a border with its paint: the one method that writes two setters.
    private sealed class BorderStyleValue(StylePart<LayoutStyle> layout, StylePart<Paint?> paint) : StyleValue("Border")
    {
        public override string? AppValueOf(UiTree tree, NodeHandle node)
        {
            string widths = WidthsOf(layout.AppValueOf(tree, node));
            return paint.AppValueOf(tree, node) is { } color ? widths + ", " + Of(color)
                : widths == "0" ? null
                : widths;
        }

        public override string Try(UiTree tree, NodeHandle node, string text)
        {
            var parts = new StyleText(Name, text);
            parts.CheckCount(BorderText, 2, 5);
            Color color = parts.Color(parts.Count - 1, BorderText);
            float left = parts.Number(0, BorderText);
            EdgeInsets<LengthPercentage> widths =
                parts.Count == 2
                    ? EdgeInsets.All(left)
                    : EdgeInsets.Px(left, parts.Number(1, BorderText), parts.Number(2, BorderText), parts.Number(3, BorderText));
            LayoutStyle style = layout.AppValueOf(tree, node);
            Paint? app = paint.AppValueOf(tree, node);
            tree.Tried.Set(node, layout.Slot, Name, written => written with { Border = widths }, style);
            layout.Write(tree, node, style);
            tree.Tried.Set(node, paint.Slot, Name, _ => color, app);
            paint.Write(tree, node, app);
            return WidthsOf(style with { Border = widths }) + ", " + StyleText.Of(color);
        }

        public override bool Undo(UiTree tree, NodeHandle node)
        {
            LayoutStyle style = layout.AppValueOf(tree, node);
            Paint? app = paint.AppValueOf(tree, node);
            if (!tree.Tried.Unset(node, layout.Slot, Name))
            {
                return false;
            }

            _ = tree.Tried.Unset(node, paint.Slot, Name);
            layout.Write(tree, node, style);
            paint.Write(tree, node, app);
            return true;
        }

        public override string CodeOf(string text)
        {
            var parts = new StyleText(Name, text);
            string color = parts.ColorCode(parts.Count - 1);
            return parts.Count == 2
                ? ".Border(" + parts.NumberCode(0) + ", " + color + ")"
                : ".Border(new BorderWidths(" + string.Join(", ", Enumerable.Range(0, 4).Select(parts.NumberCode)) + "), " + color + ")";
        }

        // One width or all four: the method takes no two.
        private static string WidthsOf(in LayoutStyle style)
        {
            EdgeInsets<LengthPercentage> widths = style.Border;
            return widths == EdgeInsets<LengthPercentage>.All(widths.Left)
                ? Of(widths.Left)
                : string.Join(", ", Of(widths.Left), Of(widths.Top), Of(widths.Right), Of(widths.Bottom));
        }
    }
}
