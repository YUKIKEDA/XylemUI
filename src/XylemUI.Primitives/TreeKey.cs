namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Returns the tree a node lives in, as a key a theme can hold its table of the tree's nodes under, weakly, so that the table
    /// goes with the window (row B1's fifth PR's review, O2). The tree's type is Core's own, so the key is an object.
    /// </summary>
    /// <param name="element">A node.</param>
    /// <returns>The node's tree.</returns>
    /// <exception cref="InvalidOperationException">The element is no node.</exception>
    internal static object TreeKey(Element element) => element.TreeOrThrow();
}
