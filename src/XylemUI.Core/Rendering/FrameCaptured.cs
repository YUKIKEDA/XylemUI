namespace XylemUI;

/// <summary>
/// Takes the picture of a frame (<see cref="WindowFrames.CaptureNextFrame"/>).
/// </summary>
/// <param name="pixels">The colors from the top left, row by row, their alpha premultiplied; <see langword="null"/> when the target
/// draws nothing, or the window closed before the picture.</param>
/// <param name="width">The width, in physical pixels.</param>
/// <param name="height">The height, in physical pixels.</param>
internal delegate void FrameCaptured(Color[]? pixels, int width, int height);
