using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The color area and the color sliders (row B2b, design §13.1, "選ぶ組の残り", "色の選択") in a headless window: the press and the
// drag on the area, its keys and edges, the thumb's place, what assistive technology reads, a slider of each channel and its keys,
// the hue's wrap, the names of the colors, the reading of hexadecimal digits, and the allocations of a drag and of the keys. The
// area is 200 × 100 at (0, 0), its thumb 10 × 10; a slider's track is 200 × 20 at (0, 100), its thumb 20 × 20.
public sealed class ColorPickerTests
{
    /// <summary>
    /// A press on the area writes the saturation along the width and the value up the height, keeps the hue and the alpha, focuses
    /// the area, and drags on, also past the edges, where the color stops.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An area of the hue 200 and the alpha 0.5.
    ///
    /// Steps:
    /// - Press at (50, 25), read the color; move to (300, 200), read it; release.
    ///
    /// Expected:
    /// - The saturation 0.25 and the value 0.75; then 1 and 0; the hue and the alpha stay; the area has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaPress_WritesTheSaturationAndTheValue_AndDragsOn()
    {
        var color = Signal.Create(new HsvColor(200, 0, 0, 0.5f));
        await using Scene scene = await Scene.StartAsync(color);

        scene.App.Pointer.Move(50, 25);
        scene.App.Pointer.Down();
        HsvColor pressed = color.Peek();
        scene.App.Pointer.Move(300, 200);
        HsvColor dragged = color.Peek();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((200f, 0.25f, 0.75f, 0.5f), (pressed.Hue, pressed.Saturation, pressed.Value, pressed.Alpha));
        Assert.Equal((200f, 1f, 0f, 0.5f), (dragged.Hue, dragged.Saturation, dragged.Value, dragged.Alpha));
        Assert.Equal(scene.Area.Node, scene.App.Tree.Focus.Focused);
    }

    /// <summary>
    /// The thumb's center is on the color's saturation and value, and a color the app writes moves it with no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An area at the saturation 0.5 and the value 0.5.
    ///
    /// Steps:
    /// - Read the thumb's box; write the saturation 1 and the value 1; read it again.
    ///
    /// Expected:
    /// - The thumb at (95, 45), then at (195, -5).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaThumb_FollowsTheColor()
    {
        var color = Signal.Create(new HsvColor(0, 0.5f, 0.5f));
        await using Scene scene = await Scene.StartAsync(color);

        Rect before = scene.App.Frames.WindowBox(scene.AreaThumb.Node);
        color.Set(new HsvColor(0, 1, 1));
        _ = scene.App.PumpAndSettle();
        Rect after = scene.App.Frames.WindowBox(scene.AreaThumb.Node);

        Assert.Equal((95f, 45f), (before.X, before.Y));
        Assert.Equal((195f, -5f), (after.X, after.Y));
    }

    /// <summary>
    /// The arrows move the saturation and the value by 1 percent, and with Control by 10, to the whole percent, and stop at the edges.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused area at the saturation 0.95 and the value 0.05.
    ///
    /// Steps:
    /// - Press Right; Control+Right; Down; Control+Down; Up; Control+Up; Left; Control+Left.
    ///
    /// Expected:
    /// - The saturation 0.96, then 1 (stops); the value 0.04, then 0 (stops), then 0.01, then 0.11;
    ///   the saturation 0.99, then 0.89; the hue stays.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaKeys_MoveByOneOrTenPercent_AndStopAtTheEdges()
    {
        var color = Signal.Create(new HsvColor(120, 0.95f, 0.05f));
        await using Scene scene = await Scene.StartAsync(color);
        _ = scene.App.Focus(scene.Area);
        var read = new List<(float, float)>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            read.Add((MathF.Round(color.Peek().Saturation, 2), MathF.Round(color.Peek().Value, 2)));
        }

        Press(Key.Right);
        Press(Key.Right, KeyModifiers.Control);
        Press(Key.Down);
        Press(Key.Down, KeyModifiers.Control);
        Press(Key.Up);
        Press(Key.Up, KeyModifiers.Control);
        Press(Key.Left);
        Press(Key.Left, KeyModifiers.Control);

