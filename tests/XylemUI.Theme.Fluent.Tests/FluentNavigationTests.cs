using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent navigation view (row B5, design §13.1, "The navigation group", "Theme"): Fluent v9's react-nav in the pane, and WinUI's
// strip and band. Unless a test says otherwise, the view is 1,100 x 500 in a window of 1,200 x 600; its main list holds Home, Mail
// with the children Inbox and Sent, a line, a heading Media, and Music, and its foot's list Settings; every item but Inbox and Sent
// has icons, and Home is selected.
public sealed class FluentNavigationTests
{
    /// <summary>
    /// An item of the open pane takes Fluent v9's values: its height in each density, its place in the pane, its indent, its text, its
    /// colors, and its mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the left form with Mail open, in the density of the case; the light theme.
    ///
    /// Steps:
    /// - Pump; read Home, Mail, Inbox, and their marks.
    ///
    /// Expected:
    /// - Home is 246 wide (260 less 10 and 4) and 40 or 28 high, on colorNeutralBackground4 with its hovered and pressed shades, its
    ///   text colorNeutralForeground2 and strong, its filled icon shown; its mark is 4 by 20, 6 before the item, in
    ///   colorCompoundBrandForeground1. Mail is 2 below it, its text not strong, its line icon shown and no mark. Inbox's text
    ///   starts 46 from its item's start in both densities.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <param name="height">The height of an item.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationDensity.Medium, 40f)]
    [InlineData(NavigationDensity.Small, 28f)]
    public async Task OpenPane_TakesFluentsValues(NavigationDensity density, float height)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Left, density: density, expanded: ["Mail"]);
        HeadlessApp app = scene.App;
        (Part home, Part mail, Part inbox) = (scene.Of("Home"), scene.Of("Mail"), scene.Of("Inbox"));
        Rect homeRect = Place(app, home.Item);
        Rect mark = Place(app, home.Bar);
        NodeVisual look = VisualOf(app, home.Item);

        Assert.Equal((246f, height), (homeRect.Width, homeRect.Height));
        Assert.Equal((-6f, (height - 20) / 2, 4f, 20f), (mark.X - homeRect.X, mark.Y - homeRect.Y, mark.Width, mark.Height));
        Assert.Equal(homeRect.Y + height + 2, Place(app, mail.Item).Y);
        Assert.Equal((Paint?)c.ColorNeutralBackground4, look.Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground4Hover, look.States!.Hovered!.Value.Background);
        Assert.Equal((Paint?)c.ColorNeutralBackground4Pressed, look.States!.Pressed!.Value.Background);
        Assert.Equal((Color?)c.ColorNeutralForeground2, look.Foreground);
        Assert.Equal((Paint?)c.ColorCompoundBrandForeground1, VisualOf(app, home.Bar).Background);
        Assert.Equal((1f, 0f), (OpacityOf(app, home.Bar), OpacityOf(app, mail.Bar)));
        Assert.Equal((0f, 1f), (OpacityOf(app, home.Regular), OpacityOf(app, home.Filled)));
        Assert.Equal((1f, 0f), (OpacityOf(app, mail.Regular), OpacityOf(app, mail.Filled)));
        Assert.Equal(light.Typography.Body1Strong.Weight, app.Tree.TextStyleOf(home.Label).Font.Weight);
        Assert.Equal(light.Typography.Body1.Weight, app.Tree.TextStyleOf(mail.Label).Font.Weight);
        Assert.Equal(46f, Place(app, inbox.Label).X - Place(app, inbox.Item).X);
    }

    /// <summary>
    /// Closing the pane to the strip keeps every item, the heading, and the foot's list at their heights, and shows an icon alone in
    /// a square with its mark inside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the left form, open, the light theme.
    ///
    /// Steps:
    /// - Read each item's top; close the pane, pump, and read them again, with Home's box, icon, and mark, and the heading.
    ///
    /// Expected:
    /// - The tops are the same. Home is 40 by 40, 4 from the strip's edge, its icon in its middle and its mark at its start. The
    ///   heading's text is not drawn. Home is still named "Home".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Strip_KeepsTheHeights_AndShowsIconsAlone()
    {
        string[] keys = ["Home", "Mail", "Music", "Settings"];
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Left);
        HeadlessApp app = scene.App;
        float[] open = [.. keys.Select(k => Place(app, scene.Of(k).Item).Y)];

        scene.PaneOpen.Set(false);
        _ = app.PumpAndSettle();

        Part home = scene.Of("Home");
        Rect item = Place(app, home.Item);
        Rect icon = Place(app, home.Regular);
        Rect mark = Place(app, home.Bar);
        Assert.Equal(open, keys.Select(k => Place(app, scene.Of(k).Item).Y));
        Assert.Equal((4f, 40f, 40f), (item.X, item.Width, item.Height));
        Assert.Equal((10f, 10f), (icon.X - item.X, icon.Y - item.Y));
        Assert.Equal((0f, 10f, 4f, 20f), (mark.X - item.X, mark.Y - item.Y, mark.Width, mark.Height));
        Assert.Equal(0f, OpacityOf(app, app.Tree.Nodes.GetRef(scene.Heading.Node).Parent));
        Assert.Equal("Home", app.AccessibilityOf(new Element(app.Tree, home.Item)).Name);
    }

    /// <summary>
    /// The separator between the items takes a whole number of pixels in each form of the view (row W3).
    /// </summary>
    /// <param name="mode">The view's form.</param>
    /// <param name="open">Whether the pane is open.</param>
    /// <param name="scale">The screen's scale.</param>
    /// <param name="pixels">The separator's pixels.</param>
    /// <remarks>
    /// Preconditions:
    /// - The view in one form, at 125 % or 150 %, whose third item is a separator.
    ///
    /// Steps:
    /// - Pump; find the boxes without children that are between 0 and 3 thick and 20 or more long.
    ///
    /// Expected:
    /// - The separator is among them, across the form's axis: 1 pixel thick at 125 % and 2 at 150 %.
    /// </remarks>
    [UiTheory]
    [InlineData(NavigationViewMode.Left, true, 1.25f, 1)]
    [InlineData(NavigationViewMode.Left, true, 1.5f, 2)]
    [InlineData(NavigationViewMode.Left, false, 1.25f, 1)]
    [InlineData(NavigationViewMode.Left, false, 1.5f, 2)]
    [InlineData(NavigationViewMode.Top, true, 1.25f, 1)]
    [InlineData(NavigationViewMode.Top, true, 1.5f, 2)]
    public async Task Separator_IsWholePixelsThick(NavigationViewMode mode, bool open, float scale, int pixels)
    {
        await using Scene scene = await Scene.StartAsync(mode, scale: scale);
        scene.PaneOpen.Set(open);
        _ = scene.App.PumpAndSettle();

        UiTree tree = scene.App.Tree;
        var lines = new List<Rect>();
        NodeHandle top = scene.Of("Home").Item;
        while (!tree.Nodes.GetRef(top).Parent.IsNone)
        {
            top = tree.Nodes.GetRef(top).Parent;
        }

        Find(top);
        bool vertical = mode == NavigationViewMode.Top;
        Assert.Contains(lines, line => vertical == line.Height > line.Width);
        Assert.All(lines.Where(line => vertical == line.Height > line.Width), line => Near(pixels, (vertical ? line.Width : line.Height) * scale));

        void Find(NodeHandle node)
        {
            NodeHandle child = tree.Nodes.GetRef(node).FirstChild;
            Rect rect = tree.Nodes.GetRef(node).Layout.Rect;
            float thin = Math.Min(rect.Width, rect.Height);
            if (child.IsNone && thin > 0 && thin < 3 && Math.Max(rect.Width, rect.Height) >= 20)
            {
                lines.Add(rect);
            }

            for (; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                Find(child);
            }
        }
    }

    /// <summary>
    /// The pane that opens over the content leaves with its motion and is gone, with the list of its foot, whose items go before the
    /// main list's (Issue #2116: the app ended when the leave did).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the compact form, its pane closed, with motion; a main list and a foot. With no accessibility tree, or with one that
    ///   is active from the start.
    ///
    /// Steps:
    /// - Press the pane's button with the pointer, settle, and count the popups; press Space, on the button of the pane that opened;
    ///   settle, and count them again. Do both once more.
    ///
    /// Expected:
    /// - 1, 0, 1, 0; the app goes on, with the strip's items.
    /// </remarks>
    /// <param name="accessibility">Whether the accessibility tree is active.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OverlayPane_ClosesWithItsMotion(bool accessibility)
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.LeftCompact, paneOpen: false);
        HeadlessApp app = scene.App;
        var popups = new List<int>();
        if (accessibility)
        {
            _ = app.AccessibilityTree();
        }

        for (int i = 0; i < 2; i++)
        {
            Element button = app.FindByRole(SemanticsRole.Button)[0];
            app.Pointer.Click(button);
            _ = app.PumpAndSettle();
            popups.Add(app.Popups.Count);
            _ = app.Keyboard.Press(Key.Space);
            _ = app.PumpAndSettle();
            popups.Add(app.Popups.Count);
        }

        Assert.Equal([1, 0, 1, 0], popups);
        Assert.True(app.Tree.Nodes.IsAlive(scene.Of("Home").Item));
    }

    /// <summary>
    /// In high contrast the selected item is Highlight with HighlightText, and its mark lies inside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the left form, a high-contrast theme whose eight colors differ.
    ///
    /// Steps:
    /// - Pump; read Home, its mark, and Mail.
    ///
    /// Expected:
    /// - Home's ground is Highlight, its text and its mark HighlightText, and its mark at the item's start. Mail's ground is Window;
    ///   hovered, it is Highlight with HighlightText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_SelectedItem_IsHighlight()
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Left, appearance: HighContrast);
        HeadlessApp app = scene.App;
        Part home = scene.Of("Home");
        NodeVisual look = VisualOf(app, home.Item);
        NodeVisual mail = VisualOf(app, scene.Of("Mail").Item);

        Assert.Equal((Paint?)DarkContrast.Highlight, look.Background);
        Assert.Equal((Color?)DarkContrast.HighlightText, look.Foreground);
        Assert.Equal((Paint?)DarkContrast.HighlightText, VisualOf(app, home.Bar).Background);
        Assert.Equal(Place(app, home.Item).X, Place(app, home.Bar).X);
        Assert.Equal((Paint?)DarkContrast.Window, mail.Background);
        Assert.Equal((Paint?)DarkContrast.Highlight, mail.States!.Hovered!.Value.Background);
        Assert.Equal((Color?)DarkContrast.HighlightText, mail.States!.Hovered!.Value.Foreground);
    }

    /// <summary>
    /// In high contrast the mark of a disabled selected item is GrayText, on a ground that is not painted in Highlight (the owner's
    /// decision, Issue #1258, comment 7957332174).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the form of the case, a high-contrast theme whose eight colors differ, and Home, the selected item, disabled.
    ///
    /// Steps:
    /// - Pump; read the disabled looks of Home and of its mark, and whether the mark is disabled with its item.
    ///
    /// Expected:
    /// - The mark is disabled and shown, in GrayText; Home's ground is Window with GrayText.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left)]
    [InlineData(NavigationViewMode.LeftCompact)]
    [InlineData(NavigationViewMode.Top)]
    public async Task HighContrast_DisabledSelectedItem_HasAGrayMark(NavigationViewMode mode)
    {
        await using Scene scene = await Scene.StartAsync(mode, appearance: HighContrast, disabled: "Home");
        HeadlessApp app = scene.App;
        Part home = scene.Of("Home");
        PaintStyle look = VisualOf(app, home.Item).States!.Disabled!.Value;

        Assert.True((app.Tree.Nodes.GetRef(home.Bar).Pseudo & PseudoState.Disabled) != 0);
        Assert.Equal(1f, OpacityOf(app, home.Bar));
        Assert.Equal((Paint?)DarkContrast.GrayText, VisualOf(app, home.Bar).States!.Disabled!.Value.Background);
        Assert.Equal(((Paint?)DarkContrast.Window, (Color?)DarkContrast.GrayText), (look.Background, look.Foreground));
    }

    /// <summary>
    /// A mark of the pane fades in over 100 ms where it is, and the mark before goes at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the left form.
    ///
    /// Steps:
    /// - Select Music and pump 0 ms, 50 ms, and 60 ms, reading the marks after each.
    ///
    /// Expected:
    /// - Music's mark at 0, 0.5, and 1, with no transform; Home's at 0 from the first frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PaneMark_FadesInWhereItIs()
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Left);
        HeadlessApp app = scene.App;
        (Part home, Part music) = (scene.Of("Home"), scene.Of("Music"));
        var seen = new List<float>();

        scene.Selected.Set("Music");
        foreach (int ms in (int[])[0, 50, 60])
        {
            app.Pump(TimeSpan.FromMilliseconds(ms));
            seen.Add(OpacityOf(app, music.Bar));
            Assert.Equal(0f, OpacityOf(app, home.Bar));
            Assert.Equal(Matrix3x2.Identity, TransformOf(app, music.Bar));
        }

        Assert.Equal([0f, 0.5f, 1f], seen.Select(v => MathF.Round(v, 3)));
    }

    /// <summary>
    /// The band's bar stretches from the item selected before to the new one in the first third of 600 ms and shrinks there in the
    /// rest, and a selection on the way leaves from where the bar is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the top form, the light theme.
    ///
    /// Steps:
    /// - Read the bar's rest places on Home and Music. Select Music; pump 0, 200, 200, and 210 ms, reading the bar on Music after
    ///   each. Select Home; pump 0 and 100 ms; read the bar's ends; select Music and pump 0 ms; read them.
    ///
    /// Expected:
    /// - The bar is 16 by 3, 4 above the item's bottom, in the item's middle. It starts on Home's place, reaches from Home's start to
    ///   Music's end at 200 ms, ends at Music's end from then on, and rests on Music at 610 ms, when Home's bar is not shown. The ends
    ///   after the second change of the selection are those before it. No frame lays anything out.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BandBar_StretchesAndShrinks_FromWhereItIs()
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Top);
        HeadlessApp app = scene.App;
        (Part home, Part music) = (scene.Of("Home"), scene.Of("Music"));
        (float Start, float End) homeRest = Ends(app, home.Bar);
        Rect bar = Place(app, home.Bar);
        Rect item = Place(app, home.Item);
        Assert.Equal((44f, 16f, 3f), (item.Height, bar.Width, bar.Height));
        Near(4, item.Y + item.Height - bar.Y - bar.Height);
        Near(item.X + (item.Width / 2), bar.X + 8);

        scene.Selected.Set("Music");
        app.Pump(TimeSpan.Zero);
        (float Start, float End) at0 = Ends(app, music.Bar);
        app.Pump(TimeSpan.FromMilliseconds(200));
        (float Start, float End) at200 = Ends(app, music.Bar);
        (float Start, float End) left200 = Ends(app, home.Bar);
        app.Pump(TimeSpan.FromMilliseconds(200));
        (float Start, float End) at400 = Ends(app, music.Bar);
        int passes = app.Frames.LayoutPasses;
        app.Pump(TimeSpan.FromMilliseconds(210));
        (float Start, float End) rest = Ends(app, music.Bar);
        Rect musicItem = Place(app, music.Item);

        Near(homeRest, at0);
        Near((homeRest.Start, rest.End), at200);
        Near(at200, left200);
        Near(rest.End, at400.End);
        Assert.InRange(at400.Start, homeRest.Start, rest.Start);
        Near(16, rest.End - rest.Start);
        Near(musicItem.X + (musicItem.Width / 2), (rest.Start + rest.End) / 2);
        Assert.Equal((0f, 1f), (OpacityOf(app, home.Bar), OpacityOf(app, music.Bar)));
        Assert.Equal(0, passes);

        scene.Selected.Set("Home");
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(100));
        (float Start, float End) before = Ends(app, home.Bar);
        scene.Selected.Set("Music");
        app.Pump(TimeSpan.Zero);
        Near(before, Ends(app, music.Bar));
        Assert.True(before.End - before.Start > 16);

        // The bar and the fade are still under way, and an app ends at rest.
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The band's bar rests at once on an item that was in the "More" menu: the item had no place to slide to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the top form, 300 wide, so that Music is in the "More" menu.
    ///
    /// Steps:
    /// - Select Music and pump 0 ms; read the bars. Select Home and pump to rest; read Home's.
    ///
    /// Expected:
    /// - Music is hidden before. Then it lies in the band, its bar shown with no transform, and Home's is not shown. Home's bar is
    ///   at its rest in the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BandBar_ItemOfTheMoreMenu_RestsAtOnce()
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Top, width: 300);
        HeadlessApp app = scene.App;
        (Part home, Part music) = (scene.Of("Home"), scene.Of("Music"));
        Assert.False(IsShown(app, music.Item));

        scene.Selected.Set("Music");
        app.Pump(TimeSpan.Zero);

        Assert.True(IsShown(app, music.Item));
        Assert.Equal((0f, 1f), (OpacityOf(app, home.Bar), OpacityOf(app, music.Bar)));
        Assert.Equal(Matrix3x2.Identity, TransformOf(app, music.Bar));

        scene.Selected.Set("Home");
        _ = app.PumpAndSettle();
        Assert.Equal((1f, 0f), (OpacityOf(app, home.Bar), OpacityOf(app, music.Bar)));
        Assert.Equal(Matrix3x2.Identity, TransformOf(app, home.Bar));
    }

    /// <summary>
    /// The chevron of an item with children turns as they open: a quarter in the pane and a half in the band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the form of the case; Mail closed.
    ///
    /// Steps:
    /// - Read the chevron's transform. Click Mail and pump to rest; read it. Click Mail again and pump to rest; read it.
    ///
    /// Expected:
    /// - No turn, the turn of the case, and no turn.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <param name="turn">The turn in quarters.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left, 1)]
    [InlineData(NavigationViewMode.Top, 2)]
    public async Task Chevron_TurnsAsTheChildrenOpen(NavigationViewMode mode, int turn)
    {
        await using Scene scene = await Scene.StartAsync(mode);
        HeadlessApp app = scene.App;
        var mail = new Element(app.Tree, scene.Of("Mail").Item);
        NodeHandle body = app.Tree.Nodes.GetRef(mail.Node).FirstChild;
        NodeHandle chevron = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(body).NextSibling).FirstChild;
        Vector2 closed = Turned();

        app.Pointer.Click(mail);
        _ = app.PumpAndSettle();
        Vector2 open = Turned();
        app.Pointer.Click(mail);
        _ = app.PumpAndSettle();

        var expected = Vector2.Transform(Vector2.UnitX, Matrix3x2.CreateRotation(turn * MathF.PI / 2));
        Assert.Equal(Vector2.UnitX, closed);
        Assert.Equal(0, Vector2.Distance(expected, open), 0.001f);
        Assert.Equal(0, Vector2.Distance(Vector2.UnitX, Turned()), 0.001f);

        Vector2 Turned() => Vector2.Transform(Vector2.UnitX, TransformOf(app, chevron));
    }

    /// <summary>
    /// A density that is not a value of its enum is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app.
    ///
    /// Steps:
    /// - Make a view with the density one after the last value, in an app's root function.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> naming the density.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Density_OutOfRange_IsRefused()
    {
        string? refused = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                refused = Assert.Throws<ArgumentOutOfRangeException>(static () => View(NavigationDensity.Small + 1)).ParamName;
                return Box();
            },
            Options(Light)
        );

        Assert.Equal("density", refused);

        static Element View(NavigationDensity density) =>
            Fluent.NavigationView(
                Signal.Create<IReadOnlyList<string>>(["Home"]),
                static s => s,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => false,
                Signal.Create<string?>("Home"),
                static look => Elements.Text(() => look.Item.Get()),
                static item => Elements.Text(() => item.Get()),
                density: density
            );
    }

    /// <summary>
    /// The Fluent view passes the app's content for no selection to the primitive: it shows while no item is selected, and hides
    /// while one is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent view in the left form with nothing selected and a content for no selection that counts its makes.
    ///
    /// Steps:
    /// - Pump; read the makes and whether the content shows. Select Home; read whether it shows. Write null; read the makes and
    ///   whether it shows.
    ///
    /// Expected:
    /// - 1 and shown; hidden; 1 and shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelectionContent_PassesThrough()
    {
        Signal<string?> selected = Signal.Create<string?>(null);
        int made = 0;
        Element none = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .NavigationView(
                        Signal.Create<IReadOnlyList<string>>(["Home"]),
                        static s => s,
                        static _ => Signal.Create<IReadOnlyList<string>>([]),
                        static _ => false,
                        selected,
                        static look => Elements.Text(() => look.Item.Get()),
                        static item => Elements.Text(() => item.Get()),
                        options: new NavigationViewOptions<string, string>
                        {
                            Mode = NavigationViewMode.Left,
                            NoSelectionContent = () =>
                            {
                                made++;
                                return none = Box().Width(100).Height(100);
                            },
                        }
                    )
                    .Width(1100)
                    .Height(500),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        var seen = new List<string> { $"{made} {Shown()}" };
        selected.Set("Home");
        _ = app.PumpAndSettle();
        seen.Add($"{Shown()}");
        selected.Set(null);
        _ = app.PumpAndSettle();
        seen.Add($"{made} {Shown()}");

        Assert.Equal(["1 True", "False", "1 True"], seen);

        bool Shown()
        {
            for (NodeHandle at = none.Node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
            {
                if (app.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// The band's bar rests on the new item at once with less motion asked for, and when no item was selected before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the top form; once with the OS asking for less motion, and once without.
    ///
    /// Steps:
    /// - With less motion, select Music. Without, select none and pump, then select Music. Pump 0 ms and read the bars.
    ///
    /// Expected:
    /// - Music's bar is shown with no transform, and Home's is not shown, already while none is selected.
    /// </remarks>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BandBar_LessMotionOrNoneBefore_RestsAtOnce(bool reduceMotion)
    {
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Top, reduceMotion: reduceMotion);
        HeadlessApp app = scene.App;
        if (!reduceMotion)
        {
            scene.Selected.Set(null);
            _ = app.PumpAndSettle();
            Assert.Equal(0f, OpacityOf(app, scene.Of("Home").Bar));
        }

        scene.Selected.Set("Music");
        app.Pump(TimeSpan.Zero);

        Part music = scene.Of("Music");
        Assert.Equal((Matrix3x2.Identity, 1f), (TransformOf(app, music.Bar), OpacityOf(app, music.Bar)));
        Assert.Equal(0f, OpacityOf(app, scene.Of("Home").Bar));

        // The bar and the fade are still under way, and an app ends at rest.
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The children of an item of the band open on the menu's surface, in the menu's colors, with the first level not indented.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the top form, the light theme.
    ///
    /// Steps:
    /// - Click Mail and pump; read Inbox and the surface around the list.
    ///
    /// Expected:
    /// - Inbox is on colorNeutralBackground1, its text 10 from its start; the surface is colorNeutralBackground1 with a padding of 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flyout_LiesOnTheMenusSurface()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using Scene scene = await Scene.StartAsync(NavigationViewMode.Top);
        HeadlessApp app = scene.App;

        app.Pointer.Click(new Element(app.Tree, scene.Of("Mail").Item));
        _ = app.PumpAndSettle();

        Part inbox = scene.Of("Inbox");
        Rect item = Place(app, inbox.Item);
        NodeHandle surface = inbox.Item;
        while (VisualOf(app, surface)?.BorderPaint is null)
        {
            surface = app.Tree.Nodes.GetRef(surface).Parent;
        }

        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, inbox.Item).Background);
        Assert.Equal(10f, Place(app, inbox.Label).X - item.X);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, surface).Background);
        Assert.Equal(5f, item.X - Place(app, surface).X);
    }

    /// <summary>
    /// The frames of the band's slide and of the pane's fade allocate nothing and lay nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the form of the case, settled.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, select Home or Music in turn and pump
    ///   16 ms; the run pumps 16 ms.
    ///
    /// Expected:
    /// - 0 bytes in every window; the last run presented a frame, with no layout.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left)]
    [InlineData(NavigationViewMode.Top)]
    public async Task MarkFrames_AllocateNothing(NavigationViewMode mode)
    {
        await using Scene scene = await Scene.StartAsync(mode);
        HeadlessApp app = scene.App;
        int presented = 0;

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            i =>
            {
                scene.Selected.Set(scene.Selected.Peek() == "Home" ? "Music" : "Home");
                app.Pump(TimeSpan.FromMilliseconds(16));
                presented = app.PresentCount;
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );

        Assert.True(app.PresentCount > presented);
        Assert.Equal(0, app.Frames.LayoutPasses);

        // The bar and the fade are still under way, and an app ends at rest.
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A switch between the light and the dark theme allocates nothing and lays nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the form of the case, whose theme a signal gives, light at first; both themes shown once.
    ///
    /// Steps:
    /// - Set the dark theme and read whether a layout is queued; pump. Under <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: set
    ///   the light theme and pump, set the dark theme and pump.
    ///
    /// Expected:
    /// - No layout is queued; 0 bytes in every window.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left)]
    [InlineData(NavigationViewMode.LeftCompact)]
    [InlineData(NavigationViewMode.Top)]
    public async Task ThemeSwitch_AllocatesNothing_AndLaysNothingOut(NavigationViewMode mode)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> theme = Signal.Create(light);
        await using Scene scene = await Scene.StartAsync(mode, theme: theme);
        HeadlessApp app = scene.App;
        theme.Set(dark);
        _ = app.PumpAndSettle();
        theme.Set(light);
        _ = app.PumpAndSettle();

        theme.Set(dark);
        int queued = app.Tree.MainWindow.LayoutRoots.Count;
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(50, _ =>
        {
            theme.Set(light);
            _ = app.PumpAndSettle();
            theme.Set(dark);
            _ = app.PumpAndSettle();
        });

        Assert.Equal(0, queued);
    }

    /// <summary>
    /// The open pane, the strip with a flyout, and the band with its "More" menu match their goldens in light, dark, and high contrast
    /// (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 480 x 440 with WARP and the view over it, in the form of the case; Mail open and Inbox selected in the pane. The
    ///   OS's appearance is light, dark, or a high-contrast theme.
    ///
    /// Steps:
    /// - Pump. In the strip, click Mail; in the band, click "More". Pump and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-navigation-(pane, strip, or band)-(light, dark, or high-contrast).png.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <param name="form">The form's part of the golden's name.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="look">The variant's part of the golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left, "pane", ThemeVariant.Light, "light")]
    [InlineData(NavigationViewMode.Left, "pane", ThemeVariant.Dark, "dark")]
    [InlineData(NavigationViewMode.Left, "pane", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData(NavigationViewMode.LeftCompact, "strip", ThemeVariant.Light, "light")]
    [InlineData(NavigationViewMode.LeftCompact, "strip", ThemeVariant.Dark, "dark")]
    [InlineData(NavigationViewMode.LeftCompact, "strip", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData(NavigationViewMode.Top, "band", ThemeVariant.Light, "light")]
    [InlineData(NavigationViewMode.Top, "band", ThemeVariant.Dark, "dark")]
    [InlineData(NavigationViewMode.Top, "band", ThemeVariant.HighContrast, "high-contrast")]
    public async Task View_EachFormAndVariant_MatchesItsGolden(NavigationViewMode mode, string form, ThemeVariant variant, string look)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        await using Scene scene = await Scene.StartAsync(
            mode,
            appearance: os,
            expanded: mode == NavigationViewMode.Left ? ["Mail"] : [],
            selected: mode == NavigationViewMode.Top ? "Home" : "Inbox",
            golden: true
        );
        HeadlessApp app = scene.App;
        if (mode == NavigationViewMode.LeftCompact)
        {
            app.Pointer.Click(new Element(app.Tree, scene.Of("Mail").Item));
        }
        else if (mode == NavigationViewMode.Top)
        {
            app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "More")[0]);
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-navigation-{form}-{look}.png");
    }

    // Whether nothing from a node up to the root hides it, as the band hides an item of its "More" menu.
    private static bool IsShown(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (app.Tree.Nodes.GetRef(at).HidesSubtree)
            {
                return false;
            }
        }

        return true;
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static float OpacityOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Opacity ?? 1;

    private static Matrix3x2 TransformOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Transform ?? Matrix3x2.Identity;

    private static Rect Place(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        (float x, float y) = (box.X, box.Y);
        for (NodeHandle at = app.Tree.Nodes.GetRef(node).Parent; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            Rect holder = app.Tree.GetRect(at);
            (x, y) = (x + holder.X, y + holder.Y);
        }

        return new Rect(x, y, box.Width, box.Height);
    }

    // The two ends of a bar as it is drawn, its transform being about its middle.
    private static (float Start, float End) Ends(HeadlessApp app, NodeHandle bar)
    {
        Rect box = Place(app, bar);
        Matrix3x2 m = TransformOf(app, bar);
        float middle = box.X + (box.Width / 2) + m.M31;
        float half = box.Width / 2 * m.M11;
        return (middle - half, middle + half);
    }

    private static void Near(float expected, float actual) => Assert.InRange(actual, expected - 0.02f, expected + 0.02f);

    private static void Near((float Start, float End) expected, (float Start, float End) actual)
    {
        Near(expected.Start, actual.Start);
        Near(expected.End, actual.End);
    }

    // The nodes of an item's look; no icons for an item with none.
    private readonly record struct Part(NodeHandle Item, NodeHandle Label, NodeHandle Bar, NodeHandle Regular, NodeHandle Filled);

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, List<Element>> _labels = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<string?> Selected { get; private init; } = null!;

        public Signal<bool> PaneOpen { get; } = Signal.Create(true);

        public Element Heading => _labels["Media"][^1];

        public static async Task<Scene> StartAsync(
            NavigationViewMode mode,
            NavigationDensity density = NavigationDensity.Medium,
            string[]? expanded = null,
            string selected = "Home",
            SystemAppearance? appearance = null,
            bool reduceMotion = false,
            Signal<FluentTheme>? theme = null,
            bool golden = false,
            string? disabled = null,
            float width = 1100,
            float scale = 1,
            bool paneOpen = true
        )
        {
            var scene = new Scene { Selected = Signal.Create<string?>(selected) };
            scene.PaneOpen.Set(paneOpen);
            IReadOnlyList<string> foot = ["Settings"];
            var options = new NavigationViewOptions<string, string>
            {
                Mode = mode,
                KindOf = static s =>
                    s switch
                    {
                        "-" => NavigationItemKind.Separator,
                        "Media" => NavigationItemKind.Header,
                        _ => NavigationItemKind.Item,
                    },
                FooterItems = Signal.Create(foot),
                Expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(expanded ?? [])),
                PaneOpen = scene.PaneOpen,
                IsEnabled = s => s != disabled,
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    if (theme is not null)
                    {
                        FluentTheme.RequestForWindow(theme);
                    }

                    Element view = Fluent.NavigationView(
                        Signal.Create<IReadOnlyList<string>>(["Home", "Mail", "-", "Media", "Music"]),
                        static s => s,
                        static s => Signal.Create<IReadOnlyList<string>>(s == "Mail" ? ["Inbox", "Sent"] : []),
                        static s => s == "Mail",
                        scene.Selected,
                        scene.Label,
                        static item => Elements.Text(() => "The page " + item.Get()).Padding(24),
                        static s =>
                            s switch
                            {
                                "Home" => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
                                "Mail" => new NavigationIcons(FluentIcons.Mail20Regular, FluentIcons.Mail20Filled),
                                "Music" => new NavigationIcons(FluentIcons.MusicNote220Regular, FluentIcons.MusicNote220Filled),
                                "Settings" => new NavigationIcons(FluentIcons.Settings20Regular, FluentIcons.Settings20Filled),
                                _ => null,
                            },
                        options,
                        density
                    );
                    return golden ? view.Width(mode == NavigationViewMode.Top ? 380 : 480).Height(440) : view.Width(width).Height(500);
                },
                Options(appearance ?? Light) with
                {
                    Width = golden ? 480 : 1200,
                    Height = golden ? 440 : 600,
                    ReduceMotion = reduceMotion,
                    Scale = scale,
                    Renderer = golden ? () => new WarpRenderer() : null,
                }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Part Of(string key)
        {
            UiTree tree = App.Tree;
            NodeHandle label = _labels[key].Last(l => tree.Nodes.IsAlive(l.Node)).Node;
            NodeHandle body = tree.Nodes.GetRef(tree.Nodes.GetRef(label).Parent).Parent;
            NodeHandle item = tree.Nodes.GetRef(body).Parent;
            NodeHandle bar = tree.Nodes.GetRef(tree.Nodes.GetRef(item).LastChild).FirstChild;
            NodeHandle first = tree.Nodes.GetRef(body).FirstChild;
            bool hasIcon = first != tree.Nodes.GetRef(label).Parent;
            return new Part(
                item,
                label,
                bar,
                hasIcon ? tree.Nodes.GetRef(first).FirstChild : default,
                hasIcon ? tree.Nodes.GetRef(first).LastChild : default
            );
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element Label(NavigationItemLook<string> look)
        {
            IReadOnlySignal<string> item = look.Item;
            Element label = Elements.Text(() => item.Get());
            string key = item.Get();
            if (!_labels.TryGetValue(key, out List<Element>? list))
            {
                _labels[key] = list = [];
            }

            list.Add(label);
            return label;
        }
    }
}
