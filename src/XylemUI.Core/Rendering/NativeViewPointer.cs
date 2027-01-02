using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An input of a pointer as a native view gets it (<see cref="INativeView.Pointer"/>, design §5.0.6, "ポインタ").
/// </summary>
/// <param name="Kind">What happened: a move, a down, an up, or a wheel; <see cref="PointerInputKind.CaptureLost"/> when the press it was told of
/// ends with no up; <see cref="PointerInputKind.Leave"/> when the pointer is over it no more, which waits for the end of a press.</param>
/// <param name="Position">The center of the pointer's pixel, in the physical pixels of the box before the transforms around it, from its top left.
/// The pixel of the box is its floor. Outside the box while a press goes on there.</param>
/// <param name="ToBox">What took the center to <paramref name="Position"/>, for the other points of the input: its contact, or its history.</param>
/// <param name="Input">The input, in the window's physical pixels; the pointer's last one for a leave and a lost capture.</param>
/// <param name="WheelDelta">How far the wheel turned, as the OS counts it (<see cref="IPointerPlatform.WheelDelta"/>); 0 for the other kinds.</param>
internal readonly record struct NativeViewPointer(PointerInputKind Kind, Vector2 Position, Matrix3x2 ToBox, PointerInput Input, int WheelDelta)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NativeViewPointer";
        }

        var text = RecordText.Begin("NativeViewPointer");
        return RecordText.End(text, PrintMembers(text));
    }
}
