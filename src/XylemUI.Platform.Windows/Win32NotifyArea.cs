using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The notification area through <c>Shell_NotifyIconW</c> (design §6.0.3, "トレイ", "Win32"). Its icons send their callbacks to the
/// host's hidden top-level window, are told apart by <c>uID</c> without <c>NIF_GUID</c>, and are set to
/// <c>NOTIFYICON_VERSION_4</c> after each <c>NIM_ADD</c>, as Microsoft Learn's <c>Shell_NotifyIconW</c> asks. <c>NIF_SHOWTIP</c>
/// brings back the standard tooltip, which version 4 does not show by default. It keeps the <c>HICON</c> it made for each icon
/// and destroys it when the icon gets another or is removed.
/// </summary>
/// <param name="window">The window the icons' callbacks go to.</param>
/// <param name="callbackMessage">The message the callbacks come as (<c>uCallbackMessage</c>).</param>
internal sealed unsafe class Win32NotifyArea(HWND window, uint callbackMessage) : INotifyArea
{
    // The handle of each icon given, by ID: a list searched in order, as an app has a few (PR #1912, the NativeAOT map).
    private readonly List<Handle> _icons = [];

    /// <summary>Gets the number of icons the notification area holds.</summary>
    public int Count => _icons.Count;

    /// <summary>
    /// Makes an icon from a square of BGRA pixels with straight alpha, rows from the top: a 32-bit color bitmap, whose alpha
    /// <c>CreateIconIndirect</c> uses, and a mask of zeros.
    /// </summary>
    /// <param name="side">The square's side.</param>
    /// <param name="pixels">The square's pixels.</param>
    /// <returns>The icon, which the caller destroys with <c>DestroyIcon</c>.</returns>
    /// <exception cref="ArgumentException">The pixels are not <paramref name="side"/> by <paramref name="side"/>.</exception>
    /// <exception cref="InvalidOperationException">Windows could not make the bitmaps or the icon.</exception>
    public static HICON CreateIcon(int side, byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(side);
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != side * side * 4)
        {
            throw new ArgumentException($"The pixels are not {side} by {side}.", nameof(pixels));
        }

        // A monochrome bitmap's rows are aligned to 16 bits (Microsoft Learn, CreateBitmap).
        byte[] mask = new byte[(side + 15) / 16 * 2 * side];
        HBITMAP color;
        HBITMAP maskBitmap;
        fixed (byte* colorBits = pixels)
        {
            color = CreateBitmap(side, side, 1, 32, colorBits);
        }

        fixed (byte* maskBits = mask)
        {
            maskBitmap = CreateBitmap(side, side, 1, 1, maskBits);
        }

        try
        {
            if (color == HBITMAP.NULL || maskBitmap == HBITMAP.NULL)
            {
                throw new InvalidOperationException("CreateBitmap failed for a tray icon.");
            }

            var info = new ICONINFO
            {
                fIcon = BOOL.TRUE,
                hbmMask = maskBitmap,
                hbmColor = color,
            };
            HICON icon = CreateIconIndirect(&info);
            return icon != HICON.NULL
                ? icon
                : throw new InvalidOperationException($"CreateIconIndirect failed (error {Marshal.GetLastSystemError()}).");
        }
        finally
        {
            // CreateIconIndirect copies the bitmaps (Microsoft Learn, CreateIconIndirect).
            _ = DeleteObject(color);
            _ = DeleteObject(maskBitmap);
        }
    }

    /// <inheritdoc/>
    public bool Add(ushort id, int side, byte[] pixels, string toolTip)
    {
        HICON icon = CreateIcon(side, pixels);
        NOTIFYICONDATAW data = Data(id, icon, toolTip);
        if (Shell_NotifyIconW(NIM_ADD, &data) == BOOL.FALSE)
        {
            _ = DestroyIcon(icon);
            return false;
        }

        data.Anonymous.uVersion = NOTIFYICON_VERSION_4;
        if (Shell_NotifyIconW(NIM_SETVERSION, &data) == BOOL.FALSE)
        {
            // Without version 4 the callbacks are not the ones the window reads, so the icon is not kept.
            _ = Shell_NotifyIconW(NIM_DELETE, &data);
            _ = DestroyIcon(icon);
            return false;
        }

        Keep(id, icon);
        return true;
    }

    /// <inheritdoc/>
    public bool Modify(ushort id, int side, byte[] pixels, string toolTip)
    {
        HICON icon = CreateIcon(side, pixels);
        NOTIFYICONDATAW data = Data(id, icon, toolTip);
        if (Shell_NotifyIconW(NIM_MODIFY, &data) == BOOL.FALSE)
        {
            _ = DestroyIcon(icon);
            return false;
        }

        Keep(id, icon);
        return true;
    }

    /// <inheritdoc/>
    public void Delete(ushort id)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = id,
        };
        _ = Shell_NotifyIconW(NIM_DELETE, &data);
        Drop(id);
    }

    /// <summary>
    /// Gives the focus back to the notification area at the icon, as a menu that the keyboard opened and that closed without a
    /// choice does (Microsoft Learn, <c>Shell_NotifyIconW</c>, <c>NIM_SETFOCUS</c>).
    /// </summary>
    /// <param name="id">The icon's <c>uID</c>.</param>
    public void SetFocus(ushort id)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = id,
        };
        _ = Shell_NotifyIconW(NIM_SETFOCUS, &data);
    }

    private NOTIFYICONDATAW Data(ushort id, HICON icon, string toolTip)
    {
        ArgumentNullException.ThrowIfNull(toolTip);
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = id,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
            uCallbackMessage = callbackMessage,
            hIcon = icon,
        };

        // szTip holds 128 characters with the terminating null; the list cuts the tooltip to 127.
        Span<char> tip = MemoryMarshal.CreateSpan(ref data.szTip[0], TrayIconList.ToolTipLength + 1);
        ReadOnlySpan<char> text = toolTip.AsSpan(0, Math.Min(toolTip.Length, TrayIconList.ToolTipLength));
        text.CopyTo(tip);
        tip[text.Length] = '\0';
        return data;
    }

    private void Keep(ushort id, HICON icon)
    {
        Drop(id);
        _icons.Add(new Handle(id, icon));
    }

    // Destroys the handle kept for the ID, if there is one.
    private void Drop(ushort id)
    {
        for (int i = 0; i < _icons.Count; i++)
        {
            if (_icons[i].Id == id)
            {
                _ = DestroyIcon(_icons[i].Icon);
                _icons.RemoveAt(i);
                return;
            }
        }
    }

    private sealed class Handle(ushort id, HICON icon)
    {
        public ushort Id { get; } = id;

        public HICON Icon { get; } = icon;
    }
}
