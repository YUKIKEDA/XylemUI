using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The command <c>frames</c> of the developer tools (design §12.6): writes the times of a window's last frames, of the app's code that ran
/// between them, and of the nodes when they were measured. Every time is in milliseconds.
/// </summary>
internal static class DevToolsFrames
{
    /// <summary>
    /// The longest time the nodes are measured at once, in seconds.
    /// </summary>
    internal const int MaxSeconds = 60;

    private const int Slowest = 5;
    private const int TopNodes = 20;

    // The names of the stages, in the order of FrameStage.
    private static readonly string[] Stages = ["layout", "afterLayout", "accessibility", "displayList", "glyphs", "tools", "submit", "present"];

    /// <summary>
    /// Checks the fields of a request, which depend on each other.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <exception cref="DevToolsException">They do not go together, or one is out of its range.</exception>
    public static void Check(DevToolsRequest request)
    {
        string? error =
            request.Last == 0 ? "The field \"last\" is from 1."
            : request.Top == 0 ? "The field \"top\" is from 1."
            : !request.Details && (request.Seconds is not null || request.Top is not null) ? "The fields \"seconds\" and \"top\" go with \"details\"."
            : request.Details && request.Last is not null ? "The field \"last\" does not go with \"details\"."
            : request.Details && request.Seconds is not (>= 1 and <= MaxSeconds) ? "With \"details\", the field \"seconds\" is wanted, from 1 to 60."
            : null;
        if (error is not null)
        {
            throw new DevToolsException(DevToolsError.BadRequest, error);
        }
    }

    /// <summary>
    /// Returns the frames of a window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>Their times.</returns>
    /// <exception cref="DevToolsException">The window writes none.</exception>
    public static FrameLog LogOf(InspectedWindow window) =>
        window.Core.Frames.Log ?? throw new DevToolsException(DevToolsError.Failed, "The window keeps no times of its frames.");

    /// <summary>
    /// Writes the reply.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <param name="nodes">The times of the nodes; <see langword="null"/> when they were not measured.</param>
    /// <param name="before">The number of the last frame before the nodes were measured.</param>
    /// <param name="json">Where the reply goes.</param>
    public static void Write(InspectedWindow window, DevToolsRequest request, NodeTimes? nodes, int before, Utf8JsonWriter json)
    {
        FrameLog log = LogOf(window);
        var all = new List<FrameRecord>(log.Count);
        for (int i = 0; i < log.Count; i++)
        {
            all.Add(log[i]);
        }

        // What the tools made slow, and a frame that drew nothing, say nothing of how fast the app draws.
        List<FrameRecord> counted = all.FindAll(static frame => FrameBars.Counts(frame));
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        if (log.Interval > 0)
        {
            Time(json, "interval", log.Interval);
        }

        json.WriteStartObject("summary");
        Summary(all, counted, json);
        json.WriteEndObject();

        IEnumerable<FrameRecord> listed =
            nodes is not null ? SlowestOf(all.FindAll(frame => frame.Number > before && (frame.Marks & FrameMarks.Drawn) != 0))
            : request.Last is { } last ? all.TakeLast(last)
            : SlowestOf(counted);
        json.WriteStartArray("frames");
        foreach (FrameRecord frame in listed)
        {
            Frame(frame, json);
        }

        json.WriteEndArray();
        json.WriteStartArray("work");
        foreach (WorkRecord work in (UiWork.Current?.LongRuns ?? []).OrderByDescending(static work => work.Duration).Take(Slowest))
        {
            json.WriteStartObject();
            Time(json, "start", work.Start);
            json.WriteString("kind", NameOf(work.Kind));
            Time(json, "duration", work.Duration);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        if (nodes is not null)
        {
            double measured = all.Where(frame => frame.Number > before).Sum(static frame => (double)frame.Total);
            json.WriteStartArray("nodes");
            Nodes(window.Core.Tree, nodes, request.Top ?? TopNodes, measured, json);
            json.WriteEndArray();
        }

        json.WriteEndObject();
    }

    private static IEnumerable<FrameRecord> SlowestOf(List<FrameRecord> frames) =>
        frames.OrderByDescending(static frame => frame.Waited).Take(Slowest);

    private static void Summary(List<FrameRecord> all, List<FrameRecord> counted, Utf8JsonWriter json)
    {
        json.WriteNumber("frames", counted.Count);
        json.WriteNumber("slow", counted.Count(static frame => frame.IsSlow));
        json.WriteNumber("notDrawn", all.Count(static frame => (frame.Marks & FrameMarks.Drawn) == 0));
        json.WriteNumber("captured", all.Count(static frame => (frame.Marks & FrameMarks.Captured) != 0));
        json.WriteNumber("detailed", all.Count(static frame => (frame.Marks & FrameMarks.Detailed) != 0));
        json.WriteNumber("toolsOnly", all.Count(static frame => (frame.Marks & FrameMarks.Tools) != 0));
        if (counted.Count == 0)
        {
            return;
        }

        float[] values = new float[counted.Count];
        Spread("total", static (frame, _) => frame.Total, 0);
        for (int stage = 0; stage < Stages.Length; stage++)
        {
            Spread(Stages[stage], static (frame, stage) => frame.Stages[stage], stage);
        }

        Spread("outside", static (frame, _) => frame.OutsideTotal, 0);
        json.WriteNumber("allocated", counted.Max(static frame => frame.Allocated));

        // The nearest rank: a value that a frame had.
        void Spread(string name, Func<FrameRecord, int, float> value, int stage)
        {
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = value(counted[i], stage);
            }

            Array.Sort(values);
            json.WriteStartObject(name);
            Time(json, "p50", values[FrameBars.Rank(values.Length, 50)]);
            Time(json, "p95", values[FrameBars.Rank(values.Length, 95)]);
            Time(json, "max", values[^1]);
            json.WriteEndObject();
        }
    }

