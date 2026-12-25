namespace XylemUI.Platform.Windows;

/// <summary>
/// What the tray asks of the notification area: <c>Shell_NotifyIconW</c> with <c>NIM_ADD</c> and <c>NIM_SETVERSION</c>,
/// <c>NIM_MODIFY</c>, and <c>NIM_DELETE</c> (design §6.0.3, "トレイ", "Win32"). The tests give one that records the calls.
/// </summary>
internal interface INotifyArea
{
    /// <summary>Adds the icon and sets its version to <c>NOTIFYICON_VERSION_4</c>, as each <c>NIM_ADD</c> needs.</summary>
    /// <param name="id">The icon's <c>uID</c>.</param>
    /// <param name="side">The side of the icon's square, for the DPI of the primary monitor.</param>
    /// <param name="pixels">The icon's pixels: <paramref name="side"/> by <paramref name="side"/>, BGRA with straight alpha.</param>
    /// <param name="toolTip">The tooltip, at most 127 characters.</param>
    /// <returns><see langword="true"/> when the notification area took the icon.</returns>
    bool Add(ushort id, int side, byte[] pixels, string toolTip);

    /// <summary>Changes the icon's picture or tooltip.</summary>
    /// <param name="id">The icon's <c>uID</c>.</param>
    /// <param name="side">The side of the icon's square.</param>
    /// <param name="pixels">The icon's pixels, as <see cref="Add"/> takes them.</param>
    /// <param name="toolTip">The tooltip, at most 127 characters.</param>
    /// <returns><see langword="true"/> when the notification area took the change.</returns>
    bool Modify(ushort id, int side, byte[] pixels, string toolTip);

    /// <summary>Removes the icon.</summary>
    /// <param name="id">The icon's <c>uID</c>.</param>
    void Delete(ushort id);
}

/// <summary>
/// The app's tray icons and whether the notification area holds each (design §6.0.3, "トレイ"). Each icon has a <c>uID</c> of its
/// own, counted from 1 in the app; version 4 keeps an icon's ID to 16 bits (Microsoft Learn, <c>NOTIFYICONDATAW</c>), so an ID is
/// not used again while its icon is there. When Explorer makes the taskbar again, and on Windows 10 when the primary monitor's DPI
/// changes, it sends <c>TaskbarCreated</c>, after which every icon added before is gone and is added again (Microsoft Learn, "The
/// Taskbar"). An icon that the notification area did not take is kept and added at the next <c>TaskbarCreated</c>. A call that
/// fails may still have left the icon there, so a removed icon is always deleted; a delete of an icon that is not there does
/// nothing.
/// </summary>
/// <param name="area">The notification area.</param>
internal sealed class TrayIconList(INotifyArea area)
{
    /// <summary>The length of the tooltip <c>szTip</c> holds before its terminating null.</summary>
    public const int ToolTipLength = 127;

    // In the order the app added them, searched in order: an app has a few icons, and a dictionary and a sort by ushort keys add
    // their own generic code to the executable, about 22 KB (PR #1912, the NativeAOT map).
    private readonly List<Entry> _icons = [];
    private ushort _lastId;

    /// <summary>Gets the number of icons the app has, held by the notification area or not.</summary>
    public int Count => _icons.Count;

    /// <summary>Returns the tooltip as <c>szTip</c> takes it: cut at <see cref="ToolTipLength"/> characters.</summary>
    /// <param name="toolTip">The tooltip.</param>
    /// <returns>The text given to the notification area.</returns>
    public static string Cut(string toolTip)
    {
        ArgumentNullException.ThrowIfNull(toolTip);
        if (toolTip.Length <= ToolTipLength)
        {
            return toolTip;
        }

        // A surrogate pair is not split: the cut text ends before its first half.
        int length = char.IsHighSurrogate(toolTip[ToolTipLength - 1]) ? ToolTipLength - 1 : ToolTipLength;
        return toolTip[..length];
    }

