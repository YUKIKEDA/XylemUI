using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The tab overview (row B5, design §13.1, "タブの一覧") in a headless window of 800 x 600 whose renderer records the pictures. Each
// content is a scrolled column of two focusable boxes, "first" and "second", with a draw function that records its key and takes the
// scene's cost on the virtual clock; while the overview is open, the content is drawn into pictures alone. The
// overview's search field and its texts need HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class TabOverviewTests
{
    /// <summary>
    /// Opening draws the pictures over frames: each frame stops once its pictures took 4 ms, and at least one is drawn (question G).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ten tabs, each selected once, the last selected; every content takes 1 ms to draw, then 10 ms.
    ///
    /// Steps:
    /// - Open; run frame by frame; read how many pictures were drawn by the end of each frame. Close, and open again with 10 ms.
    ///
    /// Expected:
    /// - The selected and 3 others in the first frame, then 3, then 3, each frame with the selected tab's again: 4 ms in each; with 10 ms, one hidden
    ///   tab a frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_DrawsAboutFourMilliseconds_InEachFrame()
    {
        await using Scene scene = await Scene.StartAsync(10);
        scene.Cost = TimeSpan.FromMilliseconds(1);
        List<int> quick = scene.OpenByFrames();
        scene.IsOpen.Set(false);
        _ = scene.App.PumpAndSettle();
        scene.Cost = TimeSpan.FromMilliseconds(10);
        List<int> slow = scene.OpenByFrames();

        Assert.Equal([4, 7, 10], quick);
        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 9, 10], slow);
    }

    /// <summary>
    /// The cards in view are drawn before the others, and the others in the order of the tabs (question F).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Forty tabs, each selected once, the last selected, in a window that shows some of them; every content takes 10 ms to draw.
    ///
    /// Steps:
    /// - Open; read the keys in the order they were first drawn, and the cards in view.
    ///
    /// Expected:
    /// - The selected tab, then the cards in view in their order, then the others in theirs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_DrawsTheCardsInViewFirst()
    {
        await using Scene scene = await Scene.StartAsync(40);
        scene.Cost = TimeSpan.FromMilliseconds(10);
        scene.Drawn.Clear();
        scene.IsOpen.Set(true);
        _ = scene.App.PumpAndSettle();

        string[] seen = [.. scene.Drawn.Distinct()];
        string[] inView = [.. scene.Items.Peek().Where(scene.InView)];
        Assert.InRange(inView.Length, 2, 38);
        Assert.Equal("t39", seen[0]);
        Assert.Equal([.. inView.Where(k => k != "t39"), .. scene.Items.Peek().Where(k => !inView.Contains(k))], seen[1..]);
    }

    /// <summary>
    /// A tab that was never selected keeps the title's card, and its content is not made (question C).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, "t0" selected, the others never.
    ///
    /// Steps:
    /// - Open; settle.
    ///
    /// Expected:
    /// - "t0" alone has a picture; one content was made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NeverSelected_HasNoPicture_AndMakesNoContent()
    {
        await using Scene scene = await Scene.StartAsync(3, visit: false);
        scene.Open();

        Assert.Equal([true, false, false], scene.HasPictures());
        Assert.Equal(["t0"], scene.Contents.Keys);
    }

    /// <summary>
    /// The selected tab's picture is drawn again in each frame that draws, the others' are not, and with no change nothing is drawn (question A).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once, the last selected; the overview open and settled.
    ///
    /// Steps:
    /// - Settle again; read the presents. Change the color of the selected content; settle; read what was drawn.
    ///
    /// Expected:
    /// - No present; then the selected content alone, once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedTab_IsDrawnAgain_WhenAFrameDraws()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Open();
        int presents = scene.App.Frames.PresentCount;
        _ = scene.App.PumpAndSettle();
        Assert.Equal(presents, scene.App.Frames.PresentCount);

        scene.Drawn.Clear();
        _ = scene.Contents["t2"].Background(Color.FromRgb(0x123456));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["t2"], scene.Drawn);
        Assert.Equal(presents + 1, scene.App.Frames.PresentCount);
    }

    /// <summary>
    /// A change of the window's size draws every picture again for the new ratio; the old ones are let go (question E).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once; an open overview in a window of 800 x 600.
    ///
    /// Steps:
    /// - Resize to 900 x 400; settle; read the images.
    ///
    /// Expected:
    /// - Every content drawn again; three images of 508 x 200, the ratio of the content of 900 x 355, and the old ones gone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resize_DrawsEveryPictureAgain_InNewImages()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Open();
        ImageHandle[] before = scene.Renderer.Taken;
        scene.Drawn.Clear();

        scene.App.Resize(900, 400);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["t0", "t1", "t2"], scene.Drawn.Distinct().Order());
        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        Assert.DoesNotContain(before, scene.App.Tree.MainWindow.Images.IsAlive);
        foreach (ImageHandle image in scene.Renderer.Taken[^3..])
        {
            scene.App.Tree.MainWindow.Images.GetSize(image, out int width, out int height);
            Assert.Equal((508, 200), (width, height));
        }
    }

    /// <summary>
    /// A picture the renderer drops (a GPU buffer could not hold it) keeps the one it showed and stays stale; the frames settle, as
    /// the cards out of the selected tab wait for the next change of the pictures' size, and then draw (design §5.0.2,
    /// "インスタンスのバッファの上限").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once; an open overview in a window of 800 x 600; a renderer that drops each capture.
    ///
    /// Steps:
    /// - Resize to 900 x 400; settle; read the images. Mark the selected content to be drawn again and settle. Let the renderer
    ///   draw; resize to 800 x 600 and settle, then to 900 x 400 and settle; read the images.
    ///
    /// Expected:
    /// - While dropped: the frames settle, the three earlier images are still the pictures, no image is drawn into, and the
    ///   selected tab's capture is tried again in the marked frame. After: three images of 508 x 200, none of the earlier ones.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DroppedCapture_KeepsTheEarlierPicture_AndIsDrawnAgain()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Open();
        ImageHandle[] before = scene.Renderer.Taken;
        scene.Renderer.Drops = true;

        scene.App.Resize(900, 400);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        Assert.All(before, image => Assert.True(scene.App.Tree.MainWindow.Images.IsAlive(image)));
        int captures = scene.Renderer.Captures;
        Invalidation.Invalidate(scene.App.Tree, scene.Contents["t2"].Node, ChangeKind.Color);
        _ = scene.App.PumpAndSettle();
        Assert.True(scene.Renderer.Captures > captures);
        Assert.Equal(before, scene.Renderer.Taken);

        scene.Renderer.Drops = false;
        scene.App.Resize(800, 600);
        _ = scene.App.PumpAndSettle();
        scene.App.Resize(900, 400);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        Assert.DoesNotContain(before, scene.App.Tree.MainWindow.Images.IsAlive);
        foreach (ImageHandle image in scene.Renderer.Taken[^3..])
        {
            scene.App.Tree.MainWindow.Images.GetSize(image, out int width, out int height);
            Assert.Equal((508, 200), (width, height));
        }
    }

    /// <summary>
    /// Pictures dropped once (the device's memory could not hold them) are drawn at the next opening: each opening makes the
    /// pictures anew, and the frames settle (design §5.0.2, "インスタンスのバッファの上限").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once; a renderer that drops the next 3 captures, the first of each picture.
    ///
    /// Steps:
    /// - Open the overview and settle. Close it and settle; open it again and settle; read the images.
    ///
    /// Expected:
    /// - The first opening settles with the selected tab's picture alone, tried again in the frame after it: one image. The two
    ///   others wait for the next opening, which settles with three images, each drawn into.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DroppedCapture_IsDrawnAtTheNextOpening()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Renderer.DropsLeft = 3;

        scene.Open();
        Assert.Equal(1, scene.App.Tree.MainWindow.Images.Count);

        scene.IsOpen.Set(false);
        _ = scene.App.PumpAndSettle();
        int taken = scene.Renderer.Taken.Length;
        scene.Open();

        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        Assert.Equal(taken + 3, scene.Renderer.Taken.Length);
        Assert.All(scene.Renderer.Taken[^3..], image => Assert.True(scene.App.Tree.MainWindow.Images.IsAlive(image)));
    }

    /// <summary>
    /// Pictures over a buffer's limit stay dropped at every opening, and the frames settle: no try asks for a frame of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once; a renderer that drops every capture.
    ///
    /// Steps:
    /// - Open the overview and settle; close it and settle; open it again and settle.
    ///
    /// Expected:
    /// - Each opening settles with no image held and none drawn into, and the second tries the captures again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CaptureOverTheLimit_StaysDroppedAndTheFramesSettle()
    {
        await using Scene scene = await Scene.StartAsync(3);
        int taken = scene.Renderer.Taken.Length;
        scene.Renderer.Drops = true;

        scene.Open();
        Assert.Equal(0, scene.App.Tree.MainWindow.Images.Count);
        scene.IsOpen.Set(false);
        _ = scene.App.PumpAndSettle();
        int captures = scene.Renderer.Captures;
        scene.Open();

        Assert.Equal(0, scene.App.Tree.MainWindow.Images.Count);
        Assert.True(scene.Renderer.Captures > captures);
        Assert.Equal(taken, scene.Renderer.Taken.Length);
    }

    /// <summary>
    /// A change of the window's scale draws every picture again at the new scale (question E).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once; an open overview in a window of 900 x 400 at scale 1.
    ///
    /// Steps:
    /// - Set the scale to 2; settle; read the images.
    ///
    /// Expected:
    /// - Three images, none of the ones before, each of ceil(2 x 200 x 900 / 355) x 400 = 1015 x 400 pixels.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scale_DrawsEveryPictureAgain()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.App.Resize(900, 400);
        scene.Open();
        ImageHandle[] before = scene.Renderer.Taken;

        scene.App.Frames.Resize(new Size(900, 400), 2);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        Assert.DoesNotContain(before, scene.App.Tree.MainWindow.Images.IsAlive);
        foreach (ImageHandle image in scene.Renderer.Taken[^3..])
        {
            scene.App.Tree.MainWindow.Images.GetSize(image, out int width, out int height);
            Assert.Equal((1015, 400), (width, height));
        }
    }

    /// <summary>
    /// Closing lets every picture go, and the next opening draws them again (question Q29).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once.
    ///
    /// Steps:
    /// - Open; settle; close; settle; read the images; open again.
    ///
    /// Expected:
    /// - Three images, none, and three; each content drawn again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_LetsThePicturesGo()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Open();
        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
        scene.IsOpen.Set(false);
        _ = scene.App.PumpAndSettle();
        Assert.Equal((0, 0), (scene.App.Tree.MainWindow.Images.Count, scene.App.Tree.MainWindow.Pictures.Count));
        scene.Drawn.Clear();
        scene.Open();

        Assert.Equal(["t0", "t1", "t2"], scene.Drawn.Distinct().Order());
        Assert.Equal(3, scene.App.Tree.MainWindow.Images.Count);
    }

    /// <summary>
    /// Drawing a hidden tab's content leaves it hidden, its scope paused, and its scroll position as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs whose contents scroll; "t0" scrolled by 50, which shows its second box whole, with the focus there; then "t1" selected.
    ///
    /// Steps:
    /// - Open; settle; close by selecting "t0"; settle; read the position.
    ///
    /// Expected:
    /// - "t0" is hidden while the overview is open; its position is 50 after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenContent_KeepsItsPlaces()
    {
        await using Scene scene = await Scene.StartAsync(2);
        scene.Selected.Set("t0");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Second["t0"]);
        scene.Scrolls["t0"].ScrollTo(new Vector2(0, 50));
        _ = scene.App.PumpAndSettle();
        Assert.Equal(50, scene.Scrolls["t0"].OffsetValue.Y);
        scene.Selected.Set("t1");
        _ = scene.App.PumpAndSettle();
        scene.Open();
        Assert.Equal(50, scene.Scrolls["t0"].OffsetValue.Y);
        UiTree tree = scene.App.Tree;
        Assert.True(tree.Nodes.GetRef(tree.Nodes.GetRef(scene.Contents["t0"].Node).Parent).Layout.Style.Hidden);

        scene.App.Pointer.Click(scene.Cards["t0"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(50, scene.Scrolls["t0"].OffsetValue.Y);
        Assert.False(tree.Nodes.GetRef(tree.Nodes.GetRef(scene.Contents["t0"].Node).Parent).Layout.Style.Hidden);
    }

    /// <summary>
    /// A content that went out with a motion is drawn whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs in a stack that fades for 100 ms; both were selected.
    ///
    /// Steps:
    /// - Open; settle; read what "t0"'s panel is drawn with.
    ///
    /// Expected:
    /// - Its presence was 1 as it was drawn; both have pictures.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StackWithAMotion_DrawsWhatLeft()
    {
        await using Scene scene = await Scene.StartAsync(2, motion: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)) });
        scene.Open();

        Assert.Equal([true, true], scene.HasPictures());
        Assert.All(scene.Presences, static value => Assert.Equal(1, value));
    }

    /// <summary>
    /// A tab first selected while the overview is open, in a stack that fades, gets its picture once the motion ended, and its card says so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs in a stack that fades for 100 ms; "t0" alone was selected.
    ///
    /// Steps:
    /// - Open; settle; read the pictures. Select "t1"; run a frame of 16 ms; read them. Settle; read them, and what "t1"'s panel was
    ///   drawn with last.
    ///
    /// Expected:
    /// - "t0" alone; "t0" alone in the motion; both, "t1"'s panel at presence 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NeverShownTab_SelectedWhileOpen_GetsItsPicture_AfterTheMotion()
    {
        await using Scene scene = await Scene.StartAsync(
            2,
            visit: false,
            motion: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)) }
        );
        scene.Open();
        Assert.Equal([true, false], scene.HasPictures());

        scene.Selected.Set("t1");
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        Assert.Equal([true, false], scene.HasPictures());

        _ = scene.App.PumpAndSettle();
        Assert.Equal([true, true], scene.HasPictures());
        Assert.Equal(("t1", 1), (scene.Drawn[^1], scene.Presences[^1]));
    }

    /// <summary>
    /// While a swipe moves the pages under an overview that opened, no picture is drawn, and the pages stay in the layout; once they
    /// rest, both tabs get their pictures, whether the swipe moved on or sprang back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs in a stack that swipes; "t0" alone was selected.
    ///
    /// Steps:
    /// - Drag a touch to the left across the content, less than half its width, or past it; with the finger down, open the overview
    ///   and run a frame of 16 ms; read the pictures and whether "t1"'s panel is laid out. Lift the finger; settle; read the
    ///   pictures, the selected key, and the panels.
    ///
    /// Expected:
    /// - No picture, and "t1"'s panel laid out, while the finger is down. At rest both have pictures: the swipe made "t1"'s content,
    ///   also when "t0" is still selected. The panel of the selected tab alone is laid out, and neither has a transform.
    /// </remarks>
    /// <param name="moves">The number of moves of 50 to the left.</param>
    /// <param name="selected">The key selected at rest.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(4, "t0")]
    [InlineData(10, "t1")]
    public async Task SwipedStack_DrawsItsPictures_OnceThePagesRest(int moves, string selected)
    {
        await using Scene scene = await Scene.StartAsync(2, visit: false, motion: new StackOptions { Swipe = true });
        scene.Touch(PointerInputKind.Down, 700);
        for (int i = 1; i <= moves; i++)
        {
            scene.App.Time.Advance(TimeSpan.FromMilliseconds(50));
            scene.Touch(PointerInputKind.Move, 700 - (50 * i));
        }

        scene.IsOpen.Set(true);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        Assert.Equal([false, false], scene.HasPictures());
        Assert.False(scene.PanelStyle("t1").Hidden);

        scene.App.Time.Advance(TimeSpan.FromMilliseconds(100));
        scene.Touch(PointerInputKind.Up, 700 - (50 * moves));
        _ = scene.App.PumpAndSettle();

        Assert.Equal([true, true], scene.HasPictures());
        Assert.Equal(selected, scene.Selected.Peek());
        Assert.Equal((selected != "t0", selected != "t1"), (scene.PanelStyle("t0").Hidden, scene.PanelStyle("t1").Hidden));
        Assert.Equal((null, null), (scene.PanelTransform("t0"), scene.PanelTransform("t1")));
    }

    /// <summary>
    /// With no stack of the same signal, the cards have no picture and still work; one made later under Show gives them theirs (question 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs over a content with no stack, which a signal shows.
    ///
    /// Steps:
    /// - Open; read the pictures. Show the stack; settle; read. Click the card "t0".
    ///
    /// Expected:
    /// - None; then "t1", the selected tab's; the click selects "t0" and closes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoStack_ShowsCardsWithNoPicture_UntilOneIsMade()
    {
        await using Scene scene = await Scene.StartAsync(2, visit: false, content: Content.Later);
        scene.Selected.Set("t1");
        scene.Open();
        Assert.Equal([false, false], scene.HasPictures());

        scene.Later.Set(true);
        _ = scene.App.PumpAndSettle();
        Assert.Equal([false, true], scene.HasPictures());

        scene.App.Pointer.Click(scene.Cards["t0"]);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(("t0", false), (scene.Selected.Peek(), scene.IsOpen.Peek()));
    }

    /// <summary>
    /// Of two stacks of the same signal, the first in the tree's order gives the pictures, and the second when the first is hidden, chosen again on each opening (question 8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One tab in two stacks beside each other, a panel first; each content records its draws.
    ///
    /// Steps:
    /// - Open; read what was drawn; close; hide the panel; open; read.
    ///
    /// Expected:
    /// - The panel; then the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoStacks_TheFirstThatShowsGivesThePictures()
    {
        await using Scene scene = await Scene.StartAsync(1, content: Content.Two);
        scene.Drawn.Clear();
        scene.Open();
        Assert.Equal(["panel t0"], scene.Drawn.Distinct());

        scene.IsOpen.Set(false);
        scene.HidePanel.Set(true);
        _ = scene.App.PumpAndSettle();
        scene.Drawn.Clear();
        scene.Open();
        Assert.Equal(["t0"], scene.Drawn.Distinct());
    }

    /// <summary>
    /// The arrows move the focus one card or one row, a shorter last row takes it on its last card, and at the ends, and with Shift, the keys go on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five tabs in a grid of 3 columns, "t0" selected; the overview open.
    ///
    /// Steps:
    /// - Right twice, Down twice, Up, Left three times; read the focus and whether each was handled. Shift+Right, Home, Space, and Ctrl+F4 on a card.
    ///
    /// Expected:
    /// - t1, t2, t4, t4 not handled, t1, t0, and t0 not handled twice; the last four not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveAmongTheCards()
    {
        await using Scene scene = await Scene.StartAsync(5, visit: false);
        scene.Open();
        Assert.Equal(3, TabOverviewLayout.Columns(800, 5));
        var seen = new List<string>();
        foreach (Key key in new[] { Key.Right, Key.Right, Key.Down, Key.Down, Key.Up, Key.Left, Key.Left, Key.Left })
        {
            bool handled = scene.App.Keyboard.Press(key);
            seen.Add(scene.Focused() + (handled ? string.Empty : " not handled"));
        }

        Assert.Equal(["t1", "t2", "t4", "t4 not handled", "t1", "t0", "t0 not handled", "t0 not handled"], seen);
        Assert.False(scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift));
        Assert.False(scene.App.Keyboard.Press(Key.Home));
        Assert.False(scene.App.Keyboard.Press(Key.Space));
        Assert.False(scene.App.Keyboard.Press(Key.F4, KeyModifiers.Control));
    }

    /// <summary>
    /// Opening moves the focus to the selected tab's card; Esc gives it back to where it was; Enter on another card gives it to that tab's content (question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once, "t2" selected, the focus on its second box.
    ///
    /// Steps:
    /// - Open; read the focus. Esc; read. Open; Left; Enter; read.
    ///
    /// Expected:
    /// - The card "t2"; the second box of "t2"; "t1" selected, closed, the focus on the first box of "t1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_GoesToTheSelectedCard_AndBack()
    {
        await using Scene scene = await Scene.StartAsync(3);
        _ = scene.App.Focus(scene.Second["t2"]);
        scene.Open();
        Assert.Equal("t2", scene.Focused());

        Assert.True(scene.App.Keyboard.Press(Key.Escape));
        _ = scene.App.PumpAndSettle();
        Assert.Equal((false, scene.Second["t2"].Node), (scene.IsOpen.Peek(), scene.App.Tree.MainWindow.Focus.Focused));

        scene.Open();
        _ = scene.App.Keyboard.Press(Key.Left);
        Assert.True(scene.App.Keyboard.Press(Key.Enter));
        _ = scene.App.PumpAndSettle();
        Assert.Equal(("t1", false), (scene.Selected.Peek(), scene.IsOpen.Peek()));
        Assert.Equal(scene.First["t1"].Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The Tab key stops at the search field, at one card, and at the new-tab button; Control+F goes to the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, "t0" selected, a new-tab button; the overview open.
    ///
    /// Steps:
    /// - Right; Tab; Tab; Tab; read the focus after each. Ctrl+F; read.
    ///
    /// Expected:
    /// - t1, the button, the field, the card of the selected tab; the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceInTheField_AndOnceInTheGrid()
    {
        await using Scene scene = await Scene.StartAsync(3, visit: false, options: new TabOverviewOptions<string> { CreateTab = static () => { } });
        scene.Open();
        var seen = new List<string>();
        _ = scene.App.Keyboard.Press(Key.Right);
        seen.Add(scene.Focused());
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            seen.Add(scene.Focused());
        }

        Assert.True(scene.App.Keyboard.Press(Key.F, KeyModifiers.Control));
        seen.Add(scene.Focused());

        Assert.Equal(["t1", "new", "search", "t0", "search"], seen);
    }

    /// <summary>
    /// The search keeps the tabs whose text holds what was typed, whatever the case; none shows two texts as one polite status; Esc empties the field first and then closes; the new-tab button hides while there is text (question 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "t0" to "t11", searched as "Tab t0" and so on, and a new-tab button; the overview open.
    ///
    /// Steps:
    /// - Ctrl+F; type "TAB T1"; read the cards, the button, and the statuses. Type "x"; read the status. Esc; read the cards and the
    ///   statuses. Esc.
    ///
    /// Expected:
    /// - t1, t10, and t11, no button, no status; "No Tabs Found Try a different search", polite, so that it is read as it is added; all
    ///   twelve, open, no status; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_KeepsTheTabsThatHoldTheText()
    {
        await using Scene scene = await Scene.StartAsync(12, visit: false, options: new TabOverviewOptions<string> { CreateTab = static () => { } });
        scene.Open();
        _ = scene.App.Keyboard.Press(Key.F, KeyModifiers.Control);
        scene.App.Keyboard.Type("TAB T1");
        _ = scene.App.PumpAndSettle();
        Assert.Equal(["t1", "t10", "t11"], scene.CardNames());
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Button, "New tab"));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Status));

        scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();
        Assert.Empty(scene.CardNames());
        Element none = Assert.Single(scene.App.FindByRole(SemanticsRole.Status, "No Tabs Found Try a different search"));
        Assert.Equal(SemanticsLive.Polite, scene.App.AccessibilityOf(none).Live);

        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        Assert.Equal((12, true), (scene.CardNames().Count, scene.IsOpen.Peek()));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Status));
        _ = scene.App.Keyboard.Press(Key.Escape);
        Assert.False(scene.IsOpen.Peek());
    }

    /// <summary>
    /// More text that keeps the same tabs gives the cards no new list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "t0" to "t11"; the overview open, "t10" typed.
    ///
    /// Steps:
    /// - Read the card "t10"; type a space before the text; read the card.
    ///
    /// Expected:
    /// - One card, the same node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_ThatKeepsTheSameTabs_KeepsTheList()
    {
        await using Scene scene = await Scene.StartAsync(12, visit: false);
        scene.Open();
        _ = scene.App.Keyboard.Press(Key.F, KeyModifiers.Control);
        scene.App.Keyboard.Type("t10");
        _ = scene.App.PumpAndSettle();
        Element card = scene.Cards["t10"];
        _ = scene.App.Keyboard.Press(Key.Home);
        scene.App.Keyboard.Type(" ");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["t10"], scene.CardNames());
        Assert.Equal(card, scene.Cards["t10"]);
    }

    /// <summary>
    /// With no tab, the overview says so, its search field has the focus, and Esc closes it (question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No tab.
    ///
    /// Steps:
    /// - Open; read the text and the focus; Esc.
    ///
    /// Expected:
    /// - "No Open Tabs"; the field; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoTabs_SaysSo_AndEscCloses()
    {
        await using Scene scene = await Scene.StartAsync(0, visit: false);
        scene.Open();
        _ = Assert.Single(scene.App.FindByRole(SemanticsRole.Status, "No Open Tabs"));
        Assert.Equal("search", scene.Focused());
        Assert.True(scene.App.Keyboard.Press(Key.Escape));
        Assert.False(scene.IsOpen.Peek());
    }

    /// <summary>
    /// The new-tab button calls the app and closes the overview; the tab the app selected gets the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two tabs and a button whose app adds "t9" and selects it.
    ///
    /// Steps:
    /// - Open; click the button; settle.
    ///
    /// Expected:
    /// - "t9" selected, closed, the focus in its content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewTab_CallsTheApp_AndCloses()
    {
        Scene? made = null;
        await using Scene scene = await Scene.StartAsync(
            2,
            options: new TabOverviewOptions<string>
            {
                CreateTabIcon = static () => Box().Width(20).Height(20),
                CreateTab = () =>
                {
                    made!.Items.Set([.. made.Items.Peek(), "t9"]);
                    made.Selected.Set("t9");
                },
            }
        );
        made = scene;
        scene.Open();
        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "New tab")));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("t9", false), (scene.Selected.Peek(), scene.IsOpen.Peek()));
        Assert.Equal(scene.First["t9"].Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Delete, the middle button, and the close button ask for a tab's close; a tab that cannot be closed is not asked, hides its button, and leaves Delete to the ancestors. The focus goes to the card of the tab selected then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "t0" to "t4", "t1" not closable; the app removes the item; "t2" selected.
    ///
    /// Steps:
    /// - Open; Delete; read the selection and the focus. Middle click "t4"; click the button of "t3". Delete, middle click, and the button of "t1".
    ///
    /// Expected:
    /// - Requests t2, t4, t3; after the first, "t3" selected, its card focused; Delete on "t1" not handled, its button hidden; the overview stays open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_IsAsked_ByDeleteTheMiddleButtonAndTheButton()
    {
        await using Scene scene = await Scene.StartAsync(5, visit: false, closable: static k => k != "t1", selected: "t2");
        scene.Open();
        Assert.True(scene.App.Keyboard.Press(Key.Delete));
        _ = scene.App.PumpAndSettle();
        Assert.Equal(("t3", "t3"), (scene.Selected.Peek(), scene.Focused()));

        scene.App.Pointer.Click(scene.Cards["t4"], PointerButton.Middle);
        scene.App.Pointer.Click(scene.CloseButtons["t3"]);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(["t2", "t4", "t3"], scene.Closed);

        Assert.True(scene.App.Focus(scene.Cards["t1"]));
        Assert.False(scene.App.Keyboard.Press(Key.Delete));
        scene.App.Pointer.Click(scene.Cards["t1"], PointerButton.Middle);
        Assert.True(scene.App.Tree.Nodes.GetRef(scene.CloseButtons["t1"].Node).Layout.Style.Hidden);
        Assert.Equal((3, true), (scene.Closed.Count, scene.IsOpen.Peek()));
    }

    /// <summary>
    /// Closing the last tab gives the focus to the search field, so Esc still closes the overview.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One tab that can be closed.
    ///
    /// Steps:
    /// - Open; Delete; settle; Esc.
    ///
    /// Expected:
    /// - The field; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosingTheLastTab_GivesTheFocusToTheField()
    {
        await using Scene scene = await Scene.StartAsync(1, closable: static _ => true);
        scene.Open();
        Assert.True(scene.App.Keyboard.Press(Key.Delete));
        _ = scene.App.PumpAndSettle();
        Assert.Equal("search", scene.Focused());
        Assert.True(scene.App.Keyboard.Press(Key.Escape));
        Assert.False(scene.IsOpen.Peek());
    }

    /// <summary>
    /// Assistive technology reads a list with its size, items with their place and selection, named by their title, a close button named Close, and a search box; not the pictures, nor the content under the overview.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three closable tabs, "t1" selected; the overview open.
    ///
    /// Steps:
    /// - Read the accessibility tree.
    ///
    /// Expected:
    /// - One List of 3; three ListItems, the second selected; three buttons "Close"; one SearchBox "Search tabs"; no node of the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsAListOfSelectableItems()
    {
        await using Scene scene = await Scene.StartAsync(3, visit: false, closable: static _ => true, selected: "t1");
        scene.Open();
        Element list = Assert.Single(scene.App.FindByRole(SemanticsRole.List));
        Assert.Equal(3, scene.App.AccessibilityOf(list).SizeOfSet);
        IReadOnlyList<Element> cards = scene.App.FindByRole(SemanticsRole.ListItem);
        Assert.Equal(["t0", "t1", "t2"], cards.Select(card => scene.App.AccessibilityOf(card).Name));
        Assert.Equal([1, 2, 3], cards.Select(card => scene.App.AccessibilityOf(card).PositionInSet));
        Assert.Equal([false, true, false], cards.Select(card => (scene.App.AccessibilityOf(card).States & SemanticsStates.Selected) != 0));
        Assert.Equal(3, scene.App.FindByRole(SemanticsRole.Button, "Close").Count);
        _ = Assert.Single(scene.App.FindByRole(SemanticsRole.SearchBox, "Search tabs"));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Text, "content"));
    }

    /// <summary>
    /// A frame of the open overview that draws the selected tab again allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Six tabs, each selected once; the overview open and settled, warmed up.
    ///
    /// Steps:
    /// - 1,000 iterations: mark the selected content to be drawn again, and settle.
    ///
    /// Expected:
    /// - No allocation; each iteration drew the content once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyFrames_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(6);
        scene.Open();
        scene.Drawn.Clear();
        scene.Records = false;
        void Step(int i)
        {
            Invalidation.Invalidate(scene.App.Tree, scene.Contents["t5"].Node, ChangeKind.Color);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        int captures = scene.Renderer.Captures;
        Step(0);
        Assert.Equal(captures + 1, scene.Renderer.Captures);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// Opening and closing leaves no scope alive.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs.
    ///
    /// Steps:
    /// - Open, close, and end the app.
    ///
    /// Expected:
    /// - No scope is left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Closed_LeaksNoScope()
    {
        await using Scene scene = await Scene.StartAsync(3);
        scene.Open();
        scene.IsOpen.Set(false);
        _ = scene.App.PumpAndSettle();
        scene.App.AssertNoLeakedScopes();
    }

    private enum Content
    {
        Tabs,
        Later,
        Two,
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public RecordingRenderer Renderer { get; } = new();

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public Signal<string> Selected { get; private set; } = null!;

        public Signal<bool> IsOpen { get; } = Signal.Create(false);

        public Signal<bool> Later { get; } = Signal.Create(false);

        public Signal<bool> HidePanel { get; } = Signal.Create(false);

        public Dictionary<string, Element> Contents { get; } = [];

        public Dictionary<string, ScrollState> Scrolls { get; } = [];

        public Dictionary<string, Element> First { get; } = [];

        public Dictionary<string, Element> Second { get; } = [];

        public Dictionary<string, Element> Cards { get; } = [];

        public Dictionary<string, Element> CloseButtons { get; } = [];

        public Dictionary<string, IReadOnlySignal<bool>> Pictures { get; } = [];

        public List<string> Closed { get; } = [];

        public List<string> Drawn { get; } = [];

        // The presence of the panel of each content drawn while the overview is open.
        public List<float> Presences { get; } = [];

        public bool Records { get; set; } = true;

        public TimeSpan Cost { get; set; }

        public static async Task<Scene> StartAsync(
            int tabs,
            bool visit = true,
            Content content = Content.Tabs,
            StackOptions? motion = null,
            TabOverviewOptions<string>? options = null,
            Func<string, bool>? closable = null,
            string selected = "t0"
        )
        {
            var scene = new Scene
            {
                Items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, tabs).Select(static i => $"t{i}")]),
                Selected = Signal.Create(selected),
            };
            if (closable is not null)
            {
                options = new TabOverviewOptions<string>
                {
                    IsClosable = closable,
                    CloseButton = static () => Box().Width(10).Height(10),
                    CloseRequested = k =>
                    {
                        scene.Closed.Add(k);
                        scene.Items.Set([.. scene.Items.Peek().Where(item => item != k)]);
                    },
                };
            }

            scene.App = await HeadlessApp.StartAsync(
                () =>
                    TabOverview(
                            scene.Items,
                            static s => s,
                            scene.Selected,
                            scene.IsOpen,
                            static s => "Tab " + s,
                            scene.Card,
                            scene.Child(content, motion),
                            options
                        )
                        .Height(600),
                new HeadlessOptions { Renderer = () => scene.Renderer }
            );
            _ = scene.App.PumpAndSettle();
            if (visit)
            {
                foreach (string k in scene.Items.Peek())
                {
                    scene.Selected.Set(k);
                    _ = scene.App.PumpAndSettle();
                }
            }

            return scene;
        }

        public void Open()
        {
            IsOpen.Set(true);
            _ = App.PumpAndSettle();
        }

        // Opens the overview and returns the number of contents drawn by the end of each frame that drew a new one.
        public List<int> OpenByFrames()
        {
            Drawn.Clear();
            IsOpen.Set(true);
            var counts = new List<int>();
            for (int i = 0; i < 20; i++)
            {
                App.Pump(TimeSpan.FromMilliseconds(16));
                int now = Drawn.Distinct().Count();
                if (counts.Count == 0 || counts[^1] != now)
                {
                    counts.Add(now);
                }
            }

            return counts;
        }

        // A touch at x, 300 below the window's top.
        public void Touch(PointerInputKind kind, int x) =>
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    300,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    App.Time.Elapsed,
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: kind == PointerInputKind.Up ? 0 : 0.5f
                )
            );

        public LayoutStyle PanelStyle(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Layout.Style;

        public Matrix3x2? PanelTransform(string k) => App.Tree.Nodes.GetRef(PanelOf(k)).Visual?.Transform;

        public bool[] HasPictures() => [.. Items.Peek().Select(k => Pictures[k].Get())];

        public bool InView(string k)
        {
            Rect card = App.Tree.GetRect(Cards[k].Node);
            NodeHandle viewport = App.Tree.Nodes.GetRef(Cards[k].Node).Parent;
            while (!App.Tree.Nodes.GetRef(viewport).Layout.Style.IsScrollContainer)
            {
                viewport = App.Tree.Nodes.GetRef(viewport).Parent;
            }

            // The grid is 5 below the top of what scrolls.
            float top = card.Y + 5 - App.Tree.ScrollOffsetOf(viewport).Y;
            return top < App.Tree.ViewportOf(viewport).Height && top + card.Height > 0;
        }

        public List<string> CardNames() => [.. App.FindByRole(SemanticsRole.ListItem).Select(card => App.AccessibilityOf(card).Name!)];

        // What has the focus: a card by its key, "search", "new", or "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            foreach (KeyValuePair<string, Element> pair in Cards)
            {
                if (pair.Value.Node == focused)
                {
                    return pair.Key;
                }
            }

            return App.FindByRole(SemanticsRole.SearchBox).Any(field => field.Node == focused) ? "search"
                : App.FindByRole(SemanticsRole.Button, "New tab").Any(button => button.Node == focused) ? "new"
                : "other";
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private NodeHandle PanelOf(string k) => App.Tree.Nodes.GetRef(Contents[k].Node).Parent;

        private Element Card(TabCardLook<string> look)
        {
            string k = look.Item.Get();
            Pictures[k] = look.HasThumbnail;
            Element title = Elements.Text(() => look.Item.Get());
            Element card = look.CloseButton is { } close ? Column(look.Thumbnail, title, close) : Column(look.Thumbnail, title);
            if (look.CloseButton is { } button)
            {
                CloseButtons[k] = button;
            }

            return Cards[k] = card;
        }

        private Element Child(Content content, StackOptions? motion) =>
            content switch
            {
                Content.Later => Column(Show(Later, () => Pages(string.Empty, motion))).Height(600),
                Content.Two => Row(Hideable(Pages("panel ", motion)), Pages(string.Empty, motion)).Height(600),
                _ => Column(Tabs(Items, static s => s, Selected, static _ => Box().Width(40).Height(40), Page, null, motion)).Height(600),
            };

        private Element Hideable(Element panel)
        {
            UiTree tree = panel.Tree!;
            _ = Effect.Create(() =>
            {
                bool hidden = HidePanel.Get();
                tree.SetStyle(panel.Node, tree.Nodes.GetRef(panel.Node).Layout.Style with { Hidden = hidden });
            });
            return panel;
        }

        private Element Pages(string prefix, StackOptions? motion) =>
            Stack(Items, static s => s, Selected, item => Page(item, prefix), motion).Width(400).Height(300);

        private Element Page(IReadOnlySignal<string> item) => Page(item, string.Empty);

        private Element Page(IReadOnlySignal<string> item, string prefix)
        {
            string k = prefix + item.Get();
            First[k] = Box().Width(50).Height(200).Focusable();
            Second[k] = Box().Width(50).Height(200).Focusable();
            Scrolls[k] = new ScrollState();
            Element page = ScrollView(Column(First[k], Second[k], Elements.Text("content")), Scrolls[k]).Width(800).Height(355);
            UiTree tree = page.Tree!;
            return Contents[k] = page.Draw(
                (_, _) =>
                {
                    if (!Records)
                    {
                        return;
                    }

                    Drawn.Add(k);
                    if (IsOpen.Peek())
                    {
                        Presences.Add(tree.Nodes.GetRef(tree.Nodes.GetRef(page.Node).Parent).Visual?.Presence ?? 1);
                        App.Time.Advance(Cost);
                    }
                }
            );
        }
    }

    // A renderer that draws nothing and records the images drawn into.
    private sealed class RecordingRenderer : HeadlessRenderer
    {
        private readonly RecordingTarget _target = new();

        public ImageHandle[] Taken => [.. _target.Taken];

        public int Captures => _target.Captures;

        // Whether each capture is dropped, as a renderer drops one that a GPU buffer cannot hold.
        public bool Drops
        {
            get => _target.Drops;
            set => _target.Drops = value;
        }

        public int DropsLeft
        {
            get => _target.DropsLeft;
            set => _target.DropsLeft = value;
        }

        internal override IRenderTarget Target => _target;

        internal override IGlyphRasterizer CreateRasterizer() => new EmptyGlyphs();

        internal override void Resize(int width, int height) { }

        internal override Color[] Capture(out int width, out int height)
        {
            (width, height) = (0, 0);
            return [];
        }
    }

    private sealed class RecordingTarget : IRenderTarget
    {
        private ImageHandle _last;

        public List<ImageHandle> Taken { get; } = [];

        public int Captures { get; private set; }

        public bool Drops { get; set; }

        // How many of the next captures are dropped, as one that the device's memory could not hold.
        public int DropsLeft { get; set; }

        public bool DroppedLastCapture { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            foreach (DisplayList list in lists)
            {
                foreach (ImageRecord record in list.Images)
                {
                    Assert.True(images.IsAlive(record.Image));
                }
            }

            images.TakeReleased();
        }

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Captures++;
            Assert.True(images.IsAlive(image));
            DroppedLastCapture = Drops || DropsLeft > 0;
            DropsLeft = Math.Max(0, DropsLeft - 1);
            if (!DroppedLastCapture && image != _last)
            {
                Taken.Add(image);
                _last = image;
            }
        }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class EmptyGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
