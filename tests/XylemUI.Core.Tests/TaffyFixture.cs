using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace XylemUI.Tests;

// Taffy's XML layout tests (Fixtures/Taffy, Chrome's results, MIT) and XylemUI's in the same form (Fixtures/XylemUI, made from
// Chrome with Taffy's gentest): reads a test, builds the UI tree it describes, lays it out in the test's viewport, and compares
// the rounded rectangles with Chrome's (design §3.2, the reference of the layout tests).
internal static class TaffyFixture
{
    // Ahem: every character is a 10 x 10 square; a zero-width space is the only break opportunity (Taffy's test measure).
    private const float AhemSize = 10;
    private const char ZeroWidthSpace = '​';

    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    private static readonly Dictionary<string, XElement> Tests = Load();

    public static IEnumerable<string> Names => Tests.Keys.Order(StringComparer.Ordinal);

    // Why a test is left out, or null when it is in the scope of the rows done so far (TaffyFixtureScope).
    public static string? ExclusionOf(string name) => TaffyFixtureScope.ExclusionOf(name, Tests[name]);

    // Lays the test out and returns the differences from Chrome's results, one line each; empty when it matches.
    public static IReadOnlyList<string> Run(string name)
    {
        XElement test = Tests[name];
        var tree = new UiTree();
        XElement rootElement = test.Element("input")!.Elements().First();
        NodeHandle root = Build(tree, rootElement);
        XElement viewport = test.Element("viewport")!;
        Invalidation.NotifyViewport(
            tree,
            root,
            new AvailableSize(ParseViewport(viewport.Attribute("width")?.Value), ParseViewport(viewport.Attribute("height")?.Value))
        );
        LayoutEngine.RunLayoutPass(tree);

        var differences = new List<string>();
        bool round = test.Attribute("use-rounding")?.Value != "false";
        Compare(tree, root, test.Element("expectations")!.Element("node")!, 0, 0, round, "root", differences);
        return differences;
    }

    // Compares a tree that a test built through the public element methods and laid out with the test's input and Chrome's
    // results: each node's inset, margin, largest sizes, own alignments, a container's alignments, and a flex container's
    // direction, and the position of each node below the root, against the style the test's attributes give, and each node's rectangle as Run compares it. The root's position
    // is the scene's: Taffy's tests make every root absolute in its viewport. Empty when both match.
    public static IReadOnlyList<string> CompareBuilt(string name, UiTree tree, NodeHandle root)
    {
        XElement test = Tests[name];
        var differences = new List<string>();
        CompareStyles(tree, root, test.Element("input")!.Elements().First(), "root", differences, isRoot: true);
        bool round = test.Attribute("use-rounding")?.Value != "false";
        Compare(tree, root, test.Element("expectations")!.Element("node")!, 0, 0, round, "root", differences);
        return differences;
    }

    private static void CompareStyles(UiTree tree, NodeHandle node, XElement input, string path, List<string> differences, bool isRoot)
    {
        LayoutStyle want = StyleOf(input);
        LayoutStyle actual = tree.Nodes.GetRef(node).Layout.Style;
        if (
            (!isRoot && actual.Position != want.Position)
            || actual.Inset != want.Inset
            || actual.Margin != want.Margin
            || actual.MaxWidth != want.MaxWidth
            || actual.MaxHeight != want.MaxHeight
        )
        {
            differences.Add(
                $"{path}: expected {want.Position} {want.Inset} {want.Margin} {want.MaxWidth} {want.MaxHeight}, got {actual.Position} {actual.Inset} {actual.Margin} {actual.MaxWidth} {actual.MaxHeight}"
            );
        }

        if (
            input.Elements().Any()
            && (actual.Algorithm, want.Algorithm) is (LayoutAlgorithm.Flex flex, LayoutAlgorithm.Flex wanted)
            && flex.Props.Direction != wanted.Props.Direction
        )
        {
            differences.Add($"{path}: expected the direction {wanted.Props.Direction}, got {flex.Props.Direction}");
        }

        if (actual.AlignSelf != want.AlignSelf || actual.JustifySelf != want.JustifySelf)
        {
            differences.Add($"{path}: expected the own alignments {want.AlignSelf} {want.JustifySelf}, got {actual.AlignSelf} {actual.JustifySelf}");
        }

        if (input.Elements().Any() && AlignmentsOf(actual.Algorithm) != AlignmentsOf(want.Algorithm))
        {
            differences.Add($"{path}: expected the container's alignments {AlignmentsOf(want.Algorithm)}, got {AlignmentsOf(actual.Algorithm)}");
        }

        int index = 0;
        NodeHandle child = tree.Nodes.GetRef(node).FirstChild;
        foreach (XElement childInput in input.Elements())
        {
            CompareStyles(tree, child, childInput, $"{path}/{index}", differences, isRoot: false);
            child = tree.Nodes.GetRef(child).NextSibling;
            index++;
        }
    }

