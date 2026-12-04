using XylemUI.Text;

namespace XylemUI.E2E;

// The text of records in the build that runs (row TH3, design §0.1, "record の文字"): a NativeAOT publish turns the switch of the
// records' value text off, and each record then writes its type's name; under the JIT each writes the compiler's text of its values.
// It prints a record struct and a record class of Core, a derived record of the abstract layout algorithm, and a record of Text.
internal static class RecordTextScene
{
    public static int Run()
    {
        using var report = new Report("record-text");
        report.Text("rect", new Rect(1, 2, 3, 4).ToString());
        report.Text("dropped_text", new DroppedText("a").ToString());
        report.Text("layout", LayoutAlgorithm.Flex.Row.ToString());
        report.Text("font_weight", FontWeight.Bold.ToString());
        return 0;
    }
}
