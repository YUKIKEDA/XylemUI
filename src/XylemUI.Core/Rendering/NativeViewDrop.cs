using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What a drag from outside the app does over a native view (<see cref="NativeViewDrop"/>, design §5.0.6, "OS からのドロップ").
/// </summary>
internal enum NativeViewDropKind : byte
{
    /// <summary>The drag came over the view: from outside the window, from another node, or from another view.</summary>
    Enter,

    /// <summary>The drag moved over the view, or its keys changed.</summary>
    Over,

    /// <summary>The drag left the view: for another node or view, out of the window, or cancelled.</summary>
    Leave,

    /// <summary>The drag dropped on the view.</summary>
    Drop,
}

/// <summary>
/// A drag from outside the app as a native view gets it (<see cref="INativeView.Drop"/>, design §5.0.6, "OS からのドロップ"): the OS's own
/// data, which the view hands to what it shows.
/// </summary>
/// <param name="Kind">What the drag did.</param>
/// <param name="Data">The OS's data object of the drag (on Windows an <c>IDataObject*</c>, which the view may keep until the drag's leave or
/// drop); 0 for the moves and the leave.</param>
/// <param name="KeyState">The OS's state of the keys and buttons (on Windows the <c>MK_*</c> flags of <c>IDropTarget</c>); 0 for the leave.</param>
/// <param name="Position">The center of the drag's pixel, in the physical pixels of the box before the transforms around it, from its top left;
/// zero for the leave.</param>
/// <param name="Allowed">The effects the OS's source allows; <see cref="DragEffects.None"/> for the leave.</param>
internal readonly record struct NativeViewDrop(NativeViewDropKind Kind, nint Data, int KeyState, Vector2 Position, DragEffects Allowed)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NativeViewDrop";
        }

        var text = RecordText.Begin("NativeViewDrop");
        return RecordText.End(text, PrintMembers(text));
    }
}
