namespace XylemUI;

/// <summary>
/// The values of a <see cref="Stroke"/> that can be wrong together, checked where a stroke is taken (design §5.0, "The API of paths").
/// </summary>
internal static class StrokeValues
{
    /// <summary>
    /// Throws when a stroke cannot be drawn.
    /// </summary>
    /// <param name="stroke">The stroke.</param>
    /// <param name="parameterName">The name of the caller's parameter.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width is negative or not a finite number, or the miter limit is less than 1 or not a finite number.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    internal static void Check(in Stroke stroke, string parameterName)
    {
        if (!(stroke.Width >= 0) || !float.IsFinite(stroke.Width))
        {
            throw new ArgumentOutOfRangeException(parameterName, stroke.Width, "The stroke's width is not a number at or above 0.");
        }

        if (!(stroke.MiterLimit >= 1) || !float.IsFinite(stroke.MiterLimit))
        {
            throw new ArgumentOutOfRangeException(parameterName, stroke.MiterLimit, "The stroke's miter limit is not a number at or above 1.");
        }

        if (stroke.Dash is not { } dash)
        {
            return;
        }

        bool isPattern =
            dash.Pattern is not null
            || (float.IsFinite(dash.On) && float.IsFinite(dash.Off) && dash.On >= 0 && dash.Off >= 0 && dash.On + dash.Off > 0);
        if (!isPattern || !float.IsFinite(dash.Offset))
        {
            throw new ArgumentException(
                "A dash pattern's lengths are numbers at or above 0 and not both 0, and its offset is a number.",
                parameterName
            );
        }
    }

    /// <summary>
    /// Returns how far from the line a stroke can reach: half its width, and more for a square end and a pointed corner.
    /// </summary>
    /// <param name="stroke">The stroke.</param>
    /// <returns>The distance.</returns>
    internal static float Reach(in Stroke stroke)
    {
        float corner = stroke.Join == LineJoin.Miter ? stroke.MiterLimit : 1;
        float end = stroke.Cap == LineCap.Square ? 1.4143f : 1;
        return stroke.Width / 2 * MathF.Max(corner, end);
    }
}
