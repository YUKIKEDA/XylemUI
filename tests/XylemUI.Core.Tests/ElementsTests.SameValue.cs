using static XylemUI.Elements;

namespace XylemUI.Tests;

// The layout setters given the value the node already has (design §2.13, "Writing the same value again"; Issue #1559): a theme's
// effect writes its layout values again at each change of the theme, and an equal value writes nothing, marks nothing, and
// allocates nothing.
public sealed partial class ElementsTests
{
    /// <summary>
    /// Gets the name of each layout setter that writes a field of the node's layout style.
    /// </summary>
    public static TheoryData<string> LayoutSetterNames =>
        [
            "Width",
            "Height",
            "WidthFraction",
            "HeightFraction",
            "MinWidth",
            "MinHeight",
            "MaxWidth",
            "MaxHeight",
            "Padding2",
            "Padding4",
            "Margin1",
            "Margin2",
            "Margin4",
            "Absolute",
            "Pinned",
            "Gap",
            "GridGap",
            "GridColumn",
            "GridRow",
            "AutoFlow",
            "AutoColumns",
            "AutoRows",
            "Border",
            "BorderWidths",
            "Overflow",
        ];

    /// <summary>
    /// A layout setter given the value the node already has writes nothing: the style's version stays, nothing is marked or laid
    /// out, no frame is asked for, and the call allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of 200 x 100 holding a grid of one column of 10, which holds a row with a box, the setter applied to
    ///   the node it works on when it is made; laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call the setter with the same value once to warm it up, and once more between two reads of the thread's allocated bytes;
    ///   read the style's version, the node's marks, the layout roots, and the frame asked for.
    ///
    /// Expected:
    /// - 0 bytes; the version is as before; the node is not marked, no layout root is queued, and no frame is asked for.
    /// </remarks>
    /// <param name="name">The setter.</param>
    [Theory]
    [MemberData(nameof(LayoutSetterNames))]
    public void LayoutSetter_SameValue_WritesNothingAndAllocatesNothing(string name) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element node = default;
            Element box = default;
            Element row = default;
            Element grid = default;
            scene.Mount(() =>
                Column(grid = Grid([GridTrack.FromTrackSize(Track.Px(10))], [], row = Row(box = Box().Width(5).Height(5)))).Width(200).Height(100)
            );
            node = name switch
            {
                "Gap" => row,
                "GridGap" or "AutoFlow" or "AutoColumns" or "AutoRows" => grid,
                _ => box,
            };
            Set(name, node);
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);
            ulong version = scene.Tree.Nodes.GetRef(node.Node).Versions.LayoutStyle;
            Set(name, node);

            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Set(name, node);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(
                (0L, version, DirtyFlags.None, 0, false),
                (
                    allocated,
                    scene.Tree.Nodes.GetRef(node.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(node.Node).Dirty.SelfDirty,
                    scene.Tree.MainWindow.LayoutRoots.Count,
                    scene.Scheduler.Pending
                )
            );
            scene.Dispose();
        });

    /// <summary>
    /// A layout setter given another value still writes it: the style's version moves on, a layout is queued, and the field reads
    /// the new value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of 200 x 100 holding a box with the padding 4, 2; laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Set the padding 6, 2; read the style's version, the layout roots, and the padding; run the frame; read the box's size.
    ///
    /// Expected:
    /// - The version is one more, a layout root is queued, the padding's left is 6 pixels, and the box laid out again is 6 + 6 + 5
    ///   = 17 wide.
    /// </remarks>
    [Fact]
    public void LayoutSetter_OtherValue_WritesItAndLaysOutAgain() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Column(Row(box = Box(Box().Width(5).Height(5)).Padding(4, 2))).Width(200).Height(100));
            scene.Scheduler.Run();
            ulong version = scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle;

            _ = box.Padding(6, 2);

            Assert.Equal(
                (version + 1, true, LengthPercentage.Px(6)),
                (
                    scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle,
                    scene.Tree.MainWindow.LayoutRoots.Count > 0,
                    scene.Tree.Nodes.GetRef(box.Node).Layout.Style.Padding.Left
                )
            );
            scene.Scheduler.Run();
            Assert.Equal(17, scene.Tree.GetRect(box.Node).Width);
            scene.Dispose();
        });

    /// <summary>
    /// Of <c>Absolute</c> and <c>Pinned</c> with the same sides, the later call wins: <c>Pinned</c> pins an absolute node, and
    /// <c>Absolute</c> takes the pin away again (Issue #1574). Each is another value, so each writes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of 200 x 100 holding a box placed absolutely at the left 3; laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>Pinned(left: 3)</c>; read the pin and the style's version; call <c>Absolute(left: 3)</c>; read them again; call
    ///   <c>Absolute(left: 3)</c> once more; read them again.
    ///
    /// Expected:
    /// - After Pinned the pin is true and the version one more; after the first Absolute the pin is false and the version two more;
    ///   after the second Absolute, the same value, the pin is still false and the version still two more.
    /// </remarks>
    [Fact]
    public void AbsoluteAndPinned_SameInset_TheLaterCallWins() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Column(box = Box().Width(5).Height(5).Absolute(left: 3)).Width(200).Height(100));
            scene.Scheduler.Run();
            ulong version = scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle;

            _ = box.Pinned(left: 3);
            (bool, ulong) pinned = Read(scene, box);
            _ = box.Absolute(left: 3);
            (bool, ulong) absolute = Read(scene, box);
            _ = box.Absolute(left: 3);
            (bool, ulong) again = Read(scene, box);

            Assert.Equal(((true, version + 1), (false, version + 2), (false, version + 2)), (pinned, absolute, again));
            scene.Dispose();

            static (bool, ulong) Read(Scene scene, Element box) =>
                (scene.Tree.Nodes.GetRef(box.Node).Layout.Style.Pinned, scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle);
        });

    private static void Set(string name, Element node)
    {
        Paint paint = Color.FromRgb(0x102030);
        _ = name switch
        {
            "Width" => node.Width(5),
            "Height" => node.Height(5),
            "WidthFraction" => node.WidthFraction(0.5f),
            "HeightFraction" => node.HeightFraction(0.5f),
            "MinWidth" => node.MinWidth(3),
            "MinHeight" => node.MinHeight(3),
            "MaxWidth" => node.MaxWidth(50),
            "MaxHeight" => node.MaxHeight(50),
            "Padding2" => node.Padding(4, 2),
            "Padding4" => node.Padding(1, 2, 3, 4),
            "Margin1" => node.Margin(2),
            "Margin2" => node.Margin(2, 1),
            "Margin4" => node.Margin(1, 2, 3, 4),
            "Absolute" => node.Absolute(left: 1, top: 2),
            "Pinned" => node.Pinned(left: 1, top: 2),
            "Gap" or "GridGap" => node.Gap(4),
            "GridColumn" => node.GridColumn(1),
            "GridRow" => node.GridRow(1),
            "AutoFlow" => node.AutoFlow(GridAutoFlow.Column),
            "AutoColumns" => node.AutoColumns(Track.Px(10), Track.Px(20)),
            "AutoRows" => node.AutoRows(Track.Px(10), Track.Px(20)),
            "Border" => node.Border(1, paint),
            "BorderWidths" => node.Border(new BorderWidths(0, 1, 1, 1), paint),
            "Overflow" => node.Overflow(XylemUI.Overflow.Hidden, XylemUI.Overflow.Scroll),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a layout setter of this test."),
        };
    }
}
