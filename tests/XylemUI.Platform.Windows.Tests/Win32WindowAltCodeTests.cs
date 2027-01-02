using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The character Windows makes when Alt is released after keys of the numeric keypad (an Alt code), through the message loop's own
// steps: a key down goes to the window before TranslateMessage, and a stopped one is neither translated nor dispatched.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32WindowAltCodeTests(UiThreadFixture ui)
{
    private const ushort VkMenu = 0x12;
    private const ushort VkDown = 0x28;
    private const ushort VkNumpad2 = 0x62;
    private const ushort VkA = 0x41;

    /// <summary>
    /// The text that reaches a window when Alt is held over the Down arrow, which the window stops, with and without the extended
    /// bit (the arrow key, and the numeric keypad's 2 with Num Lock off), and over the keypad's 2, which it does not stop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window in the foreground, with the keyboard's focus, whose key handler stops Down and lets the other keys through,
    ///   and whose text handler records the text; the messages go through the message loop's steps.
    ///
    /// Steps:
    /// - With SendInput: Alt down, Down down and up with the extended bit, Alt up; then the same without the extended bit; then Alt
    ///   down, the keypad's 2 down and up, Alt up; then A down and up. Pump the messages after each.
    ///
    /// Expected:
    /// - No text for the two stopped Downs; a character for the keypad's 2 that no handler stopped (an Alt code typed on purpose);
    ///   "a" for A.
    /// </remarks>
    [Fact]
    public void AltCode_AfterAStoppedKey_DoesNotReachTheWindow() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("altcode", 200, 100);
            window.KeyInputReceived = (in KeyInput input) => input.Key == XylemUI.Key.Down;
            var texts = new List<string>();
            window.TextInputReceived = (in TextInput input) =>
            {
                texts.Add(input.Text);
                return true;
            };
            window.Show();
            BringToFront(window.Hwnd);

            var found = new List<string>();
            ushort[][] cases =
            [
                [VkMenu, VkDown],
                [VkMenu, VkDown | 0x8000],
                [VkMenu, VkNumpad2],
                [VkA],
            ];
            foreach (ushort[] keys in cases)
            {
                texts.Clear();
                Press(keys);
                Pump(window);
                found.Add(string.Join("|", texts.Select(static text => string.Join(' ', text.Select(static c => $"U+{(int)c:X4}")))));
            }

            Assert.True(
                found[0].Length == 0 && found[1].Length == 0 && found[2].Length > 0 && found[3] == "U+0061",
                $"Alt+Down extended: [{found[0]}]; Alt+Down not extended: [{found[1]}]; Alt+keypad 2: [{found[2]}]; A: [{found[3]}]"
            );
        });

    // Presses the keys in order and lets them go in the reverse order; a key with 0x8000 goes without the extended bit.
    private static void Press(ushort[] keys)
    {
        var inputs = new INPUT[keys.Length * 2];
        for (int i = 0; i < keys.Length; i++)
        {
            inputs[i] = Key(keys[i], up: false);
            inputs[^(i + 1)] = Key(keys[i], up: true);
        }

        fixed (INPUT* first = inputs)
        {
            Assert.Equal((uint)inputs.Length, SendInput((uint)inputs.Length, first, sizeof(INPUT)));
        }
    }

    private static INPUT Key(ushort key, bool up)
    {
        ushort virtualKey = (ushort)(key & 0x7FFF);
        bool extended = virtualKey == VkDown && (key & 0x8000) == 0;
        var input = new INPUT { type = INPUT.INPUT_KEYBOARD };
        input.ki.wVk = virtualKey;
        input.ki.wScan = (ushort)MapVirtualKeyW(virtualKey, MAPVK_VK_TO_VSC);
        input.ki.dwFlags = (up ? KEYEVENTF_KEYUP : 0u) | (extended ? KEYEVENTF_EXTENDEDKEY : 0u);
        return input;
    }

    // The message loop's steps (Win32MessageLoop.RunLoop), until no message came for 300 ms.
    private static void Pump(Win32Window window)
    {
        MSG message;
        long quiet = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(quiet).TotalMilliseconds < 300)
        {
            if (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE) == BOOL.FALSE)
            {
                Thread.Sleep(10);
                continue;
            }

            quiet = Stopwatch.GetTimestamp();
            if (Win32Window.DeliverKeyBeforeTranslate(&message))
            {
                continue;
            }

            _ = TranslateMessage(&message);
            Win32Window.ForgetAltCode(&message);
            _ = DispatchMessageW(&message);
        }

        Assert.True(window.IsAlive);
    }

    // SetForegroundWindow works for the thread that the foreground lock lets through: this one joins the input of the foreground
    // window's thread first (as the NVDA runs do, NvdaRun.BringToFront).
    private static void BringToFront(HWND hwnd)
    {
        for (int i = 0; i < 20 && GetForegroundWindow() != hwnd; i++)
        {
            uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), null);
            uint self = GetCurrentThreadId();
            bool attached = foreground != 0 && foreground != self && AttachThreadInput(self, foreground, true);
            try
            {
                _ = BringWindowToTop(hwnd);
                _ = SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attached)
                {
                    _ = AttachThreadInput(self, foreground, false);
                }
            }

            Thread.Sleep(100);
        }

        Assert.True(GetForegroundWindow() == hwnd, "The window could not be brought to the foreground.");
    }
}
