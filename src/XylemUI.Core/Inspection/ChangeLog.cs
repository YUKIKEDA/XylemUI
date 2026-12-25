using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// Why the nodes of a window are drawn again (design §12.6, "描き直した理由"): each change with the lines of the app's code that led to
/// it, while the developer tools ask for it. A change is mostly made in an effect, which runs after the write that dirtied it returned to
/// the batch: a write is tied to the effects it reaches, and the changes made while one runs take its writes.
/// </summary>
/// <remarks>
/// It takes the stack at each write, so what it records is slower. It keeps the last <see cref="Kept"/> changes and at most
/// <see cref="MaxCauses"/> writes for an effect, so that it does not grow with the time it runs.
/// </remarks>
/// <param name="tree">The window's tree.</param>
/// <param name="frames">The window's frames, whose numbers the changes take; <see langword="null"/> for none.</param>
internal sealed class ChangeLog(UiTree tree, FrameLog? frames)
{
    /// <summary>
    /// The number of changes kept.
    /// </summary>
    internal const int Kept = 4096;

    /// <summary>
    /// The number of writes kept for an effect that waits.
    /// </summary>
    internal const int MaxCauses = 16;

    /// <summary>
    /// The name of a change that has a node laid out again, as <see cref="NameOf"/> names <see cref="ChangeKind.Size"/>.
    /// </summary>
    internal const string LayoutChange = "layout";

    /// <summary>
    /// The name of a change of a node's children: some came, went, or moved.
    /// </summary>
    internal const string ChildrenChange = "children";

    // XylemUI's assemblies, whose code is not the app's. A name and not the prefix: an app may be called XylemUI.Something.
    private static readonly HashSet<string> Own =
    [
        "XylemUI.Core",
        "XylemUI.Desktop",
        "XylemUI.DevTools",
        "XylemUI.Imaging",
        "XylemUI.Platform.Windows",
        "XylemUI.Primitives",
        "XylemUI.Primitives.Translations",
        "XylemUI.Rendering.D3D11",
        "XylemUI.Testing",
        "XylemUI.Testing.D3D11",
        "XylemUI.Testing.XUnit",
        "XylemUI.Text",
        "XylemUI.Theme.Fluent",
    ];

    // Where the loop, the OS, or a frame begins to run code: what is under it on the stack did not make the change.
    private static readonly HashSet<(string Type, string Method)> Entries =
    [
        ("XylemUI.UiDispatcher", "Drain"),
        ("XylemUI.WindowFrames", "RunFrame"),
        ("XylemUI.WindowFrames", "RunStages"),
        ("XylemUI.WindowInput", "Handle"),
        ("XylemUI.Platform.Windows.Win32Window", "WindowProcedure"),
        ("XylemUI.XylemApp", "Run"),
    ];

    private readonly ChangeRecord[] _records = new ChangeRecord[Kept];
    private readonly Dictionary<Effect, List<ChangeCause>> _waiting = [];
    private readonly HashSet<Computation> _passed = [];
    private long _written;

    // The write that marks its readers now, and the writes of the effect that runs now. A write without a line of the app, which an
    // effect of XylemUI made, stands for the writes that ran the effect.
    private IReadOnlyList<ChangeCause>? _writing;
    private bool _holds;
    private IReadOnlyList<ChangeCause>? _running;
    private ChangeSource _source;

    /// <summary>
    /// Gets the window's tree.
    /// </summary>
    internal UiTree Tree { get; } = tree;

    /// <summary>
    /// Gets the number of changes no longer kept.
    /// </summary>
    internal long Dropped => Math.Max(0, _written - Kept);

    /// <summary>
    /// Gets the number of the times the stack was taken, for the tests.
    /// </summary>
    internal static int StacksTaken { get; private set; }

    /// <summary>
    /// Gets the changes kept, the oldest first.
    /// </summary>
    internal IEnumerable<ChangeRecord> Records
    {
        get
        {
            for (long i = Dropped; i < _written; i++)
            {
                yield return _records[i % Kept];
            }
        }
    }

    /// <summary>
    /// Tells what of XylemUI makes the changes from here on.
    /// </summary>
    /// <param name="source">It.</param>
    /// <returns>What it was, to give back after them.</returns>
    internal ChangeSource Enter(ChangeSource source)
    {
        ChangeSource before = _source;
        _source = source;
        return before;
    }

    /// <summary>
    /// Ends what <see cref="Enter"/> began.
    /// </summary>
    /// <param name="before">What it returned.</param>
    internal void Leave(ChangeSource before) => _source = before;

    /// <summary>
    /// A signal was written: its readers are marked until <see cref="EndWrite"/>.
    /// </summary>
    internal void BeginWrite()
    {
        _writing = _holds ? _writing : CausesNow();
        _passed.Clear();
    }

    /// <summary>
    /// The readers of the signal are marked.
    /// </summary>
    internal void EndWrite() => _writing = _holds ? _writing : null;

