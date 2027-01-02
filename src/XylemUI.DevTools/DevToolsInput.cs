using System.Numerics;
using System.Text;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The commands of the developer tools that press and type (design §12.6): they give a window's input what the OS's messages would, as
/// the test harness does, so hit testing, capture, bubbling, and what a modal popup holds back run as they do for a person. No input of
/// the OS is made: it reaches no other program, and the window need not be in front.
/// </summary>
/// <remarks>
/// They run on the UI thread between frames and outside a batch: each input is a batch of its own, as the OS's are, so that the effects
/// of a press have run when its release comes.
/// </remarks>
internal static class DevToolsInput
{
    // What a press at a node's center reaches.
    private enum Reach
    {
        Node,
        Covered,
        CutOff,
    }

    /// <summary>
    /// Returns whether a command presses or types.
    /// </summary>
    /// <param name="command">The command's name.</param>
    /// <returns>Whether <see cref="Run"/> runs it.</returns>
    public static bool Has(string? command) => command is "click" or "press" or "type";

    /// <summary>
    /// Runs a request's command.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <returns>What writes the fields of its result.</returns>
    /// <exception cref="DevToolsException">A field is missing or wrong, no node matches, or the point is not the node's.</exception>
    public static Action<Utf8JsonWriter> Run(InspectedWindow window, DevToolsRequest request) =>
        request.Command switch
        {
            "click" => Click(window, request),
            "press" => Press(window, request),
            _ => Type(window, request),
        };

    /// <summary>
    /// Asks the next frame to scroll the node of a click into view, when its scroll containers do not show its center. The caller waits
    /// for the frame, then calls <see cref="PressScrolled"/>.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <param name="target">The node, and where its center was.</param>
    /// <returns>Whether the click waits for the scroll; <see langword="false"/> for another command, for a click at a point, and for a node
    /// that is in view or behind a modal popup, which covers it wherever it is.</returns>
    /// <exception cref="DevToolsException">A field is missing or wrong, no node matches, or the node does not show.</exception>
    public static bool ScrollsFirst(InspectedWindow window, DevToolsRequest request, out (NodeHandle Node, Vector2 Center) target)
    {
        target = default;
        if (request.Command != "click")
        {
            return false;
        }

        CheckClick(window, request);
        if (request.X is not null)
        {
            return false;
        }

        WindowCore core = window.Core;
        NodeHandle node = TargetOf(window, request);
        if (core.UiWindow.Popups.IsBehindModal(node))
        {
            return false;
        }

        // A row that a virtualized list keeps outside its range is not laid out: its box says nothing.
        bool laidOut = IsLaidOut(core.Tree, node);
        if (laidOut)
        {
            CheckShown(core.Tree, node);
        }

        target = (node, CenterOf(core.Tree, node));
        if (laidOut && !IsScrolledAway(core, node, target.Center))
        {
            return false;
        }

        core.UiWindow.Focus.BringIntoView(node, center: true);
        return true;
    }

    /// <summary>
    /// Presses the center of a node that <see cref="ScrollsFirst"/> asked to scroll into view.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="target">The node, and where its center was.</param>
    /// <returns>What writes the fields of the command's result.</returns>
    /// <exception cref="DevToolsException">The node is gone, does not show, or another node takes the pointer at its center.</exception>
    public static Action<Utf8JsonWriter> PressScrolled(InspectedWindow window, (NodeHandle Node, Vector2 Center) target)
    {
        UiTree tree = window.Core.Tree;
        if (!tree.Nodes.IsAlive(target.Node))
        {
            throw new DevToolsException(DevToolsError.NotFound, "The node " + NodeWriter.IdOf(target.Node) + " went when the view scrolled.");
        }

        bool scrolled = CenterOf(tree, target.Node) != target.Center;
        try
        {
            return PressNode(window, target.Node, scrolled);
        }
        catch (DevToolsException error) when (scrolled)
        {
            throw new DevToolsException(error.Code, error.Message + " The view was scrolled to the node.", error.Node);
        }
    }

