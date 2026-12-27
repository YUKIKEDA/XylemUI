using System.Numerics;
using System.Text;

namespace XylemUI.Testing;

/// <summary>
/// The mouse of a <see cref="HeadlessApp"/>: it sends pointer input into the window's input as the OS's mouse messages do (design
/// §12.4), in the window's physical pixels, so hit testing, capture, and bubbling run as they do in an app. Each call runs the UI
/// queue after the input.
/// </summary>
public sealed class HeadlessPointer
{
    private readonly HeadlessWindow _window;
    private PointerButtons _buttons;
    private int _clickCount = 1;
    private int _x;
    private int _y;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessPointer"/> class for a window.
    /// </summary>
    /// <param name="window">The window.</param>
    internal HeadlessPointer(HeadlessWindow window) => _window = window;

    /// <summary>
    /// Gets where the pointer is, in the window's physical pixels.
    /// </summary>
    public (int X, int Y) Position => (_x, _y);

    /// <summary>
    /// Moves the pointer to the center of a node's box, presses the left button, and releases it there.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    [UiThreadOnly]
    public void Click(Element element, KeyModifiers modifiers = KeyModifiers.None) => Click(element, PointerButton.Left, modifiers);

    /// <summary>
    /// Moves the pointer to the center of a node's box, presses a button, and releases it there: the right button opens a context
    /// menu (design §12.4).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="button">The button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    [UiThreadOnly]
    public void Click(Element element, PointerButton button, KeyModifiers modifiers = KeyModifiers.None)
    {
        (int x, int y) = _window.CenterOf(element);
        Click(x, y, button, modifiers);
    }

    /// <summary>
    /// Moves the pointer to a point, presses a button, and releases it there: a press outside a popup, which closes it (design §12.4).
    /// </summary>
    /// <param name="x">The x of the window's client area, in physical pixels.</param>
    /// <param name="y">The y.</param>
    /// <param name="button">The button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    [UiThreadOnly]
    public void Click(int x, int y, PointerButton button = PointerButton.Left, KeyModifiers modifiers = KeyModifiers.None)
    {
        Move(x, y, modifiers);
        Down(button, modifiers);
        Up(button, modifiers);
    }

    /// <summary>
    /// Moves the pointer, with the buttons it holds.
    /// </summary>
    /// <param name="x">The x of the window's client area, in physical pixels.</param>
    /// <param name="y">The y.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    [UiThreadOnly]
    public void Move(int x, int y, KeyModifiers modifiers = KeyModifiers.None)
    {
        _x = x;
        _y = y;
        Send(PointerInputKind.Move, PointerButton.None, modifiers, clickCount: 0);
    }

    /// <summary>
    /// Presses a button where the pointer is.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <param name="clickCount">The presses of the same button in a row this one is, as the OS counts them within its double-click
    /// time: 2 for a double click, 3 for a triple click (a text field's word and line, design §4.9).</param>
    [UiThreadOnly]
    public void Down(PointerButton button = PointerButton.Left, KeyModifiers modifiers = KeyModifiers.None, int clickCount = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(clickCount, 1);
        _buttons |= Bit(button);
        _clickCount = clickCount;
        Send(PointerInputKind.Down, button, modifiers, clickCount);
    }

    /// <summary>
    /// Releases a button where the pointer is.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    [UiThreadOnly]
    public void Up(PointerButton button = PointerButton.Left, KeyModifiers modifiers = KeyModifiers.None)
    {
        _buttons &= ~Bit(button);
        Send(PointerInputKind.Up, button, modifiers, _clickCount);
    }

