using XylemUI.Text;

namespace XylemUI;

/// <content>
/// The width of a text that is no node, for a part whose width follows texts it has not made (design §13.1, "多段の Select
/// （Cascader）").
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// The most texts <see cref="WidestText"/> measures all of; of more, it measures those its estimate finds widest.
    /// </summary>
    internal const int MeasuredWhole = 500;

    /// <summary>
    /// The number of texts the estimate finds widest that <see cref="WidestText"/> measures, of more than
    /// <see cref="MeasuredWhole"/>.
    /// </summary>
    internal const int MeasuredOfEstimated = 64;

    // The texts the estimate finds widest, widest first: their estimates and their indexes; made at the first long list.
    private float[]? _topEstimates;
    private int[]? _topIndexes;

    // The one leaf the texts are measured in: its text and caches are written again for each text, and their arrays are reused.
    private TextLeaf? _measured;

    // The advances TextEstimate adds, in ems at the scale of the font that renders each code point, for the font and language of
    // _estimated: one for each code point read, dropped when another font or language is estimated.
    // Made at the first estimate.
    private Dictionary<int, float>? _advances;
    private (FontRequest Font, TextLanguage Language) _estimated;

    /// <summary>
    /// Gets a value indicating whether the leaf <see cref="TextWidth"/> measures in holds a shaped text: tests check that it keeps
    /// nothing of the texts.
    /// </summary>
    internal bool MeasuringLeafHoldsAResult => _measured?.Shaped?.Valid ?? false;

    /// <summary>
    /// Gets the number of texts <see cref="TextWidth"/> has measured: tests check which texts <see cref="WidestText"/> measures.
    /// </summary>
    internal int TextsMeasured { get; private set; }

    /// <summary>
    /// Returns the width of a text on one line, as a text leaf made here under a node takes at its max-content width: the same
    /// style the node gives its leaves, the language given, the same shaping, font fallback, and rounding
    /// (design §3.2, "Text leaves"). It keeps nothing of the text, draws nothing, and, once its arrays have grown, allocates
    /// nothing; a new language, font, or style is read on each call.
    /// </summary>
    /// <param name="parent">The node whose text style the text takes.</param>
    /// <param name="text">The text.</param>
    /// <param name="language">The text's language, which chooses its fonts (design §4.5): a leaf takes its locale's.</param>
    /// <returns>The width, in logical pixels; 0 for an empty text.</returns>
    /// <exception cref="InvalidOperationException">The tree has no <see cref="TextContext"/>, or the call is not on the UI thread.</exception>
    [UiThreadOnly]
    internal float TextWidth(NodeHandle parent, ReadOnlySpan<char> text, TextLanguage language)
    {
        UiThread.VerifyAccess();
        TextContext context = Text ?? throw new InvalidOperationException("The UI tree has no text context, so it cannot measure a text.");
        TextLeaf leaf = _measured ??= new TextLeaf(Elements.DefaultTextStyle(language));
        TextStyleKey key = TextStyleGivenBy(parent).Resolve(TextStyleKey.Of(Elements.DefaultTextStyle(language)), TextStyleFields.None, float.NaN);
        _ = leaf.SetStyle(key);
        _ = leaf.SetContent(text);
        float width = LayoutEngine.MaxContentWidth(context, leaf);
        TextsMeasured++;

        // The results go, and their arrays stay for the next text.
        leaf.DropCaches();
        return width;
    }

    /// <summary>
    /// Returns an estimate of the width of a text on one line, with no shaping: the sum of the advances that the character maps of the
    /// fonts that render its code points give them (the node's font, or the font fallback chooses for a code point it lacks), at the
    /// node's text size. Kerning, ligatures, the clusters fallback joins, and rounding are not in it, so it orders texts by width
    /// without measuring them (<see cref="TextWidth"/>). Each code point's advance is read once and kept for the font and language;
    /// another font or language drops them; once they are read, it allocates nothing.
    /// </summary>
    /// <param name="parent">The node whose text style the text takes.</param>
    /// <param name="text">The text.</param>
    /// <param name="language">The text's language, which chooses its fonts.</param>
    /// <returns>The estimate, in logical pixels; 0 for an empty text.</returns>
    /// <exception cref="InvalidOperationException">The tree has no <see cref="TextContext"/>, or the call is not on the UI thread.</exception>
    [UiThreadOnly]
    internal float TextEstimate(NodeHandle parent, ReadOnlySpan<char> text, TextLanguage language)
    {
        UiThread.VerifyAccess();
        TextContext context = Text ?? throw new InvalidOperationException("The UI tree has no text context, so it cannot measure a text.");
        TextStyleKey key = TextStyleGivenBy(parent).Resolve(TextStyleKey.Of(Elements.DefaultTextStyle(language)), TextStyleFields.None, float.NaN);
        Dictionary<int, float> advances = _advances ??= [];
        if (_estimated != (key.Font, language))
        {
            _estimated = (key.Font, language);
            advances.Clear();
        }

        float ems = 0;
        for (int i = 0; i < text.Length; )
        {
            int length = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            int codePoint = length == 2 ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            if (!advances.TryGetValue(codePoint, out float advance))
            {
                FontMatch match = FontFallback.ResolveWithFallback(context.Fonts, text.Slice(i, length), 0, language, key.Font);
                advance = (match.Font!.NominalAdvance(codePoint) ?? 0) * match.Scale;
                advances[codePoint] = advance;
            }

            ems += advance;
            i += length;
        }

        return ems * key.Size;
    }

    /// <summary>
    /// Returns the width of the widest of a list's texts on one line, as <see cref="TextWidth"/> measures each: of
    /// <see cref="MeasuredWhole"/> texts or fewer, all are measured; of more, every text is estimated (<see cref="TextEstimate"/>)
    /// and the <see cref="MeasuredOfEstimated"/> it finds widest are measured, so that only kerning, ligatures, or a fallback's
    /// clusters can leave the widest out. The measuring stops at the first text that reaches the room.
    /// </summary>
    /// <typeparam name="TList">The list's type.</typeparam>
    /// <param name="parent">The node whose text style the texts take.</param>
    /// <param name="list">The list.</param>
    /// <param name="count">The number of its texts.</param>
    /// <param name="textAt">What gives the text at an index of the list.</param>
    /// <param name="language">The texts' language.</param>
    /// <param name="room">The width at which the measuring stops.</param>
    /// <returns>The width, in logical pixels; 0 for no text.</returns>
    [UiThreadOnly]
    internal float WidestText<TList>(NodeHandle parent, TList list, int count, Func<TList, int, string> textAt, TextLanguage language, float room)
    {
        float widest = 0;
        if (count <= MeasuredWhole)
        {
            for (int i = 0; i < count && widest < room; i++)
            {
                widest = Math.Max(widest, TextWidth(parent, textAt(list, i), language));
            }

            return widest;
        }

        float[] estimates = _topEstimates ??= new float[MeasuredOfEstimated];
        int[] indexes = _topIndexes ??= new int[MeasuredOfEstimated];
        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            float estimate = TextEstimate(parent, textAt(list, i), language);
            if (kept == MeasuredOfEstimated && estimate <= estimates[kept - 1])
            {
                continue;
            }

            // Into its place among the widest, the narrowest going when they are full.
            int at = kept < MeasuredOfEstimated ? kept++ : kept - 1;
            while (at > 0 && estimates[at - 1] < estimate)
            {
                estimates[at] = estimates[at - 1];
                indexes[at] = indexes[at - 1];
                at--;
            }

            estimates[at] = estimate;
            indexes[at] = i;
        }

        for (int k = 0; k < kept && widest < room; k++)
        {
            widest = Math.Max(widest, TextWidth(parent, textAt(list, indexes[k]), language));
        }

        return widest;
    }
}