    // The four alignments of a container that has children: a flex container's, a grid's, or a block's, with the fields it lacks
    // at their default.
    private static ContainerAlignment AlignmentsOf(LayoutAlgorithm algorithm) =>
        algorithm switch
        {
            LayoutAlgorithm.Flex flex => new(flex.Props.JustifyContent, flex.Props.AlignItems, flex.Props.AlignContent, default),
            LayoutAlgorithm.Grid grid => new(grid.Props.JustifyContent, grid.Props.AlignItems, grid.Props.AlignContent, grid.Props.JustifyItems),
            LayoutAlgorithm.Block block => new(default(ContentAlignment), default(ItemAlignment), block.Props.AlignContent, block.Props.JustifyItems),
            _ => default,
        };

    private static Dictionary<string, XElement> Load()
    {
        var tests = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (string file in System.IO.Directory.EnumerateFiles(Directory, "*.xml", SearchOption.AllDirectories))
        {
            string group = Path.GetFileNameWithoutExtension(file);
            foreach (XElement test in XDocument.Load(file).Root!.Elements("test"))
            {
                tests.Add($"{group}/{test.Attribute("name")!.Value}", test);
            }
        }

        return tests;
    }

    private static NodeHandle Build(UiTree tree, XElement element)
    {
        LayoutStyle style = StyleOf(element);
        NodeHandle node;
        if (element.Elements().Any())
        {
            node = tree.CreateNode(style);
            foreach (XElement child in element.Elements())
            {
                tree.AppendChild(node, Build(tree, child));
            }
        }
        else
        {
            string text = element.Value.Trim();
            node = text.Length == 0 ? tree.CreateNode(style) : tree.CreateNode(style, AhemMeasure(text), AhemWidths(text));
        }

        OptionalSize intrinsic = ContainIntrinsicSizeOf(element);
        if (!float.IsNaN(intrinsic.Width) || !float.IsNaN(intrinsic.Height))
        {
            tree.SetContainIntrinsicSize(node, intrinsic);
        }

        // The tests write the direction on every node, as Chrome computed it.
        if (element.Attribute("direction")?.Value is { } direction)
        {
            tree.SetDirection(node, direction == "rtl" ? Direction.Rtl : Direction.Ltr);
        }

        return node;
    }

    // The content widths of Ahem text, as AhemMeasure gives them under a min-content and a max-content width; they do not
    // depend on the height.
    private static IntrinsicWidthsFunc AhemWidths(string text)
    {
        string[] runs = text.Split(ZeroWidthSpace);
        float longest = runs.Max(run => run.Length) * AhemSize;
        float total = runs.Sum(run => run.Length) * AhemSize;
        return _ => new IntrinsicWidths(longest, total, DependsOnHeight: false);
    }