    /// <summary>
    /// Turns the wheel where the pointer is: the node under it gets the amount as <see cref="PointerEvent.WheelDelta"/>, and the
    /// scroll containers around it scroll with what the handlers let pass (design §12.4).
    /// </summary>
    /// <param name="delta">How far, in logical pixels: a positive y scrolls down, as the wheel turned toward the user does, and a
    /// positive x to the right. One notch of a mouse's wheel is 100 by Windows' default of 3 lines.</param>
    /// <param name="modifiers">The modifier keys held: with Shift a scroll container goes across.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is not finite.</exception>
    [UiThreadOnly]
    public void Wheel(Vector2 delta, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "The wheel turns by a finite amount.");
        }

        Send(PointerInputKind.Wheel, PointerButton.None, modifiers, clickCount: 0, delta);
    }

    private static PointerButtons Bit(PointerButton button) =>
        button switch
        {
            PointerButton.Left => PointerButtons.Left,
            PointerButton.Right => PointerButtons.Right,
            PointerButton.Middle => PointerButtons.Middle,
            PointerButton.XButton1 => PointerButtons.XButton1,
            PointerButton.XButton2 => PointerButtons.XButton2,
            _ => throw new ArgumentOutOfRangeException(nameof(button), button, "The button is one of the five a mouse has."),
        };

    private void Send(PointerInputKind kind, PointerButton button, KeyModifiers modifiers, int clickCount, Vector2 delta = default)
    {
        _window.VerifyOpen();
        var input = new PointerInput(kind, _x, _y, button, _buttons, modifiers, clickCount, _window.Time.Elapsed, PointerType.Mouse, delta);
        if (_window.TakesInput)
        {
            if (kind == PointerInputKind.Down)
            {
                _window.Raise();
            }

            _window.Input.Handle(input);
        }

        _ = _window.DrainQueue();
    }
}

/// <summary>
/// The keyboard of a <see cref="HeadlessApp"/>: it sends keys into the window's input as the OS's key messages do (design §12.4),
/// so they go to the focused node with capture and bubbling. Each call runs the UI queue after the input. <see cref="Type"/> sends
/// text as the OS's <c>WM_CHAR</c> does (design §4.9).
/// </summary>
public sealed class HeadlessKeyboard
{
    private readonly HeadlessWindow _window;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessKeyboard"/> class for a window.
    /// </summary>
    /// <param name="window">The window.</param>
    internal HeadlessKeyboard(HeadlessWindow window) => _window = window;

    /// <summary>
    /// Presses a key and releases it. A letter, a digit, the space bar, the plus and the minus key, and the keypad's add and subtract
    /// carry the character they type on a US layout (upper case and the plus and the underscore with Shift, none with Control), as
    /// Windows' key messages do; no text input is sent, which <see cref="Type"/> sends.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns><see langword="true"/> when a handler handled the press.</returns>
    [UiThreadOnly]
    public bool Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        bool handled = Down(key, modifiers);
        _ = Up(key, modifiers);
        return handled;
    }

    /// <summary>
    /// Presses a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <param name="isRepeat">Whether the press repeats a key that is held.</param>
    /// <returns><see langword="true"/> when a handler handled it.</returns>
    [UiThreadOnly]
    public bool Down(Key key, KeyModifiers modifiers = KeyModifiers.None, bool isRepeat = false) => Send(KeyEventKind.Down, key, modifiers, isRepeat);

    /// <summary>
    /// Releases a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns><see langword="true"/> when a handler handled it.</returns>
    [UiThreadOnly]
    public bool Up(Key key, KeyModifiers modifiers = KeyModifiers.None) => Send(KeyEventKind.Up, key, modifiers, isRepeat: false);

    /// <summary>
    /// Types text: one <see cref="TextInputEvent"/> for each code point, as Windows sends one <c>WM_CHAR</c> for each character and
    /// the platform joins a surrogate pair (design §4.9, "Text input on Windows"). Control characters are not text and are not sent.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when a handler stopped every code point sent.</returns>
    [UiThreadOnly]
    public bool Type(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _window.VerifyOpen();
        bool handled = true;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (!UsKeyboard.IsTyped(rune))
            {
                continue;
            }

            handled &= _window.TakesInput && _window.Input.Handle(new TextInput(rune.ToString(), _window.Time.Elapsed));
            _ = _window.DrainQueue();
        }

        return handled;
    }

    private bool Send(KeyEventKind kind, Key key, KeyModifiers modifiers, bool isRepeat)
    {
        _window.VerifyOpen();
        KeyInput input = UsKeyboard.MakeKey(kind, key, modifiers, isRepeat, _window.Time.Elapsed);
        bool handled = _window.TakesInput && _window.Input.Handle(input);
        _ = _window.DrainQueue();
        return handled;
    }
}
