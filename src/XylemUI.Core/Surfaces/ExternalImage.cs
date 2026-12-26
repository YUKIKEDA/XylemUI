namespace XylemUI;

/// <summary>
/// An app's texture that an <see cref="ExternalSurface"/> can show (<see cref="ExternalSurface.Import"/>). Its members can be used on
/// any thread.
/// </summary>
public sealed class ExternalImage : IDisposable
{
    // The app's use of it, and one for each update not copied yet. Under the gate, as every field.
    private int _uses = 1;
    private SurfaceTexture? _texture;
    private bool _isLost;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalImage"/> class.
    /// </summary>
    /// <param name="owner">The surface it was imported into.</param>
    /// <param name="texture">The texture; <see langword="null"/> for one that cannot be shown.</param>
    internal ExternalImage(ExternalSurface owner, SurfaceTexture? texture)
    {
        Owner = owner;
        _texture = texture;
        _isLost = texture is null;
    }

    /// <summary>
    /// Gets a value indicating whether it can no longer be shown because the GPU device was lost, or because its surface was closed
    /// or had lost its device when it was imported. Updates with it are dropped; import the texture again when
    /// <see cref="ExternalSurface.Lost"/> comes.
    /// </summary>
    public bool IsLost => Volatile.Read(ref _isLost);

    /// <summary>
    /// Gets the surface it was imported into.
    /// </summary>
    internal ExternalSurface Owner { get; }

    /// <summary>
    /// Gets the texture; <see langword="null"/> once it was let go.
    /// </summary>
    internal SurfaceTexture? Texture => _texture;

    /// <summary>
    /// Gets a value indicating whether the app, or the end of its surface, let it go.
    /// </summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the app's device ended while it held the texture's key (design §5.0.5): the
    /// updates with it are dropped.
    /// </summary>
    internal bool IsAbandoned { get; set; }

    /// <summary>
    /// Lets the texture go. An update already given is still shown, and the texture is let go after it, so the app does not wait.
    /// </summary>
    public void Dispose()
    {
        lock (ExternalSurface.Gate)
        {
            DisposeHeld();
        }
    }

    /// <summary>
    /// As <see cref="Dispose"/>, with the gate held.
    /// </summary>
    internal void DisposeHeld()
    {
        if (!IsDisposed)
        {
            IsDisposed = true;
            Owner.Remove(this);
            EndUse();
        }
    }

    /// <summary>
    /// Counts an update with it.
    /// </summary>
    internal void BeginUse() => _uses++;

    /// <summary>
    /// Ends a use, with the gate held; the last one lets the texture go.
    /// </summary>
    internal void EndUse()
    {
        if (--_uses == 0)
        {
            _texture?.Release();
            _texture = null;
        }
    }

    /// <summary>
    /// Marks it lost, with the gate held. The uses go on until their updates are dropped.
    /// </summary>
    internal void Lose() => Volatile.Write(ref _isLost, true);
}
