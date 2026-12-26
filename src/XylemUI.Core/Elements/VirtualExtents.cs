namespace XylemUI;

/// <summary>
/// The lengths an app gives a virtualized list's rows (<see cref="VirtualOptions.ExtentOf"/>), without the list's item types: the
/// checks and their errors.
/// </summary>
internal static class VirtualExtents
{
    /// <summary>
    /// Reads the length of a row and checks it.
    /// </summary>
    /// <param name="extentOf">The app's function.</param>
    /// <param name="index">The row's index.</param>
    /// <returns>The length.</returns>
    /// <exception cref="InvalidOperationException">The length is not a finite number above 0.</exception>
    internal static float Read(Func<int, float> extentOf, int index)
    {
        float length = extentOf(index);
        return float.IsFinite(length) && length > 0
            ? length
            : throw new InvalidOperationException(
                $"VirtualOptions.ExtentOf gives each row a finite length above 0; it gave {length} for the index {index}."
            );
    }

    /// <summary>
    /// Makes the error of a list that is told its rows' lengths changed and has no function that gives them.
    /// </summary>
    /// <returns>The error.</returns>
    internal static InvalidOperationException NoneGiven() =>
        new("The list has no VirtualOptions.ExtentOf, so its rows' lengths are not the app's to change.");
}
