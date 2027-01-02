using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// A part of the window that moves between places with its state (design §2.7, "移せる中身"): a panel that goes from the bottom to the
/// side, or a tab that goes to another group, keeps its nodes, its signals and effects, its scroll positions, its undo history, and
/// its focus. The app makes it once and calls <see cref="Place"/> where it shows it.
/// </summary>
/// <remarks>
/// While it is shown nowhere it is kept, and its effects wait until it is shown again. It goes away with the scope that made it, unless
/// it is shown elsewhere then: it goes away once it is shown nowhere. <see cref="Dispose"/> takes it away at once.
/// </remarks>
/// <example>
/// <code>
/// MovableContent terminal = MovableContent.Create(() =&gt; Terminal());
/// return Show(atBottom, () =&gt; Column(Editor(), terminal.Place()), () =&gt; Row(Editor(), terminal.Place()));
/// </code>
/// </example>
public sealed class MovableContent : IDisposable
{
    // A place asks for up to 7 sizes of a content in a column (its two measuring modes, at the least, the most, and the given width).
    private const int MeasuredCapacity = 8;

    private readonly Func<Element> _render;
    private readonly Measured[] _measured = new Measured[MeasuredCapacity];
    private readonly ScopeRef _maker;
    private readonly string _owner;
    private UiTree? _tree;
    private ScopeHandle _scope;
    private NodeHandle _shownBox;
    private int _placeCount;
    private int _measuredCount;
    private int _measuredNext;
    private ulong _measuredEpoch;
    private bool _rendering;
    private bool _makerGone;
    private bool _paused;
    private bool _reported;
    private bool _disposed;

    private MovableContent(Func<Element> render, ScopeRef maker, string owner)
    {
        _render = render;
        _maker = maker;
        _owner = owner;
    }

    /// <summary>Gets the content's root node; none before the first <see cref="Place"/>.</summary>
    internal NodeHandle Root { get; private set; }

    /// <summary>Gets or sets the box of the place that shows the content; none while it is shown nowhere.</summary>
    internal NodeHandle Box { get; set; }

    /// <summary>Gets or sets a value indicating whether the content has yet to take what its new ancestors give.</summary>
    internal bool Arriving { get; set; }

    /// <summary>
    /// Gets or sets the rows of the window whose frame's end the content waits for (<see cref="Settle"/>); <see langword="null"/> when it
    /// waits for none.
    /// </summary>
    internal WindowRows? NotedIn { get; set; }

    /// <summary>Gets or sets a value indicating whether the last move disabled or enabled the content.</summary>
    internal bool DisabledChanged { get; set; }

    /// <summary>Gets or sets the box of the place that was hidden or went away with the focus in the content; none otherwise.</summary>
    internal NodeHandle FocusWaitsIn { get; set; }

    /// <summary>
    /// Makes a content that the current scope owns. <paramref name="render"/> runs once, at the first <see cref="Place"/>, and finds the
    /// values provided around this call (<see cref="Context{T}"/>), wherever the content is shown.
    /// </summary>
    /// <param name="render">Returns the content: a node with no parent.</param>
    /// <param name="owner">The name of the content's scope; the caller's name by default.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="render"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static MovableContent Create(Func<Element> render, [CallerMemberName] string owner = "")
    {
        ArgumentNullException.ThrowIfNull(render);
        UiThread.VerifyAccess();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("A movable content is made inside a scope, which owns it; there is no current scope.");
        }