    // Taffy's test measure for Ahem text: the min-content width is the longest run between break opportunities, the max-content
    // width all of them, and the height ten pixels a line at the width given.
    private static MeasureFunc AhemMeasure(string text)
    {
        string[] runs = text.Split(ZeroWidthSpace);
        int longest = runs.Max(run => run.Length);
        int total = runs.Sum(run => run.Length);
        return (known, available) =>
        {
            if (known.IsComplete)
            {
                return MeasureResult.Of(known.Width, known.Height);
            }

            float fromSpace = available.Width.Kind switch
            {
                AvailableSpaceKind.MinContent => longest * AhemSize,
                AvailableSpaceKind.MaxContent => total * AhemSize,
                _ => Math.Min(available.Width.Value, total * AhemSize),
            };
            float width = Math.Max(Maybe.Or(known.Width, fromSpace), longest * AhemSize);
            float height = known.Height;
            if (float.IsNaN(height))
            {
                int perLine = (int)Math.Floor(width / AhemSize);
                int lines = 1;
                int current = 0;
                foreach (string run in runs)
                {
                    if (current + run.Length > perLine)
                    {
                        if (current > 0)
                        {
                            lines++;
                        }

                        current = run.Length;
                    }
                    else
                    {
                        current += run.Length;
                    }
                }

                height = lines * AhemSize;
            }

            return MeasureResult.Of(width, height);
        };
    }

    private static LayoutStyle StyleOf(XElement e) =>
        new()
        {
            Algorithm =
                e.Attribute("display")?.Value == "grid" ? new LayoutAlgorithm.Grid(GridPropsOf(e))
                : e.Attribute("display")?.Value is "block" or "flow-root"
                    ? new LayoutAlgorithm.Block(
                        new BlockProps
                        {
                            JustifyItems = ParseAlignItems(e, "justify-items") ?? default,
                            AlignContent = ParseAlignContent(e, "align-content"),
                        }
                    )
                : new LayoutAlgorithm.Flex(
                    new FlexProps
                    {
                        Direction = e.Attribute("flex-direction")?.Value switch
                        {
                            "column" => FlexDirection.Column,
                            "row-reverse" => FlexDirection.RowReverse,
                            "column-reverse" => FlexDirection.ColumnReverse,
                            _ => FlexDirection.Row,
                        },
                        Wrap = e.Attribute("flex-wrap")?.Value switch
                        {
                            "wrap" => FlexWrap.Wrap,
                            "wrap-reverse" => FlexWrap.WrapReverse,
                            _ => FlexWrap.NoWrap,
                        },
                        JustifyContent = ParseAlignContent(e, "justify-content"),
                        AlignItems = ParseAlignItems(e, "align-items") ?? default,
                        AlignContent = ParseAlignContent(e, "align-content"),
                        ColumnGap = ParseLengthPercentage(e.Attribute("column-gap")?.Value),
                        RowGap = ParseLengthPercentage(e.Attribute("row-gap")?.Value),
                    }
                ),
            Position = e.Attribute("position")?.Value == "absolute" ? Position.Absolute : Position.Relative,
            Inset = new(
                ParseLengthPercentageAuto(e, "left"),
                ParseLengthPercentageAuto(e, "top"),
                ParseLengthPercentageAuto(e, "right"),
                ParseLengthPercentageAuto(e, "bottom")
            ),
            AspectRatio = ParseFloat(e.Attribute("aspect-ratio")?.Value, float.NaN),
            Hidden = e.Attribute("display")?.Value == "none",
            AlignSelf = ParseAlignItems(e, "align-self"),
            JustifySelf = ParseAlignItems(e, "justify-self"),
            GridColumn = new GridPlacement(ParseGridLine(e, "grid-column-start"), ParseGridLine(e, "grid-column-end")),
            GridRow = new GridPlacement(ParseGridLine(e, "grid-row-start"), ParseGridLine(e, "grid-row-end")),
            Width = ParseLength(e, "width"),
            Height = ParseLength(e, "height"),
            MinWidth = ParseLength(e, "min-width"),
            MinHeight = ParseLength(e, "min-height"),
            MaxWidth = ParseLength(e, "max-width"),
            MaxHeight = ParseLength(e, "max-height"),
            Padding = ParseInsets(e, "padding"),
            Border = ParseInsets(e, "border"),
            Margin = new(
                ParseLengthPercentageAuto(e, "margin-left", zero: true),
                ParseLengthPercentageAuto(e, "margin-top", zero: true),
                ParseLengthPercentageAuto(e, "margin-right", zero: true),
                ParseLengthPercentageAuto(e, "margin-bottom", zero: true)
            ),
            FlexGrow = ParseFloat(e.Attribute("flex-grow")?.Value, 0),
            FlexShrink = ParseFloat(e.Attribute("flex-shrink")?.Value, 1),
            FlexBasis = e.Attribute("flex-basis")?.Value == "content" ? Length.Content : ParseLength(e, "flex-basis"),
            OverflowX = ParseOverflow(e.Attribute("overflow-x")?.Value),
            OverflowY = ParseOverflow(e.Attribute("overflow-y")?.Value),
            ScrollbarWidth = ParseFloat(e.Attribute("scrollbar-width")?.Value, 0),
            Contain = ParseContain(e.Attribute("contain")?.Value),
        };

