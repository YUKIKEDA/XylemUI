using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The pictures of a tab overview on WARP (row B5, design §13.1, "タブの一覧"): each card shows its own tab's content, in the colors
// the content has in the window.
public sealed class TabOverviewPixelTests
{
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Color[] Fills = [Color.FromRgb(0xCC3333), Color.FromRgb(0x33AA33), Color.FromRgb(0x3366CC)];

    /// <summary>
    /// Each card shows its tab's content scaled: a filled left half over the window's white, and a text in the color its ancestor
    /// gives it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three tabs, each selected once, in a headless app of 640 x 480 on WARP; each content is a box over the left half in its own
    ///   color, and a text of block letters in the right half; the element around the tabs sets the color of text to red.
    ///
    /// Steps:
    /// - Open the overview; settle; read the pixels of each card's picture.
    ///
    /// Expected:
    /// - A quarter of the way across is the tab's color, the far right is white, each channel within 1; the right half holds red
    ///   pixels and none that is dark.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cards_ShowTheirTabsContent()
    {
        Signal<int> selected = Signal.Create(0);
        Signal<bool> isOpen = Signal.Create(false);
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        var cards = new Dictionary<int, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                TabOverview(
                        items,
                        static i => i,
                        selected,
                        isOpen,
                        static i => $"Tab {i}",
                        look => cards[look.Item.Get()] = Column(look.Thumbnail),
                        Column(Stack(items, static i => i, selected, Page)).Foreground(Color.FromRgb(0xFF0000)),
                        options: null
                    )
                    .Height(480),
            new HeadlessOptions
            {
                Width = 640,
                Height = 480,
                Renderer = static () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        foreach (int i in items.Peek())
        {
            selected.Set(i);
            _ = app.PumpAndSettle();
        }

        isOpen.Set(true);
        _ = app.PumpAndSettle();

        Color[] pixels = app.Capture(out int width, out _);
        foreach (int i in items.Peek())
        {
            (int x, int y) = app.CenterOf(cards[i]);
            Rect card = app.Tree.GetRect(cards[i].Node);
            AssertNear(Fills[i], pixels[(y * width) + x - (int)(card.Width / 4)]);
            AssertNear(White, pixels[(y * width) + x + (int)(card.Width / 2) - 2]);
            int red = 0;
            for (int dy = -(int)(card.Height / 2) + 1; dy < (int)(card.Height / 2) - 1; dy++)
            {
                for (int dx = 2; dx < (int)(card.Width / 2) - 1; dx++)
                {
                    Color pixel = pixels[((y + dy) * width) + x + dx];
                    Assert.True(pixel.R >= 250, $"card {i} at ({x + dx}, {y + dy}): {pixel}");
                    red += pixel.G < 60 ? 1 : 0;
                }
            }

            Assert.InRange(red, 50, 5_000);
        }
    }

    private static Element Page(IReadOnlySignal<int> item) =>
        Row(Box().Width(320).Height(480).Background(Computed.Create(() => new Paint(Fills[item.Get()]))), Elements.Text("HHHH").FontSize(80))
            .Height(480);

    private static void AssertNear(Color expected, Color actual)
    {
        int difference = Math.Max(Math.Abs(expected.R - actual.R), Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B)));
        Assert.True(difference <= 1, $"expected {expected}, got {actual}");
    }
}
