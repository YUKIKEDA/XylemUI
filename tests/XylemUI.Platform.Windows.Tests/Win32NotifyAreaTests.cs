using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The tray's calls to Windows (row D6, design §6.0.3, "トレイ", "Win32"): the icon made from its pixels, the icon added to the
// notification area and removed, and the hidden window passing on the tray's messages. The tests that add an icon remove it before
// they end; whether it was shown is not looked at, only what the calls return (design §6.0.3, "確かめ方").
[Collection(UiThreadGroup.Name)]
public sealed class Win32NotifyAreaTests(UiThreadFixture ui)
{
    /// <summary>
    /// An icon made from a square of pixels has a 32-bit color bitmap of the square's size (design §6.0.3, "DPI とハイコントラスト");
    /// pixels that are not the square's size are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make an icon from 24 by 24 half-transparent red pixels; read its color bitmap with <c>GetIconInfo</c> and
    ///   <c>GetObjectW</c>. Make one from 23 by 24 pixels.
    ///
    /// Expected:
    /// - The color bitmap is 24 by 24 with 32 bits per pixel.
    /// - The second throws <see cref="ArgumentException"/>.
    /// </remarks>
    [Fact]
    public unsafe void CreateIcon_HasTheSquaresColorBitmap()
    {
        byte[] pixels = new byte[24 * 24 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = 255;
            pixels[i + 3] = 128;
        }

        HICON icon = Win32NotifyArea.CreateIcon(24, pixels);
        BITMAP color;
        try
        {
            ICONINFO info;
            Assert.NotEqual(BOOL.FALSE, GetIconInfo(icon, &info));
            _ = GetObjectW(info.hbmColor, sizeof(BITMAP), &color);
            _ = DeleteObject(info.hbmColor);
            _ = DeleteObject(info.hbmMask);
        }
        finally
        {
            _ = DestroyIcon(icon);
        }

        Assert.Equal((24, 24, 32), (color.bmWidth, color.bmHeight, (int)color.bmBitsPixel));
        Assert.Throws<ArgumentException>(() => Win32NotifyArea.CreateIcon(24, new byte[23 * 24 * 4]));
    }

    /// <summary>
    /// The notification area takes an icon, a change to it, and its removal, with the hidden window as its window (design §6.0.3,
    /// "トレイ", "Win32"); a change to an icon it does not hold is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread and a notification area on it. Runs on CI only: it adds an icon to the notification area
    ///   of the machine, and removes it before it ends.
    ///
    /// Steps:
    /// - Add icon 1 at 16; change its picture and tooltip; change icon 2, which was never added; remove icon 1.
    ///
    /// Expected:
    /// - The add and the change of icon 1 return true and the area holds 1 icon; the change of icon 2 returns false.
    /// - After the removal the area holds no icon.
    /// </remarks>
    [Fact]
    public void AddModifyDelete_GoToTheNotificationArea() =>
        ui.Invoke(() =>
        {
            using var window = new Win32SessionWindow();
            var area = new Win32NotifyArea(window.Hwnd, Win32SessionWindow.TrayMessage);
            byte[] pixels = new byte[16 * 16 * 4];
            bool added = false;
            try
            {
                added = area.Add(1, 16, pixels, "XylemUI test icon");
                bool changed = area.Modify(1, 16, pixels, "XylemUI test icon, changed");
                bool other = area.Modify(2, 16, pixels, "Never added");
                int held = area.Count;

                Assert.True(added);
                Assert.True(changed);
                Assert.False(other);
                Assert.Equal(1, held);
            }
            finally
            {
                area.Delete(1);
            }

            Assert.Equal(0, area.Count);
        });

    /// <summary>
    /// The hidden window calls its handlers for <c>TaskbarCreated</c> and for a tray callback, with version 4's icon ID, event, and
    /// point (design §6.0.3, "キー操作", "DPI とハイコントラスト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A session window on the UI thread with both handlers set.
    ///
    /// Steps:
    /// - Send its <c>TaskbarCreated</c> message to it alone. Send the tray message with icon 3, <c>WM_CONTEXTMENU</c>, and the
    ///   point (-5, 700).
    ///
    /// Expected:
    /// - The message is registered (not 0) and its handler ran once.
    /// - The callback saw 3, <c>WM_CONTEXTMENU</c>, -5, and 700.
    /// </remarks>
    [Fact]
    public void SessionWindow_PassesOnTheTraysMessages() =>
        ui.Invoke(() =>
        {
            using var window = new Win32SessionWindow();
            int created = 0;
            (ushort Id, uint Event, int X, int Y) seen = default;
            window.TaskbarCreated = () => created++;
            window.TrayCallback = (id, e, x, y) => seen = (id, e, x, y);

            _ = SendMessageW(window.Hwnd, window.TaskbarCreatedMessage, 0, 0);
            nuint point = (700u << 16) | 0xFFFBu; // 0xFFFB is -5 in the low word.
            _ = SendMessageW(window.Hwnd, Win32SessionWindow.TrayMessage, point, (nint)((3 << 16) | WM.WM_CONTEXTMENU));

            Assert.NotEqual(0u, window.TaskbarCreatedMessage);
            Assert.Equal(1, created);
            Assert.Equal(((ushort)3, (uint)WM.WM_CONTEXTMENU, -5, 700), seen);
        });
}
