using System.Globalization;
using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// What the tools' window shows and takes on the app's own windows (design §12.6, "アプリの窓に重ねる物", "画面で選ぶ"): the frame of the
/// selected part, and, while a part is picked, the frame, the name, and the size of the one under the pointer, whose press selects it.
/// </summary>
/// <param name="windows">Returns the app's open windows.</param>
/// <param name="nearest">Returns the row of a node, or of the nearest one it is in that the tree shows.</param>
/// <param name="picked">Takes the node pressed and whether the picking goes on. It is called in the press, which is not the time to read the
/// app.</param>
internal sealed class PartPicker(
    Func<IReadOnlyList<InspectedWindow>> windows,
    Func<InspectedWindow, NodeHandle, PartRow?> nearest,
    Action<InspectedWindow, NodeHandle, bool> picked
)
{
    // The same in every theme. The app shows through them.
    private static readonly Color MarginColor = Color.FromRgb(0xF2A33A) with { A = 0x80 };
    private static readonly Color PaddingColor = Color.FromRgb(0x7CB342) with { A = 0x80 };
    private static readonly Color ContentColor = Color.FromRgb(0x4A90E2) with { A = 0x80 };
    private static readonly Color LabelBackground = Color.FromRgb(0x2B2B2B);
    private static readonly Color LabelText = Color.FromRgb(0xFFFFFF);
    private static readonly TextStyle LabelStyle = new(FontRequest.Default, 12, TextLanguage.FromTag("en"), float.NaN, LabelText);

    private readonly Dictionary<InspectedWindow, OnWindow> _on = [];
    private readonly Signal<bool> _isPicking = Signal.Create(false);
    private PartRow? _selected;
    private bool _closed;

    /// <summary>
    /// Gets a value indicating whether a part is being picked.
    /// </summary>
    public bool IsPicking => _isPicking.Peek();

    /// <summary>Gets <see cref="IsPicking"/> as a signal, for the button that shows it.</summary>
    public IReadOnlySignal<bool> Picking => _isPicking;

    /// <summary>
    /// Shows the frame of a part in the place of the one before.
    /// </summary>
    /// <param name="row">The part.</param>
    public void Show(PartRow row)
    {
        PartRow? before = _selected;
        _selected = row;
        if (before is not null && before.Window != row.Window)
        {
            Redraw(before.Window);
        }

        Redraw(row.Window);
    }

    /// <summary>
    /// Starts picking a part: the windows' pointers no longer reach the app, whose presses that go on are cancelled.
    /// </summary>
    public void Start()
    {
        if (_isPicking.Peek() || _closed)
        {
            return;
        }

        foreach (InspectedWindow window in windows())
        {
            window.Core.Input.CancelPresses();
        }

        _isPicking.Set(true);
        Follow();
    }

    /// <summary>
    /// Ends the picking: the frame is the selected part's again.
    /// </summary>
    public void Stop()
    {
        if (!_isPicking.Peek())
        {
            return;
        }

        _isPicking.Set(false);

        // A copy: the app's handlers of the hover run here, and may open or close a window.
        foreach ((InspectedWindow window, OnWindow on) in _on.ToArray())
        {
            on.At = null;
            on.TellTaker();
            Redraw(window);
        }
    }

    /// <summary>
    /// The app has opened or closed a window.
    /// </summary>
    public void WindowsChanged()
    {
        foreach (InspectedWindow window in _on.Keys.Where(static window => window.Core.IsClosed).ToArray())
        {
            _ = _on.Remove(window);
        }

        if (_isPicking.Peek())
        {
            Follow();
        }
    }

    /// <summary>
    /// The tools' window closes: nothing is left on the app's windows.
    /// </summary>
    public void Close()
    {
        Stop();
        _closed = true;
        _selected = null;
        foreach ((InspectedWindow window, OnWindow on) in _on.ToArray())
        {
            if (!window.Core.IsClosed)
            {
                on.Leave();
            }
        }

        _on.Clear();
    }

    /// <summary>
    /// Returns the text beside the frame of the part under the pointer.
    /// </summary>
    /// <param name="row">The part.</param>
    /// <param name="box">Its box, in logical pixels.</param>
    /// <returns>Its name and its size.</returns>
    internal static string LabelOf(PartRow row, Rect box) =>
        string.Create(CultureInfo.InvariantCulture, $"{PartValues.LabelOf(row)} {box.Width:0.#}×{box.Height:0.#}");

    private void Follow()
    {
        foreach (InspectedWindow window in windows())
        {
            On(window).TellTaker();
            Redraw(window);
        }
    }

    private void Redraw(InspectedWindow window)
    {
        if (!window.Core.IsClosed && !_closed)
        {
            On(window).Redraw();
        }
    }

    private OnWindow On(InspectedWindow window)
    {
        if (!_on.TryGetValue(window, out OnWindow? on))
        {
            on = new OnWindow(this, window);
            _on.Add(window, on);
        }

        return on;
    }

    private PartRow? Nearest(InspectedWindow window, NodeHandle node) => nearest(window, node);

    private void PointerIn(OnWindow at)
    {
        foreach (OnWindow on in _on.Values)
        {
            if (on != at && on.At is not null)
            {
                on.At = null;
                on.Redraw();
            }
        }
    }

    private void Pick(InspectedWindow window, NodeHandle node, bool goesOn)
    {
        if (!goesOn)
        {
            Stop();
        }

        picked(window, node, goesOn);
    }

    // One window of the app: what is drawn over it, and its pointers.
    private sealed class OnWindow(PartPicker picker, InspectedWindow window) : IWindowOverlay, IPointerTaker
    {
        private readonly List<NodeHandle> _nodes = [];
        private TextLayout? _label;
        private string _labelText = string.Empty;

        // The pointer whose press picked a part: its release is not the app's either.
        private int? _held;

        // Where the pointer is, in the window's physical pixels; none out of the window.
        public Vector2? At { get; set; }

        public bool IsPicking => picker._isPicking.Peek();

        private WindowFrames Frames => window.Core.Frames;

        public void Redraw()
        {
            if (Frames.Overlay is null)
            {
                Frames.SetOverlay(this);
            }
            else
            {
                Frames.RedrawOverlay();
            }
        }

        public void TellTaker()
        {
            if (!window.Core.IsClosed)
            {
                window.Core.Input.SetTaker(IsPicking || _held is not null ? this : null);
            }
        }

        public void Leave()
        {
            _held = null;
            window.Core.Input.SetTaker(null);
            Frames.SetOverlay(null);
        }

        public NodeHandle Draw(WindowFrames frames, DisplayList list)
        {
            if (IsPicking)
            {
                // With no pointer over the window too: a touch presses with no move before it, and its press finds the regions made here.
                if (NodeAt(At ?? new Vector2(-1, -1)) is not { IsNone: false } node || picker.Nearest(window, node) is not { } over)
                {
                    return default;
                }

                DrawFrame(frames, list, over, labelled: true);
                return over.Node;
            }

            // Not a whole window nor a popup's root, which covers it: its color would lie over the app.
            if (
                picker._selected is not { Parent: not null } row
                || row.Window != window
                || !row.IsAlive
                || window.Core.Tree.Nodes.GetRef(row.Node).Parent.IsNone
            )
            {
                return default;
            }

            DrawFrame(frames, list, row, labelled: false);
            return row.Node;
        }

        public bool Takes(in PointerInput input)
        {
            if (!IsPicking)
            {
                return TakesRest(input);
            }

            switch (input.Kind)
            {
                case PointerInputKind.Move:
                    Point(input);
                    break;
                case PointerInputKind.Leave:
                    At = null;
                    Redraw();
                    break;
                case PointerInputKind.Down when input.Button == PointerButton.Left:
                    Point(input);
                    _held = input.PointerId;
                    if (NodeAt(At!.Value) is { IsNone: false } node)
                    {
                        picker.Pick(window, node, (input.Modifiers & KeyModifiers.Alt) != 0);
                    }

                    break;
                case PointerInputKind.Up when input.PointerId == _held && input.Buttons == PointerButtons.None:
                    _held = null;
                    break;
                default:
                    break;
            }

            return true;
        }

        private bool TakesRest(in PointerInput input)
        {
            if (input.PointerId != _held)
            {
                return false;
            }

            // A move with no button down: the release was out of the window, which had no capture.
            bool lost = input.Kind == PointerInputKind.Move && input.Buttons == PointerButtons.None;
            if (lost || input.Kind == PointerInputKind.CaptureLost || (input.Kind == PointerInputKind.Up && input.Buttons == PointerButtons.None))
            {
                _held = null;
                TellTaker();
            }

            return !lost;
        }

        private void Point(in PointerInput input)
        {
            picker.PointerIn(this);
            At = new Vector2(input.X + 0.5f, input.Y + 0.5f);
            Redraw();
        }

        // The part seen at a point: in the front one that draws something there, the deepest that has the point, so that a row that draws
        // nothing is found in its card, and not the row of an empty layer over the card.
        private NodeHandle NodeAt(Vector2 at)
        {
            Frames.NodesAt(at, _nodes);
            UiTree tree = window.Core.Tree;
            NodeHandle seen = _nodes.Find(node => Draws(tree.Nodes.GetRef(node)));
            return seen.IsNone ? _nodes.FirstOrDefault() : _nodes.Find(node => tree.IsInSubtree(node, seen));
        }

        private static bool Draws(in UiNode node) =>
            node.Text is { Length: > 0 }
            || (
                node.Visual is { } visual
                && (visual.Background is not null || visual.BorderPaint is not null || visual.Shadow is not null || visual.Draw is not null)
            );

        private void DrawFrame(WindowFrames frames, DisplayList list, PartRow row, bool labelled)
        {
            UiTree tree = window.Core.Tree;
            Rect box = tree.DrawnRectOf(row.Node);
            if (!(box.Width > 0) || !(box.Height > 0) || !frames.IsDrawn(row.Node))
            {
                return;
            }

            ref UiNode n = ref tree.Nodes.GetRef(row.Node);

            // Percentages are of the parent's content width, as CSS has them; an auto margin has no width of its own here.
            float basis = 0;
            if (!n.Parent.IsNone)
            {
                ref LayoutState parent = ref tree.Nodes.GetRef(n.Parent).Layout;
                Edges around = EdgeInsets.ResolveOrZero(parent.Style.Padding, parent.Rect.Width);
                basis = MathF.Max(0, parent.Rect.Width - parent.Border.Left - parent.Border.Right - around.Left - around.Right);
            }

            Edges margin = EdgeInsets.ResolveOrZero(n.Layout.Style.Margin, basis);
            Edges padding = EdgeInsets.ResolveOrZero(n.Layout.Style.Padding, basis);
            Edges border = n.Layout.Border;
            Matrix3x2 matrix = frames.DrawnMatrixOf(row.Node);
            list.PushTransform(matrix);
            var outer = new Rect(0, 0, box.Width, box.Height);
            Ring(list, Outset(outer, margin), outer, MarginColor);
            Rect inner = Inset(outer, border);
            Rect content = Inset(inner, padding);
            Ring(list, inner, content, PaddingColor);
            if (content.Width > 0 && content.Height > 0)
            {
                list.FillRect(content.X, content.Y, content.Width, content.Height, ContentColor);
            }

            list.Pop();
            if (labelled)
            {
                DrawLabel(frames, list, LabelOf(row, box), BoundsOf(matrix, box));
            }
        }

        // Under the part, or over it where there is no room, inside the window.
        private void DrawLabel(WindowFrames frames, DisplayList list, string text, Rect part)
        {
            if (window.Core.Tree.Text is null)
            {
                return;
            }

            if (_label is null || text != _labelText)
            {
                (_label, _labelText) = (new TextLayout(text, LabelStyle), text);
            }

            const float Side = 6;
            const float Gap = 4;
            var context = new DrawingContext(list, default, frames, LabelText);
            Size size = context.LayoutText(_label, float.PositiveInfinity);
            Rect view = window.Core.Tree.DrawnRectOf(window.Core.RootNode);
            float width = size.Width + (2 * Side);
            float height = size.Height + Gap;
            float below = part.Y + part.Height + Gap;
            float y = below + height <= view.Height ? below : part.Y - Gap - height;
            float x = Math.Clamp(part.X, 0, MathF.Max(0, view.Width - width));
            y = Math.Clamp(y, 0, MathF.Max(0, view.Height - height));
            list.FillRect(x, y, width, height, new Paint(LabelBackground), new CornerRadii(3, 3, 3, 3));
            context.DrawText(_label, x + Side, y + (Gap / 2));
        }

        private static Rect BoundsOf(in Matrix3x2 matrix, Rect box)
        {
            Vector2 a = Vector2.Transform(Vector2.Zero, matrix);
            Vector2 b = Vector2.Transform(new Vector2(box.Width, 0), matrix);
            Vector2 c = Vector2.Transform(new Vector2(0, box.Height), matrix);
            Vector2 d = Vector2.Transform(new Vector2(box.Width, box.Height), matrix);
            Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
            Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
            return new Rect(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }

        private static Rect Inset(Rect box, Edges by) =>
            new(box.X + by.Left, box.Y + by.Top, MathF.Max(0, box.Width - by.Left - by.Right), MathF.Max(0, box.Height - by.Top - by.Bottom));

        // A negative margin pulls the box: there is nothing around it to color on that side.
        private static Rect Outset(Rect box, Edges by)
        {
            float left = MathF.Max(0, by.Left);
            float top = MathF.Max(0, by.Top);
            return new(box.X - left, box.Y - top, box.Width + left + MathF.Max(0, by.Right), box.Height + top + MathF.Max(0, by.Bottom));
        }

        // What of a rectangle is around another in it, each point once.
        private static void Ring(DisplayList list, Rect outer, Rect inner, Color color)
        {
            float right = inner.X + inner.Width;
            float bottom = inner.Y + inner.Height;
            Fill(outer.X, outer.Y, outer.Width, inner.Y - outer.Y);
            Fill(outer.X, bottom, outer.Width, outer.Y + outer.Height - bottom);
            Fill(outer.X, inner.Y, inner.X - outer.X, inner.Height);
            Fill(right, inner.Y, outer.X + outer.Width - right, inner.Height);

            void Fill(float x, float y, float width, float height)
            {
                if (width > 0 && height > 0)
                {
                    list.FillRect(x, y, width, height, color);
                }
            }
        }
    }
}
