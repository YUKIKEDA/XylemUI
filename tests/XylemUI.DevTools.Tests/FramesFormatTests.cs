using System.Text.Json;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// The text of the command frames (design §12.6), which a person reads.
public sealed class FramesFormatTests
{
    private const string Spread = """{"p50":0.1,"p95":0.25,"max":12.345}""";

    /// <summary>
    /// The summary, the frames, the long runs, and the nodes become one table each, their times with two decimals.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write a result of one slow frame after a click, with one long run and one node.
    ///
    /// Expected:
    /// - The tables, their columns aligned; a time the frame has none of is "-".
    /// </remarks>
    [Fact]
    public void Of_WritesTables()
    {
        string stages = string.Join(
            ',',
            ((string[])["layout", "afterLayout", "accessibility", "displayList", "glyphs", "tools", "submit", "present"]).Select(name =>
                $"\"{name}\":0.5"
            )
        );
        string spreads = string.Join(
            ',',
            ((string[])["total", "layout", "afterLayout", "accessibility", "displayList", "glyphs", "tools", "submit", "present", "outside"]).Select(
                name => $"\"{name}\":{Spread}"
            )
        );
        using var result = JsonDocument.Parse(
            $$"""
            {"window":1,"interval":16.667,
             "summary":{"frames":1,"slow":1,"notDrawn":2,"captured":0,"detailed":3,"toolsOnly":4,{{spreads}},"allocated":64},
             "frames":[{"number":7,"start":1200.5,"total":3.5,{{stages}},"outside":{"total":31,"longest":30,"kind":"pointer"},"allocated":64,"layouts":1,"slow":true}],
             "work":[{"start":1170,"kind":"pointer","duration":30}],
             "nodes":[{"id":"4.1","testId":"list","self":1.25,"total":2.5,"count":3,"max":1,"share":0.357}]}
            """
        );

        string[] lines = FramesFormat.Of(result.RootElement).ReplaceLineEndings("\n").Split('\n');

        Assert.Equal(
            "1 frames, 1 slow (over 16.67 ms); not counted: 2 drew nothing, 0 with a screenshot, 3 with details, 4 of the tools alone",
            lines[0]
        );
        Assert.Equal("MS              P50   P95  MAX", lines[1]);
        Assert.Equal("total          0.10  0.25  12.35", lines[2]);
        Assert.Contains("At most 64 bytes allocated in a frame.", lines);
        int frames = Array.IndexOf(lines, "Frames");
        Assert.Equal(
            "FRAME    START  TOTAL  LAYOUT  AFTER  A11Y  LIST  GLYPHS  TOOLS  SUBMIT  PRESENT        OUTSIDE  GPU  BYTES",
            lines[frames + 1]
        );
        Assert.Equal(
            "7      1200.50   3.50    0.50   0.50  0.50  0.50    0.50   0.50    0.50     0.50  30.00 pointer    -     64  slow",
            lines[frames + 2]
        );
        int nodes = Array.IndexOf(lines, "Nodes");
        Assert.Equal("4.1   1.25   2.50      3  1.00  35.7%  list", lines[nodes + 2]);
    }

    /// <summary>
    /// With no frame drawn there is no table of the times.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write a result with no frame and no interval.
    ///
    /// Expected:
    /// - One line.
    /// </remarks>
    [Fact]
    public void Of_NoFrames_IsOneLine()
    {
        using var result = JsonDocument.Parse(
            """{"window":1,"summary":{"frames":0,"slow":0,"notDrawn":0,"captured":0,"detailed":0,"toolsOnly":0},"frames":[],"work":[]}"""
        );

        Assert.Equal(
            "0 frames, 0 slow; not counted: 0 drew nothing, 0 with a screenshot, 0 with details, 0 of the tools alone",
            FramesFormat.Of(result.RootElement)
        );
    }
}
