using System.Runtime.InteropServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The text scales of a window's transforms, from one build of its display lists to the next (design §5.0.3, "拡大が動く文字", row
/// R13). A transform's text, whose scale changed in the last <see cref="SettleTime"/>, is drawn at the step above its scale and shrunk
/// to it, so that a scale that moves adds a glyph for each step and not for each scale; the others are drawn at their scale.
/// </summary>
/// <remarks>
/// A transform is known by the node that pushed it and by how many transforms other than a move the node pushed before it in its
/// draw, since the order of the states changes as nodes are added. A transform not pushed in a build of the window's list is
/// forgotten.
/// </remarks>
internal sealed class ScaleMotion
{
    /// <summary>
    /// The time a scale stays the same before its text is drawn at its scale again: Firefox's 4 generations of 100 ms of
    /// <c>ActiveLayerTracker</c> end 300 to 400 ms after the last change (decided by the owner on PR #1824).
    /// </summary>
    internal static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(300);

    // The steps per doubling of the scale: a stepped image is shrunk by no less than 2^(-1/4), about 0.84.
    private const float StepsPerDoubling = 4;

    private readonly Dictionary<Key, Entry> _states = new(16);
    private TimeSpan _now;
    private int _build;

    /// <summary>
    /// Gets the earliest time a transform drawn at its step since <see cref="ClearDeadline"/> stops moving, or null when none was.
    /// </summary>
    internal TimeSpan? Deadline { get; private set; }

    /// <summary>Gets the number of transforms known.</summary>
    internal int Count => _states.Count;

    /// <summary>
    /// Returns the step a scale is drawn at while it moves: the power of 2^(1/4) at or above it.
    /// </summary>
    /// <param name="scale">The scale, above 0.</param>
    /// <returns>The step.</returns>
    internal static float Step(float scale) => MathF.Pow(2, MathF.Ceiling(MathF.Log2(scale) * StepsPerDoubling) / StepsPerDoubling);

    /// <summary>
    /// Starts a build of the window's lists or of a popup's, at the frame's time.
    /// </summary>
    /// <param name="now">The frame's time.</param>
    internal void Begin(TimeSpan now)
    {
        _now = now;
        _build++;
    }

    /// <summary>
    /// Returns the scale a transform's text is drawn at: the step above its scale while the scale changed in the last
    /// <see cref="SettleTime"/>, and the scale otherwise. A transform seen for the first time is drawn at its scale.
    /// </summary>
    /// <param name="node">The node that pushed the transform.</param>
    /// <param name="ordinal">The transforms other than a move the node pushed before it in its draw.</param>
    /// <param name="scale">The transform's text scale, above 0.</param>
    /// <returns>The scale the text is drawn at.</returns>
    internal float TextScale(NodeHandle node, int ordinal, float scale)
    {
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_states, new Key(node, ordinal), out bool known);
        entry.Seen = _build;
        if (!known)
        {
            entry.Scale = scale;
            return scale;
        }

        if (entry.Scale != scale)
        {
            entry.Scale = scale;
            entry.ChangedAt = _now;
            entry.Moving = true;
        }
        else if (entry.Moving && _now - entry.ChangedAt >= SettleTime)
        {
            entry.Moving = false;
        }

        if (!entry.Moving)
        {
            return scale;
        }

        TimeSpan due = entry.ChangedAt + SettleTime;
        if (Deadline is not { } earliest || due < earliest)
        {
            Deadline = due;
        }

        return Step(scale);
    }

    /// <summary>
    /// Ends a build of the window's list, which builds every popup's too: the transforms it did not push are forgotten.
    /// </summary>
    internal void EndWindowBuild()
    {
        // Removing while enumerating is allowed for a Dictionary since .NET Core 3.0, and allocates nothing.
        foreach (KeyValuePair<Key, Entry> pair in _states)
        {
            if (pair.Value.Seen != _build)
            {
                _ = _states.Remove(pair.Key);
            }
        }
    }

    /// <summary>
    /// Forgets the deadline, when the frame it asked for comes: the build of that frame sets it again for what still moves.
    /// </summary>
    internal void ClearDeadline() => Deadline = null;

    // A transform of the build: the node that pushed it, and its place among the node's transforms that are not a move.
    private readonly record struct Key(NodeHandle Node, int Ordinal)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Key";
            }

            var text = RecordText.Begin("Key");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private struct Entry
    {
        public float Scale;
        public TimeSpan ChangedAt;
        public bool Moving;
        public int Seen;
    }
}
