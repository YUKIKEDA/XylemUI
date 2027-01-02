using System.Numerics;

namespace XylemUI;

// Where a list draws (design §5.0.6, "ポップアップの層の持ち方"; row NV1): what the picture of a popup over a native view has to hold.
public sealed partial class DisplayList
{
    private static readonly Vector4 NoInk = new(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);

    // Whether the commands' bounds are gathered until the next Reset, and their union: left, top, right, and bottom.
    private bool _gathersInk;
    private Vector4 _ink = NoInk;

    // The solid rectangle that is the first thing drawn, outside every clip and transform: a dialog's backdrop when it covers the
    // window.
    private Vector4 _firstRect = NoInk;

    /// <summary>
    /// Gathers the bounds of what is written from here to the next <see cref="Reset"/>, for <see cref="Ink"/>. Only the lists that are
    /// drawn into a picture of their own ask for it: a command then costs what it costs in an opacity group.
    /// </summary>
    internal void GatherInk()
    {
        _gathersInk = true;
        _ink = NoInk;
        _firstRect = NoInk;
        _scopes ??= new ScopeStreams();
        UpdateMode();
    }

    /// <summary>
    /// Returns the bounds of what the list draws, in physical pixels, cut to its clips and with the shadows' blur. Read once the glyphs
    /// are resolved. A solid rectangle under everything else that covers the whole window is left out, as a dialog's backdrop: it has
    /// one color wherever nothing of the list is over it.
    /// </summary>
    /// <param name="width">The window's width, in physical pixels.</param>
    /// <param name="height">The window's height, in physical pixels.</param>
    /// <param name="hasBackdrop">Whether such a rectangle was left out.</param>
    /// <returns>The left, top, right, and bottom; the whole window for a list that did not gather them.</returns>
    internal Vector4 Ink(int width, int height, out bool hasBackdrop)
    {
        hasBackdrop = false;
        if (!_gathersInk)
        {
            return new Vector4(0, 0, width, height);
        }

        hasBackdrop = _firstRect.X <= 0 && _firstRect.Y <= 0 && _firstRect.Z >= width && _firstRect.W >= height;
        return hasBackdrop ? _ink : Union(_ink, _firstRect);
    }

    private static Vector4 Union(Vector4 a, Vector4 b) => new(Lesser(a.X, b.X), Lesser(a.Y, b.Y), Greater(a.Z, b.Z), Greater(a.W, b.W));

    // Whether the rectangle FillRect just wrote is the first thing drawn, under every other command and outside every clip and transform.
    private bool IsFirstRect()
    {
        if (_commands[CommandCount - 1] != CommandTag.FillRect || _state >= 0 || _transformed)
        {
            return false;
        }

        foreach (CommandTag tag in _commands.AsSpan(0, CommandCount - 1))
        {
            if (tag != CommandTag.PushOpacity)
            {
                return false;
            }
        }

        return true;
    }
}
