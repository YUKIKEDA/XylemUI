using System.Runtime.CompilerServices;

namespace XylemUI.Tests;

// The size of the measure cache a node holds (Issue #1161): the first baseline of each entry fills the padding the entry's alignment
// left after its size, so the cache keeps its 576 bytes a node.
public sealed class MeasureCacheLayoutTests
{
    /// <summary>
    /// The cache key is 64 bytes and the measure cache 576 bytes a node, with the baseline in each of its 4 entries.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read <c>Unsafe.SizeOf</c> of <see cref="LayoutCacheKey"/> and of <see cref="MeasureCache"/>.
    ///
    /// Expected:
    /// - 64 and 576 bytes. An entry is the key, the axis (1 byte and 3 of padding), the size (8), and the baseline (4): 80 bytes, as
    ///   without the baseline, whose place the alignment of 8 left empty. A field more in the entry, or one moved, shows here.
    /// </remarks>
    [Fact]
    public void Sizes_KeepTheBaselineInThePadding() =>
        Assert.Equal((64, 576), (Unsafe.SizeOf<LayoutCacheKey>(), Unsafe.SizeOf<MeasureCache>()));
}
