namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Makes a drawn caret blink as a text field's caret does: shown, then hidden and shown again at the OS's interval, from when it
    /// is made until its scope ends; it stays shown when the OS does not blink the caret, or when the thread has no synchronization
    /// context the timer can post to. A one-time code field's theme draws its fake caret with it (input-otp's slot shows a blinking
    /// caret, shadcn/ui's input-otp.tsx at e4734c7, lines 59 to 63).
    /// </summary>
    /// <param name="caret">The caret's node.</param>
    /// <returns>The same node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    internal static Element BlinkCaret(Element caret)
    {
        UiTree tree = caret.Tree ?? throw new InvalidOperationException("The caret is no node of a tree.");
        if (tree.TextEditing.CaretBlink is not { } interval || SynchronizationContext.Current is not { } ui)
        {
            return caret;
        }

        var blink = new Blinker(tree, caret.Node, ui);
        ITimer timer = tree.WindowOfPart(caret.Node).Time.CreateTimer(static state => ((Blinker)state!).Tick(), blink, interval, interval);
        blink.Timer = timer;
        Scope.OnCleanup(blink.Stop);
        return caret;
    }

    // The timer's state: the caret's node, shown or hidden in turn on the UI thread.
    private sealed class Blinker(UiTree tree, Handle<UiNode> caret, SynchronizationContext ui)
    {
        private static readonly SendOrPostCallback Toggle = static state => ((Blinker)state!).Flip();
        private bool _hidden;

        public ITimer? Timer { get; set; }

        public void Tick() => ui.Post(Toggle, this);

        public void Stop()
        {
            Timer?.Dispose();
            Timer = null;
        }

        private void Flip()
        {
            if (Timer is null || !tree.Nodes.IsAlive(caret))
            {
                return;
            }

            _hidden = !_hidden;
            _ = new Element(tree, caret).Opacity(_hidden ? 0 : 1);
        }
    }
}
