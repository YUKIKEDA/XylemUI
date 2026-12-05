namespace XylemUI;

/// <summary>
/// What a window shows behind its tree (design §6.0.2, "Mica の描き方"): chosen for each window when it opens, and kept while it is
/// open.
/// </summary>
public enum WindowBackdrop : byte
{
    /// <summary>
    /// The theme's single color: the default.
    /// </summary>
    Solid,

    /// <summary>
    /// The OS's Mica material, from Windows 11 build 22621. Older Windows and the other OSes draw it as <see cref="Solid"/>; the
    /// window tells which in <see cref="WindowSurface.UsesMica"/>.
    /// </summary>
    Mica,
}
