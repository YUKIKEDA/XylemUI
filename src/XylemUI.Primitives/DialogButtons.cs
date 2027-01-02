using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The title, the description, and the button row of a dialog (design §13.1, "The dialog and flyout group").
/// </content>
public static partial class Primitive
{
    // The buttons that take Enter of each tree, found by their node alone (design §13.1, "The dialog and flyout group", "Keys").
    private static readonly ConditionalWeakTable<UiTree, EnterButtonTable> EnterButtonsOf = [];

    // The backdrops of each window's open dialogs ("Stacking").
    private static readonly ConditionalWeakTable<UiWindow, DialogBackdrops> BackdropsOf = [];

    /// <summary>
    /// Marks the title of a dialog (design §13.1, "The dialog and flyout group", "Title and description"): the nearest dialog it is
    /// made in is labelled by it, and named by its text. Outside a dialog, it marks nothing.
    /// </summary>
    /// <param name="content">The title.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node.</exception>
    public static Element DialogTitle(Element content)
    {
        DialogRoot? root = NearestDialog(content);
        if (root is not null)
        {
            NodeHandle node = content.Node;
            root.AddTitle(node);
            Scope.OnCleanup(() => root.RemoveTitle(node));
        }

        return content;
    }

    /// <summary>
    /// Marks the description of a dialog, its message, as <see cref="DialogTitle"/> marks its title: the nearest dialog it is made
    /// in is described by it.
    /// </summary>
    /// <param name="content">The description.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node.</exception>
    public static Element DialogDescription(Element content)
    {
        DialogRoot? root = NearestDialog(content);
        root?.AddDescription(content.Node);
        return content;
    }

    // The root of the dialog the title or the description is made in, if any.
    private static DialogRoot? NearestDialog(Element content)
    {
        if (content.IsNone)
        {
            throw new ArgumentException("The content is no node.", nameof(content));
        }

        return DialogRoot.Key.TryUse(out DialogRoot? root) ? root : null;
    }

    /// <summary>
    /// Makes a dialog's row of buttons (design §13.1, "The dialog and flyout group", "The button row"): the buttons in the order of
    /// their kinds that <see cref="DialogButtonsOptions.Order"/> names, buttons of one kind side by side in the order given, the row
    /// at the end of its line. A press calls <paramref name="onChoose"/> with the button's value; closing the dialog is the caller's.
    /// In the nearest dialog it is made in, Enter presses the default button while it is enabled and the focused node is no button
    /// that takes Enter itself, and Esc presses the cancel button, or the only button; with neither, Esc does nothing more. The row
    /// has no role and no look.
    /// </summary>
    /// <typeparam name="T">The type of the buttons' values.</typeparam>
    /// <param name="buttons">The buttons: at least one, one of the kind <see cref="DialogButtonKind.Cancel"/> at most, and one
    /// default at most.</param>
    /// <param name="onChoose">What a press runs, with the button's value, in the scope current now.</param>
    /// <param name="options">The order and the look; the platform's order and <see cref="Button(string, Action)"/> when
    /// <see langword="null"/>.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentException">No button, two cancel buttons, or two default buttons.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DialogButtons<T>(IReadOnlyList<DialogButton<T>> buttons, Action<T> onChoose, DialogButtonsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        ArgumentNullException.ThrowIfNull(onChoose);
        CheckDialogButtons(buttons);
        RequireScope(nameof(DialogButtons));
        DialogButtonsOptions settings = options ?? new DialogButtonsOptions();
        DialogButtonOrder order = settings.Order == DialogButtonOrder.Platform ? PlatformOrder() : settings.Order;
        ReadOnlySpan<DialogButtonKind> kinds = order is DialogButtonOrder.MacOS or DialogButtonOrder.Gnome ? TrailingAffirmative : LeadingAffirmative;
        var row = new DialogRow(buttons.Count);
        var elements = new Element[buttons.Count];
        int at = 0;
        foreach (DialogButtonKind kind in kinds)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                DialogButton<T> button = buttons[i];
                if (button.Kind != kind)
                {
                    continue;
                }

                T value = button.Value;
                Action press = () => onChoose(value);
                var look = new DialogButtonLook(button.Label, button.Kind, button.IsDefault, button.IsDestructive, button.Enabled);
                Element element = settings.Button is { } make ? make(look, press) : Button(button.Label, press);
                if (button.Enabled is { } enabled)
                {
                    _ = element.Disabled(Computed.Create(() => !enabled.Get()));
                }

