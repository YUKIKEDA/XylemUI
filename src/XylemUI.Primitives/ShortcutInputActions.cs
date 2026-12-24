namespace XylemUI.Primitives;

/// <summary>
/// An action of a shortcut input (design §13.1, "ショートカットの入力"; §7, "The default keys and actions"): the base type of the
/// actions, so that the field has one handler for them all.
/// </summary>
public abstract class ShortcutInputAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.ShortcutInput();

    /// <summary>
    /// Initializes a new instance of the <see cref="ShortcutInputAction"/> class.
    /// </summary>
    private protected ShortcutInputAction() { }
}

/// <summary>
/// The actions of a shortcut input (design §13.1, "ショートカットの入力"), which the field handles. While it records, the keymap is not
/// read, so no key asks for one; a button does.
/// </summary>
public static class ShortcutInputActions
{
    /// <summary>
    /// Empties the field and records the keys pressed from now on; the default of Enter. While the field records, the action goes on.
    /// </summary>
    [Action("shortcut_input::StartRecording")]
    public sealed class StartRecording : ShortcutInputAction;

    /// <summary>
    /// Ends the recording and keeps the keys recorded, an Esc among them. While the field does not record, the action goes on.
    /// </summary>
    [Action("shortcut_input::StopRecording")]
    public sealed class StopRecording : ShortcutInputAction;

    /// <summary>
    /// Empties the field; the default of Delete. While the field is empty, the action goes on.
    /// </summary>
    [Action("shortcut_input::ClearKeystrokes")]
    public sealed class ClearKeystrokes : ShortcutInputAction;
}
