using System.Runtime.InteropServices;

namespace XylemUI;

/// <summary>
/// What <see cref="FrameLog"/> keeps of a frame (design §12.6). The times are in milliseconds.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal struct FrameRecord
{
    /// <summary>
    /// The frame's number, from 1 in each window.
    /// </summary>
    public int Number;

    /// <summary>
    /// When it started, from the start of the records.
    /// </summary>
    public double Start;

    /// <summary>
    /// How long it took on the UI thread, without <see cref="FrameStage.Tools"/>.
    /// </summary>
    public float Total;

    /// <summary>
    /// The times of its stages. The sum of all but <see cref="FrameStage.Tools"/> is not above <see cref="Total"/>.
    /// </summary>
    public StageTimes Stages;

    /// <summary>
    /// The GPU's time from the frame's first command to its last, its waits in between included; NaN when it was not measured.
    /// </summary>
    public float Gpu;

    /// <summary>
    /// How long the app's code ran before it, from what asked for the frame on (<see cref="UiWork"/>).
    /// </summary>
    public float OutsideTotal;

    /// <summary>
    /// The longest run of that code.
    /// </summary>
    public float OutsideLongest;

    /// <summary>
    /// What the longest run was; <see cref="WorkKind.None"/> for none.
    /// </summary>
    public WorkKind OutsideKind;

    /// <summary>
    /// The time between two refreshes of the screen the window was on; 0 when it is not known.
    /// </summary>
    public float Interval;

    /// <summary>
    /// The bytes the UI thread allocated in it.
    /// </summary>
    public long Allocated;

    /// <summary>
    /// The number of its layout passes.
    /// </summary>
    public int Layouts;

    /// <summary>
    /// What else is to say of it.
    /// </summary>
    public FrameMarks Marks;

    /// <summary>
    /// Gets the time that decides whether the frame is slow: the frame, and the longest run of the app's code before it, which the user
    /// waited for one after the other.
    /// </summary>
    public readonly float Waited => Total + OutsideLongest;

    /// <summary>
    /// Gets a value indicating whether the frame was slow: longer than the time between two refreshes.
    /// </summary>
    public readonly bool IsSlow => Interval > 0 && Waited > Interval;
}
