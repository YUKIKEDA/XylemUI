using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent dialog, its button row, the Fluent dialog presenter, and the Fluent drawer (row B7, design §13.1, "The dialog and
// flyout group", "Theme"): Fluent v9's react-dialog and react-drawer values.
public sealed class FluentDialogTests
{
    /// <summary>
    /// A Fluent dialog takes Fluent v9's values in light and in high contrast: the surface's colors, border, corners, and two
    /// shadows, its padding of 24, its width of 600 in a wide window, the backdrop of colorBackgroundOverlay, and the window's
    /// margin of 24.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 × 600, light or high contrast, with a closed Fluent dialog of a box of 100 × 40.
    ///
    /// Steps:
    /// - Open it; settle; read the box's ancestors: the surface, the box around it, the primitive's surface, and the backdrop.
    ///
    /// Expected:
    /// - The surface: colorNeutralBackground1, colorNeutralForeground1, a border of colorTransparentStroke, corners
    ///   borderRadiusXLarge, shadow64's key shadow, and the box 25 in from its left and top (24 and the border's 1). The box around
    ///   it: corners borderRadiusXLarge and shadow64's ambient shadow, 600 wide, at x 100. The backdrop: colorBackgroundOverlay,
    ///   the size of the window.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Dialog_TakesFluentsValues(ThemeVariant variant)
    {
        var open = Signal.Create(false);
        Element content = default;
        IReadOnlySignal<FluentTheme>? theme = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                theme = FluentTheme.UseForControl();
                return Fluent.Dialog(open, () => content = Box().Width(100).Height(40));
            },
            Options(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle surface = Parent(app, content.Node);
        NodeHandle wrap = Parent(app, surface);
        NodeHandle backdrop = Parent(app, Parent(app, wrap));
        NodeVisual s = VisualOf(app, surface);
        FluentTheme t = theme!.Get();
        FluentColors c = t.Colors;

        Assert.Equal((Paint?)c.ColorNeutralBackground1, s.Background);
        Assert.Equal(c.ColorNeutralForeground1, s.Foreground);
        Assert.Equal((Paint?)c.ColorTransparentStroke, s.BorderPaint);
        Assert.Equal(new CornerRadii(t.Radii.BorderRadiusXLarge), s.Radii);
        Assert.Equal(t.Shadows.Shadow64.Key, s.Shadow);
        Assert.Equal(25f, app.Tree.GetRect(content.Node).X - app.Tree.GetRect(surface).X);
        Assert.Equal(25f, app.Tree.GetRect(content.Node).Y - app.Tree.GetRect(surface).Y);
        Assert.Equal(new CornerRadii(t.Radii.BorderRadiusXLarge), VisualOf(app, wrap).Radii);
        Assert.Equal(t.Shadows.Shadow64.Ambient, VisualOf(app, wrap).Shadow);
        Assert.Equal((100f, 600f), (WindowRect(app, wrap).X, WindowRect(app, wrap).Width));
        Assert.Equal((Paint?)new Paint(c.ColorBackgroundOverlay), VisualOf(app, backdrop).Background);
        Assert.Equal((800f, 600f), (app.Tree.GetRect(backdrop).Width, app.Tree.GetRect(backdrop).Height));
    }

    /// <summary>
    /// In a window at most 480 wide, the Fluent dialog's surface fills the room inside the margin of 24, and its button row stacks
    /// its buttons and stretches them across; in a wider window, the surface is as wide as the room up to 600, and the buttons stand
    /// in a row at its end, 8 apart. 480 stacks and 481 does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 400 high and 400, 480, 481, or 800 wide, with a closed Fluent dialog of a column of a box of 100 × 40
    ///   and a Fluent button row of "Save" (the default) and "Cancel".
    ///
    /// Steps:
    /// - Open it; settle; read the box around the surface and the two buttons.
    ///
    /// Expected:
    /// - The box is the window's width less 48, at most 600, centered: 352, 432, 433, and 600. At 400 and 480 the buttons are as
    ///   wide as the row, the one 8 under the other; at 481 and 800 they are on one line, 8 apart, the last one ending at the
    ///   row's end.
    /// </remarks>
    /// <param name="width">The window's width.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(400f)]
    [InlineData(480f)]
    [InlineData(481f)]
    [InlineData(800f)]
    public async Task Dialog_InANarrowWindow_FillsTheRoomAndStacksTheButtons(float width)
    {
        var open = Signal.Create(false);
        Element box = default;
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Dialog(open, () => Column(box = Box().Width(100).Height(40), row = Fluent.DialogButtons(Buttons, _ => { }))),
            Options(Light) with
            {
                Width = width,
                Height = 400,
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        Rect wrap = WindowRect(app, Parent(app, Parent(app, Parent(app, box.Node))));
        float expected = MathF.Min(width - 48, 600);

        Assert.Equal(((width - expected) / 2, expected), (wrap.X, wrap.Width));
        AssertButtonRow(app, row.Node, stacked: width <= 480);
    }

    /// <summary>
    /// A Fluent dialog that is open while the window crosses 480 stacks its buttons and puts them back in a row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 800 × 400, with an open Fluent dialog of a box and a Fluent button row of "Save" (the default)
    ///   and "Cancel"; settled.
    ///
    /// Steps:
    /// - Read the buttons. Make the window 480 wide; settle; read them. Make it 481 wide; settle; read them.
    ///
    /// Expected:
    /// - In a row, then stacked, then in a row again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Dialog_WhenTheWindowCrosses480WhileOpen_StacksAndUnstacksTheButtons()
    {
        var open = Signal.Create(true);
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Dialog(open, () => Column(Box().Width(100).Height(40), row = Fluent.DialogButtons(Buttons, _ => { }))),
            Options(Light) with
            {
                Width = 800,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();
        AssertButtonRow(app, row.Node, stacked: false);

        app.Resize(480, 400);
        _ = app.PumpAndSettle();
        AssertButtonRow(app, row.Node, stacked: true);

        app.Resize(481, 400);
        _ = app.PumpAndSettle();
        AssertButtonRow(app, row.Node, stacked: false);
    }

    /// <summary>
    /// A Fluent dialog's button row that turns between a row and a stack as the window crosses 480 allocates nothing, as a resize
    /// that does not cross (design §13.1, "The dialog and flyout group", "Theme"; zero allocation on the frame path).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 800 × 400, with an open Fluent dialog of a box and a Fluent button row of "Save" (the default)
    ///   and "Cancel"; settled; the window resized across 480 and back once.
    ///
    /// Steps:
    /// - 20 times: resize the window from 490 to 470, then from 470 to 490, settling after each, and count the bytes; resize it
    ///   from 490 to 495 and from 495 to 490 the same way, and count the bytes. After each first resize, note whether the second
    ///   button sits below the first (read from the layout, which allocates nothing).
    ///
    /// Expected:
    /// - The fewest bytes of both are 0. The buttons were stacked after each of the 21 resizes to 470 (the one before the loop
    ///   included) and after none of the 20 to 495; the last crossing left the row in a row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Dialog_CrossingTheNarrowWindow_AllocatesNothing()
    {
        var open = Signal.Create(true);
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Dialog(open, () => Column(Box().Width(100).Height(40), row = Fluent.DialogButtons(Buttons, _ => { }))),
            Options(Light) with
            {
                Width = 800,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();
        int stacked = 0;
        _ = Twice(470, 490);

        long crossing = long.MaxValue;
        long staying = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            crossing = Math.Min(crossing, Twice(470, 490));
            staying = Math.Min(staying, Twice(495, 490));
        }

        Assert.Equal((0L, 0L, 21), (staying, crossing, stacked));
        AssertButtonRow(app, row.Node, stacked: false);

        long Twice(float first, float then)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            app.Resize(first, 400);
            _ = app.PumpAndSettle();
            NodeHandle a = app.Tree.Nodes.GetRef(row.Node).FirstChild;
            if (app.Tree.GetRect(app.Tree.Nodes.GetRef(a).NextSibling).Y > app.Tree.GetRect(a).Y)
            {
                stacked++;
            }

            app.Resize(then, 400);
            _ = app.PumpAndSettle();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>
    /// Fluent's about dialog draws its surfaces and buttons with the Fluent dialog presenter, whatever presenter is provided where it
    /// is declared, and its backdrop with the theme's color at the time it opens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in which a presenter of plain boxes is provided, with a closed Fluent about dialog of "Notes" with
    ///   one license.
    ///
    /// Steps:
    /// - Open it; settle; read its surface, its buttons, and the backdrop; close it; settle. Turn the OS dark; open it; settle;
    ///   read the backdrop.
    ///
    /// Expected:
    /// - The surface colorNeutralBackground1 with corners borderRadiusXLarge; "Close", the default, colorBrandBackground, and
    ///   "View licenses" colorNeutralBackground1; the backdrop the light theme's colorBackgroundOverlay, then the dark theme's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AboutDialog_TakesTheFluentPresenter_AndTheThemeAtTheTimeItOpens()
    {
        var open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                DialogPresenter.Current.Provide(new PlainPresenter(), () =>
                    Fluent.AboutDialog(open, new AboutInfo("Notes") { Licenses = [new LicenseEntry("XylemUI", "MIT License")] })
                ),
            Options(Light)
        );
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;

        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle root = app.FindByRole(SemanticsRole.Dialog).Single().Node;
        NodeVisual surface = VisualOf(app, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(root).FirstChild).FirstChild);
        Element close = app.FindByRole(SemanticsRole.Button, "Close").Single();
        Element licenses = app.FindByRole(SemanticsRole.Button, "View licenses").Single();
        (Paint? Surface, CornerRadii Radii) look = (surface.Background, surface.Radii);
        (Paint? Close, Paint? Licenses) buttons = (VisualOf(app, close.Node).Background, VisualOf(app, licenses.Node).Background);
        Paint? lightBackdrop = VisualOf(app, Parent(app, root)).Background;
        open.Set(false);
        _ = app.PumpAndSettle();
        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        Paint? darkBackdrop = VisualOf(app, Parent(app, app.FindByRole(SemanticsRole.Dialog).Single().Node)).Background;

        Color darkOverlay = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors.ColorBackgroundOverlay;
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(light.Radii.BorderRadiusXLarge)), look);
        Assert.Equal(((Paint?)c.ColorBrandBackground, (Paint?)c.ColorNeutralBackground1), buttons);
        Assert.Equal((Paint?)new Paint(c.ColorBackgroundOverlay), lightBackdrop);
        Assert.Equal((Paint?)new Paint(darkOverlay), darkBackdrop);
    }

    /// <summary>
    /// The backdrop's color is the theme's at the time the dialog opens: a dialog made in light and opened after the OS turned
    /// dark has the dark theme's colorBackgroundOverlay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with a closed Fluent dialog of a box.
    ///
    /// Steps:
    /// - Open it; settle; read the backdrop; close it; settle. Turn the OS dark; open it; settle; read the backdrop.
    ///
    /// Expected:
    /// - The light theme's colorBackgroundOverlay, then the dark theme's, which differ.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Backdrop_FollowsTheThemeAtTheTimeItOpens()
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Dialog(open, () => content = Box().Width(100).Height(40)),
            Options(Light)
        );
        Paint? BackdropPaint() => VisualOf(app, Parent(app, Parent(app, Parent(app, Parent(app, content.Node))))).Background;

        open.Set(true);
        _ = app.PumpAndSettle();
        Paint? light = BackdropPaint();
        open.Set(false);
        _ = app.PumpAndSettle();
        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        Paint? dark = BackdropPaint();

        Color lightOverlay = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorBackgroundOverlay;
        Color darkOverlay = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors.ColorBackgroundOverlay;
        Assert.NotEqual(lightOverlay, darkOverlay);
        Assert.Equal((Paint?)new Paint(lightOverlay), light);
        Assert.Equal((Paint?)new Paint(darkOverlay), dark);
    }

    /// <summary>
    /// The Fluent dialog's options take the theme's values where the app's are null, and keep the app's: the surface grows from
    /// 0.85 and fades in 250 ms along curveDecelerateMid and leaves in 250 ms along curveAccelerateMin; the backdrop fades both ways
    /// in 250 ms along curveEasyEase; the margin is 24.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme; empty options, and options with a margin of 10 and a motion of their own.
    ///
    /// Steps:
    /// - Read the dialog's look of each.
    ///
    /// Expected:
    /// - The empty options: the values above and the backdrop of colorBackgroundOverlay. The app's: its margin and its motion.
    /// </remarks>
    [Fact]
    public void DialogLook_TakesTheThemesValuesWhereTheAppsAreNull()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        ShowMotion own = ShowMotion.Fade(TimeSpan.FromMilliseconds(100));

        DialogOptions look = Fluent.DialogLook(light, new DialogOptions());
        DialogOptions app = Fluent.DialogLook(light, new DialogOptions { Margin = 10, Motion = own });

        ShowMotion surface = look.Motion!;
        ShowMotion backdrop = look.BackdropMotion!;
        Assert.Equal(
            (FluentMotion.DurationGentle, FluentMotion.CurveDecelerateMid, 0.85f, true),
            (surface.Duration, surface.Curve, surface.OutScale, surface.HasExit)
        );
        Assert.Equal((FluentMotion.DurationGentle, FluentMotion.CurveAccelerateMin), (surface.ExitDuration, surface.ExitCurve));
        Assert.Equal(
            (FluentMotion.DurationGentle, FluentMotion.CurveEasyEase, FluentMotion.DurationGentle, FluentMotion.CurveEasyEase, 1f),
            (backdrop.Duration, backdrop.Curve, backdrop.ExitDuration, backdrop.ExitCurve, backdrop.OutScale)
        );
        Assert.Equal((Paint?)new Paint(light.Colors.ColorBackgroundOverlay), look.Backdrop);
        Assert.Equal(24f, look.Margin);
        Assert.Equal((10f, own), (app.Margin, app.Motion));
    }

    /// <summary>
    /// <see cref="FluentRoot.Wrap"/> provides the Fluent dialog presenter: an awaited confirmation is a Fluent surface with its
    /// title in Subtitle1, a Primary button for the default and a Standard one for the cancel button, over the theme's backdrop,
    /// and Esc ends it with false.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, that takes the window's dialog host; the provided presenter is read in the root function.
    ///
    /// Steps:
    /// - Confirm "Delete?" with "It cannot be undone."; settle; read the surface, the title, and the buttons. Press Esc; settle.
    ///
    /// Expected:
    /// - The presenter is the Fluent one. The surface: colorNeutralBackground1 with corners borderRadiusXLarge; the title: Subtitle1's
    ///   size and weight; the OK button colorBrandBackground and the Cancel button colorNeutralBackground1; the backdrop
    ///   colorBackgroundOverlay. The task ends with false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presenter_IsTheFluentOne_AndDrawsTheAwaitedDialogs()
    {
        DialogHost? host = null;
        DialogPresenter? presenter = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                presenter = DialogPresenter.Current.Use();
                return Box();
            },
            Options(Light)
        );
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;

        Task<bool> confirm = host!.ConfirmAsync("Delete?", "It cannot be undone.");
        _ = app.PumpAndSettle();
        NodeHandle root = app.FindByRole(SemanticsRole.AlertDialog).Single().Node;
        NodeHandle surface = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(root).FirstChild).FirstChild;
        Element ok = app.FindByRole(SemanticsRole.Button, "OK").Single();
        Element cancel = app.FindByRole(SemanticsRole.Button, "Cancel").Single();
        NodeHandle title = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(surface).FirstChild).FirstChild;
        (Paint? Surface, CornerRadii Radii) look = (VisualOf(app, surface).Background, VisualOf(app, surface).Radii);
        (Paint? Ok, Paint? Cancel) buttons = (VisualOf(app, ok.Node).Background, VisualOf(app, cancel.Node).Background);
        Paint? backdrop = VisualOf(app, Parent(app, root)).Background;
        TextStyleKey titleStyle = app.Tree.Nodes.GetRef(TitleText(app, title)).Text!.Style;
        app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.IsType<FluentDialogPresenter>(presenter);
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(light.Radii.BorderRadiusXLarge)), look);
        Assert.Equal(((Paint?)c.ColorBrandBackground, (Paint?)c.ColorNeutralBackground1), buttons);
        Assert.Equal((Paint?)new Paint(c.ColorBackgroundOverlay), backdrop);
        Assert.Equal((light.Typography.Subtitle1.FontSize, light.Typography.Subtitle1.Weight), (titleStyle.Size, titleStyle.Font.Weight));
        Assert.False(await confirm);
    }

    /// <summary>
    /// The box that scrolls an awaited dialog's content in Fluent's surface leaves the focus where it is when it can no longer scroll: on
    /// itself, until the focus leaves it, and on a part of the content (Issue #2271).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 × 600, light, that takes the window's dialog host; a dialog of a button "More", a box 2,000 high, and "OK",
    ///   the default.
    ///
    /// Steps:
    /// - Focus the box that scrolls; make the content 20 high; settle; press Tab; settle. Make it 2,000 high, focus "More", make it 20
    ///   high; settle.
    ///
    /// Expected:
    /// - The box has the focus and takes it; after Tab it does neither. "More" has the focus, and the box takes none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presenter_ContentStopsScrolling_LeavesTheFocusWhereItIs()
    {
        DialogHost? host = null;
        Signal<float> height = Signal.Create(2_000f);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            Options(Light)
        );
        Element Content()
        {
            Element tall = Box().Width(100);
            _ = Effect.Create(() => tall.Height(height.Get()));
            return Column(Primitive.Button(Elements.Text("More"), static () => { }), tall);
        }

        _ = host!.ShowAsync(new DialogRequest<int>("T", [new("OK", 1) { IsDefault = true }]) { Content = Content });
        _ = app.PumpAndSettle();
        Element box = Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer));
        Element more = Assert.Single(app.FindByRole(SemanticsRole.Button, "More"));

        _ = box.Focus();
        SetHeight(20);
        (bool Has, bool Takes) held = Now();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        (bool Has, bool Takes) left = Now();
        SetHeight(2_000);
        _ = more.Focus();
        SetHeight(20);

        Assert.Equal((true, true), held);
        Assert.Equal((false, false), left);
        Assert.Equal((false, false), Now());
        Assert.Equal(more.Node, app.Tree.MainWindow.Focus.Focused);

        void SetHeight(float next)
        {
            height.Set(next);
            _ = app.PumpAndSettle();
        }

        (bool Has, bool Takes) Now() => (app.Tree.MainWindow.Focus.Focused == box.Node, app.AccessibilityOf(box).IsFocusable);
    }

    /// <summary>
    /// The parts of an awaited dialog's Fluent surface are 8 apart, as Fluent v9's DialogBody has them: the title, the message, the
    /// app's content, and the buttons (Issue #2109).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, that takes the window's dialog host.
    ///
    /// Steps:
    /// - Show a dialog of a title, a message, a content of a box of 100 × 40, and the buttons "Save" and "Cancel"; settle; read the
    ///   rectangles of the parts.
    ///
    /// Expected:
    /// - The message is 8 under the title, the content 8 under the message, and the buttons 8 under the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presenter_PartsAreEightApart()
    {
        DialogHost? host = null;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            Options(Light)
        );
        var request = new DialogRequest<int>("Title", Buttons) { Message = "Message", Content = () => content = Box().Width(100).Height(40) };
        Task<int> shown = host!.ShowAsync(request);
        _ = app.PumpAndSettle();
        NodeHandle root = app.FindByRole(SemanticsRole.Dialog).Single().Node;
        NodeHandle surface = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(root).FirstChild).FirstChild;
        NodeHandle title = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(surface).FirstChild).FirstChild;
        NodeHandle message = app.Tree.Nodes.GetRef(Parent(app, content.Node)).FirstChild;
        NodeHandle buttons = Parent(app, app.FindByRole(SemanticsRole.Button, "Save").Single().Node);
        Rect[] parts = [WindowRect(app, title), WindowRect(app, message), WindowRect(app, content.Node), WindowRect(app, buttons)];
        app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        _ = await shown;

        Assert.Equal([8f, 8f, 8f], parts.Zip(parts.Skip(1), static (above, below) => below.Y - above.Y - above.Height));
    }

    /// <summary>
    /// A Fluent drawer takes the size's length across its edge and the whole window along it, at most the window: 320, 592, 940,
    /// and the window at the start; 320 high at the bottom, and the window's height for a size taller than it. Its surface is colorNeutralBackground1 with colorNeutralForeground1 and
    /// shadow64, with a border of 1 of colorTransparentStroke on its inner edge only, over the theme's backdrop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 1,000 × 600, with a closed Fluent drawer of a box of 100 × 40, of a size at an edge.
    ///
    /// Steps:
    /// - Open it; settle; read the box around the surface, the surface, and the backdrop.
    ///
    /// Expected:
    /// - The box's rectangle: start small (0, 0, 320, 600); start medium (0, 0, 592, 600); start large (0, 0, 940, 600); start
    ///   full (0, 0, 1,000, 600); end small (680, 0, 320, 600); bottom small (0, 280, 1,000, 320); bottom large, taller than the window, (0, 0, 1,000, 600). The border is on the right at
    ///   the start, on the left at the end, and none at the bottom. The surface's colors and shadows and the backdrop as above.
    /// </remarks>
    /// <param name="side">The edge.</param>
    /// <param name="size">The size.</param>
    /// <param name="x">The expected x.</param>
    /// <param name="y">The expected y.</param>
    /// <param name="w">The expected width.</param>
    /// <param name="h">The expected height.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(DrawerSide.Start, DrawerSize.Small, 0f, 0f, 320f, 600f)]
    [InlineData(DrawerSide.Start, DrawerSize.Medium, 0f, 0f, 592f, 600f)]
    [InlineData(DrawerSide.Start, DrawerSize.Large, 0f, 0f, 940f, 600f)]
    [InlineData(DrawerSide.Start, DrawerSize.Full, 0f, 0f, 1000f, 600f)]
    [InlineData(DrawerSide.End, DrawerSize.Small, 680f, 0f, 320f, 600f)]
    [InlineData(DrawerSide.Bottom, DrawerSize.Small, 0f, 280f, 1000f, 320f)]
    [InlineData(DrawerSide.Bottom, DrawerSize.Large, 0f, 0f, 1000f, 600f)]
    public async Task Drawer_TakesFluentsSizesAndValues(DrawerSide side, DrawerSize size, float x, float y, float w, float h)
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Drawer(open, () => content = Box().Width(100).Height(40), size, new DrawerOptions { Side = side }),
            Options(Light) with
            {
                Width = 1000,
                Height = 600,
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle surface = Parent(app, content.Node);
        NodeHandle wrap = Parent(app, surface);
        NodeHandle backdrop = Parent(app, Parent(app, wrap));
        Rect box = WindowRect(app, wrap);
        Rect inner = WindowRect(app, surface);
        Rect held = WindowRect(app, content.Node);
        NodeVisual s = VisualOf(app, surface);
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;

        Assert.Equal((x, y, w, h), (box.X, box.Y, box.Width, box.Height));
        Assert.Equal(box, inner);
        float left = held.X - inner.X;
        Assert.Equal(side == DrawerSide.End ? 1f : 0f, left);
        Assert.Equal(0f, held.Y - inner.Y);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, s.Background);
        Assert.Equal(c.ColorNeutralForeground1, s.Foreground);
        Assert.Equal((Paint?)c.ColorTransparentStroke, s.BorderPaint);
        Assert.Equal((light.Shadows.Shadow64.Key, light.Shadows.Shadow64.Ambient), (s.Shadow, VisualOf(app, wrap).Shadow));
        Assert.Equal(default, s.Radii);
        Assert.Equal((Paint?)new Paint(c.ColorBackgroundOverlay), VisualOf(app, backdrop).Background);
        if (side == DrawerSide.Start)
        {
            Assert.Equal(1f, app.Tree.Nodes.GetRef(surface).Layout.Style.Border.Right.Value);
        }
    }

    /// <summary>
    /// A Fluent drawer at the start or the end of a window narrower than its size takes the window's width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 300 × 400, with a closed small Fluent drawer (320) of a box of 100 × 40 at the edge.
    ///
    /// Steps:
    /// - Open it; settle; read the box around the surface.
    ///
    /// Expected:
    /// - (0, 0, 300, 400).
    /// </remarks>
    /// <param name="side">The edge.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(DrawerSide.Start)]
    [InlineData(DrawerSide.End)]
    public async Task Drawer_InAWindowNarrowerThanItsSize_TakesTheWindowsWidth(DrawerSide side)
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Drawer(open, () => content = Box().Width(100).Height(40), DrawerSize.Small, new DrawerOptions { Side = side }),
            Options(Light) with
            {
                Width = 300,
                Height = 400,
            }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        Rect box = WindowRect(app, Parent(app, Parent(app, content.Node)));

        Assert.Equal((0f, 0f, 300f, 400f), (box.X, box.Y, box.Width, box.Height));
    }

    /// <summary>
    /// A Fluent drawer of a size that is not a value of <see cref="DrawerSize"/> throws ArgumentOutOfRangeException naming the
    /// size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, whose root function makes a Fluent drawer of the size 4.
    ///
    /// Steps:
    /// - Start the app; read what the call threw.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException whose parameter is "size".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_SizeNotADrawerSize_Throws()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                thrown = Record.Exception(() => Fluent.Drawer(Signal.Create(false), static () => Box(), (DrawerSize)4));
                return Box();
            },
            Options(Light)
        );

        Assert.Equal("size", Assert.IsType<ArgumentOutOfRangeException>(thrown).ParamName);
    }

    /// <summary>
    /// A Fluent drawer's surface fades and slides in by its own size from its edge, in the size's time along curveDecelerateMid,
    /// and leaves along curveAccelerateMin; its backdrop fades in the same time along curveLinear.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme; each size at the start, and small at the end and at the bottom.
    ///
    /// Steps:
    /// - Read the drawer's look of each.
    ///
    /// Expected:
    /// - Times: small 250 ms, medium 300, large 400, full 500. The slide by the size: (-1, 0) at the start, (1, 0) at the end,
    ///   (0, 1) at the bottom. The backdrop of colorBackgroundOverlay.
    /// </remarks>
    /// <param name="side">The edge.</param>
    /// <param name="size">The size.</param>
    /// <param name="ms">The expected time in milliseconds.</param>
    /// <param name="fx">The expected slide across, in the surface's widths.</param>
    /// <param name="fy">The expected slide down, in the surface's heights.</param>
    [Theory]
    [InlineData(DrawerSide.Start, DrawerSize.Small, 250, -1f, 0f)]
    [InlineData(DrawerSide.Start, DrawerSize.Medium, 300, -1f, 0f)]
    [InlineData(DrawerSide.Start, DrawerSize.Large, 400, -1f, 0f)]
    [InlineData(DrawerSide.Start, DrawerSize.Full, 500, -1f, 0f)]
    [InlineData(DrawerSide.End, DrawerSize.Small, 250, 1f, 0f)]
    [InlineData(DrawerSide.Bottom, DrawerSize.Small, 250, 0f, 1f)]
    public void DrawerLook_MovesBySizeAndEdge(DrawerSide side, DrawerSize size, int ms, float fx, float fy)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        TimeSpan time = TimeSpan.FromMilliseconds(ms);

        DrawerOptions look = Fluent.DrawerLook(light, new DrawerOptions { Side = side }, size);

        ShowMotion surface = look.Motion!;
        ShowMotion backdrop = look.BackdropMotion!;
        Assert.Equal(
            (time, FluentMotion.CurveDecelerateMid, time, FluentMotion.CurveAccelerateMin),
            (surface.Duration, surface.Curve, surface.ExitDuration, surface.ExitCurve)
        );
        Assert.Equal((new System.Numerics.Vector2(fx, fy), true), (surface.Offset, surface.OffsetBySize));
        Assert.Equal(
            (time, FluentMotion.CurveLinear, time, FluentMotion.CurveLinear),
            (backdrop.Duration, backdrop.Curve, backdrop.ExitDuration, backdrop.ExitCurve)
        );
        Assert.Equal((Paint?)new Paint(light.Colors.ColorBackgroundOverlay), look.Backdrop);
    }

    /// <summary>
    /// An awaited confirmation, a destructive one, and a Fluent drawer match their goldens in light, dark, and high contrast
    /// (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 560 × 320 with WARP that takes the window's dialog host. The OS's appearance is light, dark, or a
    ///   high-contrast theme.
    ///
    /// Steps:
    /// - Confirm "Delete the file?" with "It cannot be undone."; settle; compare with the confirmation's golden; press Esc; settle.
    ///   Confirm the same, destructive, with "Delete"; settle; compare with the destructive golden; press Esc; settle. Open a
    ///   small drawer at the start of a text "Settings"; settle; compare with the drawer's golden.
    ///
    /// Expected:
    /// - The frames match fluent-dialog-confirm-{variant}.png, fluent-dialog-destructive-{variant}.png, and
    ///   fluent-drawer-{variant}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The variant's name in the goldens' file names.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task DialogsAndDrawer_EachVariant_MatchTheirGoldens(ThemeVariant variant, string name)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        DialogHost? host = null;
        var drawer = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Column(Elements.Text("Document"), Fluent.Drawer(drawer, () => Box(Elements.Text("Settings")).Padding(16)));
            },
            Options(os) with
            {
                Width = 560,
                Height = 320,
                Renderer = () => new WarpRenderer(),
            }
        );

        Task<bool> confirm = host!.ConfirmAsync("Delete the file?", "It cannot be undone.");
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync($"fluent-dialog-confirm-{name}.png");
        app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Task<bool> destructive = host.ConfirmAsync(
            "Delete the file?",
            "It cannot be undone.",
            new ConfirmOptions { ConfirmLabel = "Delete", IsDestructive = true }
        );
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync($"fluent-dialog-destructive-{name}.png");
        app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        drawer.Set(true);
        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync($"fluent-drawer-{name}.png");

        Assert.False(await confirm);
        Assert.False(await destructive);
    }

    // "Save", the default, and "Cancel".
    private static readonly DialogButton<int>[] Buttons = [new("Save", 1) { IsDefault = true }, new("Cancel", 0, DialogButtonKind.Cancel)];

    // Checks the two buttons of a dialog's row: stacked, as wide as the row and 8 apart down it; or on one line, 8 apart, the last
    // one ending at the row's end.
    private static void AssertButtonRow(HeadlessApp app, NodeHandle row, bool stacked)
    {
        Rect r = app.Tree.GetRect(row);
        NodeHandle first = app.Tree.Nodes.GetRef(row).FirstChild;
        Rect a = app.Tree.GetRect(first);
        Rect b = app.Tree.GetRect(app.Tree.Nodes.GetRef(first).NextSibling);
        if (stacked)
        {
            Assert.Equal((r.Width, r.Width), (a.Width, b.Width));
            Assert.Equal(a.Y + a.Height + 8, b.Y);
        }
        else
        {
            Assert.Equal(a.Y, b.Y);
            Assert.Equal(a.X + a.Width + 8, b.X);
            Assert.Equal(r.Width, b.X + b.Width);
        }
    }

    // A node's box in the window's coordinates: its layout box moved by its ancestors' (nothing here scrolls).
    private static Rect WindowRect(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        float x = rect.X;
        float y = rect.Y;
        for (NodeHandle at = Parent(app, node); !at.IsNone; at = Parent(app, at))
        {
            x += app.Tree.GetRect(at).X;
            y += app.Tree.GetRect(at).Y;
        }

        return new Rect(x, y, rect.Width, rect.Height);
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // The text node of the title: the first node at or under it that holds text.
    private static NodeHandle TitleText(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).FirstChild)
        {
            if (app.Tree.Nodes.GetRef(at).Text is not null)
            {
                return at;
            }
        }

        throw new InvalidOperationException("The title holds no text.");
    }

    // A presenter of plain boxes: what Fluent's about dialog must not use.
    private sealed class PlainPresenter : DialogPresenter
    {
        public override Element Surface(DialogSurface surface) => Box(surface.Buttons);

        public override Element Button(DialogButtonLook button, Action onClick) => Primitive.Button(button.Label, onClick);
    }
}
