namespace XylemUI.Platform.Windows;

/// <summary>
/// A probe (row T20 follow-up): how many DirectWrite font faces the process made.
/// </summary>
public static class FaceProbe
{
    /// <summary>
    /// The count of the faces made.
    /// </summary>
#pragma warning disable SA1401, CA2211
    public static int Made;
#pragma warning restore SA1401, CA2211
}
