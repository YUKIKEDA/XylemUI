using System.Numerics;
using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// What a drag between two windows of the app asks of Windows (row MW1, design §6.0.1, "窓をまたぐドラッグ"): the app's window in front at
// a point of the screen, and OLE's drag that comes over another window of the app.
public sealed unsafe partial class Win32PlatformWindowTests
{
    private const uint PlaceFlags = SWP.SWP_NOSIZE | SWP.SWP_NOACTIVATE | SWP.SWP_SHOWWINDOW;

    // What NoteOwnDrag gives a window of the app, and what it saw.
    private static Win32Window? _dragOver;
    private static Recorder? _dragCalls;

    /// <summary>
    /// The app's window at a point is the one the user sees in front there, a disabled one too, which <c>WindowFromPoint</c> passes over;
    /// a hidden window is at no point, and a closed one is forgotten.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of a host at the same place, above every other window of the desktop.
    ///
    /// Steps:
    /// - Read the window at the place with the second in front; with the second disabled; with the first in front of the disabled second;
    ///   with the second hidden and the first disabled; and once the first is disposed.
    ///
    /// Expected:
    /// - The second, the second, the first, the first, none.
    /// </remarks>
    [Fact]
    public void WindowAt_GivesTheWindowInFront_ADisabledOneToo() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new AnimatedWindow(app, "first");
            using var second = new AnimatedWindow(app, "second");
            Place(first.Window.Window, 100, 100);
            Place(second.Window.Window, 100, 100);
            PutBehind(first.Window.Window, second.Window.Window);
            Vector2 point = first.Window.ClientToScreen(new Vector2(50, 50));
            var found = new List<string>();
            var stacks = new StringBuilder();
            Note();

            second.Window.SetEnabled(false);
            Note();
            PutBehind(second.Window.Window, first.Window.Window);
            Note();
            _ = ShowWindow(second.Window.Window.Hwnd, SW.SW_HIDE);
            first.Window.SetEnabled(false);
            Note();
            first.Dispose();
            Note();

            string[] expected = ["second", "second", "first", "first", "none"];
            Assert.True(found.SequenceEqual(expected), $"{string.Join(", ", found)}; the windows at the point, from the front:{stacks}");
            Assert.Equal(new Vector2(50, 50), second.Window.ScreenToClient(second.Window.ClientToScreen(new Vector2(50, 50))));

