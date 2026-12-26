using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace XylemUI;

/// <summary>
/// What the code that XylemUI's generator writes in a development build calls around a call that makes a part, so that the developer
/// tools know the line of the app that made it (design §12.6). Not for apps to call.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class CreationPlaces
{
    // Read around every part, so a field and not the switch: the switch is a lookup in a table.
    private static bool _active;

    [ThreadStatic]
    private static ChangePlace? _now;

    /// <summary>
    /// Gets a value indicating whether the lines are kept: while the developer tools run.
    /// </summary>
    [FeatureSwitchDefinition(DevToolsSupport.SwitchName)]
    public static bool IsActive => _active;

    /// <summary>
    /// Gets the line of the app that makes a part now, the innermost one, or <see langword="null"/> while XylemUI runs by itself.
    /// </summary>
    internal static ChangePlace? Now => _now;

    /// <summary>
    /// Tells that a line of the app calls what makes a part.
    /// </summary>
    /// <param name="method">The type and the method that has the line.</param>
    /// <param name="file">The full path of the file.</param>
    /// <param name="line">The line, from 1.</param>
    /// <param name="id">What names the call, whatever its line: the method called and its order in the member that has the line.</param>
    /// <returns>What <see cref="Leave"/> takes.</returns>
    public static object? Enter(string method, string file, int line, string id)
    {
        ChangePlace? before = _now;
        _now = new ChangePlace(method, file, line, id);
        return before;
    }

    /// <summary>
    /// Tells that the call has returned or failed.
    /// </summary>
    /// <param name="before">What <see cref="Enter"/> returned.</param>
    public static void Leave(object? before) => _now = (ChangePlace?)before;

    /// <summary>
    /// Marks a part that a line of the app got from the call, which tells it from the nodes inside it that XylemUI made.
    /// </summary>
    /// <param name="part">What the call returned.</param>
    /// <returns><paramref name="part"/>.</returns>
    public static Element Made(Element part)
    {
        if (part.Tree is { } tree && tree.Nodes.IsAlive(part.Node))
        {
            tree.MarkMadeByApp(part.Node);
        }

        return part;
    }

    /// <summary>
    /// Sets whether the lines are kept. The tools set it before the app makes its first node: a tree made while it was off keeps none.
    /// </summary>
    /// <param name="on">Whether they are kept.</param>
    internal static void SetActive(bool on) => _active = on;
}
