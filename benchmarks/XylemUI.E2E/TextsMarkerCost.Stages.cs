namespace XylemUI.E2E;

// The parts of TextsMarkerCost that need main after 8d3233d1b: the developer tools' frame log (row DT2), whose stages each switched
// frame reports, and the members the window tier has since row MW1. Publish with -p:XylemUIDevToolsSupport=true: without it the
// log writes nothing, and the stages are left out of the report.
internal static partial class TextsMarkerCost
{
    private static readonly string[] StageNames = ["layout", "after_layout", "accessibility", "display_list", "glyphs", "submit", "present"];

    static partial void AddStages(MarkerScene scene, List<double[]> stages)
    {
        FrameLog? log = scene.Frames.Log;
        if (log is null || log.Count == 0)
        {
            return;
        }

        FrameRecord frame = log[log.Count - 1];
        var times = new double[StageTimes.Count + 1];
        for (int s = 0; s < StageTimes.Count; s++)
        {
            times[s] = frame.Stages[s];
        }

        times[StageTimes.Count] = frame.Total;
        stages.Add(times);
    }

    static partial void ReportStages(Report report, List<double[]> stages)
    {
        report.Number("frame_log", stages.Count > 0 ? 1 : 0);
        if (stages.Count == 0)
        {
            return;
        }

        for (int s = 0; s <= StageTimes.Count; s++)
        {
            string name = s < StageTimes.Count ? StageNames[s] : "total";
            report.Series("log_" + name + "_ms", stages.ConvertAll(times => times[s]));
        }
    }

    private sealed partial class MarkerScene
    {
        partial void AttachLog()
        {
            if (DevToolsSupport.IsSupported)
            {
                Frames.Log = new FrameLog(Frames, new UiWork());
            }
        }
    }

    private sealed partial class OffscreenWindow
    {
        public WindowPlacement Placement => default;

        public IFileDialogHost FileDialogs { get; } = new ThemeFollowCost.NoFileDialogs();

        public void SetState(WindowState state) { }

        public void Detach() { }

        public void Activate() { }
    }
}
