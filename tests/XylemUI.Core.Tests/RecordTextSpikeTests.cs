using XylemUI.RecordTextSwitches.Core;

namespace XylemUI.Tests;

/// <summary>
/// Spike TH3 (Issue #1004): under the JIT the switch is on, and a record writes the compiler's text.
/// </summary>
public sealed class RecordTextSpikeTests
{
    /// <summary>
    /// Preconditions: no switch set. Steps: write a public record struct, an internal one, and a derived record of the sealed base.
    /// Expected: the compiler's text; a failing Assert.Equal prints it.
    /// </summary>
    [Fact]
    public void ToString_SwitchOn_WritesTheValues()
    {
        Assert.True(RecordText.IsEnabled);
        Assert.Equal("Rect { X = 1, Y = 2, Width = 3, Height = 4 }", new Rect(1, 2, 3, 4).ToString());
        Assert.Equal("Size { Width = 5, Height = 6 }", new Size(5, 6).ToString());
        Assert.StartsWith("Block { Props = BlockProps { ", LayoutAlgorithm.Block.Instance.ToString(), StringComparison.Ordinal);
        TestContext.Current.SendDiagnosticMessage("Rect: " + new Rect(1, 2, 3, 4));
        TestContext.Current.SendDiagnosticMessage("Flex.Row: " + LayoutAlgorithm.Flex.Row);
        TestContext.Current.SendDiagnosticMessage("Block: " + LayoutAlgorithm.Block.Instance);
        TestContext.Current.SendDiagnosticMessage("SpanStyle: " + new Rect(0, 0, 1, 1) with { X = 7 });
        TestContext.Current.SendDiagnosticMessage("JIT methods: " + System.Runtime.JitInfo.GetCompiledMethodCount());
    }

    /// <summary>
    /// Preconditions: the switch set off at run time. Steps: write the same records. Expected: the type's names.
    /// </summary>
    [Fact]
    public void ToString_SwitchOffAtRunTime_WritesTheNames()
    {
        AppContext.SetSwitch(RecordText.SwitchName, false);
        try
        {
            Assert.Equal("Rect", new Rect(1, 2, 3, 4).ToString());
            Assert.Equal("LayoutAlgorithm", LayoutAlgorithm.Flex.Row.ToString());
        }
        finally
        {
            AppContext.SetSwitch(RecordText.SwitchName, true);
        }
    }
}
