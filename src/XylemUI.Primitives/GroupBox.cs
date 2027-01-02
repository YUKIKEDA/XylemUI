using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The group box (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a group box (design §13.1, "GroupBox"): a column of a header and the content below it, which assistive technology reads
    /// as a group named by the header. The access key of an <see cref="AccessText"/> in the header (Alt and its letter) gives the
    /// focus to the first node of the content in the order of Tab, while the header shows and such a node is there. The group box
    /// takes no focus itself and has no look.
    /// </summary>
    /// <param name="header">The header: a node of the current tree with no parent, usually an <see cref="AccessText"/>.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <returns>The group box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The header or the content is no node, is of another window, or has a parent.</exception>
    public static Element GroupBox(Element header, Element content) => GroupBox(header, content, out _);

    /// <summary>
    /// Makes a group box as <see cref="GroupBox(Element, Element)"/> does, and gives the box that holds its header, which a theme
    /// dresses (design §13.1, "実装の 7b の作り").
    /// </summary>
    /// <param name="header">The header: a node of the current tree with no parent.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="title">The box that holds the header.</param>
    /// <returns>The group box.</returns>
    internal static Element GroupBox(Element header, Element content, out Element title)
    {
        RequireScope(nameof(GroupBox));
        title = Box(header);
        Element body = Box(content);
        Element group = Column(title, body).LabelledBy(header);
        UiTree tree = group.Tree!;
        tree.SetPartAccessibility(group.Node, Roles.Group);
        RegisterHost(tree, title.Node, new GroupHost(body.Node));
        return group;
    }

    // A group box's header focuses the first node of its content that takes the focus, while the header shows (design §13.1, "Keys").
    private sealed class GroupHost(NodeHandle content) : AccessKeyHost
    {
        public override AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node)
        {
            if (!Shows(tree, node))
            {
                return null;
            }

            NodeHandle first = tree.WindowOfPart(node).Focus.FirstIn(content);
            return first.IsNone ? null : new AccessKeyTarget(node, first, null);
        }
    }
}
