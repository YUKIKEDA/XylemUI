using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The button inside a field: the open button of an auto-complete field and of a date picker, the clear button of a search field,
/// and the reveal button of a password field (design §13.1).
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a button inside a field: no tab stop, the focus kept where it is on a press, and its accessibility kept up to date.
    /// </summary>
    /// <param name="content">What the button shows.</param>
    /// <param name="onClick">What a press does.</param>
    /// <param name="accessibility">The button's role, name, and states, read again whenever a signal it reads changes.</param>
    /// <param name="look">The app's look around the button; the button alone when <see langword="null"/>.</param>
    /// <param name="shows">Whether the button shows, read again whenever a signal it reads changes; the button always shows when
    /// <see langword="null"/>. The look is what hides.</param>
    /// <returns>The look, or the button when there is none.</returns>
    private static Element FieldButton(
        Element content,
        Action onClick,
        Func<AccessibilityInfo> accessibility,
        Func<Element, Element>? look = null,
        Func<bool>? shows = null
    )
    {
        Element button = Box(content).KeepsFocusOnPress().OnClick(onClick);
        NodeHandle node = button.Node;
        UiTree tree = button.Tree!;
        _ = Effect.Create(() => tree.SetPartAccessibility(node, accessibility()));
        Element shown = look?.Invoke(button) ?? button;
        if (shows is not null)
        {
            NodeHandle hidden = shown.Node;
            _ = Effect.Create(() =>
            {
                bool now = shows();
                LayoutStyle style = tree.Nodes.GetRef(hidden).Layout.Style;
                if (style.Hidden == now)
                {
                    tree.SetStyle(hidden, style with { Hidden = !now });
                }
            });
        }

        return shown;
    }
}
