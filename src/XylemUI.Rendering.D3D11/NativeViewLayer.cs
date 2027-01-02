using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The visuals of one native view in a window's DirectComposition tree (design §5.0.6, "位置・切り抜き・変形・不透明度"):
/// <see cref="Outer"/>, which has the view's opacity and the rectangle of its straight clips; under it one visual for each rounded or
/// turned clip, each in the one before; and in the last of them <see cref="Content"/>, the view's own layer, which has its transform.
/// </summary>
/// <remarks>
/// A frame writes only what changed since the last one, and allocates nothing: the visuals of the clips are kept for a later frame that
/// has as many again. A clip that cuts out (<see cref="ClipCommand.Outside"/>) has no form here and is left out.
/// </remarks>
internal sealed unsafe class NativeViewLayer : IDisposable
{
    // A clip's edge that is not a number the compositor takes, or that lies past every window. SetClip refuses infinity.
    private const float Far = 1 << 20;

    private readonly IDCompositionDevice2* _device;
    private readonly List<Level> _levels = [];
    private int _used;
    private float _opacity = 1;
    private Matrix3x2 _transform = Matrix3x2.Identity;
    private Matrix3x2 _place = Matrix3x2.Identity;
    private Vector2 _box;
    private Vector2 _clipped = new(float.NaN);
    private float _contentScale = float.NaN;

    private NativeViewLayer(IDCompositionDevice2* device)
    {
        _device = device;
    }

    /// <summary>Gets the visual that goes in the window's tree.</summary>
    public IDCompositionVisual* Outer => _levels[0].Visual;

    /// <summary>Gets the visual the native view gives its content to.</summary>
    public IDCompositionVisual* Content { get; private set; }

