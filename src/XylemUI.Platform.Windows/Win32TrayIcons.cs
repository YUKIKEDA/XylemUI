using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The app's tray icons on Windows (design §6.0.3, "トレイ"): each icon's picture, decoded on the decode queue's workers and fitted
/// to the small icon's size for the DPI of the hidden window's monitor (<see cref="TrayIconPixels"/>); its callbacks
/// (<see cref="TrayIconInput"/>); its menu (<see cref="Win32TrayMenu"/>); the icons added again at <c>TaskbarCreated</c>
/// (<see cref="TrayIconList"/>); and the picture for high contrast, which it swaps to and back as the OS's setting changes.
/// </summary>
/// <remarks>
/// An icon shows once its picture is decoded: the decode of a large image does not hold the UI thread, and the icon is not shown
/// first with no picture (作り手の選択).
/// </remarks>
internal sealed class Win32TrayIcons : IDisposable
{
    private readonly Win32SessionWindow _window;
    private readonly IPlatformSettings _settings;
    private readonly SynchronizationContext _context;
    private readonly Win32NotifyArea _area;
    private readonly TrayIconList _list;
    private readonly TrayIconInput _input = new();
    private readonly List<Icon> _icons = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32TrayIcons"/> class, which takes the hidden window's tray callbacks and
    /// <c>TaskbarCreated</c>.
    /// </summary>
    /// <param name="window">The host's hidden top-level window.</param>
    /// <param name="settings">The OS's settings, whose high contrast swaps the pictures.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or it has no synchronization context to
    /// post the decoded pictures to.</exception>
    [UiThreadOnly]
    public Win32TrayIcons(Win32SessionWindow window, IPlatformSettings settings)
    {
        UiThread.VerifyAccess();
        _window = window;
        _settings = settings;
        _context = SynchronizationContext.Current
            ?? throw new InvalidOperationException("The UI thread has no synchronization context for the tray icons' pictures.");
        _area = new Win32NotifyArea(window.Hwnd, Win32SessionWindow.TrayMessage);
        _list = new TrayIconList(_area);
        _input.Invoked = id => Find(id)?.Owner.Invoke();
        _input.OpenMenu = OpenMenu;
        window.TrayCallback = (id, trayEvent, x, y) => _input.Receive(id, trayEvent, x, y, Environment.TickCount64, GetDoubleClickTime());
        window.TaskbarCreated = TaskbarCreated;
        settings.Changed += SettingsChanged;
    }

    private bool HighContrast => _settings.Appearance.HighContrast;

    /// <summary>Shows an icon once its picture is decoded.</summary>
    /// <param name="owner">The icon.</param>
    /// <returns>The host's icon.</returns>
    [UiThreadOnly]
    public IPlatformTrayIcon Add(TrayIcon owner)
    {
        UiThread.VerifyAccess();
        var icon = new Icon(this, owner);
        _icons.Add(icon);
        icon.Load();
        return icon;
    }

    /// <summary>Removes every icon and lets go of the window's callbacks. A second call does nothing.</summary>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        foreach (Icon icon in _icons.ToArray())
        {
            icon.Remove();
        }