            void Note()
            {
                WindowCore? core = app.WindowAt(point);
                found.Add(
                    core == first.Core ? "first"
                    : core == second.Core ? "second"
                    : "none"
                );
                _ = stacks.Append('\n').Append(found.Count).Append(':');
                AppendStack(stacks, point);
            }
        });

    /// <summary>
    /// The data object of a drag the app handed to the OS is known as the app's own by any of its windows while that drag runs; after it,
    /// and for a data object without the mark, the window takes the file as a drop from the OS.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows; what runs the OS's drag is replaced by one that brings the data object over the second window, as OLE does. The
    ///   object is kept for after the drag.
    ///
    /// Steps:
    /// - Hand a drag of a file from the first window to the OS; then bring the same object over the second window again, and one that no
    ///   drag of the app made.
    ///
    /// Expected:
    /// - "return" during the drag; "enter" of the file for the two after it.
    /// </remarks>
    [Fact]
    public void OwnDrag_IsKnownWhileItRuns() =>
        ui.Invoke(() =>
        {
            delegate* managed<IDataObject*, IDropSource*, uint, uint*, int> runner = Win32Window.DragRunner;
            using var first = new Win32Window("first", 200, 100);
            using var second = new Win32Window("second", 200, 100);
            var calls = new Recorder();
            second.ExternalDrops = calls;
            (_dragOver, _dragCalls) = (second, calls);
            IDataObject* other = Win32Window.CreateDataObject(new ExternalDragData([@"C:\x"], null));
            try
            {
                Win32Window.DragRunner = &NoteOwnDrag;
                _ = first.StartExternalDrag(new ExternalDragData([@"C:\x"], null), DragEffects.Copy);
                Assert.True(calls.Kept != 0);
                _ = second.DropEnter((IDataObject*)calls.Kept, 0, default, (uint)DragEffects.Copy);
                _ = second.DropEnter(other, 0, default, (uint)DragEffects.Copy);

                Assert.Equal(["return", @"enter C:\x", @"enter C:\x"], calls.Names);
            }
            finally
            {
                Win32Window.DragRunner = runner;
                var kept = (IDataObject*)calls.Kept;
                Com.Release(ref kept);
                Com.Release(ref other);
                (_dragOver, _dragCalls) = (null, null);
            }
        });

    /// <summary>
    /// A drag that OLE runs, from one window of the app to another, reaches the other window as the app's own, and OLE gives back the
    /// effect it chose.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host, which initializes OLE on the thread. Two windows next to each other, above every other window of the desktop; the
    ///   pointer's left button is down over the first, and the thread has read it, as when a drag begins from the button's moves. The
    ///   second takes everything with Move. A desktop that takes input.
    ///
    /// Steps:
    /// - Hand a drag of a file from the first window to OLE. Meanwhile another thread moves the pointer into the second window and
    ///   releases the button there.
    ///
    /// Expected:
    /// - The second window's calls begin with "return" and end with "drop", with no "enter" of a file. The drag's effect is Move.
    /// </remarks>
    [Fact]
    [Trait("Category", "OsTiming")]
    public void OleDrag_BetweenTwoWindows_ComesBackAsTheAppsOwn() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new Win32Window("first", 200, 100);
            using var second = new Win32Window("second", 200, 100);
            var calls = new Recorder();
            second.ExternalDrops = calls;
            Place(first, 100, 100);
            Place(second, 500, 100);
            Vector2 from = first.ToScreen(new Vector2(50, 40));
            Vector2 to = second.ToScreen(new Vector2(50, 40));
            Assert.True(SetCursorPos((int)from.X, (int)from.Y));
            Button(MOUSEEVENTF.MOUSEEVENTF_LEFTDOWN);

            // OLE ends a drag whose button is up in the state of the thread's queue, which changes as the thread reads the message.
            PumpUntil(static () => GetKeyState(VK.VK_LBUTTON) < 0, TimeSpan.FromSeconds(10));
            bool pressed = GetKeyState(VK.VK_LBUTTON) < 0;
            var mover = new Thread(() =>
            {
                // OLE's loop takes each step; the last ones are inside the second window.
                for (int step = 1; step <= 20; step++)
                {
                    Thread.Sleep(20);
                    Vector2 at = Vector2.Lerp(from, to, Math.Min(step / 15f, 1));
                    _ = SetCursorPos((int)at.X, (int)at.Y);
                }

                Thread.Sleep(100);
                Button(MOUSEEVENTF.MOUSEEVENTF_LEFTUP);
            });
            mover.Start();
            DragEffects effect;
            try
            {
                effect = first.StartExternalDrag(new ExternalDragData([@"C:\x"], null), DragEffects.Move);
            }
            finally
            {
                mover.Join();
            }

            Assert.True(pressed);
            Assert.Equal(["return", "drop"], calls.Names.Where(static name => name != "over"));
            Assert.Equal(DragEffects.Move, effect);
        });

    // Shows a window at a place of the screen, above every other window, without activating it. HWND_NOTOPMOST comes first: after a test
    // of the class that sent WM_ACTIVATE, the HWND_TOPMOST of the next test's first window succeeds and changes nothing, however often it
    // is repeated, until the window was given HWND_NOTOPMOST (seen on the CI's Windows; the runner's terminal then stays in front).
    private static void Place(Win32Window window, int x, int y)
    {
        Assert.True(SetWindowPos(window.Hwnd, HWND.HWND_NOTOPMOST, x, y, 0, 0, SWP.SWP_NOSIZE | SWP.SWP_NOACTIVATE));
        Assert.True(SetWindowPos(window.Hwnd, HWND.HWND_TOPMOST, x, y, 0, 0, PlaceFlags));
        Assert.True((GetWindowLongPtrW(window.Hwnd, GWL.GWL_EXSTYLE) & WS.WS_EX_TOPMOST) != 0, "The window did not become topmost.");
    }

    // Puts a window behind another one, and reads that it is there. The order of two windows of a test is set with this and not by
    // giving the front one HWND_TOPMOST again: on the CI's Windows such a call succeeded once and left the other window in front.
    private static void PutBehind(Win32Window window, Win32Window front)
    {
        Assert.True(SetWindowPos(window.Hwnd, front.Hwnd, 0, 0, 0, 0, SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOACTIVATE));
        HWND behind = GetWindow(front.Hwnd, GW_HWNDNEXT);
        while (behind != HWND.NULL && behind != window.Hwnd)
        {
            behind = GetWindow(behind, GW_HWNDNEXT);
        }

        var stack = new StringBuilder();
        AppendStack(stack, front.ToScreen(new Vector2(50, 50)));
        Assert.True(behind == window.Hwnd, $"The window is not behind the other one; the windows there, from the front:{stack}");
    }

    // The shown windows at a point of the screen, from the front to the back, with what decides which one a drag is over: the desktop of
    // the runner is not the test's, so a failure says what was on it.
    private static void AppendStack(StringBuilder text, Vector2 at)
    {
        var point = new POINT { x = (int)at.X, y = (int)at.Y };
        HWND hit = GetAncestor(WindowFromPoint(point), GA.GA_ROOT);
        char* name = stackalloc char[64];
        for (HWND hwnd = GetTopWindow(HWND.NULL); hwnd != HWND.NULL; hwnd = GetWindow(hwnd, GW_HWNDNEXT))
        {
            RECT rect;
            if (!IsWindowVisible(hwnd) || !GetWindowRect(hwnd, &rect) || !PtInRect(&rect, point))
            {
                continue;
            }

            uint cloaked = 0;
            _ = DwmGetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint));
            uint process;
            _ = GetWindowThreadProcessId(hwnd, &process);
            int length = process == Environment.ProcessId ? GetWindowTextW(hwnd, name, 64) : GetClassNameW(hwnd, name, 64);
            _ = text.Append(' ').Append(name, length);
            _ = text.Append((GetWindowLongPtrW(hwnd, GWL.GWL_EXSTYLE) & WS.WS_EX_TOPMOST) != 0 ? " topmost" : string.Empty);
            _ = text.Append(IsWindowEnabled(hwnd) ? string.Empty : " disabled").Append(cloaked != 0 ? " cloaked" : string.Empty);
            _ = text.Append(hwnd == hit ? " hit;" : ";");
        }
    }

    private static void Button(uint flags)
    {
        var input = new INPUT { type = INPUT.INPUT_MOUSE };
        input.mi.dwFlags = flags;
        _ = SendInput(1, &input, sizeof(INPUT));
    }

    private static int NoteOwnDrag(IDataObject* data, IDropSource* source, uint allowed, uint* effect)
    {
        _ = data->AddRef();
        _dragCalls!.Kept = (nint)data;
        *effect = _dragOver!.DropEnter(data, 0, default, allowed);
        _dragOver.DropLeave();
        return Ole.DragDropCancel;
    }

    // The names of the calls of a drop target that takes everything with Move; the leaves are not noted.
    private sealed class Recorder : IExternalDropTarget
    {
        public List<string> Names { get; } = [];

        // The data object of the drag, with a reference of its own.
        public nint Kept { get; set; }

        public DragEffects DropEnter(object value, int x, int y, DragEffects allowed, KeyModifiers modifiers) =>
            Note("enter " + string.Join('|', ((DroppedFiles)value).Paths));

        public DragEffects DropReturn(int x, int y, KeyModifiers modifiers) => Note("return");

        public DragEffects DropOver(int x, int y, KeyModifiers modifiers) => Note("over");

        public void DropLeave() { }

        public DragEffects Drop(int x, int y, KeyModifiers modifiers) => Note("drop");

        public DragEffects? DropOnNativeView(NativeViewDropKind kind, nint data, int keyState, int x, int y, DragEffects allowed) => null;

        private DragEffects Note(string name)
        {
            Names.Add(name);
            return DragEffects.Move;
        }
    }
}
