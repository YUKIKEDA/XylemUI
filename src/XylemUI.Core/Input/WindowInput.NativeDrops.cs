using System.Numerics;

namespace XylemUI;

// A drag from outside the app over a native view (row WV1, design §5.0.6, "OS からのドロップ"). The window's one drop target takes it; at each
// of the OS's calls the point is hit as a pointer's is, and the view in front there gets the OS's data as it is, not a drag of the app. A drop
// target of the app sees nothing while the drag is over a view. The app's own drags go to the app's drop targets only.
internal sealed partial class WindowInput
{
    // The view the OS's drag is over, and its node; null when it is over none.
    private INativeView? _dropView;
    private NodeHandle _dropNode;

    /// <inheritdoc/>
    public DragEffects? DropOnNativeView(NativeViewDropKind kind, nint data, int keyState, int x, int y, DragEffects allowed)
    {
        if (kind == NativeViewDropKind.Leave)
        {
            LeaveDropView();
            return null;
        }

        // A drag of the app that the pointer runs in the window is not the OS's; the OS's drag the app took over (Id -1) moves on to a view.
        NodeHandle hit = _frames.IsBuilding || _appDrag.Current is { PointerId: not -1 } ? default : FrontNodeAt(x, y);
        Matrix3x2 toBox = default;
        INativeView? view =
            hit.IsNone || !_frames.MayShowNativeViews || (_tree.Nodes.GetRef(hit).Pseudo & PseudoState.Disabled) != 0
                ? null
                : _frames.FindNativeView(hit, out toBox);
        if (view != _dropView || hit != _dropNode)
        {
            LeaveDropView();
        }

        if (view is null)
        {
            return null;
        }

        Vector2 position = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), toBox);
        if (_dropView is null)
        {
            _dropView = view;
            _dropNode = hit;
            DragEffects entered = view.Drop(new NativeViewDrop(NativeViewDropKind.Enter, data, keyState, position, allowed)) & allowed;
            if (kind == NativeViewDropKind.Over)
            {
                return entered;
            }
        }

        DragEffects effect = view.Drop(new NativeViewDrop(kind, kind == NativeViewDropKind.Drop ? data : 0, keyState, position, allowed)) & allowed;
        if (kind == NativeViewDropKind.Drop)
        {
            _dropView = null;
            _dropNode = default;
        }

        return effect;
    }

    private void LeaveDropView()
    {
        if (_dropView is not { } view)
        {
            return;
        }

        // Cleared first: the view may pump messages.
        _dropView = null;
        _dropNode = default;
        _ = view.Drop(new NativeViewDrop(NativeViewDropKind.Leave, 0, 0, Vector2.Zero, DragEffects.None));
    }
}