    // CSS's contain: the kinds the design takes (§3.2, "containment"); the scope leaves out a fixture with another.
    private static Containment ParseContain(string? value)
    {
        Containment containment = Containment.None;
        foreach (string kind in (value ?? "none").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            containment |= kind switch
            {
                "none" => Containment.None,
                "size" => Containment.Size,
                "inline-size" => Containment.InlineSize,
                "layout" => Containment.Layout,
                _ => throw new InvalidOperationException($"The containment {kind} is not read by these tests."),
            };
        }

        return containment;
    }

    // CSS's contain-intrinsic-width and contain-intrinsic-height, in pixels; NaN for none.
    private static OptionalSize ContainIntrinsicSizeOf(XElement e) =>
        new(ParsePixels(e.Attribute("contain-intrinsic-width")?.Value), ParsePixels(e.Attribute("contain-intrinsic-height")?.Value));

    private static float ParsePixels(string? value) =>
        value is null ? float.NaN : float.Parse(value.AsSpan(0, value.Length - 2), System.Globalization.CultureInfo.InvariantCulture);

    private static GridProps GridPropsOf(XElement e) =>
        new()
        {
            Columns = [.. ParseTrackList(e.Attribute("grid-template-columns")?.Value)],
            Rows = [.. ParseTrackList(e.Attribute("grid-template-rows")?.Value)],
            AutoColumns = [.. ParseTrackList(e.Attribute("grid-auto-columns")?.Value).Select(track => track.Single)],
            AutoRows = [.. ParseTrackList(e.Attribute("grid-auto-rows")?.Value).Select(track => track.Single)],
            AutoFlow = e.Attribute("grid-auto-flow")?.Value switch
            {
                null or "row" => GridAutoFlow.Row,
                "column" => GridAutoFlow.Column,
                "row dense" or "dense" => GridAutoFlow.RowDense,
                "column dense" => GridAutoFlow.ColumnDense,
                string value => throw new InvalidOperationException($"The auto-flow {value} is not read by these tests."),
            },
            JustifyItems = ParseAlignItems(e, "justify-items") ?? default,
            AlignItems = ParseAlignItems(e, "align-items") ?? default,
            JustifyContent = ParseAlignContent(e, "justify-content"),
            AlignContent = ParseAlignContent(e, "align-content"),
            ColumnGap = ParseGap(e.Attribute("column-gap")?.Value),
            RowGap = ParseGap(e.Attribute("row-gap")?.Value),
        };

    // A grid's gap: absent is `normal` (null), which a subgrid takes from its parent.
    private static LengthPercentage? ParseGap(string? value) => value is null or "normal" ? null : ParseLengthPercentage(value);