    /// <summary>Adds an icon and gives it to the notification area.</summary>
    /// <param name="picture">What makes the icon's pixels for a side (<see cref="TrayIconPixels"/>), called again at each DPI.</param>
    /// <param name="side">The side of the icon's square.</param>
    /// <param name="toolTip">The tooltip.</param>
    /// <returns>The icon's ID.</returns>
    /// <exception cref="InvalidOperationException">The app has 65,535 icons.</exception>
    public ushort Add(Func<int, byte[]> picture, int side, string toolTip)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ushort id = NextId();
        var entry = new Entry(id, picture, Cut(toolTip));
        _icons.Add(entry);
        entry.Held = area.Add(id, side, picture(side), entry.ToolTip);
        return id;
    }

    /// <summary>Returns whether the notification area holds the icon now.</summary>
    /// <param name="id">The icon's ID.</param>
    /// <returns><see langword="true"/> when the icon was taken and not lost since.</returns>
    public bool IsHeld(ushort id) => Find(id) is { Held: true };

    /// <summary>
    /// Changes an icon's picture or tooltip. An icon the notification area does not hold, or whose change it refused, keeps the
    /// change for the next time it is added; a refused change leaves the icon held, as it was.
    /// </summary>
    /// <param name="id">The icon's ID.</param>
    /// <param name="picture">What makes the icon's pixels now; null keeps the one it has.</param>
    /// <param name="side">The side of the icon's square.</param>
    /// <param name="toolTip">The tooltip.</param>
    public void Change(ushort id, Func<int, byte[]>? picture, int side, string toolTip)
    {
        Entry entry = Find(id) ?? throw new KeyNotFoundException($"No tray icon has the ID {id}.");
        entry.Picture = picture ?? entry.Picture;
        entry.ToolTip = Cut(toolTip);
        if (entry.Held)
        {
            _ = area.Modify(id, side, entry.Picture(side), entry.ToolTip);
        }
    }

    /// <summary>Removes an icon, held or not; an ID that is not there does nothing.</summary>
    /// <param name="id">The icon's ID.</param>
    public void Remove(ushort id)
    {
        if (Find(id) is { } entry)
        {
            _ = _icons.Remove(entry);
            area.Delete(id);
        }
    }

    /// <summary>
    /// Adds every icon again after <c>TaskbarCreated</c>, in the order the app added them, at the side for the primary monitor's
    /// DPI now. Each is deleted first: after a change of the primary monitor's DPI the notification area may still hold it, and an
    /// add of an ID it holds fails. Chromium does the same (<c>StatusIconWin::ResetIcon</c>, NIM_DELETE and then NIM_ADD).
    /// </summary>
    /// <param name="side">The side of the icons' square.</param>
    public void TaskbarCreated(int side)
    {
        foreach (Entry entry in _icons)
        {
            area.Delete(entry.Id);
            entry.Held = area.Add(entry.Id, side, entry.Picture(side), entry.ToolTip);
        }
    }

    /// <summary>Removes every icon, as the app ends.</summary>
    public void RemoveAll()
    {
        while (_icons.Count > 0)
        {
            Remove(_icons[0].Id);
        }
    }

    // The next ID after the last, from 1, skipping the IDs of icons still there.
    private ushort NextId()
    {
        if (_icons.Count == ushort.MaxValue)
        {
            throw new InvalidOperationException("The app has 65,535 tray icons, the most version 4 of the notification area tells apart.");
        }

        _lastId = Following(_lastId);
        while (Find(_lastId) is not null)
        {
            _lastId = Following(_lastId);
        }

        return _lastId;
    }

    private static ushort Following(ushort id) => id == ushort.MaxValue ? (ushort)1 : (ushort)(id + 1);

    private Entry? Find(ushort id)
    {
        foreach (Entry entry in _icons)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    private sealed class Entry(ushort id, Func<int, byte[]> picture, string toolTip)
    {
        public ushort Id { get; } = id;

        public Func<int, byte[]> Picture { get; set; } = picture;

        public string ToolTip { get; set; } = toolTip;

        public bool Held { get; set; }
    }
}
