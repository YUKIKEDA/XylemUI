using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The title bar and its buttons (design §13.1, "タイトルバー"; the window's side in design §6.0.2).
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes the title bar of a window whose tree draws its own (<see cref="TitleBarKind.Custom"/>): a box that holds the content and
    /// moves the window where nothing in it is operated (<see cref="WindowControlArea.Drag"/>). Assistive technology sees it as a
    /// title bar named with the window's title (<see cref="WindowControls.Title"/>). Its height is the layout's: the part sets none,
    /// and no background or color either. A part in the content that takes presses or the focus (a search field, a menu bar) stays
    /// part of the window's client area. In a window with the OS's title bar the host reads no mark, and the bar is a plain box.
    /// </summary>
    /// <param name="content">The content: the title, an icon, the app's parts, and the <see cref="TitleBarButton"/>s, laid out as the
    /// app or the theme lays them out; a node of the current tree with no parent.</param>
    /// <returns>The title bar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the window
    /// provides no <see cref="WindowControls"/> here.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    [UiThreadOnly]
    public static Element TitleBar(Element content)
    {
        WindowControls controls = WindowControls.Current.Use();
        Element bar = Box(content).WindowControlArea(WindowControlArea.Drag);
        bar.Tree!.SetPartAccessibility(bar.Node, new AccessibilityInfo { Role = SemanticsRole.TitleBar, Name = controls.Title });
        return bar;
    }

    /// <summary>
    /// Makes a minimize, maximize, or close button of a title bar (<see cref="TitleBar"/>): a box that holds the content, marked with
    /// <paramref name="area"/> so that the OS takes it for the button (Windows 11's snap layouts open on the maximize button), and
    /// whose left click asks the window to <see cref="WindowControls.Minimize"/>, <see cref="WindowControls.ToggleMaximize"/>, or
    /// <see cref="WindowControls.Close"/>, as assistive technology's invoke does. It has the hovered and pressed pseudo-states of a
    /// box that takes clicks, takes no focus from Tab or from a press, and leaves the focus where it is (design §6.0.2, "a11y").
    /// Assistive technology sees a button named from <see cref="PrimitiveStrings"/> in the window's locale; the maximize button is
    /// named restore while the window is maximized, and is disabled when the user may neither maximize
    /// (<see cref="WindowControls.CanMaximize"/>) nor restore it. In a window with the OS's title bar, whose buttons the OS draws, it is a box of
    /// size 0 that is not shown, takes no input, and is left out of the accessibility tree.
    /// </summary>
    /// <param name="area">Which button: <see cref="WindowControlArea.Minimize"/>, <see cref="WindowControlArea.Maximize"/>, or
    /// <see cref="WindowControlArea.Close"/>.</param>
    /// <param name="content">The content, the button's glyph: a node of the current tree with no parent.</param>
    /// <returns>The button.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="area"/> is <see cref="WindowControlArea.Drag"/> or not a value
    /// of its enum.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the window
    /// provides no <see cref="WindowControls"/> here.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    [UiThreadOnly]
    public static Element TitleBarButton(WindowControlArea area, Element content)
    {
        if (area is not (WindowControlArea.Minimize or WindowControlArea.Maximize or WindowControlArea.Close))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, "A title bar's button is Minimize, Maximize, or Close.");
        }

        WindowControls controls = WindowControls.Current.Use();
        if (controls.TitleBar == TitleBarKind.System)
        {
            // The OS's buttons stay the window's only ones (PR #1012's question 18): the content is kept in a box that takes no part
            // in the layout (an empty rectangle, no room, no flex parent's gap), which also hides its subtree, so that nothing draws
            // it, hits it, focuses it, or reads it (UiNode.HidesSubtree).
            Element none = Box(content);
            none.Tree!.SetStyle(none.Node, new LayoutStyle { Hidden = true });
            return none;
        }

        Action click = area switch
        {
            WindowControlArea.Minimize => controls.Minimize,
            WindowControlArea.Maximize => controls.ToggleMaximize,
            _ => controls.Close,
        };
        Element button = Box(content).OnClick(click).KeepsFocusOnPress().WindowControlArea(area);
        var names = new ButtonNames(button.Tree!, button.Node, area);
        if (area == WindowControlArea.Maximize)
        {
            _ = button.Disabled(Computed.Create(() => !controls.CanMaximize.Get() && !controls.IsMaximized.Get()));
        }

        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        _ =
            area == WindowControlArea.Maximize
                ? Effect.Create(() => names.Show(strings.Get(), controls.IsMaximized.Get()))
                : Effect.Create(() => names.Show(strings.Get(), maximized: false));
        return button;
    }

    // The accessibility information of one title bar button: role Button, named from the dictionary. The information is made when
    // the dictionary's object changes (a change of the window's locale), not at each toggle of the maximized state, which switches
    // between the two made.
    private sealed class ButtonNames(UiTree tree, NodeHandle node, WindowControlArea area)
    {
        private PrimitiveStrings? _strings;
        private AccessibilityInfo? _name;
        private AccessibilityInfo? _restore;

        public void Show(PrimitiveStrings strings, bool maximized)
        {
            if (!ReferenceEquals(strings, _strings))
            {
                _strings = strings;
                string name = area switch
                {
                    WindowControlArea.Minimize => strings.MinimizeButtonLabel,
                    WindowControlArea.Maximize => strings.MaximizeButtonLabel,
                    _ => strings.CloseButtonLabel,
                };
                _name = new AccessibilityInfo { Role = SemanticsRole.Button, Name = name };
                _restore =
                    area == WindowControlArea.Maximize
                        ? new AccessibilityInfo { Role = SemanticsRole.Button, Name = strings.RestoreButtonLabel }
                        : null;
            }

            if (tree.Nodes.IsAlive(node))
            {
                tree.SetPartAccessibility(node, maximized ? _restore! : _name!);
            }
        }
    }
}
