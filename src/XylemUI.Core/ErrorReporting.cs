using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// Where every exception goes that the framework catches and goes on from: an effect's, a cleanup's, a flush or a layout pass
/// that did not stabilize, a measure or draw function's, an input handler's, a part's build, a message receiver's, the work
/// queued on the UI thread, and a window procedure's (design §2.2.2, "未処理の例外の行き先").
/// </summary>
/// <remarks>
/// <para>
/// After the handler returns, a process with a debugger attached stops at <see cref="Debugger.Break"/>, unless
/// <see cref="DebugMode"/> is <see langword="false"/>. The flush, the pass, the frame, or the route then goes on.
/// </para>
/// <para>
/// The same source, at the same node (or the same effect or receiver, for a source with no node), that throws an exception of
/// the type it threw before is not reported again. The record is cleared when it runs without throwing, and when the node changes
/// as design §2.4.1 clears a layout's record. An internal invariant's violation is never caught (design §0.1). All members but
/// <see cref="DefaultHandler"/> belong to the UI thread.
/// </para>
/// </remarks>
public static class ErrorReporting
{
    private static Action<ErrorReport> _handler = DefaultHandler;
    private static int _written;
    private static Action<string>? _standardError;

    // What each source that reports once last reported, made at the first such report: a frame with no exception allocates nothing.
    private static Dictionary<ReportKey, Type>? _reported;

