using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The host's message-only windows: the loop's wake window and the clipboard's owner (design §6.0). The window is made on the UI
// thread and destroyed there, since a window belongs to the thread that made it.
[Collection(UiThreadGroup.Name)]
public sealed class MessageWindowTests(UiThreadFixture ui)
{
    // A class is the process's: no other code registers this name, and the one test that uses it runs once in its process.
    private const string ClassName = "XylemUI.Tests.MessageWindow";

    /// <summary>
    /// A class that is registered already, as an earlier call that registered it and then failed to make its window leaves it, is
    /// used as it is: the window is made (PR #937's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A class name of this test's own, registered by a first call whose window is then destroyed: the class stays registered
    ///   with no window, as after a failed <c>CreateWindowExW</c>.
    ///
    /// Steps:
    /// - Make a message-only window of the same class again.
    ///
    /// Expected:
    /// - Both calls give a window and an error of 0; the first window is destroyed, and the second exists.
    /// </remarks>
    [Fact]
    public void Create_ClassRegisteredAlready_MakesTheWindow() =>
        ui.Invoke(() =>
        {
            HWND first = MessageWindow.Create(ClassName, out int firstError);
            bool destroyed = DestroyWindow(first);

            HWND second = MessageWindow.Create(ClassName, out int secondError);
            try
            {
                Assert.NotEqual(HWND.NULL, first);
                Assert.Equal(0, firstError);
                Assert.True(destroyed);
                Assert.NotEqual(HWND.NULL, second);
                Assert.Equal(0, secondError);
                Assert.True(IsWindow(second));
            }
            finally
            {
                if (second != HWND.NULL)
                {
                    _ = DestroyWindow(second);
                }
            }
        });

    /// <summary>
    /// A loop's run whose wake window could not be made throws the system's error and keeps no window, so the next run tries
    /// again; the window made then is kept, and a later run makes none (design §6.0; PR #937's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slot of the test's own with no window, and a function that counts its calls, gives no window and error 8
    ///   (<c>ERROR_NOT_ENOUGH_MEMORY</c>) at the first, and a handle value of the test's own after (no window is made).
    ///
    /// Steps:
    /// - On the UI thread, ensure the window three times.
    ///
    /// Expected:
    /// - The first throws <see cref="System.ComponentModel.Win32Exception"/> with error 8 and leaves the slot empty; the second
    ///   and the third throw nothing; the function was called twice, and the slot keeps the handle.
    /// </remarks>
    [Fact]
    public void EnsureWindow_NotMade_ThrowsAndTheNextCallMakesIt() =>
        ui.Invoke(() =>
        {
            nint[] slot = [0];
            int made = 0;
            Func<(HWND Window, int Error)> create = () => ++made == 1 ? (HWND.NULL, 8) : ((HWND)0x1234, 0);

            Exception? first = Record.Exception(() => Win32MessageLoop.EnsureWindow(ref slot[0], create));
            nint keptAfterFirst = slot[0];
            Exception? second = Record.Exception(() => Win32MessageLoop.EnsureWindow(ref slot[0], create));
            Exception? third = Record.Exception(() => Win32MessageLoop.EnsureWindow(ref slot[0], create));

            var failure = Assert.IsType<System.ComponentModel.Win32Exception>(first);
            Assert.Equal(8, failure.NativeErrorCode);
            Assert.Equal(0, keptAfterFirst);
            Assert.Null(second);
            Assert.Null(third);
            Assert.Equal(2, made);
            Assert.Equal(0x1234, slot[0]);
        });
}
