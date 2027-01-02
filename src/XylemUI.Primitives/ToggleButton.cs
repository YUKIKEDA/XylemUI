using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The toggle button, the switch, and the hyperlink button (design §13.1, "The button group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a toggle button (design §13.1, "The button group"): a button whose click turns its value and then runs
    /// <paramref name="onClick"/>, from a press, Enter, Space, its access text's key, and assistive technology. While the value is
    /// <see langword="true"/>, the button has the checked pseudo-state (<see cref="ElementExtensions.Checked"/>), and assistive
    /// technology reads it as a button that can be checked, checked or not. A value the app writes runs no click. It has no look.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <param name="onClick">What a click runs after the value turned, in the scope current now; none when <see langword="null"/>.</param>
    /// <returns>The toggle button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element ToggleButton(Element content, Signal<bool> isChecked, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        RequireScope(nameof(ToggleButton));
        return MakeToggle(content, isChecked, onClick, Roles.ToggleButton, Roles.CheckedToggleButton);
    }

    /// <summary>
    /// Makes a toggle button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <param name="onClick">What a click runs after the value turned; none when <see langword="null"/>.</param>
    /// <returns>The toggle button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ToggleButton(string label, Signal<bool> isChecked, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(isChecked);
        return ToggleButton(Elements.Text(label), isChecked, onClick);
    }

    /// <summary>
    /// Makes a switch (design §13.1, "Switch"): a <see cref="ToggleButton(Element, Signal{bool}, Action?)"/> whose role to
    /// assistive technology is a switch, on or off.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isOn">Whether it is on, written both ways.</param>
    /// <param name="onClick">What a click runs after the value turned, in the scope current now; none when <see langword="null"/>.</param>
    /// <returns>The switch.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element Switch(Element content, Signal<bool> isOn, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(isOn);
        RequireScope(nameof(Switch));
        Element toggle = MakeToggle(content, isOn, onClick, Roles.Switch, Roles.CheckedSwitch);
        DescribeRole(toggle, static strings => strings.SwitchRoleDescription);
        return toggle;
    }

    /// <summary>
    /// Makes a switch whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="isOn">Whether it is on, written both ways.</param>
    /// <param name="onClick">What a click runs after the value turned; none when <see langword="null"/>.</param>
    /// <returns>The switch.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Switch(string label, Signal<bool> isOn, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(isOn);
        return Switch(Elements.Text(label), isOn, onClick);
    }

    /// <summary>
    /// Makes a hyperlink button (design §13.1, "The button group"): a <see cref="Button(Element, Action)"/> whose role to assistive
    /// technology is a hyperlink. Enter and Space click it as they click a button.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <returns>The hyperlink button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element HyperlinkButton(Element content, Action onClick) => MakeHyperlink(content, onClick, Roles.Hyperlink);

    /// <summary>
    /// Makes a hyperlink button that opens a URI (design §13.1, "HyperlinkButton の URI"): a click runs <paramref name="onClick"/>,
    /// then gives <paramref name="navigateUri"/> to the window's launcher (<see cref="Launcher.Current"/>), read now, and does
    /// not wait for the result, which it ignores: an app that needs it calls the launcher itself. An <paramref name="onClick"/> that
    /// throws opens nothing. Assistive technology reads the URI as the link's value.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="navigateUri">The URI.</param>
    /// <param name="onClick">What a click runs before the URI is opened, in the scope current now; none when
    /// <see langword="null"/>.</param>
    /// <returns>The hyperlink button.</returns>
    /// <remarks>
    /// An app that makes the URI from data it does not trust checks its scheme first (<see cref="ILauncher.LaunchUriAsync"/>).
    /// </remarks>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no window
    /// provides a launcher to it.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element HyperlinkButton(Element content, Uri navigateUri, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(navigateUri);
        ILauncher launcher = Launcher.Current.Use();
        return MakeHyperlink(
            content,
            () =>
            {
                onClick?.Invoke();
                _ = launcher.LaunchUriAsync(navigateUri);
            },
            new AccessibilityInfo { Role = SemanticsRole.Hyperlink, Url = Launcher.TextOf(navigateUri) }
        );
    }

    /// <summary>
    /// Makes a hyperlink button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <returns>The hyperlink button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element HyperlinkButton(string label, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        return HyperlinkButton(Elements.Text(label), onClick);
    }

    /// <summary>
    /// Makes a hyperlink button that opens a URI, whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="navigateUri">The URI.</param>
    /// <param name="onClick">What a click runs before the URI is opened, in the scope current now; none when
    /// <see langword="null"/>.</param>
    /// <returns>The hyperlink button.</returns>
    /// <remarks>
    /// An app that makes the URI from data it does not trust checks its scheme first (<see cref="ILauncher.LaunchUriAsync"/>).
    /// </remarks>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no window
    /// provides a launcher to it.</exception>
    public static Element HyperlinkButton(string label, Uri navigateUri, Action? onClick = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(navigateUri);
        return HyperlinkButton(Elements.Text(label), navigateUri, onClick);
    }

    // A button whose role to assistive technology is a hyperlink, with the information given.
    private static Element MakeHyperlink(Element content, Action onClick, AccessibilityInfo info)
    {
        Element button = Button(content, onClick);
        button.Tree!.SetPartAccessibility(button.Node, info);
        return button;
    }

    // Writes the kind of part assistive technology reads for a node, in the window's language (design §13.1, "種類の名前"): a
    // switch's "Toggle Switch", as WinUI's ToggleSwitchAutomationPeer names it, and a split button's "Split Button", UIA's control
    // type of WinUI's split buttons.
    private static void DescribeRole(Element part, Func<PrimitiveStrings, string> text)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        UiTree tree = part.Tree!;
        NodeHandle node = part.Node;

        // The effect goes with the scope that made the node, which frees it: it never runs for a freed node.
        _ = Effect.Create(() =>
        {
            tree.SetAccessibilityRoleDescription(node, text(strings.Get()));
        });
    }

    // A button whose click turns a value and then runs the app's click (Avalonia's order), with the checked pseudo-state and the
    // accessibility of the value.
    private static Element MakeToggle(Element content, Signal<bool> value, Action? onClick, AccessibilityInfo off, AccessibilityInfo on)
    {
        Element button = Box(content)
            .Focusable()
            .OnClick(() =>
            {
                value.Set(!value.Peek());
                onClick?.Invoke();
            });
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;

        // An access text in the content clicks the button, which turns the value (design §13.1, "Access keys").
        RegisterHost(tree, node, ButtonHost.Instance);
        FieldContext.AttachPart(button);
        _ = Effect.Create(() =>
        {
            bool isOn = value.Get();
            tree.SetPseudoState(node, PseudoState.Checked, on: isOn);
            tree.SetPartAccessibility(node, isOn ? on : off);
        });
        return WithButtonKeys(button, acceptsEnter: true);
    }
}
