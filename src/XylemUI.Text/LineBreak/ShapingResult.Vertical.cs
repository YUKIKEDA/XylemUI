namespace XylemUI.Text.LineBreak;

// The runs of vertical text (design §4.16, "行"). A result keeps every glyph in the coordinates of its line: the advance and the x
// offset along the line, downwards, and the y offset across it, to the right, from the line's center. So the wrapping, the laying
// out, the justifying, and the trimming take the runs of vertical text as they take those of horizontal text, and only the draw
// stage turns a line.
internal sealed partial class ShapingResult
{
    // A run of the text shaped once, its flags written to their place in `_unsafe`, as the horizontal runs' are.
    private ReadOnlySpan<ShapedGlyph> ShapeVertical(
        ReadOnlySpan<char> text,
        in FontRun run,
        in RunStyle style,
        ReadOnlySpan<int> halt,
        TextShaper shaper
    ) =>
        shaper.ShapeInLine(
            run.Font,
            run.Orientation,
            text,
            run.Start,
            run.Length,
            style.Language,
            style.Features,
            run.Script,
            ref _unsafe,
            _glyphCount,
            halt,
            run.IsRightToLeft
        );

    // A part of a run shaped again at a line's end, or its hyphen.
    private static ReadOnlySpan<ShapedGlyph> ShapeVerticalAgain(
        ReadOnlySpan<char> text,
        int start,
        int length,
        in FontRun run,
        in RunStyle style,
        ReadOnlySpan<int> halt,
        TextShaper shaper
    ) => shaper.ShapeInLine(run.Font, run.Orientation, text, start, length, style.Language, style.Features, run.Script, halt, run.IsRightToLeft);
}