    /// <summary>
    /// Makes the visuals of a view with no clip.
    /// </summary>
    /// <param name="device">The window's DirectComposition device, which outlives the layer.</param>
    /// <returns>The layer.</returns>
    /// <exception cref="InvalidOperationException">DirectComposition could not make a visual.</exception>
    public static NativeViewLayer Create(IDCompositionDevice2* device)
    {
        var layer = new NativeViewLayer(device);
        try
        {
            layer.AddLevel();

            // The edges of a view or a clip that lie between pixels, as those of a turned one, are smoothed as an image's are; the
            // visuals under this one take its mode.
            HResults.ThrowIfFailed(
                layer.Outer->SetBorderMode(DCOMPOSITION_BORDER_MODE.DCOMPOSITION_BORDER_MODE_SOFT),
                "IDCompositionVisual::SetBorderMode"
            );
            layer.Content = NewVisual(device);
            HResults.ThrowIfFailed(layer.Outer->AddVisual(layer.Content, BOOL.FALSE, null), "IDCompositionVisual::AddVisual");
            layer._used = 1;
            return layer;
        }
        catch
        {
            layer.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gives the visuals the transform, the clips, and the opacity of a native view in a frame.
    /// </summary>
    /// <param name="list">The list the entry is in.</param>
    /// <param name="entry">The native view's entry.</param>
    /// <returns>Whether a visual changed.</returns>
    /// <exception cref="InvalidOperationException">DirectComposition failed.</exception>
    public bool Place(DisplayList list, in NativeViewEntry entry)
    {
        bool changed = false;
        if (_opacity != entry.Opacity)
        {
            changed = true;
            SetOpacity(entry.Opacity);
        }

        // The straight clips of the state hold those of every scope around it, the layers of the clips past MaxRoundedClips too.
        ReadOnlySpan<StateRecord> states = list.States;
        Vector4 straight = entry.State < 0 ? new Vector4(-Far, -Far, Far, Far) : states[entry.State].ClipRect;
        changed |= _levels[0].Clip(straight, default);
        int used = 1;
        Matrix3x2 toLast = Matrix3x2.Identity;
        if (entry.State >= 0)
        {
            changed |= PlaceClips(list, states[entry.State], ref used, ref toLast);
        }

        for (int group = entry.Group; group >= 0; group = list.Groups[group].ClipLayer)
        {
            int around = list.Groups[group].State;
            if (around >= 0)
            {
                changed |= PlaceClips(list, states[around], ref used, ref toLast);
            }
        }

        changed |= Nest(used);
        Matrix3x2 transform = Matrix3x2.CreateTranslation(entry.Left, entry.Top);
        if (entry.State >= 0)
        {
            transform = transform * states[entry.State].Transform * toLast;
        }

        _place = transform;
        _box = new Vector2(entry.Width, entry.Height);
        return PlaceContent() | changed;
    }

    /// <summary>
    /// Takes the content as drawn this many times larger than the box: it is shrunk by it, and cut at the box's edges.
    /// </summary>
    /// <param name="scale">The content's pixels for a pixel of the box, above 0.</param>
    /// <returns>Whether a visual changed.</returns>
    /// <exception cref="InvalidOperationException">DirectComposition failed.</exception>
    public bool SetContentScale(float scale)
    {
        _contentScale = scale;
        return PlaceContent();
    }

    /// <summary>
    /// Returns how many times the transforms around a native view enlarge its box, along the axis they enlarge most.
    /// </summary>
    /// <param name="list">The list the entry is in.</param>
    /// <param name="entry">The native view's entry.</param>
    /// <returns>The zoom; 1 with no transform around it.</returns>
    public static float ZoomOf(DisplayList list, in NativeViewEntry entry)
    {
        if (entry.State < 0)
        {
            return 1;
        }

        Matrix3x2 transform = list.States[entry.State].Transform;
        return MathF.Max(new Vector2(transform.M11, transform.M12).Length(), new Vector2(transform.M21, transform.M22).Length());
    }

    /// <summary>
    /// Releases the visuals; the window takes <see cref="Outer"/> out of its tree first.
    /// </summary>
    public void Dispose()
    {
        ComReference.Release((IUnknown*)Content);
        Content = null;
        foreach (Level level in _levels)
        {
            level.Release();
        }

        _levels.Clear();
    }

    // A part that never set a scale has no clip of its own: its content ends at its box.
    private bool PlaceContent()
    {
        bool changed = false;
        Matrix3x2 transform = _place;
        if (!float.IsNaN(_contentScale))
        {
            transform = Matrix3x2.CreateScale(1 / _contentScale) * transform;
            Vector2 clip = _box * _contentScale;
            if (_clipped != clip)
            {
                changed = true;
                var edges = new D2D_RECT_F
                {
                    left = 0,
                    top = 0,
                    right = clip.X,
                    bottom = clip.Y,
                };
                HResults.ThrowIfFailed(Content->SetClip(&edges), "IDCompositionVisual::SetClip");
                _clipped = clip;
            }
        }

        if (_transform != transform)
        {
            changed = true;
            SetTransform(Content, transform);
            _transform = transform;
        }

        return changed;
    }

    private static IDCompositionVisual* NewVisual(IDCompositionDevice2* device)
    {
        IDCompositionVisual2* visual;
        HResults.ThrowIfFailed(device->CreateVisual(&visual), "IDCompositionDevice2::CreateVisual (native view)");
        return (IDCompositionVisual*)visual;
    }

    private static void SetTransform(IDCompositionVisual* visual, Matrix3x2 transform) =>
        HResults.ThrowIfFailed(visual->SetTransform((D2D_MATRIX_3X2_F*)&transform), "IDCompositionVisual::SetTransform");

    private void SetOpacity(float opacity)
    {
        IDCompositionVisual3* visual;
        HResults.ThrowIfFailed(Outer->QueryInterface(__uuidof<IDCompositionVisual3>(), (void**)&visual), "IDCompositionVisual3");
        HRESULT result = visual->SetOpacity(opacity);
        _ = visual->Release();
        HResults.ThrowIfFailed(result, "IDCompositionVisual3::SetOpacity");
        _opacity = opacity;
    }

    // A level for each clip of a state that keeps its inside. `toLast` takes physical pixels to the coordinates of the last level.
    private bool PlaceClips(DisplayList list, in StateRecord state, ref int used, ref Matrix3x2 toLast)
    {
        bool changed = false;
        foreach (ClipCommand clip in list.Clips.Slice(state.ClipStart, state.ClipCount))
        {
            if (clip.Outside || !Matrix3x2.Invert(clip.Inverse, out Matrix3x2 forward))
            {
                continue;
            }

            if (used == _levels.Count)
            {
                AddLevel();
            }

            Level level = _levels[used++];
            changed |= level.Move(forward * toLast);
            changed |= level.Clip(new Vector4(clip.X, clip.Y, clip.X + clip.Width, clip.Y + clip.Height), clip.Radii);
            toLast = clip.Inverse;
        }

        return changed;
    }

    // Puts the content in the last of the levels in use, and takes the ones past it out of the tree.
    private bool Nest(int used)
    {
        if (used == _used)
        {
            return false;
        }

        HResults.ThrowIfFailed(_levels[_used - 1].Visual->RemoveVisual(Content), "IDCompositionVisual::RemoveVisual");
        for (int i = _used; i < used; i++)
        {
            HResults.ThrowIfFailed(_levels[i - 1].Visual->AddVisual(_levels[i].Visual, BOOL.FALSE, null), "IDCompositionVisual::AddVisual");
        }

        if (used < _used)
        {
            HResults.ThrowIfFailed(_levels[used - 1].Visual->RemoveVisual(_levels[used].Visual), "IDCompositionVisual::RemoveVisual");
            for (int i = used + 1; i < _used; i++)
            {
                HResults.ThrowIfFailed(_levels[i - 1].Visual->RemoveVisual(_levels[i].Visual), "IDCompositionVisual::RemoveVisual");
            }
        }

        HResults.ThrowIfFailed(_levels[used - 1].Visual->AddVisual(Content, BOOL.FALSE, null), "IDCompositionVisual::AddVisual");
        _used = used;
        return true;
    }

    private void AddLevel()
    {
        var level = new Level(NewVisual(_device));
        _levels.Add(level);
        level.MakeClip(_device);
    }

    // A visual with one clip, and what they are set to.
    private sealed class Level(IDCompositionVisual* visual)
    {
        private IDCompositionRectangleClip* _clip;
        private Matrix3x2 _transform = Matrix3x2.Identity;
        private Vector4 _edges = new(float.NaN);
        private CornerRadii _radii;

        public IDCompositionVisual* Visual { get; private set; } = visual;

        public void MakeClip(IDCompositionDevice2* device)
        {
            IDCompositionRectangleClip* clip;
            HResults.ThrowIfFailed(device->CreateRectangleClip(&clip), "IDCompositionDevice2::CreateRectangleClip");
            _clip = clip;
            _ = Clip(new Vector4(-Far, -Far, Far, Far), default);
            HResults.ThrowIfFailed(Visual->SetClip((IDCompositionClip*)clip), "IDCompositionVisual::SetClip");
        }

        public bool Move(Matrix3x2 transform)
        {
            if (_transform == transform)
            {
                return false;
            }

            SetTransform(Visual, transform);
            _transform = transform;
            return true;
        }

        // The clip, in the coordinates of the visual's transform, which moves it (Microsoft Learn, IDCompositionVisual::SetClip,
        // "Remarks"): left, top, right, and bottom. Nothing is seen in one with no area.
        public bool Clip(Vector4 edges, CornerRadii radii)
        {
            edges = Vector4.Clamp(edges, new Vector4(-Far), new Vector4(Far));
            if (edges.Z <= edges.X || edges.W <= edges.Y)
            {
                edges = Vector4.Zero;
            }

            if (_edges == edges && _radii == radii)
            {
                return false;
            }

            HRESULT result = _clip->SetLeft(edges.X);
            result = result < 0 ? result : _clip->SetTop(edges.Y);
            result = result < 0 ? result : _clip->SetRight(edges.Z);
            result = result < 0 ? result : _clip->SetBottom(edges.W);
            if (_radii != radii)
            {
                result = result < 0 ? result : _clip->SetTopLeftRadiusX(radii.TopLeft);
                result = result < 0 ? result : _clip->SetTopLeftRadiusY(radii.TopLeft);
                result = result < 0 ? result : _clip->SetTopRightRadiusX(radii.TopRight);
                result = result < 0 ? result : _clip->SetTopRightRadiusY(radii.TopRight);
                result = result < 0 ? result : _clip->SetBottomRightRadiusX(radii.BottomRight);
                result = result < 0 ? result : _clip->SetBottomRightRadiusY(radii.BottomRight);
                result = result < 0 ? result : _clip->SetBottomLeftRadiusX(radii.BottomLeft);
                result = result < 0 ? result : _clip->SetBottomLeftRadiusY(radii.BottomLeft);
            }

            HResults.ThrowIfFailed(result, "IDCompositionRectangleClip");
            _edges = edges;
            _radii = radii;
            return true;
        }

        public void Release()
        {
            ComReference.Release((IUnknown*)_clip);
            ComReference.Release((IUnknown*)Visual);
            _clip = null;
            Visual = null;
        }
    }
}
