using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The tray's parts that need no OS call (row D6, design §6.0.3, "トレイ"): the icon's pixels at each scale, and the list of icons
// through TaskbarCreated and an icon the notification area did not take, and what the icon's callbacks call.
public sealed class TrayIconTests
{
    /// <summary>
    /// The image is read with its longer side at the square's side and its ratio kept, at the small icon's side for 100, 125, 150,
    /// and 200 percent (design §6.0.3, "DPI とハイコントラスト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Fit a 64 by 64 image, a 64 by 32 image, and a 30 by 64 image to 16, 20, 24, and 32.
    ///
    /// Expected:
    /// - The square image is the side by the side; the wide one is the side by half of it; the tall one is the side's 30/64,
    ///   rounded, by the side.
    /// </remarks>
    [Theory]
    [InlineData(16, 8, 8)]
    [InlineData(20, 10, 9)]
    [InlineData(24, 12, 11)]
    [InlineData(32, 16, 15)]
    public void Fit_KeepsTheRatio_AtEachScale(int side, int half, int tallWidth)
    {
        Assert.Equal((side, side), TrayIconPixels.Fit(64, 64, side));
        Assert.Equal((side, half), TrayIconPixels.Fit(64, 32, side));
        Assert.Equal((tallWidth, side), TrayIconPixels.Fit(30, 64, side));
    }

    /// <summary>
    /// A smaller image sits in the middle of a transparent square, its premultiplication undone (design §6.0.3, "DPI とハイコントラスト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 2 by 1 image: an opaque red pixel and a half transparent blue pixel, premultiplied (blue 128, alpha 128).
    ///
    /// Steps:
    /// - Put it in a square of 4.
    ///
    /// Expected:
    /// - The pixels at (1, 1) and (2, 1) are the image's, with the blue straight at 255 and alpha 128; every other pixel is 0.
    /// </remarks>
    [Fact]
    public void Square_CentersTheImage_WithStraightAlpha()
    {
        byte[] image = [0, 0, 255, 255, 128, 0, 0, 128];

        byte[] square = TrayIconPixels.Square(image, 2, 1, 4);

        Assert.Equal(64, square.Length);
        Assert.Equal([0, 0, 255, 255], square[20..24]);
        Assert.Equal([255, 0, 0, 128], square[24..28]);
        int others = square.Where((value, index) => index / 4 is not (5 or 6) && value != 0).Count();
        Assert.Equal(0, others);
    }

    /// <summary>
    /// The list gives each icon an ID from 1, adds again after <c>TaskbarCreated</c> every icon, the one the notification area did
    /// not take included, keeps a change for an icon that is not held, and deletes each icon at its removal (design §6.0.3,
    /// "Win32" and "DPI とハイコントラスト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A notification area that records its calls and refuses the second icon's first add.
    ///
    /// Steps:
    /// - Add two icons; change the second one's tooltip; send <c>TaskbarCreated</c> at side 24; remove the first; remove all.
    ///
    /// Expected:
    /// - The IDs are 1 and 2; before <c>TaskbarCreated</c> only the first is held and the change made no call.
    /// - <c>TaskbarCreated</c> deletes and adds 1 and then 2 at 24, the second with the changed tooltip, and both are held.
    /// - The removes delete 1 and then 2, and the list is empty.
    /// </remarks>
    [Fact]
    public void TaskbarCreated_AddsEveryIconAgain_TheLostOneIncluded()
    {
        var area = new RecordingArea { RefuseNext = [2] };
        var list = new TrayIconList(area);

        ushort first = list.Add(Picture, 16, "First");
        ushort second = list.Add(Picture, 16, "Second");
        list.Change(second, null, 16, "Second, changed");
        bool heldBefore = list.IsHeld(second);
        list.TaskbarCreated(24);
        bool heldAfter = list.IsHeld(second);
        list.Remove(first);
        list.RemoveAll();

        Assert.Equal((1, 2), (first, second));
        Assert.False(heldBefore);
        Assert.True(heldAfter);
        Assert.Equal(
            [
                "add 1 16 1024 First",
                "add 2 16 1024 Second",
                "delete 1",
                "add 1 24 2304 First",
                "delete 2",
                "add 2 24 2304 Second, changed",
                "delete 1",
                "delete 2",
            ],
            area.Calls
        );
        Assert.Equal(0, list.Count);
    }

    /// <summary>
    /// An icon whose <c>NIM_ADD</c>, <c>NIM_MODIFY</c>, or add after <c>TaskbarCreated</c> failed is still deleted when it is removed:
    /// a call that fails may have left the icon in the notification area, and a delete of an icon that is not there does nothing. A
    /// failed change leaves the icon held, with the change kept for the next add (design §6.0.3, "Win32").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A notification area that records its calls, refuses the first icon's first add, the second icon's first change, and the
    ///   third icon's second add.
    ///
    /// Steps:
    /// - Add three icons; change the second one's tooltip and read whether it is held; send <c>TaskbarCreated</c> at side 16; remove
    ///   the three.
    ///
    /// Expected:
    /// - The second icon is held after the failed change, and <c>TaskbarCreated</c> adds it with the changed tooltip.
    /// - The removes delete 1, 2, and 3.
    /// </remarks>
    [Fact]
    public void Remove_DeletesAnIconWhoseAddOrChangeFailed()
    {
        var area = new RecordingArea { RefuseNext = [1], RefuseModify = [2] };
        var list = new TrayIconList(area);

        ushort first = list.Add(Picture, 16, "First");
        ushort second = list.Add(Picture, 16, "Second");
        ushort third = list.Add(Picture, 16, "Third");
        list.Change(second, null, 16, "Second, changed");
        bool heldAfterChange = list.IsHeld(second);
        area.RefuseNext.Add(third);
        list.TaskbarCreated(16);
        bool readded = area.Calls.Contains("add 2 16 1024 Second, changed");
        area.Calls.Clear();
        list.Remove(first);
        list.Remove(second);
        list.Remove(third);

        Assert.True(heldAfterChange);
        Assert.True(readded);
        Assert.Equal(["delete 1", "delete 2", "delete 3"], area.Calls);
    }

