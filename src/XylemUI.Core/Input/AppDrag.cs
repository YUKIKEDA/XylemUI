using System.Numerics;

namespace XylemUI;

/// <summary>
/// The app's one drag (design §6.0.1, "窓をまたぐドラッグ", and §7, "Drag and drop"): it begins in one window and may go over another,
/// so its state is the app's. A window made with no app, as in a test of the core alone, has one of its own.
/// </summary>
/// <param name="app">The app, or <see langword="null"/>.</param>
internal sealed class AppDrag(AppCore? app)
{
    /// <summary>
    /// Gets or sets the drag that runs, or <see langword="null"/>.
    /// </summary>
    public DragSession? Current { get; set; }

    /// <summary>
    /// Gets or sets the drag the OS runs for the app, which a window of the app gets back with its own value; <see langword="null"/>
    /// while none was handed over.
    /// </summary>
    public DragSession? Handed { get; set; }

    /// <summary>
    /// Gets a value indicating whether the app has more than one window: a drag in the only one never looks for another.
    /// </summary>
    public bool HasOtherWindows => app is { HasSeveralWindows: true };

    /// <summary>
    /// Returns the app's window in front at a point of the screen, a disabled one too.
    /// </summary>
    /// <param name="screenPoint">The point, in physical pixels of the screen.</param>
    /// <returns>The window, or <see langword="null"/> when none of the app's is in front there.</returns>
    public WindowCore? WindowAt(Vector2 screenPoint) => app?.WindowAt(screenPoint);

    /// <summary>
    /// Cancels the drag when no window of the app is active once the OS has told every window: it tells the one that stops being active
    /// before the one that becomes it.
    /// </summary>
    public void CancelUnlessActive()
    {
        DragSession? drag = Current;
        app!.Post(() =>
        {
            if (drag is not null && Current == drag && !app.IsActive)
            {
                drag.From?.CancelDrag(drag.PointerId);
            }
        });
    }
}

/// <summary>
/// A drag that runs (design §7, "Drag and drop"): what it carries, the window it began in, and the window the pointer is over, with
/// what it found there.
/// </summary>
/// <param name="pointerId">The pointer, or −1 for a drag whose moves the OS gives.</param>
/// <param name="value">The value.</param>
/// <param name="entry">The source.</param>
/// <param name="from">The input of the window it began in; <see langword="null"/> for a drag whose moves the OS gives.</param>
/// <param name="source">The node it began at, in that window.</param>
/// <param name="grab">Where the source was pressed, in logical pixels from its top left.</param>
internal sealed class DragSession(int pointerId, object value, DragSourceEntry entry, WindowInput? from, NodeHandle source, Vector2 grab)
{
    /// <summary>
    /// Gets the pointer, or −1 for a drag whose moves the OS gives.
    /// </summary>
    public int PointerId { get; } = pointerId;

    /// <summary>
    /// Gets the value.
    /// </summary>
    public object Value { get; } = value;

    /// <summary>
    /// Gets the source.
    /// </summary>
    public DragSourceEntry Entry { get; } = entry;

    /// <summary>
    /// Gets the input of the window the drag began in, which holds the pointer's capture; <see langword="null"/> for a drag whose moves
    /// the OS gives.
    /// </summary>
    public WindowInput? From { get; } = from;

    /// <summary>
    /// Gets the node the drag began at, in <see cref="From"/>.
    /// </summary>
    public NodeHandle Source { get; } = source;

    /// <summary>
    /// Gets where the source was pressed, in logical pixels from its top left.
    /// </summary>
    public Vector2 Grab { get; } = grab;

    /// <summary>
    /// Gets a value indicating whether the drag is the app's own, which the OS runs and which came back over a window of the app: its
    /// effect is chosen as in the app, and its end comes with the OS's drag.
    /// </summary>
    public bool Returned { get; init; }

    /// <summary>
    /// Gets or sets the modifier keys held.
    /// </summary>
    public KeyModifiers Modifiers { get; set; }

    /// <summary>
    /// Gets or sets the input of the window whose tree the drag is in now; <see langword="null"/> over a window that takes no input.
    /// </summary>
    public WindowInput? Over { get; set; }

    /// <summary>
    /// Gets or sets the pointer's last input, its position in the client area of <see cref="Over"/>.
    /// </summary>
    public PointerInput At { get; set; }

    /// <summary>
    /// Gets or sets the pointer's last position in the client area of <see cref="From"/>, which holds the capture.
    /// </summary>
    public (int X, int Y) CapturedAt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether nothing may take the drag at the point, though the OS gave the drag to <see cref="Over"/>:
    /// a disabled window of the app is in front there, or it is <see cref="Over"/> itself.
    /// </summary>
    public bool Covered { get; set; }

    /// <summary>
    /// Gets or sets the drop target, in <see cref="Over"/>; none while nothing takes the drag.
    /// </summary>
    public NodeHandle Target { get; set; }

    /// <summary>
    /// Gets or sets what the target was made with.
    /// </summary>
    public DropTargetEntry? TargetEntry { get; set; }

    /// <summary>
    /// Gets or sets the effect a drop would choose now.
    /// </summary>
    public DragEffects Effect { get; set; }

    /// <summary>
    /// Gets or sets the scroll container last under the pointer, in <see cref="Over"/>.
    /// </summary>
    public NodeHandle Scroll { get; set; }

    /// <summary>
    /// Gets or sets when the auto-scroll last moved, or <see langword="null"/> while it does not run.
    /// </summary>
    public TimeSpan? ScrolledAt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the source was asked what the value is outside the app.
    /// </summary>
    public bool ExternalRead { get; set; }

    /// <summary>
    /// Gets or sets the preview in <see cref="Over"/>, or <see langword="null"/> with none.
    /// </summary>
    public PopupBlock? Preview { get; set; }

    /// <summary>
    /// Gets or sets the scope of a preview made in another window than the source's; none for the source's own.
    /// </summary>
    public ScopeHandle PreviewScope { get; set; }
}
