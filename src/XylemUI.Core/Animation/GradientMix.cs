namespace XylemUI;

/// <summary>
/// The picture between two paints of which one or both are gradients (design §2.14, "グラデーションの混ぜ方"), kept by a transition and
/// written again each frame, so that a move allocates nothing after its start.
/// </summary>
/// <remarks>
/// The picture is a sum of gradients, one for each kind and color space at most, each with its share. A target of a kind and color
/// space in the picture moves that gradient to it; one of another kind or color space is added and takes the picture over. A solid
/// color, or none, moves the stops of every gradient to it. So a target that changes on the way goes on from the picture on the
/// screen, and no gradient is dropped.
/// </remarks>
internal sealed class GradientMix
{
    private const int ColorSpaces = 2;

    private readonly GradientLayer?[] _layers = new GradientLayer?[3 * ColorSpaces];
    private GradientRow[] _stops = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="GradientMix"/> class.
    /// </summary>
    public GradientMix() => Brush = new GradientBrush(this);

    /// <summary>
    /// Gets the brush that draws the picture. It is the same one for every frame.
    /// </summary>
    public GradientBrush Brush { get; }

    /// <summary>
    /// Gets the gradients, by kind and color space; one that is <see langword="null"/> or whose share is 0 is not drawn.
    /// </summary>
    public ReadOnlySpan<GradientLayer?> Layers => _layers;

    /// <summary>
    /// Gets the rows of four numbers the renderer writes for the picture: 2 for each gradient drawn and 2 for each of its stops, and
    /// with none or several drawn, 1 for the picture and 1 for each gradient's place.
    /// </summary>
    public int RowCount
    {
        get
        {
            int rows = 0;
            int drawn = 0;
            foreach (GradientLayer? layer in _layers)
            {
                if (layer is { Weight: > 0 })
                {
                    rows += 2 + (2 * layer.Rows.Length);
                    drawn++;
                }
            }

            return drawn == 1 ? rows : 1 + drawn + rows;
        }
    }

    /// <summary>
    /// Starts a move between two paints, one of which is a gradient at least.
    /// </summary>
    /// <param name="from">The paint on the screen: <see cref="Brush"/> when the target changed on the way.</param>
    /// <param name="to">The target.</param>
    public void Start(Paint? from, Paint? to)
    {
        GradientBrush? start = from?.Gradient;
        GradientBrush? target = to?.Gradient;
        if (!ReferenceEquals(start, Brush))
        {
            foreach (GradientLayer? layer in _layers)
            {
                layer?.Clear();
            }

            // A solid color, or none, is the target's shape with that color at every stop (Avalonia's ConvertSolidColorBrushToGradient).
            GradientBrush shape = start ?? target!;
            LayerOf(shape).Show(shape, Stops(shape, start is null ? from?.Color ?? default : null), 1);
        }

        if (target is null)
        {
            foreach (GradientLayer? layer in _layers)
            {
                layer?.MoveTo(to?.Color ?? default);
            }

            return;
        }

        foreach (GradientLayer? layer in _layers)
        {
            layer?.MoveWeight(0);
        }

        GradientLayer goal = LayerOf(target);
        ReadOnlySpan<GradientRow> stops = Stops(target, null);
        if (goal.Weight == 0)
        {
            goal.Show(target, stops, 0);
        }

        goal.MoveTo(target, stops);
    }

    /// <summary>
    /// Moves the picture on.
    /// </summary>
    /// <param name="t">How far the move is; past 0 to 1 for a curve that overshoots.</param>
    public void Move(float t)
    {
        foreach (GradientLayer? layer in _layers)
        {
            layer?.Move(t);
        }
    }

    private GradientLayer LayerOf(GradientBrush brush) =>
        _layers[((int)brush.Kind * ColorSpaces) + (int)brush.ColorSpace] ??= new GradientLayer(brush.Kind, brush.ColorSpace);

    // A brush's stops as the shader interpolates them, or the brush's offsets with one color.
    private ReadOnlySpan<GradientRow> Stops(GradientBrush brush, Color? color)
    {
        ReadOnlySpan<GradientStop> stops = brush.Stops;
        if (_stops.Length < stops.Length)
        {
            _stops = new GradientRow[Math.Max(stops.Length, _stops.Length * 2)];
        }

        bool oklab = brush.ColorSpace == GradientColorSpace.Oklab;
        for (int i = 0; i < stops.Length; i++)
        {
            _stops[i] = new GradientRow(GradientColors.Premultiplied(color ?? stops[i].Color, oklab), stops[i].Offset);
        }

        return _stops.AsSpan(0, stops.Length);
    }
}
