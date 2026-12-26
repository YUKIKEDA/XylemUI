using System.Numerics;
using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text;

namespace XylemUI;

// The shadows of text (design §4.8, roadmap row T14): runs of blurred glyph images from the atlas, drawn stretched.
public sealed partial class DisplayList
{
    private int _stretchedCount;
    private int _stretchedRuns;
    private int _pendingShadows;
    private ShadowStreams? _shadows;

    /// <summary>
    /// Gets the number of stretched glyphs written since the last <see cref="Reset"/>.
    /// </summary>
    internal int StretchedGlyphCount => _stretchedCount;

    /// <summary>
    /// Gets the glyphs of every run of stretched glyphs, one run after another.
    /// </summary>
    internal ReadOnlySpan<StretchedGlyph> StretchedGlyphs => _shadows is null ? default : _shadows.Glyphs.AsSpan(0, _stretchedCount);

    /// <summary>
    /// Gets the number of glyphs of each run of stretched glyphs.
    /// </summary>
    internal ReadOnlySpan<int> StretchedLengths => _shadows is null ? default : _shadows.Lengths.AsSpan(0, _stretchedRuns);

    /// <summary>
    /// Appends the shadow of shaped text: each glyph blurred on its own, in one color, placed as
    /// <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> places the
    /// text and moved by <paramref name="offset"/>. The text is drawn by its own call, after its shadows.
    /// </summary>
    /// <param name="glyphs">The glyphs, from <see cref="TextShaper.Shape"/> with <paramref name="font"/>.</param>
    /// <param name="font">The font the glyphs were shaped with.</param>
    /// <param name="size">The size in logical pixels per em.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The text's pen start, in logical pixels.</param>
    /// <param name="baseline">The text's baseline, in logical pixels from the top.</param>
    /// <param name="offset">How far right of and below the text the shadow is, in logical pixels.</param>
    /// <param name="blurRadius">
    /// The blur radius in logical pixels, 0 or more: twice the standard deviation of the Gaussian blur, as <see cref="BoxShadow"/>'s.
    /// </param>
    /// <param name="color">The color of the shadow. A color glyph's shadow is its shape in this color.</param>
    /// <param name="aliased">Whether the text is bilevel; its shadow is then blurred from the bilevel glyphs.</param>
    /// <remarks>
    /// The images are grayscale in a ClearType window too, and the renderer does not correct their coverage for the color, as it does
    /// that of text: the correction would make a light shadow heavier as it blurs. A glyph larger than an atlas plot has no shadow
    /// (roadmap row T3).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="size"/> is not a positive number, <paramref name="blurRadius"/> is not a number at or above 0, or
    /// <paramref name="offset"/> is not finite.
    /// </exception>
    internal void DrawTextShadow(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Vector2 offset,
        float blurRadius,
        Color color,
        bool aliased = false
    )
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(atlas);
        if (!(size * Scale > 0) || !float.IsFinite(size * Scale))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a positive number.");
        }

        if (!(blurRadius >= 0) || !float.IsFinite(blurRadius))
        {
            throw new ArgumentOutOfRangeException(nameof(blurRadius), blurRadius, "The blur radius is not a number at or above 0.");
        }

        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset is not finite.");
        }

        // As in DrawText: the text's pixels are the physical ones outside a transform, and nothing is drawn inside a scale of 0.
        bool inside = _mode != 0;
        float unit = Scale * (inside ? _textScale : 1);
        if (!(unit > 0) || glyphs.IsEmpty)
        {
            return;
        }

        Vector2 shift = inside ? _shift : default;
        float left = ((x + offset.X) * unit) + shift.X;
        float bottom = ((baseline + offset.Y) * unit) + shift.Y;
        float pixelSize = size * unit;
        float scale = pixelSize / font.UnitsPerEm;
        int blur = GlyphBlur.StepOf(blurRadius / 2 * unit);
        bool shrunk = GlyphBlur.IsShrunk(blur);

        Span<StretchedGlyph> destination = ReserveStretched(glyphs.Length);
        int first = _stretchedCount;
        int written = 0;
        long pen = 0;
        foreach (ShapedGlyph shaped in glyphs)
        {
            float position = left + ((pen + shaped.XOffset) * scale);
            float line = bottom - (shaped.YOffset * scale);
            int subpixel = 0;
            if (!shrunk && !aliased)
            {
                _ = GlyphPosition.Snap(position, out subpixel);
            }

            var key = new ShadowKey(new GlyphKey(font, shaped.GlyphId, pixelSize, subpixel, Aliased: aliased), blur);
            GlyphLookup lookup = atlas.LookupShadow(key, out ShadowGlyph glyph);
            if (lookup == GlyphLookup.Found && glyph.Image.Width > 0)
            {
                destination[written++] = PlaceShadow(glyph, key, position, line);
            }
            else if (lookup == GlyphLookup.Missing)
            {
                destination[written] = PendShadow(first + written, key, position, line);
                written++;
            }

            pen += shaped.XAdvance;
        }

        if (written > 0)
        {
            EndStretchedRun(written, color);
        }
    }

    // Where a shadow's image goes. One that is not shrunk goes where its glyph would, on a quarter of a pixel across (which is in the
    // image) and a whole pixel down, or on a whole pixel for a color or bilevel glyph, so that a shadow without blur is as sharp as the
    // text. A shrunk one goes to the pen's own place.
    private static StretchedGlyph PlaceShadow(in ShadowGlyph glyph, in ShadowKey key, float position, float line)
    {
        if (!GlyphBlur.IsShrunk(key.Blur))
        {
            position = glyph.IsColor || key.Glyph.Aliased ? GlyphPosition.Round(position) : GlyphPosition.Snap(position, out _);
            line = RoundToPixel(line);
        }

        AtlasGlyph image = glyph.Image;
        return new StretchedGlyph(
            position + image.BearingX,
            line - image.BearingY,
            image.Width * glyph.Reduction,
            image.Height * glyph.Reduction,
            image.Page,
            image.X,
            image.Y,
            image.Width,
            image.Height
        );
    }

    // Leaves room for a shadow's image the atlas does not have, for ResolveGlyphs.
    private StretchedGlyph PendShadow(int instance, in ShadowKey key, float position, float line)
    {
        ShadowStreams shadows = _shadows!;
        if (_pendingShadows == 0)
        {
            shadows.RequestIndex.Clear();
        }

        if (!shadows.RequestIndex.TryGetValue(key, out int index))
        {
            index = shadows.RequestIndex.Count;
            if (index == shadows.Requests.Length)
            {
                Array.Resize(ref shadows.Requests, index * 2);
                Array.Resize(ref shadows.Resolved, index * 2);
                Array.Resize(ref shadows.Found, index * 2);
            }

            shadows.Requests[index] = key;
            shadows.RequestIndex.Add(key, index);
        }

        if (_pendingShadows == shadows.Pending.Length)
        {
            Array.Resize(ref shadows.Pending, _pendingShadows * 2);
        }

        shadows.Pending[_pendingShadows++] = new PendingShadow(instance, index, position, line);
        return default;
    }

    // Makes the pending images and fills their room. An image without ink or without room in the atlas stays in the list with no size,
    // in this frame only: the next one finds it so in the atlas. After the text's glyphs, whose runs may change the commands.
    private void ResolveShadows(GlyphAtlas atlas)
    {
        ShadowStreams shadows = _shadows!;
        int requests = shadows.RequestIndex.Count;
        atlas.GetManyShadows(shadows.Requests.AsSpan(0, requests), shadows.Resolved, shadows.Found);
        foreach (PendingShadow room in shadows.Pending.AsSpan(0, _pendingShadows))
        {
            ShadowGlyph glyph = shadows.Resolved[room.Request];
            if (shadows.Found[room.Request] && glyph.Image.Width > 0)
            {
                shadows.Glyphs[room.Instance] = PlaceShadow(glyph, shadows.Requests[room.Request], room.Position, room.Line);
            }
        }

        if (_groupRecords > 0)
        {
            WidenByShadows(shadows);
        }

        _pendingShadows = 0;
        shadows.RequestIndex.Clear();
    }

    // Adds the images placed now to the bounds of the groups around them, whose text was written before the boxes were known.
    private void WidenByShadows(ShadowStreams shadows)
    {
        int groupRecord = 0;
        int stateRecord = 0;
        int open = 0;
        int run = 0;
        int glyph = 0;
        int pending = 0;
        foreach (CommandTag tag in _commands.AsSpan(0, CommandCount))
        {
            if (tag != CommandTag.StretchedGlyphs)
            {
                TrackScopes(tag, ref open, ref groupRecord, ref stateRecord);
                continue;
            }

            glyph += shadows.Lengths[run++];
            for (; pending < _pendingShadows && shadows.Pending[pending].Instance < glyph; pending++)
            {
                StretchedGlyph placed = shadows.Glyphs[shadows.Pending[pending].Instance];
                if (open > 0 && placed.Width > 0)
                {
                    Widen(open, new Vector4(placed.X, placed.Y, placed.X + placed.Width, placed.Y + placed.Height));
                }
            }
        }
    }

    // Room for `count` stretched glyphs after the used ones.
    private Span<StretchedGlyph> ReserveStretched(int count)
    {
        ShadowStreams shadows = _shadows ??= new ShadowStreams();
        if (_stretchedCount + count > shadows.Glyphs.Length)
        {
            Array.Resize(ref shadows.Glyphs, Math.Max(_stretchedCount + count, shadows.Glyphs.Length * 2));
            GrowthCount++;
        }

        return shadows.Glyphs.AsSpan(_stretchedCount, count);
    }

    // Closes a run of stretched glyphs. As text does, it makes the groups around it layers, and adds the glyphs placed now to them.
    private void EndStretchedRun(int count, Color color)
    {
        ShadowStreams shadows = _shadows!;
        if (_opacityDepth > 0)
        {
            MarkText();
            float unit = 1 / _textScale;
            foreach (StretchedGlyph glyph in shadows.Glyphs.AsSpan(_stretchedCount, count))
            {
                if (glyph.Width > 0)
                {
                    AccumulateLocal(glyph.X * unit, glyph.Y * unit, (glyph.X + glyph.Width) * unit, (glyph.Y + glyph.Height) * unit);
                }
            }
        }

        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        if (_stretchedRuns == shadows.Lengths.Length)
        {
            Array.Resize(ref shadows.Lengths, _stretchedRuns * 2);
            GrowthCount++;
        }

        _commands[CommandCount++] = CommandTag.StretchedGlyphs;
        _colors[_usedColors++] = color.Packed;
        shadows.Lengths[_stretchedRuns++] = count;
        _stretchedCount += count;
    }

    // A shadow's image that DrawTextShadow left room for: its glyph, its request, and where its pen and its baseline are.
    private readonly record struct PendingShadow(int Instance, int Request, float Position, float Line)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "PendingShadow";
            }

            var text = RecordText.Begin("PendingShadow");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The stretched glyphs and the lengths of their runs; the images left for ResolveGlyphs in the order of their glyphs, the distinct
    // ones they ask the atlas for, and its answers. Made with a list's first shadow.
    private sealed class ShadowStreams
    {
        public readonly Dictionary<ShadowKey, int> RequestIndex = [];
        public StretchedGlyph[] Glyphs = new StretchedGlyph[64];
        public int[] Lengths = new int[8];
        public PendingShadow[] Pending = new PendingShadow[64];
        public ShadowKey[] Requests = new ShadowKey[64];
        public ShadowGlyph[] Resolved = new ShadowGlyph[64];
        public bool[] Found = new bool[64];
    }
}