    /// <summary>
    /// A tooltip longer than <c>szTip</c> holds is cut at 127 characters, before a surrogate pair rather than inside it (design
    /// §6.0.3, "Win32").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Cut a tooltip of 127 characters, one of 200, and one whose 127th and 128th characters are a surrogate pair.
    ///
    /// Expected:
    /// - The first is kept; the second is its first 127 characters; the third is its first 126.
    /// </remarks>
    [Fact]
    public void Cut_KeepsAtMost127Characters_WithoutSplittingAPair()
    {
        string exact = new('a', 127);
        string longer = new('b', 200);
        string pair = new string('c', 126) + "\U0001F600" + "d";

        Assert.Same(exact, TrayIconList.Cut(exact));
        Assert.Equal(longer[..127], TrayIconList.Cut(longer));
        Assert.Equal(pair[..126], TrayIconList.Cut(pair));
    }

    /// <summary>
    /// A click, a double click, Enter, and Space each call <c>Invoked</c> once, and the menu key and the right button open the
    /// menu at the callback's point, telling the keyboard's apart (design §6.0.3, "キー操作").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader of the callbacks with a double-click time of 500 ms.
    ///
    /// Steps:
    /// - Give icon 1 a click (<c>NIN_SELECT</c>); a double click (<c>NIN_SELECT</c>, <c>WM_LBUTTONDBLCLK</c>, <c>NIN_SELECT</c>);
    ///   Enter (<c>NIN_KEYSELECT</c> twice at 1,000 ms); Space twice, a second apart (<c>NIN_KEYSELECT</c> at 2,000 and 3,000 ms);
    ///   then <c>WM_CONTEXTMENU</c> at (-5, 700); then the right button (<c>WM_RBUTTONDOWN</c>, <c>WM_RBUTTONUP</c>,
    ///   <c>WM_CONTEXTMENU</c> at (10, 20)). Give icon 2 a click.
    ///
    /// Expected:
    /// - <c>Invoked</c> saw icon 1 five times (the click, the double click, Enter, and each Space), then icon 2.
    /// - The menu opened twice for icon 1: at (-5, 700) from the keyboard, then at (10, 20) from the mouse.
    /// </remarks>
    [Fact]
    public void Callbacks_CallInvokedOncePerChoice()
    {
        var invoked = new List<ushort>();
        var menus = new List<(ushort, int, int, bool)>();
        var input = new TrayIconInput { Invoked = invoked.Add, OpenMenu = (id, x, y, keyboard) => menus.Add((id, x, y, keyboard)) };

        input.Receive(1, NIN_SELECT, 0, 0, 0, 500);
        input.Receive(1, NIN_SELECT, 0, 0, 100, 500);
        input.Receive(1, WM.WM_LBUTTONDBLCLK, 0, 0, 200, 500);
        input.Receive(1, NIN_SELECT, 0, 0, 250, 500);
        input.Receive(1, NIN_KEYSELECT, 0, 0, 1000, 500);
        input.Receive(1, NIN_KEYSELECT, 0, 0, 1000, 500);
        input.Receive(1, NIN_KEYSELECT, 0, 0, 2000, 500);
        input.Receive(1, NIN_KEYSELECT, 0, 0, 3000, 500);
        input.Receive(1, WM.WM_CONTEXTMENU, -5, 700, 4000, 500);
        input.Receive(1, WM.WM_RBUTTONDOWN, 10, 20, 4100, 500);
        input.Receive(1, WM.WM_RBUTTONUP, 10, 20, 4200, 500);
        input.Receive(1, WM.WM_CONTEXTMENU, 10, 20, 4200, 500);
        input.Receive(2, NIN_SELECT, 0, 0, 5000, 500);

        Assert.Equal([1, 1, 1, 1, 1, 2], invoked);
        Assert.Equal([(1, -5, 700, true), (1, 10, 20, false)], menus);
    }

    private static byte[] Picture(int side) => new byte[side * side * 4];

    private sealed class RecordingArea : INotifyArea
    {
        public List<string> Calls { get; } = [];

        public HashSet<ushort> RefuseNext { get; init; } = [];

        public HashSet<ushort> RefuseModify { get; init; } = [];

        public bool Add(ushort id, int side, byte[] pixels, string toolTip)
        {
            Calls.Add($"add {id} {side} {pixels.Length} {toolTip}");
            return !RefuseNext.Remove(id);
        }

        public bool Modify(ushort id, int side, byte[] pixels, string toolTip)
        {
            Calls.Add($"modify {id} {side} {toolTip}");
            return !RefuseModify.Remove(id);
        }

        public void Delete(ushort id) => Calls.Add($"delete {id}");
    }
}
