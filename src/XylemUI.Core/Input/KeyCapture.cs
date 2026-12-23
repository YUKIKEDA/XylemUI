namespace XylemUI;

/// <summary>
/// How a node's capture of the keys ended (<see cref="ElementExtensions.CaptureKeys"/>, design §7, "Taking the keys as they come").
/// </summary>
public enum KeyCaptureEnd : byte
{
    /// <summary>
    /// <see cref="ElementExtensions.ReleaseKeys"/> ended it, or the node began to take text.
    /// </summary>
    Released,

    /// <summary>
    /// Esc went down three times in a row.
    /// </summary>
    Escaped,

    /// <summary>
    /// The focus left the node, or the window stopped being active.
    /// </summary>
    FocusLost,
}

/// <summary>
/// The capture of a window's keys by its focused node (design §7, "Taking the keys as they come"): while it is active, every key goes
/// to one handler and to nothing else. Made the first time a node of the window captures the keys, and kept.
/// </summary>
/// <param name="tree">The window's tree.</param>
internal sealed class KeyCapture(UiTree tree)
{
    // The downs of Esc in a row that end the capture (decided in Issue #1637), with no limit of time.
    private const int EscapesToEnd = 3;

    private KeyHandler? _onKey;
    private Action<KeyCaptureEnd>? _onEnded;
    private ScopeRef _scope;
    private int _escapes;

    /// <summary>
    /// Gets the node that captures the keys; none while the capture is not active.
    /// </summary>
    public NodeHandle Node { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a node captures the keys.
    /// </summary>
    public bool Active => !Node.IsNone;

    /// <summary>
    /// Begins the capture.
    /// </summary>
    /// <param name="node">The focused node.</param>
    /// <param name="onKey">The handler of the keys.</param>
    /// <param name="onEnded">Called when the capture ends.</param>
    public void Begin(NodeHandle node, KeyHandler onKey, Action<KeyCaptureEnd>? onEnded)
    {
        Node = node;
        _onKey = onKey;
        _onEnded = onEnded;
        _scope = Scope.CurrentRef;
        _escapes = 0;
    }

    /// <summary>
    /// Counts a key toward the end, and gives it to the handler unless it is the last Esc. The count is kept here and not by the part,
    /// so that a user can leave whatever the handler does.
    /// </summary>
    /// <param name="input">The window's input.</param>
    /// <param name="key">The key.</param>
    /// <returns>Whether the key ends the capture; the handler did not get it then.</returns>
    public bool Deliver(WindowInput input, in KeyInput key)
    {
        if (key.Kind == KeyEventKind.Down)
        {
            if (key.Key != Key.Escape || key.Modifiers != KeyModifiers.None)
            {
                _escapes = 0;
            }
            else if (!key.IsRepeat && ++_escapes == EscapesToEnd)
            {
                return true;
            }
        }

        NodeHandle node = Node;
        KeyHandler handler = _onKey!;
        ScopeRef scope = _scope;
        ScopeRef previous = default;
        if (!scope.IsNone && !Scope.TryEnter(scope, out previous))
        {
            return false;
        }

        var e = new KeyEvent(input, node, node, key);
        try
        {
            handler(in e);
            ErrorReporting.Succeeded(ExceptionSource.Input, tree, node, handler);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(scope), tree, node, handler);
        }
        finally
        {
            if (!scope.IsNone)
            {
                Scope.Exit(previous);
            }
        }

        return false;
    }

    /// <summary>
    /// Ends the capture, then tells the part. A part whose scope is being disposed is not told.
    /// </summary>
    /// <param name="end">How it ended.</param>
    public void End(KeyCaptureEnd end)
    {
        NodeHandle node = Node;
        Action<KeyCaptureEnd>? ended = _onEnded;
        ScopeRef scope = _scope;
        Node = default;
        _onKey = null;
        _onEnded = null;
        _scope = default;
        ScopeRef previous = default;
        if (ended is null || (!scope.IsNone && !Scope.TryEnter(scope, out previous)))
        {
            return;
        }

        try
        {
            ended(end);
            ErrorReporting.Succeeded(ExceptionSource.Input, tree, node, ended);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Input, Scope.NameOf(scope), tree, node, ended);
        }
        finally
        {
            if (!scope.IsNone)
            {
                Scope.Exit(previous);
            }
        }
    }
}
