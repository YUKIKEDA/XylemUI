using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What marks a character of a block's text, apart from an image: the marks, the link, and the style of the run over it (design
/// §13.1, "打った文字の書式"). The default is plain text, which no run covers.
/// </summary>
/// <param name="Marks">How the character is drawn.</param>
/// <param name="Link">The address the character links to; <see langword="null"/> when it links nowhere.</param>
/// <param name="Style">The character's own style; <see langword="null"/> when it has none.</param>
internal readonly record struct InlineFormat(InlineMarks Marks, string? Link, InlineStyle? Style)
{
    /// <summary>
    /// Gets a value indicating whether the format is plain text, which no run covers.
    /// </summary>
    public bool IsPlain => Marks == InlineMarks.None && Link is null && Style is null;

    /// <summary>
    /// Returns the format of a run.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The format.</returns>
    public static InlineFormat Of(in InlineRun run) => new(run.Marks, run.Link, run.Style);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InlineFormat";
        }

        var text = RecordText.Begin("InlineFormat");
        return RecordText.End(text, PrintMembers(text));
    }
}
