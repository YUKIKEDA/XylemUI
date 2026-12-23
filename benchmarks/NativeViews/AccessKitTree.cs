using System.Runtime.InteropServices;
using System.Text;

namespace NativeViews;

/// <summary>
/// A fixed AccessKit tree for part uia, made through the C API as src/XylemUI.Platform.Windows/AccessKit.cs declares it
/// (accesskit.dll from vendor/out, release 0.23.2 of the C bindings): a window with a button and a node where the
/// WebView sits. It shows what UIA sees today, before any change upstream (design §5.0.6, decision 8).
/// </summary>
internal static unsafe partial class AccessKitTree
{
    private const string Library = "accesskit";

    // Roles of accesskit.h (0.23.2, lines 278–485), as in AccessKit.cs.
    private const byte RoleButton = 18;
    private const byte RolePane = 20;
    private const byte RoleWindow = 133;

    private const ulong RootId = 1;
    private const ulong ButtonId = 2;
    private const ulong HostId = 3;

    private static nint s_adapter;
    private static Rect s_button;
    private static Rect s_host;

    /// <summary>Makes the adapter of <paramref name="window"/> and answers its WM_GETOBJECT with the tree.</summary>
    public static void Attach(Window window, Rect button, Rect host)
    {
        s_button = button;
        s_host = host;
        s_adapter = WindowsAdapterNew(window.Handle, 1, &OnAction, 0);
        window.GetObject = (wParam, lParam) =>
        {
            OptionalLresult answer = WindowsAdapterHandleWmGetObject(s_adapter, (nuint)wParam.Value, lParam.Value, &OnActivate, 0);
            return answer.HasValue != 0 ? new TerraFX.Interop.Windows.LRESULT(answer.Value) : null;
        };
    }

    public static void Detach(Window window)
    {
        window.GetObject = null;
        if (s_adapter != 0)
        {
            WindowsAdapterFree(s_adapter);
            s_adapter = 0;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnAction(nint request, nint userData) => ActionRequestFree(request);

    [UnmanagedCallersOnly]
    private static nint OnActivate(nint userData)
    {
        nint update = TreeUpdateWithCapacityAndFocus(3, ButtonId);
        nint root = NodeNew(RoleWindow);
        Label(root, "NV0 uia");
        ulong* children = stackalloc ulong[2] { ButtonId, HostId };
        NodeSetChildren(root, 2, children);
        TreeUpdatePushNode(update, RootId, root);

        nint button = NodeNew(RoleButton);
        Label(button, "XylemUI button");
        NodeSetBounds(button, s_button);
        TreeUpdatePushNode(update, ButtonId, button);

        // The node of the WebView: today it can only be a leaf; the page's own tree is not under it.
        nint host = NodeNew(RolePane);
        Label(host, "WebView host");
        NodeSetBounds(host, s_host);
        TreeUpdatePushNode(update, HostId, host);

        TreeUpdateSetTreeInfo(update, TreeInfoNew(RootId));
        return update;
    }

    private static void Label(nint node, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* value = bytes)
        {
            NodeSetLabel(node, value, (nuint)bytes.Length);
        }
    }

    /// <summary>accesskit_rect: x0, y0, x1, y1 in the window's client pixels.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Rect(double X0, double Y0, double X1, double Y1);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct OptionalLresult
    {
        public readonly byte HasValue;
        public readonly nint Value;
    }

    [LibraryImport(Library, EntryPoint = "accesskit_node_new")]
    private static partial nint NodeNew(byte role);

    [LibraryImport(Library, EntryPoint = "accesskit_node_set_children")]
    private static partial void NodeSetChildren(nint node, nuint length, ulong* values);

    [LibraryImport(Library, EntryPoint = "accesskit_node_set_label_with_length")]
    private static partial void NodeSetLabel(nint node, byte* value, nuint length);

    [LibraryImport(Library, EntryPoint = "accesskit_node_set_bounds")]
    private static partial void NodeSetBounds(nint node, Rect value);

    [LibraryImport(Library, EntryPoint = "accesskit_tree_info_new")]
    private static partial nint TreeInfoNew(ulong root);

    [LibraryImport(Library, EntryPoint = "accesskit_tree_update_with_capacity_and_focus")]
    private static partial nint TreeUpdateWithCapacityAndFocus(nuint capacity, ulong focus);

    [LibraryImport(Library, EntryPoint = "accesskit_tree_update_push_node")]
    private static partial void TreeUpdatePushNode(nint update, ulong id, nint node);

    [LibraryImport(Library, EntryPoint = "accesskit_tree_update_set_tree_info")]
    private static partial void TreeUpdateSetTreeInfo(nint update, nint tree);

    [LibraryImport(Library, EntryPoint = "accesskit_action_request_free")]
    private static partial void ActionRequestFree(nint request);

    [LibraryImport(Library, EntryPoint = "accesskit_windows_adapter_new")]
    private static partial nint WindowsAdapterNew(
        TerraFX.Interop.Windows.HWND hwnd,
        byte isWindowFocused,
        delegate* unmanaged<nint, nint, void> actionHandler,
        nint actionHandlerUserData
    );

    [LibraryImport(Library, EntryPoint = "accesskit_windows_adapter_free")]
    private static partial void WindowsAdapterFree(nint adapter);

    [LibraryImport(Library, EntryPoint = "accesskit_windows_adapter_handle_wm_getobject")]
    private static partial OptionalLresult WindowsAdapterHandleWmGetObject(
        nint adapter,
        nuint wParam,
        nint lParam,
        delegate* unmanaged<nint, nint> activationHandler,
        nint activationHandlerUserData
    );
}