    /// <summary>
    /// A list is written, which changes the rows made from it before its readers are marked: all of it is one write until
    /// <see cref="Release"/>.
    /// </summary>
    /// <returns>Whether it began here, and not in the write of another list; for <see cref="Release"/>.</returns>
    internal bool Hold()
    {
        if (_holds)
        {
            return false;
        }

        _writing = CausesNow();
        _holds = true;
        return true;
    }

    /// <summary>
    /// The list is written.
    /// </summary>
    /// <param name="held">What <see cref="Hold"/> returned.</param>
    internal void Release(bool held)
    {
        if (held)
        {
            _holds = false;
            _writing = null;
        }
    }

    /// <summary>
    /// The mark of a write reached a computed value.
    /// </summary>
    /// <param name="computed">The computed value.</param>
    /// <returns>Whether the write reaches it for the first time, and goes on to its readers although it is dirty already.</returns>
    internal bool Pass(Computation computed) => _writing is not null && _passed.Add(computed);

    /// <summary>
    /// The mark of a write reached an effect, which takes it as a reason of its next run.
    /// </summary>
    /// <param name="effect">The effect.</param>
    internal void Reach(Effect effect)
    {
        if (_writing is null)
        {
            return;
        }

        if (!_waiting.TryGetValue(effect, out List<ChangeCause>? causes))
        {
            _waiting[effect] = causes = [];
        }

        foreach (ChangeCause cause in _writing)
        {
            if (causes.Contains(cause))
            {
                continue;
            }

            if (causes.Count == MaxCauses)
            {
                causes.RemoveAt(0);
            }

            causes.Add(cause);
        }
    }

    /// <summary>
    /// A queued effect runs, for the writes that reached it.
    /// </summary>
    /// <param name="effect">The effect.</param>
    /// <returns>What <see cref="Ran"/> takes after it.</returns>
    internal IReadOnlyList<ChangeCause>? Runs(Effect effect)
    {
        IReadOnlyList<ChangeCause>? before = _running;
        _running = _waiting.Remove(effect, out List<ChangeCause>? causes) ? causes : null;
        return before;
    }

    /// <summary>
    /// The effect ran.
    /// </summary>
    /// <param name="before">What <see cref="Runs"/> returned.</param>
    internal void Ran(IReadOnlyList<ChangeCause>? before) => _running = before;

    /// <summary>
    /// The effect runs no more.
    /// </summary>
    /// <param name="effect">The effect.</param>
    internal void Forget(Effect effect) => _ = _waiting.Remove(effect);

    /// <summary>
    /// A node changed. One not in the tree yet is drawn for the first time, not again: the change of its parent's children tells it.
    /// </summary>
    /// <param name="changed">The tree of the node.</param>
    /// <param name="node">The node.</param>
    /// <param name="change">What changed, as the tools name it.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void Add(UiTree changed, NodeHandle node, string change)
    {
        if (changed != Tree || !changed.Nodes.GetRef(node).IsAttached)
        {
            return;
        }

        IReadOnlyList<ChangeCause> causes = _writing ?? _running ?? CausesNow();
        _records[_written % Kept] = new ChangeRecord(frames?.Next ?? 0, node, change, causes);
        _written++;
    }

    /// <summary>
    /// Returns the name of a kind of change.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(ChangeKind kind) =>
        kind switch
        {
            ChangeKind.TextContent => "text",
            ChangeKind.Font => "font",
            ChangeKind.Size => LayoutChange,
            ChangeKind.Color => "paint",
            ChangeKind.TransformProp => "transform",
            ChangeKind.A11yLabel => "accessibility",
            ChangeKind.Layout => "textPlace",
            _ => "clip",
        };

    private IReadOnlyList<ChangeCause> CausesNow()
    {
        ChangeCause cause = CauseNow();
        return cause.Place is null && _running is { } causes ? causes : [cause];
    }

    // The first code of the app on the stack, down to what began to run it. The line is looked up for that frame alone: reading the
    // symbols of all of them takes most of the time.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ChangeCause CauseNow()
    {
        StacksTaken++;
        var stack = new StackTrace(fNeedFileInfo: false);
        for (int i = 0; i < stack.FrameCount; i++)
        {
            if (stack.GetFrame(i) is not { } frame || DiagnosticMethodInfo.Create(frame) is not { } method)
            {
                continue;
            }

            string type = method.DeclaringTypeName ?? string.Empty;
            string assembly = method.DeclaringAssemblyName;
            int comma = assembly.IndexOf(',', StringComparison.Ordinal);
            assembly = comma < 0 ? assembly : assembly[..comma];
            if (Own.Contains(assembly))
            {
                if (Entries.Contains((type, method.Name)))
                {
                    break;
                }

                continue;
            }

            if (assembly.StartsWith("System.", StringComparison.Ordinal))
            {
                continue;
            }

            var line = new StackFrame(i, needFileInfo: true);
            return new ChangeCause(
                new ChangePlace(ChangePlace.NameOf(type, method.Name), line.GetFileName(), line.GetFileLineNumber()),
                ChangeSource.None,
                WorkKind.None
            );
        }

        return new ChangeCause(null, _source, UiWork.CurrentKind);
    }
}
