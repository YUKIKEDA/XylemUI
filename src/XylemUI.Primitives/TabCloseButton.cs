using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The close button of a tab, in a tab strip and in a tab overview's card (design §13.1, "The container group", "タブの一覧").
/// </content>
public static partial class Primitive
{
    // The action whose keys the tooltip of the selected tab's close button shows.
    private static readonly TabsActions.Close CloseTabAction = new();

    // A tab's close button: it asks for the tab's close, is no Tab stop and keeps the focus where it is on a press (WinUI's
    // TabView.xaml line 576), keeps its press from the tab, is hidden while the tab cannot be closed (WinUI's TabViewItem.cpp
    // lines 251 to 258), and is named Close. While `showsKeys` is true, a strip's selected tab, its tooltip adds the keys of
    // tabs::Close (zed's Tooltip::for_action_in, pane.rs lines 3037 to 3048), and its node holds those keys as its shortcut (design
    // §4.4.1, "Shortcuts and access keys"; Avalonia's ButtonAutomationPeer.cs lines 22 to 32); an overview's card, which takes no
    // Control+F4, passes null.
    private static Element TabCloseButton(Element icon, Action close, IReadOnlySignal<bool> closable, IReadOnlySignal<bool>? showsKeys)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        Element button = Button(icon, close)
            .On(PointerEventKind.Click, EventPhase.Bubble, static (in PointerEvent e) => e.StopPropagation())
            .On(PointerEventKind.Down, EventPhase.Bubble, static (in PointerEvent e) =>
            {
                if (e.Button == PointerButton.Left)
                {
                    e.StopPropagation();
                }
            })
            .TabStop(false)
            .KeepsFocusOnPress();
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;
        string? Keys() =>
            showsKeys?.Get() == true && button.KeyBindingFor(CloseTabAction, button) is { } keys ? keys.ToDisplayString(strings.Get()) : null;
        _ = button.Tooltip(() => Row(Elements.Text(() => strings.Get().CloseButtonLabel), Elements.Text(() => Keys() ?? string.Empty)));
        _ = Effect.Create(() =>
            tree.SetPartAccessibility(
                node,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.Button,
                    Name = strings.Get().CloseButtonLabel,
                    KeyboardShortcut = Keys(),
                }
            )
        );
        _ = Effect.Create(() => SetHidden(tree, node, !closable.Get()));
        return button;
    }
}
