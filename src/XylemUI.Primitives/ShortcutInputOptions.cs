using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The length and the look of a shortcut input (design §13.1, "ショートカットの入力").
/// </summary>
public sealed record ShortcutInputOptions
{
    private readonly int _maxKeystrokes = 3;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ShortcutInputOptions";
        }

        var text = RecordText.Begin("ShortcutInputOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how many steps the field records, 3 by default, as zed's keystroke input. A key after the last step begins the recording
    /// again from that key.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxKeystrokes
    {
        get => _maxKeystrokes;
        init => _maxKeystrokes = value >= 1 ? value : throw TooFew(value);
    }

    /// <summary>
    /// Gets the function that makes what the field shows, once; <see langword="null"/>, the default, for a line of text: the keys, or
    /// a hint while there are none. How to end the recording is not the look's: the field shows it on a surface below it.
    /// </summary>
    public Func<ShortcutInputView, Element>? Look { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that ends the recording; <see langword="null"/>, the default, for the
    /// text "■".
    /// </summary>
    public Func<Element>? StopContent { get; init; }

    /// <summary>
    /// Gets the function that makes the content of the button that empties the field; <see langword="null"/>, the default, for the
    /// text "✕".
    /// </summary>
    public Func<Element>? ClearContent { get; init; }

    /// <summary>
    /// Gets the function that dresses each of the two buttons, of which one shows at most: the one that ends the recording while the
    /// field records, and the one that empties the field while it holds keys and does not record. <see langword="null"/>, the default,
    /// for no look.
    /// </summary>
    public Func<Element, Element>? Button { get; init; }

    /// <summary>
    /// Gets what the field calls when a recording has ended, however it ended, with the keys it holds then; <see langword="null"/>,
    /// the default, for nothing. The field's signal has each key as it is recorded, so an app that binds or saves the shortcut does it
    /// here.
    /// </summary>
    public Action<IReadOnlyList<Keystroke>>? OnRecorded { get; init; }

    /// <summary>
    /// Gets the function that puts the words that say how to end the recording on the theme's surface; <see langword="null"/> for the
    /// words alone.
    /// </summary>
    internal Func<Element, Element>? HintFrame { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the field its box; <see langword="null"/> for no look. It gets no placeholder.
    /// </summary>
    internal TextFieldDress? Dress { get; init; }

    private static ArgumentOutOfRangeException TooFew(int value) => new(nameof(value), value, "The MaxKeystrokes of a shortcut input is 1 or more.");
}

/// <summary>
/// What a shortcut input's <see cref="ShortcutInputOptions.Look"/> shows (design §13.1, "ショートカットの入力").
/// </summary>
/// <param name="Keystrokes">The steps the field holds, those recorded so far while it records.</param>
/// <param name="HeldModifiers">The modifier keys held down with no other key yet, which are not recorded; none while the field does not
/// record or holds as many steps as it takes.</param>
/// <param name="IsRecording">Whether the field records.</param>
public sealed record ShortcutInputView(
    IReadOnlySignal<IReadOnlyList<Keystroke>> Keystrokes,
    IReadOnlySignal<KeyModifiers> HeldModifiers,
    IReadOnlySignal<bool> IsRecording
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ShortcutInputView";
        }

        var text = RecordText.Begin("ShortcutInputView");
        return RecordText.End(text, PrintMembers(text));
    }
}
