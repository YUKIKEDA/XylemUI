using System.Runtime.CompilerServices;

namespace XylemUI.Generated;

// Stands where the generator's code does: in the app's assembly, in the generator's namespace.
internal static class AsGenerated
{
    // Not inlined: it has to be on the stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ChangePlace? Ask()
    {
        ChangePlace? place = AppCode.Here();
        return place;
    }
}
