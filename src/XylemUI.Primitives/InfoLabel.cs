using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The label with an info button (design §13.1, "文字の入力の組", "情報ボタン付きのラベル").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a label with an info button after it (design §13.1, "文字の入力の組", "情報ボタン付きのラベル"; Fluent v9's InfoLabel): a
    /// press on the button, Enter, and Space open a standard <see cref="Flyout"/> against the button that holds the information, and
    /// close it when it is open. The button is a tab stop, also where the label is a <see cref="Field"/>'s label. Assistive
    /// technology reads it as a button named by the label's text and the primitives' "Information" in the window's language; the
    /// flyout is named by the button. A field labelled by the whole label reads the label's text alone, as the button is a node of
    /// its own. It has no look.
    /// </summary>
    /// <param name="label">The label: a node of the current tree with no parent, usually a text.</param>
    /// <param name="info">What the flyout shows: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">The button's look and the flyout's place; the defaults when <see langword="null"/>.</param>
    /// <returns>The row that holds the label and the button.</returns>
    /// <exception cref="ArgumentException">The options' flyout is not <see cref="FlyoutShowMode.Standard"/>; or the label is no node,
    /// is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element InfoLabel(Element label, Func<Element> info, InfoLabelOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        RequireScope(nameof(InfoLabel));
        options ??= new InfoLabelOptions();
        if (options.Flyout is { ShowMode: not FlyoutShowMode.Standard })
        {
            throw new ArgumentException("The info button's flyout takes the focus: its ShowMode is Standard.", nameof(options));
        }

        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        Signal<bool> isOpen = Signal.Create(false);
        Element content = options.ButtonContent?.Invoke(isOpen) ?? Elements.Text("ⓘ");
        Element button = Box(content).Focusable().OnClick(() => isOpen.Set(!isOpen.Peek()));
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;
        RegisterHost(tree, node, ButtonHost.Instance);
        button = WithButtonKeys(button, acceptsEnter: true);

        _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().InfoButtonLabel }));
        _ = button.Flyout(isOpen, info, options.Flyout);
        Element shown = options.Button?.Invoke(button) ?? button;
        Element row = Row(label, shown);

        // Named by the label, then by its own "Information" (Fluent v9's aria-labelledby of the label and the button,
        // useInfoLabel.ts line 81; the owner's decision, https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7909185994).
        tree.AddAccessibilityRelation(node, AccessibilityRelation.LabelledBy, label.Node);
        tree.AddAccessibilityRelation(node, AccessibilityRelation.LabelledBy, node);
        return row;
    }
}