    /// <summary>
    /// Gets or sets the handler that receives each report. The default is <see cref="DefaultHandler"/>. An exception the handler
    /// throws is dropped, so that the framework goes on.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public static Action<ErrorReport> Handler
    {
        get => _handler;
        set => _handler = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets or sets a value indicating whether the framework helps a developer find an exception: a part that failed to build
    /// shows the exception's type and message in a red box, and a process with a debugger attached stops after the handler. The
    /// default, <see langword="null"/>, reads <see cref="Debugger.IsAttached"/> at each report and each failed part.
    /// </summary>
    public static bool? DebugMode { get; set; }

    /// <summary>
    /// Gets the number of reports left out because the same source threw the same type again at the same place. Tests read it.
    /// </summary>
    internal static int SuppressedCount { get; private set; }

    /// <summary>
    /// Gets or sets the number of reports <see cref="DefaultHandler"/> wrote; at 0 its next report is written in full. Tests set it.
    /// </summary>
    internal static int WrittenCount
    {
        get => Volatile.Read(ref _written);
        set => Volatile.Write(ref _written, value);
    }

    /// <summary>
    /// Gets or sets what writes a text to the process's standard error, or <see langword="null"/>, where
    /// <see cref="DefaultHandler"/> writes to <see cref="Trace"/> only. The platform host sets it when it is made and puts back the
    /// one before when it is disposed (design §2.2.2, question E13): the engine writes to no console (<c>BannedSymbols.txt</c>),
    /// and <c>System.Console</c> would bring its encodings into every app. Any thread may call the writer.
    /// </summary>
    internal static Action<string>? StandardError
    {
        get => Volatile.Read(ref _standardError);
        set => Volatile.Write(ref _standardError, value);
    }

    /// <summary>
    /// Gets a value indicating whether the framework helps a developer now: <see cref="DebugMode"/>, or, when it is
    /// <see langword="null"/>, whether a debugger is attached.
    /// </summary>
    internal static bool IsDebug => DebugMode ?? Debugger.IsAttached;

    /// <summary>
    /// Writes a report to the standard error, through the platform host, and to <see cref="Trace"/>: the process's first report
    /// with the exception's full text (<see cref="Exception.ToString"/>), and each later one on one line that starts with "Another
    /// exception was reported", as Flutter's <c>dumpErrorToConsole</c> does. With no platform host, as in a headless test, it
    /// writes to <see cref="Trace"/> only. Any thread may call it.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ArgumentNullException">The report holds no exception.</exception>
    public static void DefaultHandler(ErrorReport report)
    {
        ArgumentNullException.ThrowIfNull(report.Exception, nameof(report));
        string owner = report.Owner ?? "no owner";
        string text =
            Interlocked.Increment(ref _written) == 1
                ? $"An exception was reported: {report.Source}, {owner}{Environment.NewLine}{report.Exception}"
                : $"Another exception was reported: {report.Source}, {owner}, {report.Exception.GetType().FullName}: {report.Exception.Message}";

        StandardError?.Invoke(text + Environment.NewLine);
        Trace.TraceError(text);
    }

    /// <summary>
    /// Passes an exception to the handler, every time, and then stops at the debugger when <see cref="DebugMode"/> allows it.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="source">Where it came from.</param>
    /// <param name="owner">The name of its effect or scope, or <see langword="null"/>.</param>
    internal static void Report(Exception exception, ExceptionSource source, string? owner = null)
    {
        try
        {
            _handler(new ErrorReport(exception, source, owner));
        }
        catch (Exception handlerException) when (handlerException is not InvariantViolationException)
        {
            // A handler that throws must not stop the flush, the pass, or the window procedure.
        }

        if (Debugger.IsAttached && DebugMode != false)
        {
            Debugger.Break();
        }
    }

    /// <summary>
    /// Passes an exception to the handler unless the same source threw one of the same type at the same place before, and nothing
    /// cleared the record since.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="source">Where it came from.</param>
    /// <param name="owner">The name of its effect or scope, or <see langword="null"/>.</param>
    /// <param name="target">The tree of the node, or the effect or receiver.</param>
    /// <param name="node">The node in the tree; none for an effect or a receiver.</param>
    /// <param name="handler">
    /// The handler of the node that threw, for an input handler: a node has many, and each reports once by itself.
    /// </param>
    internal static void Report(
        Exception exception,
        ExceptionSource source,
        string? owner,
        object target,
        NodeHandle node = default,
        object? handler = null
    )
    {
        var key = new ReportKey(source, target, node, handler);
        Type type = exception.GetType();
        Dictionary<ReportKey, Type> reported = _reported ??= [];
        if (reported.TryGetValue(key, out Type? last) && last == type)
        {
            SuppressedCount++;
            return;
        }

        reported[key] = type;
        Report(exception, source, owner);
    }

    /// <summary>
    /// Clears the record of a place that ran without throwing, so that its next exception is reported.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="target">The tree of the node, or the effect or receiver.</param>
    /// <param name="node">The node in the tree; none for an effect or a receiver.</param>
    /// <param name="handler">The input handler of the node that ran, as <see cref="Report(Exception, ExceptionSource, string?, object, NodeHandle, object?)"/> takes it.</param>
    internal static void Succeeded(ExceptionSource source, object target, NodeHandle node = default, object? handler = null)
    {
        if (_reported is { Count: > 0 } reported)
        {
            _ = reported.Remove(new ReportKey(source, target, node, handler));
        }
    }

    /// <summary>
    /// Clears the records of every source and every input handler at a place: a node that changed or went away, or an effect or a
    /// receiver that went away. It looks through the records, which exist only while something keeps throwing.
    /// </summary>
    /// <param name="target">The tree of the node, or the effect or receiver.</param>
    /// <param name="node">The node in the tree; none for an effect or a receiver.</param>
    internal static void Forget(object target, NodeHandle node = default)
    {
        if (_reported is not { Count: > 0 } reported)
        {
            return;
        }

        // Removing while enumerating is allowed for Dictionary and keeps the enumeration valid.
        foreach (ReportKey key in reported.Keys)
        {
            if (key.IsAt(target, node))
            {
                _ = reported.Remove(key);
            }
        }
    }

    // A place that reports once: the source, and the tree and node, or the effect or receiver; for an input handler, the handler
    // too. A plain struct, not a record: a record brings its printing and equality members into every binary.
    private readonly struct ReportKey(ExceptionSource source, object target, NodeHandle node, object? handler) : IEquatable<ReportKey>
    {
        private readonly ExceptionSource _source = source;
        private readonly object _target = target;
        private readonly NodeHandle _node = node;
        private readonly object? _handler = handler;

        public bool IsAt(object target, NodeHandle node) => ReferenceEquals(_target, target) && _node == node;

        public bool Equals(ReportKey other) =>
            _source == other._source && ReferenceEquals(_target, other._target) && _node == other._node && ReferenceEquals(_handler, other._handler);

        public override bool Equals(object? obj) => obj is ReportKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(_source, RuntimeHelpers.GetHashCode(_target), _node, _handler is null ? 0 : RuntimeHelpers.GetHashCode(_handler));
    }
}
