using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// Writes the nodes of a tree as JSON (design §12.6, <c>tree</c>): the number, the parent, the box, the text, the test ID, and the role
/// and the name that assistive technology gets. A field with nothing to say is left out.
/// </summary>
internal sealed class NodeWriter : IDisposable
{
    private readonly UiTree _tree;
    private readonly Utf8JsonWriter _json;
    private readonly bool _madeAccessibility;

    /// <summary>
    /// Initializes a new instance of the <see cref="NodeWriter"/> class, and brings the accessibility tree up to date, which it makes
    /// when no assistive technology has asked for it yet.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="json">Where the nodes go.</param>
    public NodeWriter(UiTree tree, Utf8JsonWriter json)
    {
        _tree = tree;
        _json = json;
        _madeAccessibility = MakeAccessibility(tree);
    }

    /// <summary>
    /// Brings an app's accessibility tree up to date, and makes it when nothing has asked for it yet.
    /// </summary>
    /// <param name="tree">The app's tree.</param>
    /// <returns>Whether it was made: the caller then drops it once it has read it (<see cref="UiTree.DropAccessibility"/>), since every
    /// change of the app's layout costs more while there is one.</returns>
    public static bool MakeAccessibility(UiTree tree)
    {
        bool made = !tree.AccessibilityActive;
        tree.Accessibility.Start();
        tree.Accessibility.Update();
        return made;
    }

    /// <summary>
    /// Drops the accessibility tree when the writer made it.
    /// </summary>
    public void Dispose()
    {
        if (_madeAccessibility)
        {
            _tree.DropAccessibility();
        }
    }

    /// <summary>
    /// Returns the number that names a node to the tools: its index and its generation, so that the number of a node that is gone names
    /// no other.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The number.</returns>
    public static string IdOf(NodeHandle node) => string.Create(CultureInfo.InvariantCulture, $"{node.Index}.{node.Generation}");

    /// <summary>
    /// Returns the node a number names.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="id">What <see cref="IdOf"/> returned.</param>
    /// <returns>The node.</returns>
    /// <exception cref="DevToolsException">It is no node's number, or the node is gone.</exception>
    public static NodeHandle Parse(UiTree tree, string id)
    {
        int dot = id.IndexOf('.', StringComparison.Ordinal);
        if (
            dot < 0
            || !int.TryParse(id.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            || !ulong.TryParse(id.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ulong generation)
        )
        {
            throw new DevToolsException(DevToolsError.BadRequest, "\"" + id + "\" is no node's number.");
        }

        var node = new NodeHandle(index, generation);
        return tree.Nodes.IsAlive(node) ? node : throw new DevToolsException(DevToolsError.NotFound, "The node " + id + " is gone.");
    }

    /// <summary>
    /// Writes a line of the app's code, as fields of the object that goes on: the full path of the file and the line, when the app's
    /// symbols have them, and the method.
    /// </summary>
    /// <param name="place">The line.</param>
    /// <param name="json">Where they go.</param>
    public static void WritePlace(ChangePlace place, Utf8JsonWriter json)
    {
        if (place.File is { } file)
        {
            json.WriteString("file", file);
            json.WriteNumber("line", place.Line);
        }

        json.WriteString("method", place.Method);
    }

    /// <summary>
    /// Writes a node and the nodes below it, in preorder.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="depth">How many levels below it.</param>
    /// <param name="details">Whether the node itself is written with the values of its layout and its look.</param>
    public void WriteSubtree(NodeHandle node, int depth, bool details)
    {
        Write(node, details);
        if (depth == 0)
        {
            return;
        }

        for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            WriteSubtree(child, depth - 1, details: false);
        }
    }

    /// <summary>
    /// Writes one node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="details">Whether to write the values of its layout and its look.</param>
    public void Write(NodeHandle node, bool details = false)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(node);
        _json.WriteStartObject();
        _json.WriteString("id", IdOf(node));
        if (!n.Parent.IsNone)
        {
            _json.WriteString("parent", IdOf(n.Parent));
        }

        Rect box = _tree.WindowBoxOf(node);
        _json.WriteStartObject("box");
        Number("x", box.X);
        Number("y", box.Y);
        Number("width", box.Width);
        Number("height", box.Height);
        _json.WriteEndObject();
        if (n.Text is { } leaf)
        {
            _json.WriteString("text", leaf.Text);
        }

        if (_tree.TestIdOf(node) is { } testId)
        {
            _json.WriteString("testId", testId);
        }

        if (_tree.Accessibility.Find(node) is { } accessible && !_tree.Accessibility.IsHidden(accessible))
        {
            _json.WriteString("role", accessible.Role.ToString());
            if (!string.IsNullOrEmpty(accessible.Name))
            {
                _json.WriteString("name", accessible.Name);
            }
        }

        if (n.Layout.Style.Hidden)
        {
            _json.WriteBoolean("hidden", true);
        }