    private static Action<Utf8JsonWriter> Click(InspectedWindow window, DevToolsRequest request)
    {
        CheckClick(window, request);
        return request.X is { } x
            ? PressAt(window.Core, new Vector2(x, request.Y!.Value), target: default, scrolled: false)
            : PressNode(window, TargetOf(window, request), scrolled: false);
    }

    private static void CheckClick(InspectedWindow window, DevToolsRequest request)
    {
        int ways = (request.Node is null ? 0 : 1) + (request.Key is null ? 0 : 1) + (request.X is null && request.Y is null ? 0 : 1);
        if (ways != 1 || request.X is null != request.Y is null)
        {
            throw new DevToolsException(DevToolsError.BadRequest, "The command \"click\" wants one of \"node\", \"key\", and \"x\" with \"y\".");
        }

        CheckVisible(window);
    }

    private static void CheckVisible(InspectedWindow window)
    {
        if (!window.Core.Frames.IsVisible)
        {
            throw new DevToolsException(DevToolsError.NotShown, "The window is hidden or minimized.");
        }
    }

    private static NodeHandle TargetOf(InspectedWindow window, DevToolsRequest request) =>
        request.Node is { } id ? NodeWriter.Parse(window.Core.UiWindow, id) : DevToolsCommands.FindOne(window, request);

