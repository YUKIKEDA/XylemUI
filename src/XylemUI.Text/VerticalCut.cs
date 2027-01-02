using System.Runtime.InteropServices;
using XylemUI.Text.LineBreak;

namespace XylemUI.Text;

/// <summary>
/// Cuts the font runs of a vertical text where its characters change between standing and lying on their side (design §4.16, "字の
/// 向き"), as <see cref="Bidi.TextOrder.Cut"/> cuts them where the embedding level changes, so that every step after it takes each run
/// as one that lies one way. Reused by one thread for every text: a steady state allocates nothing.
/// </summary>
internal sealed class VerticalCut
{
    private readonly VerticalParts _parts = new();
    private readonly List<FontRun> _runs = [];
    private readonly List<RunStyle> _styles = [];

    /// <summary>
    /// Cuts the runs in place, and gives each its <see cref="FontRun.Orientation"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="orientation">The orientation of the text's characters.</param>
    /// <param name="shaper">The shaper, of this thread, which tells whether a font has a vertical form of a character.</param>
    /// <param name="runs">The font runs, which cover the text in order, cut where the embedding level changes.</param>
    /// <param name="styles">What each run is shaped with; cut as the runs are.</param>
    public void Cut(ReadOnlySpan<char> text, TextOrientation orientation, TextShaper shaper, List<FontRun> runs, List<RunStyle> styles)
    {
        _runs.Clear();
        _styles.Clear();
        for (int r = 0; r < runs.Count; r++)
        {
            FontRun run = runs[r];
            RunStyle style = styles[r];
            VerticalRuns.Split(
                text,
                run.Start,
                run.Start + run.Length,
                orientation,
                run.Font,
                shaper,
                style.Language,
                style.Features,
                _parts,
                run.Script
            );
            int start = run.Start;
            for (int p = 0; p < _parts.Count; p++)
            {
                int end = _parts.End(p);
                _runs.Add(
                    run with
                    {
                        Start = start,
                        Length = end - start,
                        Orientation = _parts.Sideways(p) ? RunOrientation.Sideways : RunOrientation.Upright,
                    }
                );
                _styles.Add(style);
                start = end;
            }
        }

        CollectionsMarshal.SetCount(runs, _runs.Count);
        CollectionsMarshal.SetCount(styles, _styles.Count);
        CollectionsMarshal.AsSpan(_runs).CopyTo(CollectionsMarshal.AsSpan(runs));
        CollectionsMarshal.AsSpan(_styles).CopyTo(CollectionsMarshal.AsSpan(styles));

        // The lists are kept for the next text, without the fonts and the features of this one.
        _runs.Clear();
        _styles.Clear();
    }
}
