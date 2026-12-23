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

    // Moves the mouse to the point, presses the left button, and releases it there: HeadlessPointer.Click.
    private static Action<Utf8JsonWriter> Click(InspectedWindow window, DevToolsRequest request)
    {
        WindowCore core = window.Core;
        float scale = core.Frames.Scale;
        int ways = (request.Node is null ? 0 : 1) + (request.Key is null ? 0 : 1) + (request.X is null && request.Y is null ? 0 : 1);
        if (ways != 1 || request.X is null != request.Y is null)
        {
            throw new DevToolsException(DevToolsError.BadRequest, "The command \"click\" wants one of \"node\", \"key\", and \"x\" with \"y\".");
        }

        if (!core.Frames.IsVisible)
        {
            throw new DevToolsException(DevToolsError.NotShown, "The window is hidden or minimized.");
        }

        Vector2 point;
        NodeHandle target = default;
        if (request.X is { } x)
        {
            point = new Vector2(x, request.Y!.Value);
        }
        else
        {
            target = request.Node is { } id ? NodeWriter.Parse(core.Tree, id) : DevToolsCommands.FindOne(window, request);
            CheckShown(core.Tree, target);
            Rect box = core.Tree.WindowBoxOf(target);
            point = new Vector2(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        }

        (int px, int py) = ((int)MathF.Round(point.X * scale), (int)MathF.Round(point.Y * scale));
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

    private static TimeSpan Now(WindowCore core) => core.Tree.Time.GetElapsedTime(0);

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

    // The press must reach the node: itself, a node in it, or, for a node that takes no pointer, as the text of a button, the node
    // around it that does. Everything else is in front of it, or shows where the node is cut off.
    private static void CheckReached(WindowCore core, NodeHandle target, NodeHandle front, Vector2 point)
    {
        UiTree tree = core.Tree;
        if (IsSelfOrDescendant(tree, front, target))
        {
            return;
        }

        if (!front.IsNone && !IsSelfOrDescendant(tree, target, front))
        {
            throw new DevToolsException(
                DevToolsError.Covered,
                Describe(tree, front) + " takes the pointer at the center of the node " + NodeWriter.IdOf(target) + ".",
                NodeWriter.IdOf(front)
            );
        }

        // The point's node is around the target, or there is none: each node up to it that takes the pointer, or cuts off what is in it,
        // must be there too.
        for (NodeHandle at = target; at != front; at = tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode node = ref tree.Nodes.GetRef(at);
            bool takesPointer = node.Input is { } input && core.Frames.ListOf(input.HitBuild) is not null;
            if (takesPointer || (at != target && node.Layout.Style.ClipsChildren && !Contains(tree.WindowBoxOf(at), point)))
            {
                throw new DevToolsException(
                    DevToolsError.NotShown,
                    Describe(tree, target) + " has its center outside what shows; scroll it into view.",
                    NodeWriter.IdOf(target)
                );
            }
        }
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
