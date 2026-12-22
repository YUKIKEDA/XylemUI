using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The arrow of the info button's popover (row B9, design §13.1, "情報ボタン付きのラベル", Issue #1547): Fluent v9's InfoButton opens a
// popover withArrow (react-infolabel's useInfoButton.tsx lines 65 to 71, microsoft/fluentui f9720c35), the small popover's arrow 6
// high and the medium one's 8 (react-popover's usePopoverSurfaceStyles.styles.ts lines 14 to 18), drawn as the teaching tip's tail is
// (FluentTeachingTipTailTests).
public sealed class FluentInfoArrowTests
{
    private static readonly FluentTheme LightTheme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    /// <summary>
    /// The info button's flyout above the button draws the arrow on its bottom side at the button's center, kept 8 plus half its
    /// square from the side's start: a square of the height × √2 turned by 225°, its center on the inner edge of the border, in
    /// colorNeutralBackground1 with a border of 1 of colorTransparentStroke and the corner borderRadiusSmall at its tip; the flyout
    /// is the arrow's height above the button. The arrow is 6 high for the medium label and 8 for the large one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in the locale "en", of 900 × 500, of an info label "Email" of the size, 300 from the left and 200 from
    ///   the top.
    ///
    /// Steps:
    /// - Click the info button; settle; find the flyout's node with a draw function; read its box and the button's in the window;
    ///   draw it on a display list.
    ///
    /// Expected:
    /// - The flyout's bottom is the height above the button's top.
    /// - It draws a transform of a turn of 225° about the point on the inner edge of its bottom border at the larger of the button's
    ///   center and 8 + the height × √2 / 2 from its left, then the square of the height × √2 about that point in those colors with
    ///   the first corner 2 and a border of 1, then the end of the transform.
    /// </remarks>
    /// <param name="size">The label's size.</param>
    /// <param name="height">The arrow's height.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(InfoLabelSize.Medium, 6f)]
    [InlineData(InfoLabelSize.Large, 8f)]
    public async Task Arrow_PointsAtTheButton_FromBelowTheFlyout(InfoLabelSize size, float height)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share it."), size: size)).Padding(300, 200),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 500,
            }
        );
        _ = app.PumpAndSettle();
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, button.Node);
        NodeHandle flyout = Flyout(app);
        Rect at = WindowRect(app, flyout);
        float edge = 1.414f * height;
        float along = Math.Max(8 + (edge / 2), box.X + (box.Width / 2) - at.X);
        Assert.Equal(height, box.Y - (at.Y + at.Height), 0.01f);
        (Matrix3x2 transform, ShapeCommand shape) = Arrow(app, flyout);
        Matrix3x2 expected = Matrix3x2.CreateRotation(225 * MathF.PI / 180) * Matrix3x2.CreateTranslation(along, at.Height - 1);
        Assert.Equal(expected.M11, transform.M11, 0.001f);
        Assert.Equal(expected.M12, transform.M12, 0.001f);
        Assert.Equal(expected.M21, transform.M21, 0.001f);
        Assert.Equal(expected.M22, transform.M22, 0.001f);
        Assert.Equal(expected.M31, transform.M31, 0.01f);
        Assert.Equal(expected.M32, transform.M32, 0.01f);
        Assert.Equal(-edge / 2, shape.X, 1f);
        Assert.Equal(-edge / 2, shape.Y, 1f);
        Assert.Equal(edge, shape.Width, 1f);
        Assert.Equal(edge, shape.Height, 1f);
        Assert.Equal(
            (
                LightTheme.Colors.ColorNeutralBackground1,
                new CornerRadii(2, 0, 0, 0),
                new BorderWidths(1, 1, 1, 1),
                LightTheme.Colors.ColorTransparentStroke
            ),
            (shape.Fill, shape.Radii, shape.BorderWidths, shape.BorderColor)
        );
    }

    /// <summary>
    /// A flyout placed from a corner of the button out past that corner has no one side toward it: no arrow and no added distance.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in the locale "en", of 900 × 500, of an info label "Email" whose flyout options place it at the
    ///   button's bottom-right corner, growing down and to the right, 300 from the left and 200 from the top.
    ///
    /// Steps:
    /// - Click the info button; settle; find the flyout's node with a draw function; read its box and the button's in the window;
    ///   draw it on a display list.
    ///
    /// Expected:
    /// - The flyout's top-left corner is the button's bottom-right corner; it draws nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrow_WithNoSideTowardTheButton_IsNotDrawn()
    {
        var options = new InfoLabelOptions
        {
            Flyout = new FlyoutOptions { Placement = new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.BottomRight) },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share it."), options)).Padding(300, 200),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 500,
            }
        );
        _ = app.PumpAndSettle();
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Rect box = WindowRect(app, button.Node);
        NodeHandle flyout = Flyout(app);
        Assert.Equal((box.X + box.Width, box.Y + box.Height), (WindowRect(app, flyout).X, WindowRect(app, flyout).Y));
        Assert.False(Drawn(app, flyout).GetReader().TryNext(out _));
    }

    /// <summary>
    /// A press on the arrow is a press on the flyout, as on the teaching tip's tail (the owner's decision 3 of PR #1549): it does not
    /// close the flyout, which a press outside it does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in the locale "en", of 900 × 500, of an info label "Email", 300 from the left and 200 from the top.
    ///
    /// Steps:
    /// - Click the info button; settle; click 3 below the flyout's bottom edge at the arrow's center and settle; then click 3 below
    ///   it at the flyout's right end, outside the arrow, and settle.
    ///
    /// Expected:
    /// - After the first click the flyout is open; after the second it is closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrow_Pressed_KeepsTheFlyoutOpen()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share it."))).Padding(300, 200),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 500,
            }
        );
        _ = app.PumpAndSettle();
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Rect at = WindowRect(app, Flyout(app));
        (Matrix3x2 transform, _) = Arrow(app, Flyout(app));
        int y = (int)(at.Y + at.Height) + 2;
        app.Pointer.Click((int)(at.X + transform.M31), y);
        _ = app.PumpAndSettle();
        Assert.Single(app.Tree.Popups.Opened);
        app.Pointer.Click((int)(at.X + at.Width) - 4, y);
        _ = app.PumpAndSettle();
        Assert.Empty(app.Tree.Popups.Opened);
    }

    // The open flyout's node with a draw function: the box around its surface in the dialog's node.
    private static NodeHandle Flyout(HeadlessApp app) => app.Tree.Nodes.GetRef(Assert.Single(app.FindByRole(SemanticsRole.Dialog)).Node).FirstChild;

    // The transform and the shape the flyout's draw function writes in its own box, which are a transform, a shape, and its end.
    private static (Matrix3x2 Transform, ShapeCommand Shape) Arrow(HeadlessApp app, NodeHandle flyout)
    {
        DisplayListReader reader = Drawn(app, flyout).GetReader();
        Assert.True(reader.TryNext(out CommandTag tag));
        Assert.Equal(CommandTag.PushState, tag);
        Matrix3x2 transform = reader.ReadState(out _).Transform;
        Assert.True(reader.TryNext(out tag));
        Assert.Equal(CommandTag.Shape, tag);
        ShapeCommand shape = reader.ReadShape();
        Assert.True(reader.TryNext(out tag));
        Assert.Equal(CommandTag.Pop, tag);
        reader.ReadPop();
        Assert.False(reader.TryNext(out _));
        return (transform, shape);
    }

    private static DisplayList Drawn(HeadlessApp app, NodeHandle flyout)
    {
        Rect box = app.Tree.GetRect(flyout);
        var list = new DisplayList();
        list.Reset(1);
        app.Tree.Nodes.GetRef(flyout).Visual!.Draw!(new DrawingContext(list, flyout), new Rect(0, 0, box.Width, box.Height));
        return list;
    }

    private static Rect WindowRect(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        float x = rect.X;
        float y = rect.Y;
        for (NodeHandle at = app.Tree.Nodes.GetRef(node).Parent; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            x += app.Tree.GetRect(at).X;
            y += app.Tree.GetRect(at).Y;
        }

        return new Rect(x, y, rect.Width, rect.Height);
    }
}