    private static Vector2 CenterOf(UiTree tree, NodeHandle node)
    {
        Rect box = tree.WindowBoxOf(node);
        return new Vector2(box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private static Action<Utf8JsonWriter> PressNode(InspectedWindow window, NodeHandle target, bool scrolled)
    {
        CheckVisible(window);
        CheckShown(window.Core.Tree, target);
        return PressAt(window.Core, CenterOf(window.Core.Tree, target), target, scrolled);
    }

    // Moves the mouse to the point, presses the left button, and releases it there: HeadlessPointer.Click.
    private static Action<Utf8JsonWriter> PressAt(WindowCore core, Vector2 point, NodeHandle target, bool scrolled)
    {
        (int px, int py) = PixelOf(core, point);
        NodeHandle front = core.Input.FrontNodeAt(px, py);
        if (!target.IsNone)
        {
            CheckReached(core, target, front, point);
        }

        // Read before the press, whose handlers may remove the node.
        string? hit = front.IsNone ? null : NodeWriter.IdOf(front);
        bool disabled = !front.IsNone && (core.Tree.Nodes.GetRef(front).Pseudo & PseudoState.Disabled) != 0;
        Send(PointerInputKind.Move, PointerButton.None, PointerButtons.None, 0);
        Send(PointerInputKind.Down, PointerButton.Left, PointerButtons.Left, 1);
        Send(PointerInputKind.Up, PointerButton.Left, PointerButtons.None, 1);
        return json =>
        {
            json.WriteNumber("x", point.X);
            json.WriteNumber("y", point.Y);
            if (hit is not null)
            {
                json.WriteString("hit", hit);
            }

            if (scrolled)
            {
                json.WriteBoolean("scrolled", true);
            }

            if (disabled)
            {
                json.WriteBoolean("disabled", true);
            }
        };

        void Send(PointerInputKind kind, PointerButton button, PointerButtons held, int count) => Timed(WorkKind.Pointer, () =>
            {
                core.Input.Handle(new PointerInput(kind, px, py, button, held, KeyModifiers.None, count, Now(core), PointerType.Mouse));
                return true;
            });
    }

    // Each input is a run of the app's code, as one of the OS is: the times of the frames show what it cost (design §12.6).
    private static bool Timed(WorkKind kind, Func<bool> input)
    {
        bool timed = UiWork.Begin(kind);
        try
        {
            return input();
        }
        finally
        {
            if (timed)
            {
                UiWork.End();
            }
        }
    }

    private static (int X, int Y) PixelOf(WindowCore core, Vector2 point)
    {
        float scale = core.Frames.Scale;
        return ((int)MathF.Round(point.X * scale), (int)MathF.Round(point.Y * scale));
    }

    // Presses the key and releases it: HeadlessKeyboard.Press.
    private static Action<Utf8JsonWriter> Press(InspectedWindow window, DevToolsRequest request)
    {
        string text = DevToolsCommands.Required(request.Stroke, "stroke", request);
        if (!TryParse(text, out Key key, out KeyModifiers modifiers))
        {
            const string Hint = "write it as ctrl-s, Ctrl+S, enter, or f5. The command \"type\" types a text.";
            throw new DevToolsException(DevToolsError.BadRequest, "\"" + text + "\" is no key of the US layout with its modifiers; " + Hint);
        }

        WindowCore core = window.Core;
        bool handled = Timed(WorkKind.Key, () =>
            core.Input.Handle(UsKeyboard.MakeKey(KeyEventKind.Down, key, modifiers, isRepeat: false, Now(core)))
        );
        _ = Timed(WorkKind.Key, () => core.Input.Handle(UsKeyboard.MakeKey(KeyEventKind.Up, key, modifiers, isRepeat: false, Now(core))));
        return json => json.WriteBoolean("handled", handled);
    }

    // Types the text one code point at a time: HeadlessKeyboard.Type.
    private static Action<Utf8JsonWriter> Type(InspectedWindow window, DevToolsRequest request)
    {
        string text = DevToolsCommands.Required(request.Text, "text", request);
        WindowCore core = window.Core;
        bool handled = true;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (UsKeyboard.IsTyped(rune))
            {
                handled &= Timed(WorkKind.Text, () => core.Input.Handle(new TextInput(rune.ToString(), Now(core))));
            }
        }

        return json => json.WriteBoolean("handled", handled);
    }

    /// <summary>
    /// Reads a key with its modifiers, in the form of a key binding (<see cref="Keystroke"/>), also with a plus between them, as a menu
    /// shows it. A character without a letter or a digit is the key that types it on the US layout, with Shift when it needs it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <returns>Whether the text is a key.</returns>
    internal static bool TryParse(string text, out Key key, out KeyModifiers modifiers)
    {
        (key, modifiers) = (Key.None, KeyModifiers.None);

        // A plus at the end is the key; the others join.
        if (
            !Keystroke.TryParse(text, out Keystroke stroke)
            && (text.Length < 2 || !Keystroke.TryParse(text[..^1].Replace('+', '-') + text[^1], out stroke))
        )
        {
            return false;
        }

        (key, modifiers) = (stroke.Key, stroke.Modifiers);
        if (!stroke.IsCharacter)
        {
            return true;
        }

        key = UsKeyboard.KeyOf(stroke.Character, out bool shift);
        modifiers |= shift ? KeyModifiers.Shift : KeyModifiers.None;
        return key != Key.None;
    }

    private static TimeSpan Now(WindowCore core) => core.UiWindow.Time.GetElapsedTime(0);

    // A node that is hidden, or in one that is, or that has no size, has no center to press.
    private static void CheckShown(UiTree tree, NodeHandle target)
    {
        Rect box = tree.WindowBoxOf(target);
        bool shown = box.Width > 0 && box.Height > 0;
        for (NodeHandle at = target; shown && !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            shown = !tree.Nodes.GetRef(at).HidesSubtree;
        }

        if (!shown)
        {
            throw new DevToolsException(DevToolsError.NotShown, Describe(tree, target) + " does not show.", NodeWriter.IdOf(target));
        }
    }

    // Whether each virtualized list around the node lays out the row that the node is in.
    private static bool IsLaidOut(UiTree tree, NodeHandle target)
    {
        NodeHandle child = target;
        for (NodeHandle at = tree.Nodes.GetRef(target).Parent; !at.IsNone; child = at, at = tree.Nodes.GetRef(at).Parent)
        {
            if (tree.VirtualHostOf(at) is { } host && host.IndexOf(child, out _) && !host.LaysOut(child, out _))
            {
                return false;
            }
        }

        return true;
    }

    // Whether the node's center is out of the view of a scroll container around it. What takes the pointer there may be a node beside the
    // container, so this comes before the look for what covers the node.
    private static bool IsScrolledAway(WindowCore core, NodeHandle target, Vector2 point)
    {
        UiTree tree = core.Tree;
        bool scrolls = false;
        for (NodeHandle at = tree.Nodes.GetRef(target).Parent; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (tree.Nodes.GetRef(at).Layout.Style.IsScrollContainer)
            {
                scrolls = true;
                if (!Contains(tree.WindowBoxOf(at), point))
                {
                    return true;
                }
            }
        }

        // Under the border or the scroll bar's room of a container, its box holds the point and its view does not.
        (int px, int py) = PixelOf(core, point);
        return scrolls && core.Input.FrontNodeAt(px, py) is var front && ReachOf(core, target, front, point) == Reach.CutOff;
    }

    // The press must reach the node.
    private static void CheckReached(WindowCore core, NodeHandle target, NodeHandle front, Vector2 point)
    {
        UiTree tree = core.Tree;
        switch (ReachOf(core, target, front, point))
        {
            case Reach.Covered:
                throw new DevToolsException(
                    DevToolsError.Covered,
                    Describe(tree, front) + " takes the pointer at the center of the node " + NodeWriter.IdOf(target) + ".",
                    NodeWriter.IdOf(front)
                );
            case Reach.CutOff:
                throw new DevToolsException(
                    DevToolsError.NotShown,
                    Describe(tree, target) + " has its center outside what shows.",
                    NodeWriter.IdOf(target)
                );
            default:
                break;
        }
    }

    // What a press at the point, whose front node is given, reaches: the node itself, a node in it, or, for a node that takes no pointer,
    // as the text of a button, the node around it that does. Everything else is in front of it, or shows where the node is cut off.
    private static Reach ReachOf(WindowCore core, NodeHandle target, NodeHandle front, Vector2 point)
    {
        UiTree tree = core.Tree;
        if (IsSelfOrDescendant(tree, front, target))
        {
            return Reach.Node;
        }

        if (!front.IsNone && !IsSelfOrDescendant(tree, target, front))
        {
            return Reach.Covered;
        }

        // The point's node is around the target, or there is none: each node up to it that takes the pointer, or cuts off what is in it,
        // must be there too.
        for (NodeHandle at = target; at != front; at = tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode node = ref tree.Nodes.GetRef(at);
            bool takesPointer = node.Input is { } input && core.Frames.ListOf(input.HitBuild) is not null;
            if (takesPointer || (at != target && node.Layout.Style.ClipsChildren && !Contains(tree.WindowBoxOf(at), point)))
            {
                return Reach.CutOff;
            }
        }

        return Reach.Node;
    }

    private static bool IsSelfOrDescendant(UiTree tree, NodeHandle node, NodeHandle ancestor)
    {
        for (; !node.IsNone; node = tree.Nodes.GetRef(node).Parent)
        {
            if (node == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(Rect box, Vector2 point) =>
        point.X >= box.X && point.Y >= box.Y && point.X < box.X + box.Width && point.Y < box.Y + box.Height;

    private static string Describe(UiTree tree, NodeHandle node)
    {
        string id = "The node " + NodeWriter.IdOf(node);
        return tree.TestIdOf(node) is { } testId ? id + " (test ID \"" + testId + "\")"
            : tree.Nodes.GetRef(node).Text is { } leaf ? id + " (text \"" + leaf.Text.ToString() + "\")"
            : id;
    }
}
