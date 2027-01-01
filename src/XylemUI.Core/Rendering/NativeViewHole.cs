using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What an opacity group's picture gives up under a native view inside the group (design §5.0.6, "位置・切り抜き・変形・不透明度"). The
/// compositor puts the view over the picture, so what the group draws behind an opaque view would show through both of them once
/// they are faded: the group's layer is faded there first, and the two together look as the group drawn as one.
/// </summary>
/// <param name="View">The view, as an index into <see cref="DisplayList.NativeViews"/>.</param>
/// <param name="Cut">How much of the layer goes in the view's place: 1 for a view that is opaque in the group.</param>
internal readonly record struct NativeViewHole(int View, float Cut)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NativeViewHole";
        }

        var text = RecordText.Begin("NativeViewHole");
        return RecordText.End(text, PrintMembers(text));
    }
}