        var content = new MovableContent(render, Scope.CurrentRef, owner);
        Scope.OnCleanup(content.MakerGone);
        return content;
    }

    /// <summary>
    /// Shows the content here, out of the place that showed it. The box returned belongs to the current scope, and the content fills it;
    /// what is set on the box, as its share of a row, stays with this place. Once the content
    /// is shown elsewhere, the box takes no room until its scope ends, nor a gap, as the empty part of a <c>Show</c>.
    /// </summary>
    /// <returns>The box of this place.</returns>
    /// <exception cref="ObjectDisposedException">The content was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The content is placed inside itself or in another window, or there is no current scope.
    /// </exception>
    [UiThreadOnly]
    public Element Place()
    {
        UiThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_rendering || (!_scope.IsNone && Scope.IsWithin(Scope.CurrentRef, _scope.Value)))
        {
            throw new InvalidOperationException("A movable content cannot be placed inside itself.");
        }

        Element box = Elements.Grid([], []);
        UiTree tree = box.Tree!;
        UiWindow window = tree.WindowOf(box.Node);
        if (_tree is { } made && made.WindowOf(Root) != window)
        {
            throw new InvalidOperationException("A movable content is placed in the window it was first placed in.");
        }

        if (_scope.IsNone)
        {
            Build(window);
        }

        _placeCount++;
        NodeHandle place = box.Node;
        Scope.OnCleanup(() => Left(place));
        tree.PlaceContent(this, place);
        _shownBox = place;
        Scope.SetPlace(_scope, Scope.CurrentRef);
        if (_paused)
        {
            _paused = false;
            Scope.Resume(_scope);
        }

        return box;
    }

    /// <summary>
    /// Takes the content away: its nodes, its scope, and its effects. The place that showed it takes no room from then on. A second call does
    /// nothing.
    /// </summary>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_tree is not { } tree)
        {
            return;
        }

        try
        {
            Scope.Dispose(_scope);
        }
        finally
        {
            tree.ForgetContent(this);
        }
    }

    /// <summary>
    /// Returns a size of the content measured before, in this place or another.
    /// </summary>
    /// <param name="key">What it was measured with.</param>
    /// <param name="axis">The axes asked for.</param>
    /// <param name="epoch">The root's <see cref="DirtyState.Epoch"/> now: another than the kept sizes' drops them.</param>
    /// <param name="size">The size.</param>
    /// <returns>Whether one was kept.</returns>
    internal bool TryGetMeasured(in LayoutCacheKey key, RequestedAxis axis, ulong epoch, out Size size)
    {
        if (_measuredEpoch == epoch)
        {
            LayoutCacheKey asked = WithoutPlacement(in key);
            for (int i = 0; i < _measuredCount; i++)
            {
                ref readonly Measured kept = ref _measured[i];
                if ((kept.Axis == RequestedAxis.Both || kept.Axis == axis) && kept.Key.Matches(in asked))
                {
                    size = kept.Size;
                    return true;
                }
            }
        }

        size = default;
        return false;
    }

    /// <summary>
    /// Keeps a measured size of the content, the oldest overwritten first.
    /// </summary>
    /// <param name="key">What it was measured with.</param>
    /// <param name="axis">The axes measured.</param>
    /// <param name="epoch">The root's <see cref="DirtyState.Epoch"/>.</param>
    /// <param name="size">The size.</param>
    internal void KeepMeasured(in LayoutCacheKey key, RequestedAxis axis, ulong epoch, Size size)
    {
        if (_measuredEpoch != epoch)
        {
            (_measuredEpoch, _measuredCount, _measuredNext) = (epoch, 0, 0);
        }

        _measured[_measuredNext] = new Measured(WithoutPlacement(in key), axis, size);
        _measuredNext = (_measuredNext + 1) % MeasuredCapacity;
        _measuredCount = Math.Min(_measuredCount + 1, MeasuredCapacity);
    }

    // Where the content's parts were placed changes no measurement: the epoch tells a change of what they hold.
    private static LayoutCacheKey WithoutPlacement(in LayoutCacheKey key) => key with { DescendantLayoutVersion = 0 };

    /// <summary>
    /// Ends a frame in which the content's places changed (<see cref="UiTree.SettleContents"/>).
    /// </summary>
    internal void Settle()
    {
        if (_disposed)
        {
            return;
        }

        UiTree tree = _tree!;
        UiWindow window = tree.WindowOf(Root);
        NodeHandle waited = FocusWaitsIn;
        FocusWaitsIn = default;
        if (Box.IsNone)
        {
            if (_makerGone)
            {
                window.Focus.Lose(Root);
                Dispose();
                return;
            }

            if (!_paused)
            {
                _paused = true;
                Scope.Pause(_scope);
                window.Focus.Lose(Root);
                window.LosePointer?.Invoke(Root);
            }
        }
        else if (waited == Box || !window.Focus.CanFocus(window.Focus.Focused))
        {
            // It stayed where it was hidden, or came to where nobody sees it or where it is disabled: as if its page had been hidden or
            // disabled around it. Nothing is lost when the focus is elsewhere.
            window.Focus.Lose(Root);
        }

        if (DisabledChanged)
        {
            DisabledChanged = false;
            tree.ContentDisabledChanged(Root);
        }

        if (_placeCount < 2)
        {
            _reported = false;
        }
        else if (!_reported)
        {
            _reported = true;
            ErrorReporting.Report(
                new InvalidOperationException(
                    $"A movable content is placed in {_placeCount} places at the end of a frame. It is shown in the last one; take it out of the others."
                ),
                ExceptionSource.Build,
                _owner
            );
        }
    }

    // The scope that placed the content in a box is gone: the content is shown nowhere, unless it was placed elsewhere since.
    private void Left(NodeHandle place)
    {
        _placeCount--;
        _tree!.ForgetPlace(place);
        if (_disposed)
        {
            return;
        }

        if (Box == place)
        {
            _tree.TakeContentOut(this);
        }

        if (_shownBox == place)
        {
            _shownBox = default;
            Scope.SetPlace(_scope, default);
        }

        _tree.NoteMoved(this);
    }

    // The scope that made the content is gone: so is the content, unless it is shown elsewhere.
    private void MakerGone()
    {
        _makerGone = true;
        if (Box.IsNone)
        {
            Dispose();
        }
    }

    // Makes the content in a scope of its own under the maker's, which its key for a hot reload and its values come from, and takes the
    // scope out of the maker's. A render that throws, or returns a node that cannot be placed, is reported, and the error node is the
    // content, as a part of Show.
    private void Build(UiWindow window)
    {
        UiTree tree = window.Tree;
        UiWindow? previousWindow = UiWindow.Current;
        Computation? running = ReactiveRuntime.Current;
        if (!Scope.TryEnter(_maker, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope that made the movable content was disposed.");
        }

        UiWindow.Current = window;
        ReactiveRuntime.Current = null;
        _rendering = true;
        try
        {
            _scope = Scope.Create(
                () =>
                {
                    // Before anything is made under it, which takes the scope's list of values.
                    Scope.MakeMovable(Scope.Current);
                    Element element;
                    try
                    {
                        element = _render();
                        ErrorNode.Verify(tree, element, "A movable content must return a node of the same window with no parent.");
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(tree, exception, _owner);
                    }

                    Root = element.Node;
                },
                _owner
            );
        }
        finally
        {
            _rendering = false;
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
            Scope.Exit(previousScope);
        }

        _tree = tree;
    }

    private readonly struct Measured(LayoutCacheKey key, RequestedAxis axis, Size size)
    {
        public readonly LayoutCacheKey Key = key;
        public readonly RequestedAxis Axis = axis;
        public readonly Size Size = size;
    }
}