    // A track list in CSS's syntax: sizes, line names in brackets, and repeat() with a count, auto-fill, or auto-fit, apart at
    // the spaces outside the parentheses and brackets.
    private static IEnumerable<GridTrack> ParseTrackList(string? value)
    {
        // `subgrid` and its line names: line entries and repetitions of them.
        if (value is not null && (value == "subgrid" || value.StartsWith("subgrid ", StringComparison.Ordinal)))
        {
            yield return Track.Subgrid([.. ParseTrackList(value[7..])]);
            yield break;
        }

        foreach (string token in SplitTopLevel(value ?? string.Empty, ' '))
        {
            if (token.StartsWith("repeat(", StringComparison.Ordinal))
            {
                string[] parts = [.. SplitTopLevel(token[7..^1], ',')];
                GridTrack[] items = [.. SplitTopLevel(string.Join(' ', parts.Skip(1)), ' ').Select(ParseTrackItem)];

                // The tests repeat past the API's 10,000 times to check the clamp of overlarge grids.
                yield return parts[0] switch
                {
                    "auto-fill" => GridTrack.Repeat(0, Repeat.AutoFill, items, nameof(value)),
                    "auto-fit" => GridTrack.Repeat(0, Repeat.AutoFit, items, nameof(value)),
                    string count => GridTrack.Repeat(int.Parse(count, CultureInfo.InvariantCulture), null, items, nameof(value)),
                };
            }
            else
            {
                yield return ParseTrackItem(token);
            }
        }
    }

    private static GridTrack ParseTrackItem(string token) =>
        token.StartsWith('[') ? Track.Line(token[1..^1].Split(' ', StringSplitOptions.RemoveEmptyEntries)) : ParseTrackSize(token);

    private static TrackSize ParseTrackSize(string token)
    {
        if (token.StartsWith("minmax(", StringComparison.Ordinal))
        {
            string[] parts = [.. SplitTopLevel(token[7..^1], ',')];
            return Track.MinMax(ParseTrackSize(parts[0]), ParseTrackSize(parts[1]));
        }

        if (token.StartsWith("fit-content(", StringComparison.Ordinal))
        {
            string argument = token[12..^1];
            return argument.EndsWith('%')
                ? TrackSize.Of(new TrackFunction(TrackKind.FitContentPercent, ParseFloat(argument[..^1], 0) / 100))
                : Track.FitContent(ParsePx(argument));
        }

        return token switch
        {
            "auto" => Track.Auto,
            "min-content" => Track.MinContent,
            "max-content" => Track.MaxContent,
            _ when token.EndsWith("fr", StringComparison.Ordinal) => Track.Fr(ParseFloat(token[..^2], 0)),
            _ when token.EndsWith('%') => Track.Percent(ParseFloat(token[..^1], 0)),
            _ => Track.Px(ParsePx(token)),
        };
    }

    private static IEnumerable<string> SplitTopLevel(string value, char separator)
    {
        int depth = 0;
        int start = 0;
        for (int i = 0; i <= value.Length; i++)
        {
            if (i < value.Length && value[i] is '(' or '[')
            {
                depth++;
            }
            else if (i < value.Length && value[i] is ')' or ']')
            {
                depth--;
            }
            else if (i == value.Length || (value[i] == separator && depth == 0))
            {
                string part = value[start..i].Trim();
                if (part.Length > 0)
                {
                    yield return part;
                }

                start = i + 1;
            }
        }
    }

    // A grid line: auto, a number, a name with a number or without, or `span` and a number, a name, or both. Numbers past the
    // API's range are written as the tests give them.
    private static GridLine ParseGridLine(XElement e, string name)
    {
        string? value = e.Attribute(name)?.Value;
        if (value is null or "auto")
        {
            return GridLine.Auto;
        }

        string[] tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool span = tokens[0] == "span";
        int? number = null;
        string? ident = null;
        foreach (string token in tokens.Skip(span ? 1 : 0))
        {
            if (int.TryParse(token, CultureInfo.InvariantCulture, out int parsed))
            {
                number = parsed;
            }
            else
            {
                ident = token;
            }
        }

        return ident is not null ? GridLine.UncheckedNamed(ident, number ?? (span ? 1 : 0), span)
            : span ? GridLine.Unchecked(GridLineKind.Span, number!.Value)
            : GridLine.Unchecked(GridLineKind.Line, number!.Value);
    }

