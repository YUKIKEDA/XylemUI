using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The tray icons in the real notification area (row D6, design §6.0.3, "トレイ"): an icon is shown once its picture is decoded,
// and comes back when the taskbar is made again. It runs in CI only, since it shows a real icon in the notification area; each
// test removes the icons it adds.
[Collection(UiThreadGroup.Name)]
public sealed class Win32TrayIconsTests(UiThreadFixture ui)
{
    /// <summary>
    /// An icon is added to the notification area once its picture is decoded off the UI thread, stays added when the taskbar is
    /// made again, and is gone after its removal (design §6.0.3, "Win32" and "DPI とハイコントラスト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The platform app on the UI thread and a 32 by 32 bitmap as the icon's picture.
    ///
    /// Steps:
    /// - Add the icon; run the loop until it is added; send <c>TaskbarCreated</c> to the hidden window; remove the icon.
    ///
    /// Expected:
    /// - It is added before the watchdog expires and the loop ran in between (the picture was decoded later than the add).
    /// - After <c>TaskbarCreated</c>, it is still added; after the removal, it is not.
    /// </remarks>
    [Fact]
    public void Icon_IsAddedOnceDecoded_AndAgainWhenTheTaskbarIsMade() =>
        ui.Invoke(() =>
        {
            using var core = new AppCore("Win32TrayIconsTests");
            using var app = new Win32PlatformApp();
            var owner = new TrayIcon(core, new TrayIconOptions(ImageSource.FromBytes(Bitmap(32)), "XylemUI test"));
            IPlatformTrayIcon icon = app.AddTrayIcon(owner);
            bool addedAtOnce = icon.IsAdded;
            using var watchdog = new LoopWatchdog();
            using var ticker = new WakeTicker(TimeSpan.FromMilliseconds(20));
            try
            {
                LoopTestHelpers.RunLoop(watchdog, () => icon.IsAdded, static () => { });
                bool expired = watchdog.Expired;
                Win32SessionWindow window = Win32SessionWindow.Current!;
                _ = SendMessageW(window.Hwnd, window.TaskbarCreatedMessage, 0, 0);
                bool addedAgain = icon.IsAdded;

                Assert.False(addedAtOnce);
                Assert.False(expired);
                Assert.True(addedAgain);
            }
            finally
            {
                icon.Remove();
            }

            Assert.False(icon.IsAdded);
        });

    // A 32-bit bottom-up BMP of side by side opaque blue pixels.
    private static byte[] Bitmap(int side)
    {
        int pixels = side * side * 4;
        var bytes = new byte[54 + pixels];
        var span = bytes.AsSpan();
        span[0] = (byte)'B';
        span[1] = (byte)'M';
        _ = BitConverter.TryWriteBytes(span[2..], bytes.Length);
        _ = BitConverter.TryWriteBytes(span[10..], 54);
        _ = BitConverter.TryWriteBytes(span[14..], 40);
        _ = BitConverter.TryWriteBytes(span[18..], side);
        _ = BitConverter.TryWriteBytes(span[22..], side);
        _ = BitConverter.TryWriteBytes(span[26..], (short)1);
        _ = BitConverter.TryWriteBytes(span[28..], (short)32);
        _ = BitConverter.TryWriteBytes(span[34..], pixels);
        for (int i = 54; i < bytes.Length; i += 4)
        {
            bytes[i] = 255;
            bytes[i + 3] = 255;
        }

        return bytes;
    }
}
