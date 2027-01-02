using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The reply of the command <c>invalidations_stop</c> (design §12.6): why the nodes of a window were drawn again, one entry for each line
/// of the app's code that wrote, or for what of XylemUI made the change without one.
/// </summary>
internal static class DevToolsInvalidations
{
    private const int ExampleCount = 3;

    /// <summary>
    /// Writes the reply.
    /// </summary>
    /// <param name="recording">The recording, which ended.</param>
    /// <param name="json">Where the reply goes.</param>
    public static void Write(ChangeRecording recording, Utf8JsonWriter json)
    {
        List<Reason> reasons = ReasonsOf(recording);
        json.WriteStartObject();
        json.WriteNumber("window", recording.Window.Id);
        json.WriteNumber("seconds", Math.Round(recording.Length.TotalSeconds, 3));
        if (recording.ReachedLimit)
        {
            json.WriteBoolean("reachedLimit", true);
        }

        json.WriteNumber("dropped", recording.Log.Dropped);
        json.WriteStartArray("reasons");
        foreach (Reason reason in reasons)
        {
            reason.Write(recording.Window.Core.Tree, json);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>
    /// Returns the reasons of a recording, the one with the most nodes first: a line of the app's code, or what of XylemUI made the change
    /// without one.
    /// </summary>
    /// <param name="recording">The recording.</param>
    /// <returns>The reasons.</returns>
    public static List<Reason> ReasonsOf(ChangeRecording recording)
    {
        var reasons = new Dictionary<(ChangePlace?, ChangeSource, WorkKind), Reason>();
        foreach (ChangeRecord record in recording.Log.Records)
        {
            foreach (ChangeCause cause in record.Causes)
            {
                // What the OS brought names a change only when nothing nearer to it does.
                WorkKind entry = cause.Source == ChangeSource.None ? cause.Entry : WorkKind.None;
                (ChangePlace?, ChangeSource, WorkKind) key = (cause.Place, cause.Source, entry);
                if (!reasons.TryGetValue(key, out Reason? reason))
                {
                    reasons[key] = reason = new Reason(cause);
                }

                reason.Add(record, cause);
            }
        }

        return [.. reasons.Values.OrderByDescending(static reason => reason.Nodes.Count)];
    }

    /// <summary>
    /// What one line of code, or one source of XylemUI, had drawn again.
    /// </summary>
    /// <param name="first">The first cause of it.</param>
    internal sealed class Reason(ChangeCause first)
    {
        private readonly HashSet<ChangeCause> _writes = [];
        private readonly HashSet<int> _frames = [];
        private readonly SortedDictionary<string, int> _changes = new(StringComparer.Ordinal);
        private readonly HashSet<NodeHandle> _seen = [];

        /// <summary>
        /// Gets the nodes drawn again, in the order they changed in.
        /// </summary>
        public List<NodeHandle> Nodes { get; } = [];

        /// <summary>
        /// Gets the line of the app's code; <see langword="null"/> for a change that XylemUI made without one.
        /// </summary>
        public ChangePlace? Place => first.Place;

        /// <summary>
        /// Gets what of XylemUI made the change, when no line of the app did.
        /// </summary>
        public string Source => SourceOf(first);

        /// <summary>
        /// Gets the number of the writes.
        /// </summary>
        public int Writes => _writes.Count;

        /// <summary>
        /// Gets the number of the frames.
        /// </summary>
        public int Frames => _frames.Count;

        /// <summary>
        /// Gets the number of each kind of change, by its name.
        /// </summary>
        public IReadOnlyDictionary<string, int> Changes => _changes;

        /// <summary>
        /// Returns the first three nodes that are still in the tree.
        /// </summary>
        /// <param name="tree">The window's tree.</param>
        /// <returns>The nodes.</returns>
        public IEnumerable<NodeHandle> Examples(UiTree tree) => Nodes.Where(node => tree.Nodes.IsAlive(node)).Take(ExampleCount);

        /// <summary>
        /// Adds a change.
        /// </summary>
        /// <param name="record">The change.</param>
        /// <param name="cause">The cause of it that this reason is.</param>
        public void Add(in ChangeRecord record, ChangeCause cause)
        {
            _writes.Add(cause);
            _frames.Add(record.Frame);
            _changes[record.Change] = _changes.GetValueOrDefault(record.Change) + 1;
            if (_seen.Add(record.Node))
            {
                Nodes.Add(record.Node);
            }
        }

        /// <summary>
        /// Writes the reason.
        /// </summary>
        /// <param name="tree">The window's tree.</param>
        /// <param name="json">Where it goes.</param>
        public void Write(UiTree tree, Utf8JsonWriter json)
        {
            json.WriteStartObject();
            if (first.Place is { } place)
            {
                NodeWriter.WritePlace(place, json);
            }
            else
            {
                json.WriteString("source", SourceOf(first));
            }

            json.WriteNumber("writes", _writes.Count);
            json.WriteNumber("nodes", Nodes.Count);
            json.WriteNumber("frames", _frames.Count);
            json.WriteStartObject("changes");
            foreach ((string change, int count) in _changes)
            {
                json.WriteNumber(change, count);
            }

            json.WriteEndObject();
            json.WriteStartArray("examples");
            foreach (NodeHandle node in Examples(tree))
            {
                json.WriteStartObject();
                json.WriteString("id", NodeWriter.IdOf(node));
                if (tree.TestIdOf(node) is { } testId)
                {
                    json.WriteString("testId", testId);
                }

                if (tree.Nodes.GetRef(node).Text is { } text)
                {
                    json.WriteString("text", text.Text);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        private static string SourceOf(ChangeCause cause) =>
            cause.Source switch
            {
                ChangeSource.Animation => "animation",
                ChangeSource.Scroll => "scroll",
                ChangeSource.Fonts => "fonts",
                ChangeSource.Device => "device",
                _ => cause.Entry == WorkKind.None ? "frame" : DevToolsFrames.NameOf(cause.Entry),
            };
    }
}