        if (_tree.PlaceOf(node) is { } place)
        {
            _json.WriteStartObject("madeAt");
            WritePlace(place, _json);
            _json.WriteEndObject();
        }

        if (details)
        {
            WriteLayout(n.Layout.Style);
            WriteLook(node, n.Visual, _tree.WrittenStatesOf(node), n.Text is not null);
        }

        _json.WriteEndObject();
    }

    private static string Text(float value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(Length length) => Text(length.Kind, length.Value);

    private static string Text(LengthPercentageAuto length) => Text(length.Kind, length.Value);

    private static string Text(LengthPercentage length) => Text(length.IsPercent ? LengthKind.Percent : LengthKind.Px, length.Value);

    // The record's own ToString is only the type's name in a publish that has the values' text turned off (RecordText).
    private static string Text(LengthKind kind, float value) =>
        kind switch
        {
            LengthKind.Px => Text(value) + "px",
            LengthKind.Percent => Text(value * 100) + "%",
            _ => kind.ToString(),
        };

    // JSON has no NaN and no infinity.
    private void Number(string name, float value)
    {
        if (float.IsFinite(value))
        {
            _json.WriteNumber(name, value);
        }
        else
        {
            _json.WriteNull(name);
        }
    }

    private void WriteLayout(in LayoutStyle style)
    {
        _json.WriteStartObject("layout");
        WriteAlgorithm(style.Algorithm);
        _json.WriteString("position", style.Position.ToString());
        _json.WriteString("width", Text(style.Width));
        _json.WriteString("height", Text(style.Height));
        _json.WriteString("minWidth", Text(style.MinWidth));
        _json.WriteString("minHeight", Text(style.MinHeight));
        _json.WriteString("maxWidth", Text(style.MaxWidth));
        _json.WriteString("maxHeight", Text(style.MaxHeight));
        if (style.HasAspectRatio)
        {
            Number("aspectRatio", style.AspectRatio);
        }

        WriteEdges("padding", Text(style.Padding.Left), Text(style.Padding.Top), Text(style.Padding.Right), Text(style.Padding.Bottom));
        WriteEdges("border", Text(style.Border.Left), Text(style.Border.Top), Text(style.Border.Right), Text(style.Border.Bottom));
        WriteEdges("margin", Text(style.Margin.Left), Text(style.Margin.Top), Text(style.Margin.Right), Text(style.Margin.Bottom));
        WriteEdges("inset", Text(style.Inset.Left), Text(style.Inset.Top), Text(style.Inset.Right), Text(style.Inset.Bottom));
        Number("flexGrow", style.FlexGrow);
        Number("flexShrink", style.FlexShrink);
        _json.WriteString("flexBasis", Text(style.FlexBasis));
        if (style.AlignSelf is { } align)
        {
            _json.WriteString("alignSelf", align.ToString());
        }

        if (style.JustifySelf is { } justify)
        {
            _json.WriteString("justifySelf", justify.ToString());
        }

        _json.WriteString("overflowX", style.OverflowX.ToString());
        _json.WriteString("overflowY", style.OverflowY.ToString());
        _json.WriteEndObject();
    }

    private void WriteAlgorithm(LayoutAlgorithm algorithm)
    {
        switch (algorithm)
        {
            case LayoutAlgorithm.Flex { Props: var flex }:
                _json.WriteString("algorithm", "Flex");
                _json.WriteString("direction", flex.Direction.ToString());
                _json.WriteString("wrap", flex.Wrap.ToString());
                _json.WriteString("justifyContent", flex.JustifyContent.ToString());
                _json.WriteString("alignItems", flex.AlignItems.ToString());
                _json.WriteString("alignContent", flex.AlignContent.ToString());
                _json.WriteString("columnGap", Text(flex.ColumnGap));
                _json.WriteString("rowGap", Text(flex.RowGap));
                break;
            case LayoutAlgorithm.Grid { Props: var grid }:
                _json.WriteString("algorithm", "Grid");
                WriteTracks("columns", grid.Columns);
                WriteTracks("rows", grid.Rows);
                _json.WriteString("autoFlow", grid.AutoFlow.ToString());
                _json.WriteString("justifyItems", grid.JustifyItems.ToString());
                _json.WriteString("alignItems", grid.AlignItems.ToString());
                _json.WriteString("justifyContent", grid.JustifyContent.ToString());
                _json.WriteString("alignContent", grid.AlignContent.ToString());
                _json.WriteString("columnGap", Text(grid.ColumnGap ?? default));
                _json.WriteString("rowGap", Text(grid.RowGap ?? default));
                break;
            case LayoutAlgorithm.Virtual:
                _json.WriteString("algorithm", "Virtual");
                break;
            case LayoutAlgorithm.Cells:
                _json.WriteString("algorithm", "Cells");
                break;
            case LayoutAlgorithm.Viewbox { Fit: var fit }:
                _json.WriteString("algorithm", "Viewbox");
                _json.WriteString("fit", fit.ToString());
                break;
            default:
                _json.WriteString("algorithm", "Block");
                break;
        }
    }

    // A template's tracks as written: "1fr", "minmax(100px, 1fr)", "repeat(3, 1fr)", "repeat(AutoFill, 200px)". Names of lines are left
    // out: the tree keeps their numbers only.
    private void WriteTracks(string name, ImmutableArray<GridTrack> tracks)
    {
        if (tracks.IsDefaultOrEmpty)
        {
            return;
        }

        _json.WriteStartArray(name);
        foreach (GridTrack track in tracks)
        {
            if (track.IsSubgrid)
            {
                _json.WriteStringValue("subgrid");
            }
            else if (track.IsRepeat)
            {
                string count = track.AutoRepeat is { } auto ? auto.ToString() : track.Count.ToString(CultureInfo.InvariantCulture);
                _json.WriteStringValue("repeat(" + count + ", " + string.Join(' ', track.Repeated.Select(Text)) + ")");
            }
            else if (!track.IsLine)
            {
                _json.WriteStringValue(Text(track.Single));
            }
        }

        _json.WriteEndArray();
    }

    private static string Text(TrackSize track) =>
        track.Min == track.Max ? Text(track.Max) : "minmax(" + Text(track.Min) + ", " + Text(track.Max) + ")";

    private static string Text(TrackFunction track) =>
        track.Kind switch
        {
            TrackKind.Px => Text(track.Value) + "px",
            TrackKind.Percent => Text(track.Value * 100) + "%",
            TrackKind.Fr => Text(track.Value) + "fr",
            TrackKind.FitContentPx => "fit-content(" + Text(track.Value) + "px)",
            _ => track.Kind.ToString(),
        };

    private void WriteEdges(string name, string left, string top, string right, string bottom)
    {
        _json.WriteStartObject(name);
        _json.WriteString("left", left);
        _json.WriteString("top", top);
        _json.WriteString("right", right);
        _json.WriteString("bottom", bottom);
        _json.WriteEndObject();
    }

    // Only a text leaf has a whole text style; a box holds at most the values it gives the texts in it.
    private void WriteLook(NodeHandle node, NodeVisual? visual, PseudoState states, bool isText)
    {
        _json.WriteStartObject("look");
        if (visual?.Background is { } background)
        {
            _json.WriteString("background", StyleValues.Of(background));
        }

        if (visual?.BorderPaint is { } border)
        {
            _json.WriteString("borderPaint", StyleValues.Of(border));
        }

        if (visual is not null && visual.Radii != default)
        {
            _json.WriteStartObject("radii");
            Number("topLeft", visual.Radii.TopLeft);
            Number("topRight", visual.Radii.TopRight);
            Number("bottomRight", visual.Radii.BottomRight);
            Number("bottomLeft", visual.Radii.BottomLeft);
            _json.WriteEndObject();
        }

        if (visual?.Shadow is { } shadow)
        {
            _json.WriteStartObject("shadow");
            _json.WriteString("color", StyleText.Of(shadow.Color));
            Number("x", shadow.Offset.X);
            Number("y", shadow.Offset.Y);
            Number("blur", shadow.BlurRadius);
            Number("spread", shadow.Spread);
            _json.WriteBoolean("inset", shadow.Inset);
            _json.WriteEndObject();
        }

        WriteTextShadows(visual?.TextShadows);
        Number("opacity", visual?.Opacity ?? 1);
        if (visual?.Transform is { } transform)
        {
            _json.WriteStartArray("transform");
            foreach (float value in (ReadOnlySpan<float>)[transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32])
            {
                _json.WriteNumberValue(value);
            }

            _json.WriteEndArray();
        }

        if (isText)
        {
            TextStyle text = _tree.TextStyleOf(node);
            _json.WriteStartObject("textStyle");
            if (text.Font.Family is { } family)
            {
                _json.WriteString("family", family);
            }

            Number("size", text.Size);
            _json.WriteNumber("weight", text.Font.Weight.Value);
            Number("lineHeight", text.LineHeight);
            if (text.Color is { } color)
            {
                _json.WriteString("color", StyleText.Of(color));
            }

            WriteTextShadows(text.Shadows);
            _json.WriteEndObject();
        }

        if (states != PseudoState.None)
        {
            _json.WriteString("states", states.ToString());
        }

        _json.WriteEndObject();
    }

    // The shadows of text a node says; an empty array for none on purpose, and nothing where it takes the ones around it.
    private void WriteTextShadows(TextShadows? shadows)
    {
        if (shadows is null)
        {
            return;
        }

        _json.WriteStartArray("textShadows");
        foreach (TextShadow shadow in shadows)
        {
            _json.WriteStartObject();
            _json.WriteString("color", StyleText.Of(shadow.Color));
            Number("x", shadow.Offset.X);
            Number("y", shadow.Offset.Y);
            Number("blur", shadow.BlurRadius);
            _json.WriteEndObject();
        }

        _json.WriteEndArray();
    }
}
