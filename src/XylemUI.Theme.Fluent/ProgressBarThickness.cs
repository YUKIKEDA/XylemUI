namespace XylemUI.Theme.Fluent;

/// <summary>
/// How thick a Fluent progress bar or meter is (design §13.1, "The status and notification group", "Theme"): Fluent v9's
/// <c>thickness</c> (react-progress's useProgressBarStyles.styles.ts lines 17 to 20 at 1f59fc2).
/// </summary>
public enum ProgressBarThickness : byte
{
    /// <summary>2 high, Fluent v9's default.</summary>
    Medium,

    /// <summary>4 high.</summary>
    Large,
}
