using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The reply of the command <c>invalidations_stop</c> (design §12.6): why the nodes of a window were drawn again, one entry for each line
/// of the app's code that wrote, or for what of XylemUI made the change without one.
/// </summary>
internal static class DevToolsInvalidations
{
    private const int Examples = 3;

    /// <summary>
    /// Writes the reply.
    /// </summary>
    /// <param name="recording">The recording, which ended.</param>
    /// <param name="json">Where the reply goes.</param>
    public static void Write(ChangeRecording recording, Utf8JsonWriter json)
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

        json.WriteStartObject();
        json.WriteNumber("window", recording.Window.Id);
        json.WriteNumber("seconds", Math.Round(recording.Length.TotalSeconds, 3));
        if (recording.ReachedLimit)
        {
            json.WriteBoolean("reachedLimit", true);
        }

        json.WriteNumber("dropped", recording.Log.Dropped);
        json.WriteStartArray("reasons");
        foreach (Reason reason in reasons.Values.OrderByDescending(static reason => reason.Nodes.Count))
        {
            reason.Write(recording.Window.Core.Tree, json);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    // What one line of code had drawn again.
    private sealed class Reason(ChangeCause first)
    {
        private readonly HashSet<ChangeCause> _writes = [];
        private readonly HashSet<int> _frames = [];
        private readonly SortedDictionary<string, int> _changes = new(StringComparer.Ordinal);
        private readonly HashSet<NodeHandle> _seen = [];

        // In the order they changed in, for the examples.
        public List<NodeHandle> Nodes { get; } = [];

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
            foreach (NodeHandle node in Nodes.Where(node => tree.Nodes.IsAlive(node)).Take(Examples))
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
