using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Where an item of a strip of spans is across (<see cref="ElementExtensions.VirtualSpans"/>, design §3.4, "列をまたぐ項目"): from
/// <see cref="Start"/> for <see cref="Length"/>, in logical pixels from the strip's content box, so that an event of a timeline can
/// start between the marks of its scale, as at 9:10.
/// </summary>
/// <param name="Start">The position the item starts at; finite.</param>
/// <param name="Length">The item's length across; finite, and at or above 0.</param>
public readonly record struct SpanPlace(float Start, float Length)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SpanPlace";
        }

        var text = RecordText.Begin("SpanPlace");
        return RecordText.End(text, PrintMembers(text));
    }
}
