using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The info bar (design §13.1, "The status and notification group", "InfoBar").
/// </content>
public static partial class Primitive
{
    private static readonly InfoBarOptions DefaultInfoBarOptions = new();

    /// <summary>
    /// Makes an info bar (design §13.1, "InfoBar"): a message placed in the tree, with a title, a message, an action, and a close
    /// button, laid out and painted by <see cref="InfoBarOptions.Panel"/>. It shows while <paramref name="isOpen"/> is
    /// <see langword="true"/>; closed, it takes no room. The close button writes <see langword="false"/> to it. To assistive
    /// technology an informational or successful info bar is a status, read when the person is idle, and one with a warning or an
    /// error an alert, read at once; its name is the text of its title and its message, which is read when it opens. That it closed is
    /// announced (<see cref="IAnnouncer"/>). The close button is named Close in the window's language.
    /// </summary>
    /// <param name="isOpen">Whether the info bar shows.</param>
    /// <param name="content">What it says and offers.</param>
    /// <param name="options">The look; the defaults when <see langword="null"/>.</param>
    /// <returns>The info bar.</returns>
    /// <exception cref="ArgumentException">The content has no title, or an element of the action or of the panel is no node, is of
    /// another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    public static Element InfoBar(Signal<bool> isOpen, InfoBarContent content, InfoBarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        if (content.Title is null)
        {
            throw new ArgumentException("The content of an info bar has a title.", nameof(content));
        }

        RequireScope(nameof(InfoBar));
        InfoBarOptions given = options ?? DefaultInfoBarOptions;
        Element title = Elements.Text(content.Title);
        Element? message = content.Message is { } text ? Elements.Text(text) : null;
        Element? action = content.Action?.Invoke();
        Element? close = content.IsClosable ? CloseButton(() => isOpen.Set(false), PrimitiveStrings.Use()) : null;
        var parts = new InfoBarParts(title, message, action, close, content.Severity);
        Element bar = Box(given.Panel is { } panel ? panel(parts) : InfoBarRow(parts));
        UiTree tree = bar.Tree!;
        NodeHandle node = bar.Node;

        // A warning and an error are alerts, as WinUI raises their notices as ImportantAll (InfoBarAutomationPeer.cpp lines 45 to
        // 56); the role folds the text of the title and the message into the name, and the node added when the bar opens is read.
        tree.SetPartAccessibility(node, content.Severity is InfoSeverity.Warning or InfoSeverity.Error ? Roles.Alert : Roles.Status);

        // Closed, the bar is out of the layout and of the accessibility tree; its parts stay, as WinUI's InfoBar keeps its template.
        // No node is left to read that it closed, so it is announced (row AX5), with the priority the bar was read with.
        var closed = BurstAnnouncer.Use(
            tree,
            content.Severity is InfoSeverity.Warning or InfoSeverity.Error ? AnnouncePriority.Important : AnnouncePriority.Normal,
            static strings => strings.InfoBarClosedMessage
        );
        bool shown = false;
        _ = Effect.Create(() =>
        {
            bool hidden = !isOpen.Get();
            if (hidden && shown)
            {
                closed?.Changed();
            }

            shown = !hidden;
            LayoutStyle style = tree.Nodes.GetRef(node).Layout.Style;
            if (style.Hidden != hidden)
            {
                tree.SetStyle(node, style with { Hidden = hidden });
            }
        });
        return bar;
    }

    /// <summary>
    /// Makes the close button of an info bar and of a toast (design §13.1, "InfoBar" and "Toast"): empty, for the panel to give its
    /// glyph, and named Close in the window's language (WinUI's <c>InfoBarCloseButtonName</c>). Its live setting is Off: under the
    /// live region its name would be read alone when the bar or the toast appears (Issue #1935). The action's button keeps the
    /// region's setting, for the person to hear that there is one.
    /// </summary>
    /// <param name="close">What a press runs.</param>
    /// <param name="strings">The primitives' strings of the window's locale.</param>
    /// <returns>The button.</returns>
    internal static Element CloseButton(Action close, IReadOnlySignal<PrimitiveStrings> strings)
    {
        Element button = Button(Box(), close);
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;
        _ = Effect.Create(() =>
            tree.SetPartAccessibility(
                node,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.Button,
                    Name = strings.Get().CloseButtonLabel,
                    Live = SemanticsLive.Off,
                }
            )
        );
        return button;
    }

    // The parts in a row, in the order of WinUI's InfoBar template (title, message, action, close button), with no paint.
    private static Element InfoBarRow(InfoBarParts parts)
    {
        Span<Element> row = [parts.Title, default, default, default];
        int count = 1;
        foreach (Element? part in (ReadOnlySpan<Element?>)[parts.Message, parts.Action, parts.CloseButton])
        {
            if (part is { } given)
            {
                row[count++] = given;
            }
        }

        return Row(row[..count]);
    }
}