        _settings.Changed -= SettingsChanged;
        _window.TrayCallback = null;
        _window.TaskbarCreated = null;
    }

    // The side of a small icon for the DPI of the monitor of the hidden window, which is the primary one.
    private int Side() => GetSystemMetricsForDpi(SM.SM_CXSMICON, GetDpiForWindow(_window.Hwnd));

    // An app has a few icons: a search in order costs less than a dictionary, whose instance for ushort keys alone adds kilobytes
    // to the executable (PR #1912, the NativeAOT map).
    private Icon? Find(ushort id)
    {
        foreach (Icon icon in _icons)
        {
            if (icon.ListedAs(id))
            {
                return icon;
            }
        }

        return null;
    }

    private void OpenMenu(ushort id, int x, int y, bool keyboard)
    {
        if (Find(id) is not { } icon)
        {
            return;
        }

        if (icon.Owner.MakeMenu() is not { } items)
        {
            if (keyboard)
            {
                _area.SetFocus(id);
            }

            return;
        }

        Win32TrayMenu.Open(_window.Hwnd, icon.Owner.MenuScope, items, icon.Owner.CanDispatch, icon.Owner.Dispatch, x, y, keyboard, () =>
            _area.SetFocus(id)
        );
    }

    // Explorer made the taskbar again, or the primary monitor's DPI changed: every icon is added again, and one whose picture is
    // for another side is decoded again for the new one.
    private void TaskbarCreated()
    {
        _list.TaskbarCreated(Side());
        foreach (Icon icon in _icons.ToArray())
        {
            icon.Load();
        }
    }

    private void SettingsChanged(PlatformSettingsChanges changes)
    {
        if ((changes & PlatformSettingsChanges.Appearance) == 0)
        {
            return;
        }

        foreach (Icon icon in _icons.ToArray())
        {
            icon.Load();
        }
    }

    // One icon: the picture it shows, decoded for a side, and whether the list has it.
    private sealed class Icon(Win32TrayIcons tray, TrayIcon owner) : IPlatformTrayIcon
    {
        private ushort _id;

        // Whether the list holds the icon under the ID.
        public bool ListedAs(ushort id) => _listed && _id == id;

        private bool _listed;
        private bool _removed;
        private int _decodes;
        private byte[]? _square;
        private int _side;
        private ImageSource? _source;

        public TrayIcon Owner => owner;

        public bool IsAdded => _listed && tray._list.IsHeld(_id);

        private ImageSource Wanted => tray.HighContrast && owner.HighContrastIcon is { } contrast ? contrast : owner.Icon;

        public void Changed() => Load();

        public void Remove()
        {
            if (_removed)
            {
                return;
            }

            _removed = true;
            _ = tray._icons.Remove(this);
            if (_listed)
            {
                tray._list.Remove(_id);
            }
        }

        // Shows the picture the icon wants for the side now, decoding it first when the one it has is another.
        public void Load()
        {
            if (_removed)
            {
                return;
            }

            int side = tray.Side();
            ImageSource source = Wanted;
            if (_square is not null && _side == side && source.Equals(_source))
            {
                Show();
                return;
            }

            Decode(source, side, byHeight: false, ++_decodes);
        }

        private void Decode(ImageSource source, int side, bool byHeight, int decode) =>
            ImageDecodeQueue.Enqueue(
                new ImageRequest(source, byHeight ? 0 : side, byHeight ? side : 0, tray._context, request => Decoded(request, side, byHeight, decode))
            );

        // On the UI thread. A later decode, or the icon's removal, makes this one's result stale. The first read keeps the image's
        // ratio at the square's width; a tall image is read again at its height.
        private void Decoded(ImageRequest request, int side, bool byHeight, int decode)
        {
            ImageResult result = request.Result;
            result.Frames?.Dispose();
            if (_removed || decode != _decodes)
            {
                return;
            }

            if (result.Pixels is not null && result.Height > side && !byHeight)
            {
                Decode(request.Source, side, byHeight: true, decode);
                return;
            }

            // An image that could not be read shows as a transparent square, so that the icon still has its tooltip and menu.
            _square =
                result.Pixels is { } pixels && result.Width <= side && result.Height <= side
                    ? TrayIconPixels.Square(pixels, result.Width, result.Height, side)
                    : new byte[side * side * 4];
            (_side, _source) = (side, request.Source);
            Show();
        }

        private void Show()
        {
            if (_listed)
            {
                tray._list.Change(_id, null, _side, owner.ToolTip);
                return;
            }

            _id = tray._list.Add(Picture, _side, owner.ToolTip);
            _listed = true;
        }

        // The picture for a side: the decoded one, or a transparent square until the one for a new side is decoded.
        private byte[] Picture(int side) => side == _side && _square is { } square ? square : new byte[side * side * 4];
    }
}