                row.Add(new DialogRowButton(FirstFocusable(element.Tree!, element.Node), look, press));
                elements[at++] = element;
            }
        }

        Element made = Row(elements).JustifyContent(JustifyContent.FlexEnd);
        row.Node = made.Node;
        if (DialogRoot.Key.TryUse(out DialogRoot? root) && root is not null)
        {
            root.SetRow(row);
            Scope.OnCleanup(() => root.RemoveRow(row));
        }

        return made;
    }

    // The order of the OS the app runs on (design §13.1, "The button row", "Platform"): Linux's desktop is read by row P04, KDE's
    // order until then.
    private static DialogButtonOrder PlatformOrder() =>
        OperatingSystem.IsMacOS() ? DialogButtonOrder.MacOS
        : OperatingSystem.IsLinux() ? DialogButtonOrder.Kde
        : DialogButtonOrder.Windows;

    // Qt's WinLayout and KdeLayout, and its MacLayout and GnomeLayout, of the three kinds.
    private static ReadOnlySpan<DialogButtonKind> LeadingAffirmative =>
        [DialogButtonKind.Affirmative, DialogButtonKind.Negative, DialogButtonKind.Cancel];

    private static ReadOnlySpan<DialogButtonKind> TrailingAffirmative =>
        [DialogButtonKind.Cancel, DialogButtonKind.Negative, DialogButtonKind.Affirmative];

    /// <summary>
    /// Checks the rules of a dialog's buttons (design §13.1, "API", question 2 of PR #1067): one at least, one cancel and one default
    /// at most.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="buttons">The buttons.</param>
    /// <exception cref="ArgumentException">A rule is broken.</exception>
    internal static void CheckDialogButtons<T>(IReadOnlyList<DialogButton<T>> buttons)
    {
        if (buttons.Count == 0)
        {
            throw new ArgumentException("A dialog has one button at least.", nameof(buttons));
        }

        int cancels = 0;
        int defaults = 0;
        for (int i = 0; i < buttons.Count; i++)
        {
            DialogButton<T> button = buttons[i];
            ArgumentNullException.ThrowIfNull(button.Label, nameof(buttons));
            cancels += button.Kind == DialogButtonKind.Cancel ? 1 : 0;
            defaults += button.IsDefault ? 1 : 0;
        }

        if (cancels > 1)
        {
            throw new ArgumentException("A dialog has one cancel button at most.", nameof(buttons));
        }

        if (defaults > 1)
        {
            throw new ArgumentException("A dialog has one default button at most.", nameof(buttons));
        }
    }

    // The first node of an element, in the order of the tree, that is focusable: a button's node in a look that wraps it.
    private static NodeHandle FirstFocusable(UiTree tree, NodeHandle top)
    {
        NodeHandle node = top;
        while (!node.IsNone)
        {
            ref UiNode n = ref tree.Nodes.GetRef(node);
            if (n.Input is { Focusable: true })
            {
                return node;
            }

            if (!n.FirstChild.IsNone)
            {
                node = n.FirstChild;
                continue;
            }

            node = NextOutside(tree, node, top);
        }

        return top;
    }

    // The node after a node's subtree in the order of the tree, inside top; none past its end.
    private static NodeHandle NextOutside(UiTree tree, NodeHandle node, NodeHandle top)
    {
        for (NodeHandle at = node; !at.IsNone && at != top; at = tree.Nodes.GetRef(at).Parent)
        {
            if (!tree.Nodes.GetRef(at).NextSibling.IsNone)
            {
                return tree.Nodes.GetRef(at).NextSibling;
            }
        }

        return default;
    }

    // Takes a node of a button that takes Enter itself into the tree's table (design §13.1, "Keys", A1): a dialog's Enter leaves
    // it to the button. A node's handle is never used again once the node is freed, so the table keeps freed ones until it prunes
    // them, and a button allocates nothing to leave it (the review of PR #1107: buttons are made in apps with no dialog too).
    private static void RegisterEnterButton(UiTree tree, NodeHandle node) => EnterButtonTable.Of(tree).AddEnterButton(tree, node);

    /// <summary>
    /// The buttons of a tree that take Enter (design §13.1, "The dialog and flyout group").
    /// </summary>
    internal sealed class EnterButtonTable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="EnterButtonTable"/> class.
        /// </summary>
        internal EnterButtonTable() { }

        // The count of the table of buttons that takes its freed nodes out before it grows past it.
        private int _pruneAt = 256;

        /// <summary>
        /// Gets the nodes of the buttons that take Enter themselves, the focused node of each, and some freed ones that no live node's
        /// handle equals.
        /// </summary>
        public HashSet<NodeHandle> EnterButtons { get; } = [];

        /// <summary>
        /// Adds the node of a button that takes Enter itself. When the table has grown to twice what it held after the last pruning,
        /// at least 256, it takes its freed nodes out first, so that it stays within twice the live buttons.
        /// </summary>
        /// <param name="tree">The window's tree.</param>
        /// <param name="node">The button's node.</param>
        public void AddEnterButton(UiTree tree, NodeHandle node)
        {
            if (EnterButtons.Count >= _pruneAt)
            {
                _ = EnterButtons.RemoveWhere(button => !tree.Nodes.IsAlive(button));
                _pruneAt = Math.Max(256, EnterButtons.Count * 2);
            }

            _ = EnterButtons.Add(node);
        }

        /// <summary>
        /// Returns the table of a tree, made the first time.
        /// </summary>
        /// <param name="tree">The tree.</param>
        /// <returns>The table.</returns>
        public static EnterButtonTable Of(UiTree tree) => EnterButtonsOf.GetValue(tree, static _ => new EnterButtonTable());
    }

    /// <summary>
    /// The backdrops of the dialogs open in a window (design §13.1, "The dialog and flyout group", "Stacking").
    /// </summary>
    internal sealed class DialogBackdrops
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DialogBackdrops"/> class.
        /// </summary>
        internal DialogBackdrops() { }

        // The backdrops of the window's open dialogs, in the order they opened: a dialog's joins when it opens and leaves when it
        // starts to close, so that one leaving with its motion is no longer the lowest.
        private readonly List<(NodeHandle Node, Paint? Fill)> _backdrops = [];

        /// <summary>
        /// Returns the backdrops of a window, made the first time.
        /// </summary>
        /// <param name="window">The window.</param>
        /// <returns>The backdrops.</returns>
        public static DialogBackdrops Of(UiWindow window) => BackdropsOf.GetValue(window, static _ => new DialogBackdrops());

        /// <summary>
        /// Adds an opening dialog's backdrop above the others, once ("Stacking"): it paints its fill when it is the lowest.
        /// </summary>
        /// <param name="tree">The window's tree.</param>
        /// <param name="node">The backdrop's node.</param>
        /// <param name="fill">The dialog's <see cref="DialogOptions.Backdrop"/>.</param>
        public void Join(UiTree tree, NodeHandle node, Paint? fill)
        {
            if (IndexOf(node) >= 0)
            {
                return;
            }

            _backdrops.Add((node, fill));
            Paint(tree);
        }

        /// <summary>
        /// Takes a closing dialog's backdrop out, so that the lowest of those left paints its fill ("Stacking"). When the one taken
        /// out painted and another takes over, its paint goes at once, so that the window does not darken twice; when none is left, it
        /// keeps its paint while its motion fades it.
        /// </summary>
        /// <param name="tree">The window's tree.</param>
        /// <param name="node">The backdrop's node.</param>
        public void Leave(UiTree tree, NodeHandle node)
        {
            int index = IndexOf(node);
            if (index < 0)
            {
                return;
            }

            _backdrops.RemoveAt(index);
            if (index == 0 && _backdrops.Count > 0)
            {
                if (tree.Nodes.IsAlive(node))
                {
                    tree.SetBackground(node, null);
                }

                Paint(tree);
            }
        }

        private int IndexOf(NodeHandle node)
        {
            for (int i = 0; i < _backdrops.Count; i++)
            {
                if (_backdrops[i].Node == node)
                {
                    return i;
                }
            }

            return -1;
        }

        // The lowest paints its fill and the others none, as the fills of stacked backdrops would add up.
        private void Paint(UiTree tree)
        {
            for (int i = 0; i < _backdrops.Count; i++)
            {
                (NodeHandle node, Paint? fill) = _backdrops[i];
                if (tree.Nodes.IsAlive(node))
                {
                    tree.SetBackground(node, i == 0 ? fill : null);
                }
            }
        }
    }

    /// <summary>
    /// A button of a dialog's row: its node, what it looks like, and what a press runs.
    /// </summary>
    /// <param name="Node">The button's node, the first node of its element that takes the focus.</param>
    /// <param name="Look">What it looks like.</param>
    /// <param name="Press">What a press runs.</param>
    internal readonly record struct DialogRowButton(NodeHandle Node, DialogButtonLook Look, Action Press)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "DialogRowButton";
            }

            var text = RecordText.Begin("DialogRowButton");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// A dialog's row of buttons, in the order shown.
    /// </summary>
    /// <param name="capacity">The number of buttons.</param>
    internal sealed class DialogRow(int capacity)
    {
        private readonly List<DialogRowButton> _buttons = new(capacity);

        /// <summary>
        /// Gets or sets the row's node.
        /// </summary>
        public NodeHandle Node { get; set; }

        /// <summary>
        /// Gets the buttons, in the order shown.
        /// </summary>
        public IReadOnlyList<DialogRowButton> Buttons => _buttons;

        /// <summary>
        /// Adds the next button.
        /// </summary>
        /// <param name="button">The button.</param>
        public void Add(DialogRowButton button) => _buttons.Add(button);

        /// <summary>
        /// Returns the default button, or <see langword="null"/>.
        /// </summary>
        /// <returns>The button.</returns>
        public DialogRowButton? Default() => Find(static look => look.IsDefault);

        /// <summary>
        /// Returns the cancel button, or <see langword="null"/>.
        /// </summary>
        /// <returns>The button.</returns>
        public DialogRowButton? Cancel() => Find(static look => look.Kind == DialogButtonKind.Cancel);

        /// <summary>
        /// Gets a value indicating whether a button of the row destroys something.
        /// </summary>
        public bool Destroys => Find(static look => look.IsDestructive) is not null;

        /// <summary>
        /// Returns the button that a dialog which destroys something focuses first (design §13.1, "The first focus"): the cancel
        /// button, else the first negative one, else the first that destroys nothing, of those that destroy nothing and take the focus
        /// now; <see langword="null"/> when there is none.
        /// </summary>
        /// <param name="focus">The window's focus.</param>
        /// <returns>The button.</returns>
        public DialogRowButton? LeastHarmful(FocusManager focus) =>
            Find(static look => !look.IsDestructive && look.Kind == DialogButtonKind.Cancel, focus)
            ?? Find(static look => !look.IsDestructive && look.Kind == DialogButtonKind.Negative, focus)
            ?? Find(static look => !look.IsDestructive, focus);

        // The first button that matches, and that takes the focus now when a focus is given.
        private DialogRowButton? Find(Func<DialogButtonLook, bool> match, FocusManager? focus = null)
        {
            foreach (DialogRowButton button in _buttons)
            {
                if (match(button.Look) && focus?.CanFocus(button.Node) != false)
                {
                    return button;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The root of a dialog's content: the surface that holds it, which its title names and its description describes, and which
    /// takes the keys of its button row (design §13.1, "The dialog and flyout group").
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    internal sealed class DialogRoot(UiTree tree)
    {
        // What Esc presses on a row of several buttons and no cancel button: nothing, though the key is taken.
        private static readonly Action Nothing = static () => { };

        private List<NodeHandle>? _titles;
        private List<NodeHandle>? _descriptions;
        private NodeHandle _node;

        // Whether the surface is labelled by NamedBy now: while no title names it.
        private bool _namedByAnchor;

        // The titles made and not yet gone, before the surface and after it.
        private int _titleCount;

        /// <summary>
        /// Gets the key the content of a dialog finds its root by.
        /// </summary>
        public static Context<DialogRoot?> Key { get; } = new(null);

        // The rows of buttons in the content, in the order they were made (PR #1107's question 10).
        private readonly List<DialogRow> _rows = [];

        /// <summary>
        /// Gets a value indicating whether Esc closes the popup rather than pressing a button: a flyout's and a popconfirm's (design
        /// §13.1, "Keys" and "Closing"), whose <see cref="DialogActions.Cancel"/> goes on to the window's
        /// <see cref="PopupActions.Dismiss"/>.
        /// </summary>
        public bool EscDismisses { get; init; }

        /// <summary>
        /// Gets the node that names the dialog while its content has no title: a flyout's and a popconfirm's anchor, or the item a
        /// navigation view's flyout opens from (design §13.1, "題と本文", the owner's decision on PR #1443), so that it is read in
        /// the anchor's words and language. A title, made before the surface or after it, takes its place while it is there, and
        /// the node names the dialog again when the last title goes; with no name in that node either, the part's name is read.
        /// None for a dialog.
        /// </summary>
        public NodeHandle NamedBy { get; init; }

        /// <summary>
        /// Gets the row of buttons the keys use: the one made last of those in the content, or <see langword="null"/>. A row that
        /// replaces another (a <c>Show</c> that swaps them makes the new one before the old one goes) takes over at once, and
        /// when the last one goes, the one made before it takes the keys again.
        /// </summary>
        public DialogRow? Row => _rows.Count > 0 ? _rows[^1] : null;

        /// <summary>
        /// Adds a node whose text names the dialog.
        /// </summary>
        /// <param name="node">The node.</param>
        public void AddTitle(NodeHandle node)
        {
            _titleCount++;
            Relate(ref _titles, node, title: true);
        }

        /// <summary>
        /// Removes a title whose scope is gone: with no title left, the dialog is named by <see cref="NamedBy"/> again.
        /// </summary>
        /// <param name="node">The title's node.</param>
        public void RemoveTitle(NodeHandle node)
        {
            _titleCount--;
            if (_node.IsNone)
            {
                _ = _titles?.Remove(node);
                return;
            }

            if (!tree.Nodes.IsAlive(_node))
            {
                return;
            }

            tree.RemoveAccessibilityRelation(_node, AccessibilityRelation.LabelledBy, node);
            if (_titleCount == 0)
            {
                NameByAnchor();
            }
        }

        /// <summary>
        /// Adds a node whose text describes the dialog.
        /// </summary>
        /// <param name="node">The node.</param>
        public void AddDescription(NodeHandle node) => Relate(ref _descriptions, node, title: false);

        /// <summary>
        /// Adds a row of buttons above those made before: the surface takes the context of a dialog's keys.
        /// </summary>
        /// <param name="row">The row.</param>
        public void SetRow(DialogRow row)
        {
            _rows.Add(row);
            if (_rows.Count == 1 && !_node.IsNone && tree.Nodes.IsAlive(_node))
            {
                _ = new Element(tree, _node).PartKeyContext(PrimitiveKeyBindings.DialogContext);
            }
        }

        /// <summary>
        /// Takes a row out, when its scope is disposed: with none left, the surface no longer takes the keys.
        /// </summary>
        /// <param name="row">The row.</param>
        public void RemoveRow(DialogRow row)
        {
            if (!_rows.Remove(row) || _rows.Count > 0)
            {
                return;
            }

            if (!_node.IsNone && tree.Nodes.IsAlive(_node))
            {
                _ = new Element(tree, _node).PartKeyContext(null);
            }
        }

        /// <summary>
        /// Sets the surface, made after the content: the titles and descriptions made before relate to it now, and it takes the keys'
        /// context when the content has a row.
        /// </summary>
        /// <param name="node">The surface's node.</param>
        public void Attach(NodeHandle node)
        {
            _node = node;
            var surface = new Element(tree, node);
            foreach (NodeHandle title in _titles ?? [])
            {
                _ = surface.LabelledBy(new Element(tree, title));
            }

            if (_titleCount == 0)
            {
                NameByAnchor();
            }

            foreach (NodeHandle description in _descriptions ?? [])
            {
                _ = surface.DescribedBy(new Element(tree, description));
            }

            if (Row is not null)
            {
                _ = surface.PartKeyContext(PrimitiveKeyBindings.DialogContext);
            }
        }

        /// <summary>
        /// Handles <see cref="DialogActions.Confirm"/> and <see cref="DialogActions.Cancel"/> (design §13.1, "Keys"); an action it does
        /// not take goes on.
        /// </summary>
        /// <param name="e">The action.</param>
        public void Handle(in ActionEvent<DialogAction> e)
        {
            if (Take(e.Action, e.TargetNode) is not { } press)
            {
                e.Propagate();
                return;
            }

            press();
        }

        /// <summary>
        /// Answers whether the dialog takes an action now, from the focused node.
        /// </summary>
        /// <param name="action">The action.</param>
        /// <returns>Whether it does.</returns>
        public bool Can(DialogAction action) => Take(action, tree.WindowOfPart(_node).Focus.KeyTarget) is not null;

        /// <summary>
        /// Focuses the first node of an open dialog (design §13.1, "The first focus"): with a row, the least harmful button when one
        /// destroys something, else the first focusable node of the body, else the default button, else the first button shown;
        /// with none, the first focusable node, else no node, or the surface itself for a flyout. When a button destroys and only
        /// such a button could take the focus, the surface takes it, and Tab goes on to the button (Issue #1191).
        /// </summary>
        /// <param name="surfaceLast">Whether the surface takes the focus when nothing in it does: a flyout's, so that Esc closes it
        /// and the focus has a place to come back from (design §13.1, "Flyout", PR #1067's question 11).</param>
        public void FocusFirst(bool surfaceLast = false)
        {
            if (Row is { } row)
            {
                if (FirstOfRow(row) is { } first && tree.WindowOfPart(_node).Focus.Focus(first))
                {
                    return;
                }

                if (row.Destroys)
                {
                    FocusSurface(tree, _node);
                    return;
                }
            }

            if (!surfaceLast)
            {
                FocusContent(tree.WindowOfPart(_node));
                return;
            }

            if (tree.WindowOfPart(_node).Focus.MoveToTabEnd(last: false))
            {
                return;
            }

            FocusSurface(tree, _node);
        }

        private NodeHandle? FirstOfRow(DialogRow row)
        {
            bool destroys = row.Destroys;
            if (destroys && row.LeastHarmful(tree.WindowOfPart(_node).Focus) is { } safe)
            {
                return safe.Node;
            }

            NodeHandle body = FirstInBody(row.Node);
            if (!body.IsNone)
            {
                return body;
            }

            if (destroys)
            {
                return null;
            }

            if (row.Default() is { } preferred && tree.WindowOfPart(_node).Focus.CanFocus(preferred.Node))
            {
                return preferred.Node;
            }

            return row.Buttons.Count > 0 ? row.Buttons[0].Node : null;
        }

        // The first node of the surface, in the order of the tree and outside the row, that Tab stops at.
        private NodeHandle FirstInBody(NodeHandle rowNode)
        {
            NodeHandle node = _node;
            while (!node.IsNone)
            {
                ref UiNode n = ref tree.Nodes.GetRef(node);
                if (node != rowNode)
                {
                    if (n.Input is { TabStop: true } && tree.WindowOfPart(_node).Focus.CanFocus(node))
                    {
                        return node;
                    }

                    if (!n.FirstChild.IsNone)
                    {
                        node = n.FirstChild;
                        continue;
                    }
                }

                node = NextOutside(tree, node, _node);
            }

            return default;
        }

        // What a key's action presses, from a node: none when the action goes on (design §13.1, "Keys").
        private Action? Take(DialogAction action, NodeHandle from)
        {
            if (Row is not { } row)
            {
                return null;
            }

            if (action.IsConfirm)
            {
                // A focused button that takes Enter itself presses itself (A1).
                if (EnterButtonTable.Of(tree).EnterButtons.Contains(from) || row.Default() is not { } preferred)
                {
                    return null;
                }

                return IsEnabled(preferred) ? preferred.Press : null;
            }

            // A flyout's Esc closes it, as a press outside it does.
            if (EscDismisses)
            {
                return null;
            }

            // One button is pressed by Esc too; with more and no cancel, Esc does nothing more (Win32's MessageBox). A disabled
            // button is not pressed, and Esc still stops there, so that the backdrop's Esc does not close the dialog around it.
            DialogRowButton? pressed = CancelOf(row);
            return pressed is { } button && IsEnabled(button) ? button.Press : Nothing;
        }

        /// <summary>
        /// Returns whether the button Esc presses (the cancel button, or the only button) is disabled, so that a press on the
        /// backdrop does not close the dialog either (PR #1107's question 2).
        /// </summary>
        /// <returns>Whether it is disabled; <see langword="false"/> with no row or no such button.</returns>
        public bool CancelDisabled() => Row is { } row && CancelOf(row) is { } button && !IsEnabled(button);

        private static DialogRowButton? CancelOf(DialogRow row) => row.Cancel() ?? (row.Buttons.Count == 1 ? row.Buttons[0] : null);

        private static bool IsEnabled(DialogRowButton button) => button.Look.Enabled?.Get() ?? true;

        // Labels the surface by NamedBy, while it and the surface are there.
        private void NameByAnchor()
        {
            if (_namedByAnchor || NamedBy.IsNone || !tree.Nodes.IsAlive(NamedBy))
            {
                return;
            }

            tree.AddAccessibilityRelation(_node, AccessibilityRelation.LabelledBy, NamedBy);
            _namedByAnchor = true;
        }

        private void Relate(ref List<NodeHandle>? nodes, NodeHandle node, bool title)
        {
            if (_node.IsNone)
            {
                (nodes ??= []).Add(node);
                return;
            }

            if (title && _namedByAnchor)
            {
                tree.RemoveAccessibilityRelation(_node, AccessibilityRelation.LabelledBy, NamedBy);
                _namedByAnchor = false;
            }

            var surface = new Element(tree, _node);
            _ = title ? surface.LabelledBy(new Element(tree, node)) : surface.DescribedBy(new Element(tree, node));
        }
    }
}
