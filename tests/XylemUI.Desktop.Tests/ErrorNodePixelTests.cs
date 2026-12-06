using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The node that stands in for a part that failed to build (row ER1, design §2.2.2, question 5), drawn on WARP: a red box with the
// exception's type and message while the debug mode is on, and nothing otherwise.
public sealed class ErrorNodePixelTests
{
    private const string Message = "System.FormatException: the part failed";

    /// <summary>
    /// With the debug mode on, a Show whose content throws shows a red box with the exception's type and message, which the
    /// accessibility tree reads, and the window matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="ErrorReporting.DebugMode"/> true. An app of 240 x 120 on WARP: a column of "above", a Show whose content throws
    ///   <see cref="FormatException"/>, and "below".
    ///
    /// Steps:
    /// - Start the app; take the reports; find the text of the exception; read what the accessibility tree holds of it; compare the
    ///   frame with "error-node-debug.png".
    ///
    /// Expected:
    /// - One report of the source Build; the text is the type's full name and the message, and the accessibility tree names it so;
    ///   the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DebugModeOn_ShowsTheExceptionInARedBox_AndMatchesItsGolden()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = true;
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(Root, Options());
            Assert.Equal(ExceptionSource.Build, Assert.Single(app.TakeExceptions()).Source);

            Element text = app.Find(Message);

            Assert.Equal(Message, app.AccessibilityOf(text).Name);
            await app.MatchesGoldenAsync("error-node-debug.png");
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// With the debug mode off, the error node takes no room, draws nothing, and is not in the accessibility tree; the window
    /// matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="ErrorReporting.DebugMode"/> false. The app of the test above.
    ///
    /// Steps:
    /// - Start the app; take the reports; look for the text of the exception; read the accessibility tree of the Show's node;
    ///   compare the frame with "error-node-release.png".
    ///
    /// Expected:
    /// - One report of the source Build; no node has the text; the Show's node is hidden and not in the accessibility tree; "below"
    ///   starts where "above" ends; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DebugModeOff_ShowsNothing_AndMatchesItsGolden()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(Root, Options());
            Assert.Equal(ExceptionSource.Build, Assert.Single(app.TakeExceptions()).Source);
            UiTree tree = app.Tree;
            NodeHandle above = app.Find("above").Node;
            NodeHandle error = tree.Nodes.GetRef(above).NextSibling;

            Assert.Empty(app.FindAll(Message));
            Assert.True(tree.Nodes.GetRef(error).Layout.Style.Hidden);
            _ = Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(new Element(tree, error)));
            Rect first = tree.GetRect(above);
            Assert.Equal(first.Y + first.Height, tree.GetRect(app.Find("below").Node).Y);
            await app.MatchesGoldenAsync("error-node-release.png");
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    private static Element Root() =>
        Column(Elements.Text("above"), Show(Signal.Create(true), () => throw new FormatException("the part failed")), Elements.Text("below"));

    private static HeadlessOptions Options() =>
        new()
        {
            Width = 240,
            Height = 120,
            Renderer = () => new WarpRenderer(),
        };
}