    private static Overflow ParseOverflow(string? value) =>
        value switch
        {
            null or "visible" => Overflow.Visible,
            "clip" => Overflow.Clip,
            "hidden" => Overflow.Hidden,
            "scroll" => Overflow.Scroll,
            _ => throw new InvalidOperationException($"The overflow {value} is not read by these tests."),
        };

    private static Length ParseLength(XElement e, string name) =>
        e.Attribute(name)?.Value switch
        {
            null or "auto" => Length.Auto,
            "min-content" => Length.MinContent,
            "max-content" => Length.MaxContent,
            "fit-content" => Length.FitContent,
            "stretch" => Length.Stretch,
            string value when value.EndsWith('%') => Length.Percent(ParseFloat(value[..^1], 0) / 100),
            string value => Length.Px(ParsePx(value)),
        };

    // An absent inset is auto; an absent margin is 0.
    private static LengthPercentageAuto ParseLengthPercentageAuto(XElement e, string name, bool zero = false) =>
        e.Attribute(name)?.Value switch
        {
            null when zero => LengthPercentageAuto.Px(0),
            null or "auto" => LengthPercentageAuto.Auto,
            string value when value.EndsWith('%') => LengthPercentageAuto.Percent(ParseFloat(value[..^1], 0) / 100),
            string value => LengthPercentageAuto.Px(ParsePx(value)),
        };

    private static EdgeInsets<LengthPercentage> ParseInsets(XElement e, string prefix) =>
        new(
            ParseLengthPercentage(e.Attribute($"{prefix}-left")?.Value),
            ParseLengthPercentage(e.Attribute($"{prefix}-top")?.Value),
            ParseLengthPercentage(e.Attribute($"{prefix}-right")?.Value),
            ParseLengthPercentage(e.Attribute($"{prefix}-bottom")?.Value)
        );

    private static LengthPercentage ParseLengthPercentage(string? value) =>
        value switch
        {
            null => LengthPercentage.Zero,
            _ when value.EndsWith('%') => LengthPercentage.Percent(ParseFloat(value[..^1], 0) / 100),
            _ => LengthPercentage.Px(ParsePx(value)),
        };

    // "auto" (an item's alignment that follows its container) and an absent alignment are null.
    private static ItemAlignment? ParseAlignItems(XElement e, string name)
    {
        string? value = e.Attribute(name)?.Value;
        if (value is null or "auto")
        {
            return null;
        }

        (bool safe, string keyword) = SplitSafety(value);
        return new ItemAlignment(
            keyword switch
            {
                "normal" => AlignItemsKeyword.Normal,
                "start" => AlignItemsKeyword.Start,
                "end" => AlignItemsKeyword.End,
                "flex-start" => AlignItemsKeyword.FlexStart,
                "flex-end" => AlignItemsKeyword.FlexEnd,
                "center" => AlignItemsKeyword.Center,
                "baseline" => AlignItemsKeyword.Baseline,
                "stretch" => AlignItemsKeyword.Stretch,
                "self-start" => AlignItemsKeyword.SelfStart,
                "self-end" => AlignItemsKeyword.SelfEnd,
                _ => throw new InvalidOperationException($"The alignment {value} is not read by these tests."),
            },
            safe
        );
    }

    private static ContentAlignment ParseAlignContent(XElement e, string name)
    {
        string? value = e.Attribute(name)?.Value;
        if (value is null)
        {
            return default;
        }

        (bool safe, string keyword) = SplitSafety(value);
        return new ContentAlignment(
            keyword switch
            {
                "normal" => AlignContentKeyword.Normal,
                "start" => AlignContentKeyword.Start,
                "end" => AlignContentKeyword.End,
                "flex-start" => AlignContentKeyword.FlexStart,
                "flex-end" => AlignContentKeyword.FlexEnd,
                "center" => AlignContentKeyword.Center,
                "stretch" => AlignContentKeyword.Stretch,
                "space-between" => AlignContentKeyword.SpaceBetween,
                "space-around" => AlignContentKeyword.SpaceAround,
                "space-evenly" => AlignContentKeyword.SpaceEvenly,
                _ => throw new InvalidOperationException($"The distribution {value} is not read by these tests."),
            },
            safe
        );
    }

