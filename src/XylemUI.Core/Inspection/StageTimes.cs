using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The time of each <see cref="FrameStage"/> of a frame, in milliseconds.
/// </summary>
[InlineArray(Count)]
internal struct StageTimes
{
    /// <summary>
    /// The number of stages.
    /// </summary>
    public const int Count = 7;

    private float _first;
}