    private static void Frame(in FrameRecord frame, Utf8JsonWriter json)
    {
        json.WriteStartObject();
        json.WriteNumber("number", frame.Number);
        Time(json, "start", frame.Start);
        Time(json, "total", frame.Total);
        for (int stage = 0; stage < Stages.Length; stage++)
        {
            Time(json, Stages[stage], frame.Stages[stage]);
        }

        if (frame.OutsideKind != WorkKind.None)
        {
            json.WriteStartObject("outside");
            Time(json, "total", frame.OutsideTotal);
            Time(json, "longest", frame.OutsideLongest);
            json.WriteString("kind", NameOf(frame.OutsideKind));
            json.WriteEndObject();
        }

        json.WriteNumber("allocated", frame.Allocated);
        json.WriteNumber("layouts", frame.Layouts);
        if (!float.IsNaN(frame.Gpu))
        {
            Time(json, "gpu", frame.Gpu);
        }

        Flag("slow", frame.IsSlow);
        Flag("notDrawn", (frame.Marks & FrameMarks.Drawn) == 0);
        Flag("captured", (frame.Marks & FrameMarks.Captured) != 0);
        Flag("detailed", (frame.Marks & FrameMarks.Detailed) != 0);
        Flag("toolsOnly", (frame.Marks & FrameMarks.Tools) != 0);
        json.WriteEndObject();

        void Flag(string name, bool value)
        {
            if (value)
            {
                json.WriteBoolean(name, true);
            }
        }
    }

    // A node that is gone has no number that another command takes.
    private static void Nodes(UiTree tree, NodeTimes nodes, int top, double measured, Utf8JsonWriter json)
    {
        foreach (NodeTime time in nodes.ToList().Where(time => tree.Nodes.IsAlive(time.Node)).Take(top))
        {
            json.WriteStartObject();
            json.WriteString("id", NodeWriter.IdOf(time.Node));
            if (tree.TestIdOf(time.Node) is { } testId)
            {
                json.WriteString("testId", testId);
            }

            Time(json, "self", time.Self);
            Time(json, "total", time.Total);
            json.WriteNumber("count", time.Count);
            Time(json, "max", time.Max);
            json.WriteNumber("share", measured > 0 ? Math.Round(time.Self / measured, 3) : 0);
            json.WriteEndObject();
        }
    }

    /// <summary>
    /// Returns the name of a stage.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(FrameStage stage) => Stages[(int)stage];

    /// <summary>
    /// Returns the name of what the OS brought.
    /// </summary>
    /// <param name="kind">It.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(WorkKind kind) =>
        kind switch
        {
            WorkKind.Pointer => "pointer",
            WorkKind.Key => "key",
            WorkKind.Text => "text",
            WorkKind.Accessibility => "accessibility",
            WorkKind.Drop => "drop",
            WorkKind.Window => "window",
            _ => "work",
        };

    // To the microsecond.
    private static void Time(Utf8JsonWriter json, string name, double milliseconds) => json.WriteNumber(name, Math.Round(milliseconds, 3));
}