    private static (bool Safe, string Keyword) SplitSafety(string value) =>
        value.StartsWith("safe ", StringComparison.Ordinal) ? (true, value[5..])
        : value.StartsWith("unsafe ", StringComparison.Ordinal) ? (false, value[7..])
        : (false, value);

    private static AvailableSpace ParseViewport(string? value) =>
        value switch
        {
            null or "max-content" => AvailableSpace.MaxContent,
            "min-content" => AvailableSpace.MinContent,
            _ => AvailableSpace.Definite(ParsePx(value)),
        };

    private static float ParsePx(string value) => ParseFloat(value.EndsWith("px", StringComparison.Ordinal) ? value[..^2] : value, 0);

    private static float ParseFloat(string? value, float fallback) =>
        value is null ? fallback : float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    // Taffy's round_layout: positions and sizes rounded on the cumulative position, so that adjacent boxes share an edge.
    private static void Compare(
        UiTree tree,
        NodeHandle node,
        XElement expected,
        float parentX,
        float parentY,
        bool round,
        string path,
        List<string> differences
    )
    {
        Rect rect = tree.GetRect(node);
        float x = parentX + rect.X;
        float y = parentY + rect.Y;
        (float X, float Y, float Width, float Height) actual = round
            ? (Round(x) - Round(parentX), Round(y) - Round(parentY), Round(x + rect.Width) - Round(x), Round(y + rect.Height) - Round(y))
            : (rect.X, rect.Y, rect.Width, rect.Height);
        (float X, float Y, float Width, float Height) want = (
            ParseFloat(expected.Attribute("x")!.Value, 0),
            ParseFloat(expected.Attribute("y")!.Value, 0),
            ParseFloat(expected.Attribute("width")!.Value, 0),
            ParseFloat(expected.Attribute("height")!.Value, 0)
        );
        if (!Near(actual.X, want.X) || !Near(actual.Y, want.Y) || !Near(actual.Width, want.Width) || !Near(actual.Height, want.Height))
        {
            differences.Add($"{path}: expected {Show(want)}, got {Show(actual)} (unrounded {Show((rect.X, rect.Y, rect.Width, rect.Height))})");
        }

        // Chrome's largest scroll position, on the scroll containers Taffy's gentest records it for (design §3.4.1).
        if (expected.Attribute("scroll_width") is { } scrollWidth)
        {
            Size max = tree.MaxScrollOffsetOf(node);
            Size want2 = new(ParseFloat(scrollWidth.Value, 0), ParseFloat(expected.Attribute("scroll_height")!.Value, 0));
            if (!Near(max.Width, want2.Width) || !Near(max.Height, want2.Height))
            {
                differences.Add($"{path}: expected the scroll range {want2.Width} x {want2.Height}, got {max.Width} x {max.Height}");
            }
        }

        int index = 0;
        NodeHandle child = tree.Nodes.GetRef(node).FirstChild;
        foreach (XElement expectedChild in expected.Elements("node"))
        {
            Compare(tree, child, expectedChild, x, y, round, $"{path}/{index}", differences);
            child = tree.Nodes.GetRef(child).NextSibling;
            index++;
        }
    }

    // Rust's f32::round: halves away from zero.
    private static float Round(float value) => MathF.Round(value, MidpointRounding.AwayFromZero);

    // Taffy's own tolerance: Chrome lays out in 1/64 px units and Taffy in floats, so unrounded sizes differ in the second
    // decimal (42.15625 and 42.176 in percentage_moderate_complexity).
    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.1f;

    private static string Show((float X, float Y, float Width, float Height) r) =>
        new StringBuilder().Append(CultureInfo.InvariantCulture, $"({r.X}, {r.Y}, {r.Width} x {r.Height})").ToString();
}
