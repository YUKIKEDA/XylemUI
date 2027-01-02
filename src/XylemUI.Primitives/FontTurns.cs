using System.Runtime.CompilerServices;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Spreads the families a window's font pickers draw for the first time over its frames (design §13.1, "フォントの選択（FontPicker）";
/// roadmap row T23): a page of the list asks for about a dozen fonts at once, which takes longer than a frame of 60 Hz when the OS has
/// not read them lately. A family shown before is drawn at once.
/// </summary>
/// <param name="window">The window, whose frames give the turns.</param>
/// <param name="samples">How the window's families are drawn.</param>
internal sealed class FontTurns(UiWindow window, FontSamples samples) : Ticking
{
    /// <summary>
    /// The families a frame draws for the first time at most.
    /// </summary>
    internal const int PerFrame = 4;

    private static readonly ConditionalWeakTable<UiWindow, FontTurns> OfWindows = [];

    // The names that wait, in the order they were made; one that leaves the list leaves here.
    private readonly List<Turn> _waiting = [];

    // The families the running frame, or the last one, draws for the first time; and those of the next frame, which a key that moves the
    // focus to a row not made yet makes before that frame starts.
    private int _taken;
    private int _ahead;

    /// <summary>
    /// Returns the turns of the window whose root function is running, one object for all its pickers.
    /// </summary>
    /// <returns>The turns.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or the window has no fonts.</exception>
    public static FontTurns OfWindow()
    {
        var samples = FontSamples.OfWindow();
        return OfWindows.GetValue(UiWindow.Current!, window => new FontTurns(window, samples));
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
        window.Animations.Add(this);
        ref int taken = ref window.IsInFrame ? ref _taken : ref _ahead;
        if (_waiting.Count == 0 && taken < PerFrame)
        {
            taken++;
            _ = samples.Of(family);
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
        (_taken, _ahead) = (_ahead, 0);
        int given = 0;
        while (given < _waiting.Count && (_taken < PerFrame || samples.Has(_waiting[given].Family)))
        {
            string family = _waiting[given++].Family;
            if (!samples.Has(family))
            {
                _taken++;
                _ = samples.Of(family);
            }
        }

        if (given == 0)
        {
            return _taken > 0;
        }

        // Out of the list before their rows change: a row made again by its turn ends the scope it waited in.
        Turn[] turns = [.. _waiting.Take(given)];
        _waiting.RemoveRange(0, given);
        foreach (Turn turn in turns)
        {
            turn.Came.Set(true);
        }

        // One more frame, also when none waits: the turns this frame gave are over with it.
        return true;
    }

    private sealed class Turn(string family)
    {
        public string Family { get; } = family;

        public Signal<bool> Came { get; } = Signal.Create(false);
    }
}
