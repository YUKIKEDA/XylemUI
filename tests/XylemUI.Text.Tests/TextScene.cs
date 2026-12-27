using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Text.Tests;

// The window of the text element tests: 400 x 300 logical pixels with the test font: its tree and frames, and what it mounted.
internal sealed class TextScene : IDisposable
{
    private readonly TextContext _text;
    private readonly GlyphAtlas _atlas;
    private readonly NodeHandle _root;
    private readonly WindowFrames _frames;
    private ScopeHandle _scope;
    private WindowInput? _input;

    // The atlas, when given, is the scene's to dispose; the clock, when given, is the tree's.
    public TextScene(Font font, GlyphAtlas? atlas = null, TimeProvider? time = null)
        : this(new TestFontProvider(font), atlas, time) { }

    // With a target of the test's own.
    public TextScene(Font font, IRenderTarget target)
        : this(new TestFontProvider(font), target: target) { }

    public TextScene(IFontProvider fonts, GlyphAtlas? atlas = null, TimeProvider? time = null, IRenderTarget? target = null)
    {
        _atlas = atlas ?? new GlyphAtlas(new TestRasterizer());
        _text = new TextContext(fonts);
        Tree = new UiTree(_text);
        _root = Tree.CreateNode(new LayoutStyle());
        _frames = new WindowFrames(Tree, _root, target ?? new NoTarget(), _atlas, Scheduler, Color.FromRgb(0xFFFFFF), time: time);
    }

    public UiTree Tree { get; }

    public WindowFrames Window => _frames;

    public TextContext Text => _text;

    public Frames Scheduler { get; } = new();

    /// <summary>
    /// Gets or sets the locale provided around the root function, as a window provides its resolved locale; none by default, so
    /// that text with no language is undetermined.
    /// </summary>
    public Locale? UiLocale { get; set; }

    public void Mount(Func<Element> root)
    {
        if (UiLocale is { } locale)
        {
            Func<Element> inner = root;
            root = () => Localization.Locale.Provide(Signal.Create(locale), inner);
        }

        UiTree.Current = Tree;
        try
        {
            _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
        }
        finally
        {
            UiTree.Current = null;
        }

        _frames.Resize(new Size(400, 300), 1);
    }

    public TextLeaf Leaf(Element text) => Tree.Nodes.GetRef(text.Node).Text!;

    public List<GlyphInstance[]> GlyphRuns()
    {
        var runs = new List<GlyphInstance[]>();
        DisplayListReader reader = _frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Assert.Equal(CommandTag.GlyphRun, tag);
            runs.Add(reader.ReadGlyphRun().Glyphs.ToArray());
        }

        return runs;
    }

    // The rectangles, glyph runs, and lines of the last frame, in order.
    public List<Drawn> Commands()
    {
        var commands = new List<Drawn>();
        DisplayListReader reader = _frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    commands.Add(new Drawn(tag, rect.X, rect.Y, rect.Width, rect.Height, rect.Color, 0, null));
                    break;
                case CommandTag.GlyphRun:
                    GlyphRunCommand run = reader.ReadGlyphRun();
                    commands.Add(new Drawn(tag, 0, 0, 0, 0, run.Color, run.Glyphs.Length, null));
                    break;
                case CommandTag.Line:
                    CurveCommand line = reader.ReadCurve();
                    commands.Add(new Drawn(tag, line.A, line.B, line.C, line.D, line.Color, 0, line.Dash, line.Width));
                    break;
                case CommandTag.Path:
                    PathCommand path = reader.ReadPath();
                    ref readonly PathRecord record = ref path.Record;
                    Assert.True(
                        record.Path.TryGetPoint(0, out Vector2 from, out _) & record.Path.TryGetPoint(record.Path.Length, out Vector2 to, out _)
                    );
                    from += record.Offset;
                    to += record.Offset;
                    commands.Add(new Drawn(tag, from.X, from.Y, to.X, to.Y, path.Color, 0, null, record.Stroke.Width));
                    break;
                default:
                    Assert.Fail($"A text leaf drew a {tag}.");
                    break;
            }
        }

        return commands;
    }

    // Draws again: the frame that a change asked for.
    public void Draw() => Scheduler.Run();

    // The window's pointer input, made the first time, and the cursors it showed.
    public WindowInput Input => _input ??= new WindowInput(Tree, _frames, Pointer);

    public CursorPlatform Pointer { get; } = new();

    public void Mouse(PointerInputKind kind, int x, int y, PointerButton button = PointerButton.None) =>
        Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                button,
                kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                TimeSpan.Zero,
                PointerType.Mouse
            )
        );

    public void Touch(PointerInputKind kind, int x, int y) =>
        Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                kind is PointerInputKind.Down or PointerInputKind.Move ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                TimeSpan.Zero,
                PointerType.Touch,
                PointerId: 1,
                IsPrimary: true,
                Pressure: kind == PointerInputKind.Up ? 0 : 0.5f
            )
        );

    // Records the cursors the input shows.
    internal sealed class CursorPlatform : IPointerPlatform
    {
        public CursorKind Cursor { get; private set; } = CursorKind.Arrow;

        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) => Cursor = cursor;
    }

    // A command of the display list: a rectangle (x, y, width, height), a glyph run (its glyph count), or a line or a path (its two
    // ends, width, and dash).
    internal readonly record struct Drawn(CommandTag Tag, float A, float B, float C, float D, Color Color, int Glyphs, Dash? Dash, float Width = 0);

    public void Dispose()
    {
        if (Scope.IsAlive(_scope))
        {
            Scope.Dispose(_scope);
        }

        _atlas.Dispose();
        _text.Dispose();
    }

    // Holds the one frame asked for, and runs it when asked.
    public sealed class Frames : IFrameScheduler
    {
        private Action? _callback;

        public int Requests { get; private set; }

        public void RequestFrame(Action callback)
        {
            Requests++;
            _callback = callback;
        }

        public bool Pending => _callback is not null;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }
}

internal sealed class NoTarget : IRenderTarget
{
    public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

    public PresentResult Present() => PresentResult.Shown;
}
