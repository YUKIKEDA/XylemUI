using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The Fluent parts that a settings row gives its least content width (design §13.1, "設定の行"; the owner's decision on PR #2377,
/// issuecomment-8298245856): the fields of a text (the text field, the password field, the masked text box, and the search field),
/// the number box, and the slider, as SettingsCard gives its TextBox, ComboBox, and Slider a MinWidth of SettingsCardContentMinWidth
/// (SC lines 105 and 146 to 163 at CommunityToolkit/Windows 73f08346). The select is not marked: its own least width, 250, is over
/// the row's. A least width the app gave that is larger stays (ThemeLayout.AtLeastWide). WinUI picks the parts by their type in the card's implicit styles; a
/// row here is handed an element and cannot see which part made it, so each part marks the element it returns, and the row reads
/// the mark of the element it places (Issue #2414). The marks of a tree are the elements alive: a part's scope takes its element's
/// mark away when it ends.
/// </summary>
internal static class SettingsField
{
    private static readonly ConditionalWeakTable<object, Marks> _marks = [];

    /// <summary>
    /// Marks the element a part returns as one that a settings row gives its least content width.
    /// </summary>
    /// <param name="element">The element the part returns.</param>
    /// <returns>The same element.</returns>
    public static Element Mark(Element element)
    {
        HashSet<Element> marks = _marks.GetValue(Primitive.TreeKey(element), static _ => new Marks()).Elements;
        _ = marks.Add(element);
        Scope.OnCleanup(() => marks.Remove(element));
        return element;
    }

    /// <summary>
    /// Gets whether a part marked the element.
    /// </summary>
    /// <param name="element">The element a row places.</param>
    /// <returns>Whether the element is marked.</returns>
    public static bool IsMarked(Element element) =>
        !element.IsNone && _marks.TryGetValue(Primitive.TreeKey(element), out Marks? marks) && marks.Elements.Contains(element);

    // The marked elements of one tree. A value of a ConditionalWeakTable is a class of our own whose constructor is not public: the
    // table keeps the public parameterless constructor of its value's type for reflection, and a HashSet's would keep what it drags
    // in (.cursor/rules/aot.mdc).
    private sealed class Marks
    {
        internal Marks() { }

        internal HashSet<Element> Elements { get; } = [];
    }
}
