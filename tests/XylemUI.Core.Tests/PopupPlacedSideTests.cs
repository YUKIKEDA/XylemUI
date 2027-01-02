using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The side a popup was placed on, read by its content's draw function (design §7.3, "The side it was placed on"; Issue #1522): the
// value of the frame the popup is placed in, after a flip and a slide, one reader for each popup, and no allocation.
[Collection(UiThreadGroup.Name)]
public sealed class PopupPlacedSideTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A draw function of the popup's content reads the side in the frame the popup is placed in, the first frame and a frame that
    /// flips it alike.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 100 window; a 40 high spacer above a 10 × 10 anchor, whose popup below is a 40 × 40 box that takes the reader while
    ///   it is made and writes what it reads in its draw function.
    ///
    /// Steps:
    /// - Open the popup and run the frame; make the window 200 × 80 (the synchronous resize runs a frame), where the popup no longer
    ///   fits below and flips above; make it 200 × 100 again.
    ///
    /// Expected:
    /// - The first frame draws Top at 5 (the anchor's center); the resize's frame draws Bottom at 5; the last draws Top again. Each
    ///   draw reads the value of its own frame.
    /// </remarks>
    [Fact]
    public void Draw_InTheFrameItIsPlacedIn_ReadsTheSide_FlippedOrNot() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var drawn = new List<(PopupSide, float)>();
            scene.Mount(() =>
                Column(
                    Box().Width(10).Height(40),
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(open, () =>
                        {
                            PopupPlacedSide placed = PopupPlacedSide.Read();
                            return Box().Width(40).Height(40).Draw((_, _) => drawn.Add((placed.Side, placed.AnchorAt)));
                        })
                )
            );

            open.Set(true);
            scene.Frame(16);
            (PopupSide, float) first = drawn[^1];
            scene.Frames.Resize(new Size(200, 80), 1);
            (PopupSide, float) flipped = drawn[^1];
            scene.Frames.Resize(new Size(200, 100), 1);

            Assert.Equal((PopupSide.Top, 5f), first);
            Assert.Equal((PopupSide.Bottom, 5f), flipped);
            Assert.Equal((PopupSide.Top, 5f), drawn[^1]);
        });

    /// <summary>
    /// A change of the anchor's place along the side alone, the popup's frame staying where a slide holds it, reaches the draw
    /// function in the frame the anchor moves in: for an anchor in the main tree, whose frame builds every list again, and for one in
    /// another popup, whose frame does not build the main list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 100 window; a row of a spacer 180 wide and a 10 × 10 anchor, whose popup is a 40 × 40 box placed below with no
    ///   horizontal flip, so that it slides to x = 160, and that writes what it reads in its draw function. The row is in the main
    ///   tree, or the content of an open popup below a 10 × 10 box at the window's top left.
    ///
    /// Steps:
    /// - Open the popups and run the frames; make the spacer 170 wide and run the frame.
    ///
    /// Expected:
    /// - The frame stays at x = 160 in both. The draw reads Top at 25 (the anchor's center 185, less 160), then Top at 15.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Draw_AnchorMovesWhileTheFrameStays_ReadsTheNewPlace(bool inAPopup) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var drawn = new List<(PopupSide, float)>();
            var options = new PopupOptions { Placement = PopupPlacement.Below with { Adjustment = PopupAdjustment.All & ~PopupAdjustment.FlipX } };
            Element spacer = default;
            Element Tipped()
            {
                spacer = Box().Width(180).Height(10);
                return Row(
                    spacer,
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(
                            open,
                            () =>
                            {
                                PopupPlacedSide placed = PopupPlacedSide.Read();
                                return Box().Width(40).Height(40).Draw((_, _) => drawn.Add((placed.Side, placed.AnchorAt)));
                            },
                            options
                        )
                );
            }

            var outer = Signal.Create(inAPopup);
            scene.Mount(() => inAPopup ? Column(Box().Width(10).Height(10).Popup(outer, Tipped)) : Tipped());

            open.Set(true);
            for (int i = 0; i < 3; i++)
            {
                scene.Frame(16);
            }

            PopupHandle popup = scene.Tree.MainWindow.Popups.Opened[^1];
            float before = scene.Tree.GetRect(popup.Frame).X;
            (PopupSide, float) first = drawn[^1];
            scene.Tree.SetStyle(spacer.Node, scene.Tree.Nodes.GetRef(spacer.Node).Layout.Style with { Width = Length.Px(170) });
            scene.Frame(16);

            Assert.Equal(inAPopup ? 2 : 1, scene.Tree.MainWindow.Popups.Opened.Count);
            Assert.Equal((160f, 160f), (before, scene.Tree.GetRect(popup.Frame).X));
            Assert.Equal((PopupSide.Top, 25f), first);
            Assert.Equal((PopupSide.Top, 15f), drawn[^1]);
        });

    /// <summary>
    /// The reader is taken only while a popup's content is made, and a popup gives the same one at each opening.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 100 window; a 10 × 10 anchor whose popup takes the reader while it is made and keeps each one it took.
    ///
    /// Steps:
    /// - Call Read outside any popup; open the popup, close it, and open it again, running a frame after each.
    ///
    /// Expected:
    /// - Read outside throws InvalidOperationException; the two openings took the same reader.
    /// </remarks>
    [Fact]
    public void Read_OutsideAPopupsContent_Throws_AndAPopupGivesOneReader() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var taken = new List<PopupPlacedSide>();
            scene.Mount(() =>
                Column(
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(open, () =>
                        {
                            taken.Add(PopupPlacedSide.Read());
                            return Box().Width(40).Height(40);
                        })
                )
            );

            _ = Assert.Throws<InvalidOperationException>(PopupPlacedSide.Read);
            open.Set(true);
            scene.Frame(16);
            open.Set(false);
            scene.Frame(16);
            open.Set(true);
            scene.Frame(16);

            Assert.Equal(2, taken.Count);
            Assert.Same(taken[0], taken[1]);
        });

    /// <summary>
    /// Each opening starts from no side and 0, before the popup is placed: the content made at a second opening reads None and 0, not
    /// the side of the first (design §7.3, "The side it was placed on"; PR #1523's decision 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 100 window; a 10 × 10 anchor whose popup, a 40 × 40 box, takes the reader while it is made, writes what the reader
    ///   holds at that moment, and writes what it reads in its draw function.
    ///
    /// Steps:
    /// - Open the popup and run the frame; close it and run the frame; open it again and run the frame.
    ///
    /// Expected:
    /// - Made the first time: None at 0; drawn: Top at 5. Made the second time: None at 0, though the reader is the same; drawn: Top
    ///   at 5 again.
    /// </remarks>
    [Fact]
    public void Reopening_StartsFromNoSide() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var made = new List<(PopupSide, float)>();
            var drawn = new List<(PopupSide, float)>();
            scene.Mount(() =>
                Column(
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(open, () =>
                        {
                            PopupPlacedSide placed = PopupPlacedSide.Read();
                            made.Add((placed.Side, placed.AnchorAt));
                            return Box().Width(40).Height(40).Draw((_, _) => drawn.Add((placed.Side, placed.AnchorAt)));
                        })
                )
            );

            open.Set(true);
            scene.Frame(16);
            (PopupSide, float) first = drawn[^1];
            open.Set(false);
            scene.Frame(16);
            open.Set(true);
            scene.Frame(16);

            Assert.Equal([(PopupSide.None, 0f), (PopupSide.None, 0f)], made);
            Assert.Equal((PopupSide.Top, 5f), first);
            Assert.Equal((PopupSide.Top, 5f), drawn[^1]);
        });

    /// <summary>
    /// The frame's placement gives the content the sides of a popup to the right and to the left of its anchor, and no side for one
    /// at a point (corner to corner) and one inside its anchor, as a teaching tip with no target is in the window's root (design
    /// §7.3, "The side it was placed on").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 100 window; a row of a spacer 80 × 10 and a 10 × 10 anchor at (80, 0), whose popup, a 40 × 40 box, writes what it
    ///   reads in its draw function; placed to the right of the anchor (a submenu's), to its left (anchor top left, gravity down and
    ///   to the left), at the point (100, 50), or inside it (anchor bottom right, gravity up and to the left).
    ///
    /// Steps:
    /// - Open the popup and run the frame.
    ///
    /// Expected:
    /// - Right: Left at 5 (the anchor's vertical center less the popup's top 0); left: Right at 5; at the point and inside: None at 0.
    /// </remarks>
    /// <param name="where">The placement: 0 right, 1 left, 2 at a point, 3 inside.</param>
    /// <param name="side">The side read.</param>
    /// <param name="at">The place along it.</param>
    [Theory]
    [InlineData(0, PopupSide.Left, 5f)]
    [InlineData(1, PopupSide.Right, 5f)]
    [InlineData(2, PopupSide.None, 0f)]
    [InlineData(3, PopupSide.None, 0f)]
    public void Draw_SideAndNone_ThroughTheFramesPlacement(int where, PopupSide side, float at) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var drawn = new List<(PopupSide, float)>();
            var options = new PopupOptions
            {
                Placement = where switch
                {
                    0 => PopupPlacement.Right,
                    1 => new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.BottomLeft),
                    2 => PopupPlacement.AtPoint(new System.Numerics.Vector2(100, 50)),
                    _ => new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.TopLeft),
                },
            };
            scene.Mount(() =>
                Row(
                    Box().Width(80).Height(10),
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(
                            open,
                            () =>
                            {
                                PopupPlacedSide placed = PopupPlacedSide.Read();
                                return Box().Width(40).Height(40).Draw((_, _) => drawn.Add((placed.Side, placed.AnchorAt)));
                            },
                            options
                        )
                )
            );

            open.Set(true);
            scene.Frame(16);

            Assert.Equal((side, at), drawn[^1]);
        });

    /// <summary>
    /// Frames that flip the popup and its draw function's reads allocate nothing (design §7.3, "The side it was placed on": a float
    /// and an enum written and read).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene of the first test, opened, with 20 resizes run between 200 × 100 and 200 × 80.
    ///
    /// Steps:
    /// - Resize between the two sizes 1,000 times, measured.
    ///
    /// Expected:
    /// - Nothing is allocated, and the last draw read Bottom (the last size is 200 × 80).
    /// </remarks>
    [Fact]
    public void Flipping_AndReading_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            PopupSide side = PopupSide.None;
            scene.Mount(() =>
                Column(
                    Box().Width(10).Height(40),
                    Box()
                        .Width(10)
                        .Height(10)
                        .Popup(open, () =>
                        {
                            PopupPlacedSide placed = PopupPlacedSide.Read();
                            return Box().Width(40).Height(40).Draw((_, _) => side = placed.Side);
                        })
                )
            );
            open.Set(true);
            scene.Frame(16);
            for (int i = 0; i < 20; i++)
            {
                scene.Frames.Resize(new Size(200, (i & 1) == 0 ? 80 : 100), 1);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, i => scene.Frames.Resize(new Size(200, (i & 1) == 0 ? 100 : 80), 1));
            Assert.Equal(PopupSide.Bottom, side);
        });

    private sealed class Scene : IDisposable
    {
        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), Atlas, Scheduler, Gray, time: Time);
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public GlyphAtlas Atlas { get; }

        public TestTime Time { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        private ScopeHandle RootScope { get; set; }

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                RootScope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Scheduler.CancelFrame();
            Frames.Resize(new Size(200, 100), 1);
        }

        // Moves the clock and runs the frame asked for, if one is.
        public void Frame(int milliseconds)
        {
            Time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            if (Scheduler.Pending)
            {
                Scheduler.Run();
            }
        }

        public void Dispose()
        {
            if (Scope.IsAlive(RootScope))
            {
                Scope.Dispose(RootScope);
            }

            Atlas.Dispose();
        }
    }
}
