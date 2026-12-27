namespace XylemUI.Primitives;

/// <summary>
/// The JSON of a <see cref="DockHidden"/>.
/// </summary>
internal sealed class DockPlaceData
{
    /// <summary>Gets or sets the panel.</summary>
    public string? Id { get; set; }

    /// <summary>Gets or sets the kind of place.</summary>
    public DockTargetKind Kind { get; set; }

    /// <summary>Gets or sets the panel whose group is meant.</summary>
    public string? Panel { get; set; }

    /// <summary>Gets or sets the side.</summary>
    public DockSide Side { get; set; }

    /// <summary>
    /// Makes the JSON of a place.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <returns>The JSON.</returns>
    public static DockPlaceData Of(DockHidden place) =>
        new()
        {
            Id = place.Id,
            Kind = place.Place.Kind,
            Panel = place.Place.Panel,
            Side = place.Place.Side,
        };
}
