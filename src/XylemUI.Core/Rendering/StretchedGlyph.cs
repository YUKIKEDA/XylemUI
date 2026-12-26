using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// One glyph image drawn at another size than the atlas keeps it at, or between two pixels: where the image is in the glyph atlas,
/// and the rectangle it is stretched over (design §5.0.3, "Text whose scale moves"; the shadows of text, roadmap row T14).
/// </summary>
/// <param name="X">The left edge on the target, in physical pixels; it need not be whole.</param>
/// <param name="Y">The top edge on the target.</param>
/// <param name="Width">The width drawn, in pixels; 0 for an image the atlas had no room for.</param>
/// <param name="Height">The height drawn.</param>
/// <param name="Page">The atlas page that holds the image, among the grayscale pages.</param>
/// <param name="AtlasX">The left edge of the image in the page.</param>
/// <param name="AtlasY">The top edge of the image in the page.</param>
/// <param name="ImageWidth">The width of the image, in texels.</param>
/// <param name="ImageHeight">The height of the image.</param>
internal readonly record struct StretchedGlyph(
    float X,
    float Y,
    float Width,
    float Height,
    int Page,
    int AtlasX,
    int AtlasY,
    int ImageWidth,
    int ImageHeight
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "StretchedGlyph";
        }

        var text = RecordText.Begin("StretchedGlyph");
        return RecordText.End(text, PrintMembers(text));
    }
}