        Assert.Equal([(0.96f, 0.05f), (1f, 0.05f), (1f, 0.04f), (1f, 0f), (1f, 0.01f), (1f, 0.11f), (0.99f, 0.11f), (0.89f, 0.11f)], read);
        Assert.Equal(120f, color.Peek().Hue);
    }

    /// <summary>
    /// Home takes the saturation to 0 and End to 1, keeping the value and the hue, as a slider's ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused area of the hue 120 at the saturation 0.5 and the value 0.3.
    ///
    /// Steps:
    /// - Press Home; Home again; End; Home.
    ///
    /// Expected:
    /// - The saturation 0, 0, 1, then 0; the value 0.3 and the hue 120 throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaHomeAndEnd_TakeTheSaturationToItsEdges()
    {
        var color = Signal.Create(new HsvColor(120, 0.5f, 0.3f));
        await using Scene scene = await Scene.StartAsync(color);
        _ = scene.App.Focus(scene.Area);
        var read = new List<(float, float, float)>();

        void Press(Key key)
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            HsvColor c = color.Peek();
            read.Add((c.Hue, MathF.Round(c.Saturation, 2), MathF.Round(c.Value, 2)));
        }

        Press(Key.Home);
        Press(Key.Home);
        Press(Key.End);
        Press(Key.Home);

        Assert.Equal([(120f, 0f, 0.3f), (120f, 0f, 0.3f), (120f, 1f, 0.3f), (120f, 0f, 0.3f)], read);
    }

    /// <summary>
    /// The area is a focusable slider to assistive technology, whose value is the color's name and its hue, saturation, and value,
    /// read again when the color changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An area of pure red, named "Color" by the app, in the English locale.
    ///
    /// Steps:
    /// - Read its information; write a dark blue; read it again.
    ///
    /// Expected:
    /// - A slider named "Color", focusable, of the value "Red, Hue 0, Saturation 100, Value 100"; then "Dark blue, Hue 240,
    ///   Saturation 80, Value 30".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaAccessibility_ReadsTheNameAndTheNumbers()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1));
        await using Scene scene = await Scene.StartAsync(color, name: "Color");

        AccessibilityNodeInfo red = scene.App.AccessibilityOf(scene.Area);
        color.Set(new HsvColor(240, 0.8f, 0.3f));
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo blue = scene.App.AccessibilityOf(scene.Area);

        Assert.Equal(
            (SemanticsRole.Slider, "Color", true, "Red, Hue 0, Saturation 100, Value 100"),
            (red.Role, red.Name, red.IsFocusable, red.Value)
        );
        Assert.Equal("Dark blue, Hue 240, Saturation 80, Value 30", blue.Value);
    }

    /// <summary>
    /// A color slider moves its channel in whole steps and keeps the other channels; a color the app writes moves the slider.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A saturation slider of a color at the hue 30, the saturation 0.2, the value 0.6, the alpha 0.4.
    ///
    /// Steps:
    /// - Press the track at x 100; read the color and the slider's range; write the saturation 0.9; read the range.
    ///
    /// Expected:
    /// - The saturation 0.5 and the rest kept; the slider at 50 of 0 to 100; then at 90.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slider_MovesItsChannel_AndFollowsTheColor()
    {
        var color = Signal.Create(new HsvColor(30, 0.2f, 0.6f, 0.4f));
        await using Scene scene = await Scene.StartAsync(color, ColorChannel.Saturation);

        scene.App.Pointer.Click(100, 110);
        _ = scene.App.PumpAndSettle();
        HsvColor pressed = color.Peek();
        SemanticsRange? range = scene.App.AccessibilityOf(scene.SliderThumb).Range;
        color.Set(new HsvColor(30, 0.9f, 0.6f, 0.4f));
        _ = scene.App.PumpAndSettle();
        double moved = scene.App.AccessibilityOf(scene.SliderThumb).Range!.Value.Value;

        Assert.Equal((30f, 0.5f, 0.6f, 0.4f), (pressed.Hue, pressed.Saturation, pressed.Value, pressed.Alpha));
        Assert.Equal((0.0, 100.0, 50.0), (range!.Value.Minimum, range.Value.Maximum, range.Value.Value));
        Assert.Equal(90.0, moved);
    }

    /// <summary>
    /// A hue slider runs from 0 to 359; an arrow and Control with an arrow move it by 1 and 30, and a step that would leave the range
    /// from an end goes on from the other end; Home and End go to the ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused hue slider at 350.
    ///
    /// Steps:
    /// - Press Control+Right; Control+Right; Right; Left; Control+Left; End; Home.
    ///
    /// Expected:
    /// - 359 (the step stops at the end), 0 (from the end it goes on from the other), 1, 0, 359, 359, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HueSlider_WrapsAtItsEnds()
    {
        var color = Signal.Create(new HsvColor(350, 1, 1));
        await using Scene scene = await Scene.StartAsync(color, ColorChannel.Hue);
        _ = scene.App.Focus(scene.SliderThumb);
        var read = new List<float>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            read.Add(color.Peek().Hue);
        }

        Press(Key.Right, KeyModifiers.Control);
        Press(Key.Right, KeyModifiers.Control);
        Press(Key.Right);
        Press(Key.Left);
        Press(Key.Left, KeyModifiers.Control);
        Press(Key.End);
        Press(Key.Home);

        Assert.Equal([359f, 0f, 1f, 0f, 359f, 359f, 0f], read);
    }

    /// <summary>
    /// The other channels stop at their ends, and Control with an arrow moves them by 10.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused value slider at 0.95.
    ///
    /// Steps:
    /// - Press Control+Right; Right; Control+Left; Page Down.
    ///
    /// Expected:
    /// - 1, 1, 0.9, 0.8.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueSlider_StopsAtItsEnds()
    {
        var color = Signal.Create(new HsvColor(0, 1, 0.95f));
        await using Scene scene = await Scene.StartAsync(color, ColorChannel.Value);
        _ = scene.App.Focus(scene.SliderThumb);
        var read = new List<float>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            read.Add(MathF.Round(color.Peek().Value, 2));
        }

        Press(Key.Right, KeyModifiers.Control);
        Press(Key.Right);
        Press(Key.Left, KeyModifiers.Control);
        Press(Key.PageDown);

        Assert.Equal([1f, 1f, 0.9f, 0.8f], read);
    }

    /// <summary>
    /// A color slider is named by its channel when the app names it not, and by the app's name when it does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A slider of each channel, in the English locale, and an alpha slider the app names "Transparency".
    ///
    /// Steps:
    /// - Read the names of their thumbs.
    ///
    /// Expected:
    /// - "Hue", "Saturation", "Value", "Opacity", and "Transparency".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sliders_AreNamedByTheirChannel()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                ColorSlider(color, ColorChannel.Hue),
                ColorSlider(color, ColorChannel.Saturation),
                ColorSlider(color, ColorChannel.Value),
                ColorSlider(color, ColorChannel.Alpha),
                ColorSlider(color, ColorChannel.Alpha).Accessible(new AccessibilityInfo { Name = "Transparency" })
            )
        );
        _ = app.PumpAndSettle();

        IEnumerable<string?> names = app.FindByRole(SemanticsRole.Slider).Select(e => app.AccessibilityOf(e).Name);

        Assert.Equal(["Hue", "Saturation", "Value", "Opacity", "Transparency"], names);
    }

    /// <summary>
    /// The area is named "Color picker" when the app gives it no name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An area with no name of the app's.
    ///
    /// Steps:
    /// - Read its name.
    ///
    /// Expected:
    /// - "Color picker".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Area_WithoutTheAppsName_HasItsOwn()
    {
        await using Scene scene = await Scene.StartAsync(Signal.Create(new HsvColor(0, 1, 1)));

        Assert.Equal("Color picker", scene.App.AccessibilityOf(scene.Area).Name);
    }

    /// <summary>
    /// The default look is 300 by 300 unless the app gives the area a size, smaller or larger; its layers fill the area, and a press
    /// at its corners and its center picks the color under the press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Areas of the default look: one of no size, one of 200 by 120, and one of 400 by 350.
    ///
    /// Steps:
    /// - Read the areas' and the layers' boxes; press the 200 by 120 area at its top left, at its bottom right (its last pixel, dragged past the edge), and at its center.
    ///
    /// Expected:
    /// - 300 by 300, 200 by 120, and 400 by 350, each layer as large as its area; the saturation and the value 0 and 1, 1 and 0, and
    ///   0.5 and 0.5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AreaDefaultLook_Is300Square_UnlessTheAppSizesIt_AndItsLayersFillIt()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1));
        Element plain = default;
        Element small = default;
        Element large = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Row(small = ColorArea(color).Width(200).Height(120)),
                    Row(plain = ColorArea(color)),
                    Row(large = ColorArea(color).Width(400).Height(350))
                ),
            new HeadlessOptions { Width = 800, Height = 900 }
        );
        _ = app.PumpAndSettle();

        foreach ((Element area, float width, float height) in new[] { (plain, 300f, 300f), (small, 200f, 120f), (large, 400f, 350f) })
        {
            Rect box = app.Frames.WindowBox(area.Node);
            Assert.Equal((width, height), (box.Width, box.Height));
            NodeHandle look = app.Tree.Nodes.GetRef(area.Node).FirstChild;
            for (NodeHandle layer = app.Tree.Nodes.GetRef(look).FirstChild; !layer.IsNone; layer = app.Tree.Nodes.GetRef(layer).NextSibling)
            {
                Assert.Equal(box, app.Frames.WindowBox(layer));
            }
        }

        Rect at = app.Frames.WindowBox(small.Node);

        // A press at a point of the area; the bottom right corner is the area's last pixel, dragged on past the edge, since the
        // pixel at (200, 120) is the next area's.
        (float, float) PickAt(int x, int y)
        {
            app.Pointer.Move((int)at.X + Math.Min(x, 199), (int)at.Y + Math.Min(y, 119));
            app.Pointer.Down();
            app.Pointer.Move((int)at.X + x, (int)at.Y + y);
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            HsvColor c = color.Peek();
            return (c.Saturation, c.Value);
        }

        Assert.Equal((0f, 1f), PickAt(0, 0));
        Assert.Equal((1f, 0f), PickAt(200, 120));
        Assert.Equal((0.5f, 0.5f), PickAt(100, 60));
    }

    /// <summary>
    /// A hue that rounds to 360 is 0 on the hue slider, inside its range of 0 to 359.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hue slider of the hue 359.7, the hue of #FF0001.
    ///
    /// Steps:
    /// - Read the slider's value.
    ///
    /// Expected:
    /// - 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HueSlider_ShowsAHueThatRoundsTo360AsZero()
    {
        var color = Signal.Create(new HsvColor(359.7f, 1, 1));
        await using Scene scene = await Scene.StartAsync(color);

        Assert.Equal(0.0, scene.App.AccessibilityOf(scene.SliderThumb).Range!.Value.Value);
    }

    /// <summary>
    /// A channel that is no value of the enumeration is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's root function that makes a color slider of the channel 9.
    ///
    /// Steps:
    /// - Start the window.
    ///
    /// Expected:
    /// - One report of an <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slider_RefusesAChannelOutOfTheEnum()
    {
        var color = Signal.Create(default(HsvColor));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => ColorSlider(color, (ColorChannel)9));

        ErrorReport report = Assert.Single(app.TakeExceptions());
        _ = Assert.IsType<ArgumentOutOfRangeException>(report.Exception);
    }

    /// <summary>
    /// The 29 names of the colors, at the boundaries of their ranges (design §13.1, "色の名前").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The primitives' strings of a window in the English locale.
    ///
    /// Steps:
    /// - Name colors on each side of the boundaries of the hues, of the light and the dark tones, and of the colors without hue.
    ///
    /// Expected:
    /// - The name of each side's range.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Names_FollowTheirBoundaries()
    {
        IReadOnlySignal<PrimitiveStrings>? used = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            used = PrimitiveStrings.Use();
            return Box();
        });
        PrimitiveStrings strings = used!.Get();

        string Name(float h, float s, float v) => ColorNames.NameOf(new HsvColor(h, s, v), strings);

        Assert.Equal(
            [
                "Red",
                "Orange",
                "Orange",
                "Yellow",
                "Yellow",
                "Green",
                "Green",
                "Cyan",
                "Cyan",
                "Blue",
                "Blue",
                "Purple",
                "Purple",
                "Pink",
                "Pink",
                "Red",
            ],
            new[] { 14.9f, 15, 44.9f, 45, 69.9f, 70, 164.9f, 165, 194.9f, 195, 254.9f, 255, 289.9f, 290, 344.9f, 345 }.Select(h => Name(h, 1, 1))
        );
        Assert.Equal(
            ["Light green", "Green", "Green", "Dark green"],
            [Name(120, 0.49f, 0.8f), Name(120, 0.5f, 0.8f), Name(120, 0.49f, 0.79f), Name(120, 1, 0.44f)]
        );
        Assert.Equal(
            ["Black", "Black", "Dark gray", "Gray", "Light gray", "White"],
            [Name(120, 1, 0.149f), Name(0, 0, 0.149f), Name(0, 0.149f, 0.39f), Name(0, 0, 0.4f), Name(0, 0, 0.65f), Name(0, 0, 0.85f)]
        );
    }

    /// <summary>
    /// The reading of hexadecimal digits (Issue #1595's decisions 2 and 7): 3, 4, 6, or 8 digits in either case, with or without the
    /// '#', the alpha last, 3 and 4 each doubled; any other text is no color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read each text.
    ///
    /// Expected:
    /// - The colors, with the alpha only from 4 and 8 digits; no color for 5 digits, a letter past F, or an empty text.
    /// </remarks>
    [Fact]
    public void Hex_ReadsThreeFourSixOrEightDigits()
    {
        (bool, Color, bool) Read(string text) => (TryParseHex(text, out Color c, out bool alpha), c, alpha);

        Assert.Equal((true, new Color(0x11, 0x22, 0x33), false), Read("#123"));
        Assert.Equal((true, new Color(0xAA, 0xBB, 0xCC, 0xDD), true), Read("abcd"));
        Assert.Equal((true, new Color(0x12, 0x34, 0x56), false), Read(" #123456 "));
        Assert.Equal((true, new Color(0x12, 0x34, 0x56, 0x78), true), Read("#12345678"));
        Assert.False(Read("#12345").Item1);
        Assert.False(Read("#12G").Item1);
        Assert.False(Read(string.Empty).Item1);
        Assert.Equal(("#123456", "#12345678"), (HexOf(new Color(0x12, 0x34, 0x56, 0x78), false), HexOf(new Color(0x12, 0x34, 0x56, 0x78), true)));
    }

    /// <summary>
    /// A drag on the area and the area's keys allocate nothing in the steady state, while no assistive technology reads the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An area and a hue slider of one color, after warming up a drag and the keys.
    ///
    /// Steps:
    /// - Measure the allocations of moves of a drag, then of the area's arrows.
    ///
    /// Expected:
    /// - Each move and each key changes the color, and none allocates.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragAndKeys_AllocateNothing()
    {
        var color = Signal.Create(new HsvColor(0, 0.5f, 0.5f));
        await using Scene scene = await Scene.StartAsync(color, ColorChannel.Hue);
        int changed = 0;
        scene.App.Pointer.Move(20, 20);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();

        void Move(int i)
        {
            HsvColor before = color.Peek();
            scene.App.Pointer.Move(20 + (i % 100), 20 + (i % 50));
            _ = scene.App.PumpAndSettle();
            changed += color.Peek() != before ? 1 : 0;
        }

        void Key(int i)
        {
            HsvColor before = color.Peek();
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);
            _ = scene.App.PumpAndSettle();
            changed += color.Peek() != before ? 1 : 0;
        }

        for (int i = 1; i < 200; i++)
        {
            Move(i);
        }

        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(100, i => Move(i + 1));
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        Assert.Equal(moves, changed);

        _ = scene.App.Focus(scene.Area);
        for (int i = 0; i < 200; i++)
        {
            Key(i);
        }

        changed = 0;
        int keys = PerformanceAssert.DoesNotAllocate(1_000, Key);
        Assert.Equal(keys, changed);
    }

    // An area of 200 × 100 with a thumb of 10 × 10 at (0, 0), and a slider of a channel under it, settled.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element area, Element areaThumb, Element sliderThumb) =>
            (App, Area, AreaThumb, SliderThumb) = (app, area, areaThumb, sliderThumb);

        public HeadlessApp App { get; }

        public Element Area { get; }

        public Element AreaThumb { get; }

        public Element SliderThumb { get; }

        public static async Task<Scene> StartAsync(Signal<HsvColor> color, ColorChannel channel = ColorChannel.Hue, string? name = null)
        {
            Element area = default;
            Element areaThumb = default;
            Element sliderThumb = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                area = ColorArea(
                    color,
                    new ColorAreaOptions { Look = _ => Box().Width(200).Height(100), Thumb = () => areaThumb = Box().Width(10).Height(10) }
                );
                if (name is not null)
                {
                    area = area.Accessible(new AccessibilityInfo { Name = name });
                }

                Element slider = ColorSlider(
                    color,
                    channel,
                    new ColorSliderOptions { Track = _ => Box().Width(200).Height(20), Thumb = () => sliderThumb = Box().Width(20).Height(20) }
                );
                return Column(Row(area), Row(slider));
            });
            _ = app.PumpAndSettle();
            return new Scene(app, area, areaThumb, sliderThumb);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
