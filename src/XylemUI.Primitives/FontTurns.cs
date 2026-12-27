using System.Runtime.CompilerServices;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Spreads the families a window's font pickers draw for the first time over its frames (design §13.1, "フォントの選択（FontPicker）";
/// roadmap row T23): a page of the list asks for about a dozen fonts at once, which may take longer than a frame of 60 Hz. A family
/// shown before is drawn at once.
/// </summary>
/// <param name="tree">The window's tree, whose frames give the turns.</param>
/// <param name="samples">How the window's families are drawn.</param>
internal sealed class FontTurns(UiTree tree, FontSamples samples) : Ticking
{
    /// <summary>
    /// The families a frame draws for the first time at most.
    /// </summary>
    internal const int PerFrame = 4;

    /// <summary>
    /// The time a frame looks for how families are drawn, after which it starts no more tries (<see cref="FontSamples.Search"/>). The
    /// names it draws are shaped and rasterized after it, in about as long again.
    /// </summary>
    internal static readonly TimeSpan SearchTime = TimeSpan.FromMilliseconds(4);

    private static readonly ConditionalWeakTable<UiTree, FontTurns> OfTrees = [];

    // The names that wait, in the order they were made; one that leaves the list leaves here.
    private readonly List<Turn> _waiting = [];

    // What the running frame, or the last one, took of its share; and what is taken of the next frame's, by a key that moves the focus to
    // a row not made yet, which is made before that frame starts.
    private Share _share;
    private Share _ahead;

    /// <summary>
    /// Returns the turns of the window whose root function is running, one object for all its pickers.
    /// </summary>
    /// <returns>The turns.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or the window has no fonts.</exception>
    public static FontTurns OfWindow()
    {
        var samples = FontSamples.OfWindow();
        return OfTrees.GetValue(UiTree.Current!, tree => new FontTurns(tree, samples));
    }

    /// <summary>
    /// Returns how the name of a family is drawn, once its turn has come.
    /// </summary>
    /// <param name="family">The family's English name.</param>
    /// <returns>Whether the name is drawn in the family's own font, and else its sample.</returns>
    public FontSamples.Drawing Of(string family) => samples.Of(family);

    /// <summary>
    /// Takes a turn of this frame for a family, or waits for one until the current scope ends.
    /// </summary>
    /// <param name="family">The family's English name.</param>
    /// <returns><see langword="null"/> when the family is drawn now; else a signal that becomes <see langword="true"/> at its turn.</returns>
    public IReadOnlySignal<bool>? Wait(string family)
    {
        if (samples.Has(family))
        {
            return null;
        }

        // The next frame gives the turns anew, and to those that wait first.
        tree.Animations.Add(this);
        if (_waiting.Count == 0 && Take(ref tree.IsInFrame ? ref _share : ref _ahead, family))
        {
            return null;
        }

        var turn = new Turn(family);
        _waiting.Add(turn);
        Scope.OnCleanup(() => _waiting.Remove(turn));
        return turn.Came;
    }

    /// <inheritdoc/>
    internal override bool Tick(TimeSpan now)
    {
        (_share, _ahead) = (_ahead, default);
        int given = 0;
        while (given < _waiting.Count && (samples.Has(_waiting[given].Family) || Take(ref _share, _waiting[given].Family)))
        {
            given++;
        }

        if (given > 0)
        {
            // Out of the list before their rows change: a row made again by its turn ends the scope it waited in.
            Turn[] turns = [.. _waiting.Take(given)];
            _waiting.RemoveRange(0, given);
            foreach (Turn turn in turns)
            {
                turn.Came.Set(true);
            }
        }

        // One more frame when this one took of its share, also when none waits: the share is over with the frame.
        return _waiting.Count > 0 || _share.Families > 0;
    }

    // Looks for how a family is drawn when the frame's share has room for it. Returns whether that is known; the next frame goes on
    // with one that the time stopped.
    private bool Take(ref Share share, string family)
    {
        if (share.Families >= PerFrame || share.Time >= SearchTime)
        {
            return false;
        }

        share.Families++;
        TimeProvider time = tree.Time;
        long start = time.GetTimestamp();
        TimeSpan left = SearchTime - share.Time;
        bool found = samples.Search(family, () => time.GetElapsedTime(start) < left);
        share.Time += time.GetElapsedTime(start);
        return found;
    }

    // What a frame took: the families started, and the time spent on them.
    private struct Share
    {
        public int Families;
        public TimeSpan Time;
    }

    private sealed class Turn(string family)
    {
        public string Family { get; } = family;

        public Signal<bool> Came { get; } = Signal.Create(false);
    }
}
