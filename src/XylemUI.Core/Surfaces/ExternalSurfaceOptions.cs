namespace XylemUI;

/// <summary>
/// How an <see cref="Elements.ExternalSurfaceView"/> shows its surface and what a screen reader reads (design §5.0.5).
/// </summary>
public sealed class ExternalSurfaceOptions
{
    /// <summary>
    /// Gets how the picture fills the element's box; <see cref="ImageFit.Fill"/> when not set, which also stretches the last picture
    /// over the new box while a resize waits for the app's next one.
    /// </summary>
    public ImageFit Fit { get; init; } = ImageFit.Fill;

    /// <summary>
    /// Gets the name a screen reader reads, with the role of an image; with none, the element is decoration and is left out of the
    /// accessibility tree, unless it is <see cref="Interactive"/>.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user operates the picture, a map or a 3D view: the element then takes the focus, and a
    /// screen reader reads it as a pane.
    /// </summary>
    public bool Interactive { get; init; }
}
