namespace XylemUI.Tests;

/// <summary>
/// The sort of the frame path that allocates nothing (<see cref="HeapSort"/>, Issue #2152).
/// </summary>
public sealed class HeapSortTests
{
    /// <summary>
    /// Keys of every length to 40, with repeats, come out as <see cref="Array.Sort{T}(T[])"/> sorts them, and each item stays with
    /// its key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each length from 0 to 40, keys from a seeded random source in 0 to 9 (so that keys repeat), and items that tell each
    ///   key's place before the sort.
    ///
    /// Steps:
    /// - Sort the keys alone, and the keys with the items.
    ///
    /// Expected:
    /// - Both orders of keys are the order Array.Sort gives; each item still names a key equal to the one beside it.
    /// </remarks>
    [Fact]
    public void Sort_OfEveryLength_OrdersTheKeys_AndKeepsEachItemWithItsKey()
    {
        var random = new Random(2152);
        for (int length = 0; length <= 40; length++)
        {
            float[] keys = new float[length];
            for (int i = 0; i < length; i++)
            {
                keys[i] = random.Next(10);
            }

            float[] before = (float[])keys.Clone();
            float[] expected = (float[])keys.Clone();
            Array.Sort(expected);
            float[] alone = (float[])keys.Clone();
            int[] items = new int[length];
            for (int i = 0; i < length; i++)
            {
                items[i] = i;
            }

            HeapSort.Sort(alone.AsSpan());
            HeapSort.Sort(keys.AsSpan(), items);

            Assert.Equal(expected, alone);
            Assert.Equal(expected, keys);
            for (int i = 0; i < length; i++)
            {
                Assert.Equal(keys[i], before[items[i]]);
            }
        }
    }

    /// <summary>
    /// A sort with items that are not one for each key throws, and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three keys and two items.
    ///
    /// Steps:
    /// - Sort them.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/>; the keys are as they were.
    /// </remarks>
    [Fact]
    public void Sort_WithItemsNotOneForEachKey_Throws()
    {
        int[] keys = [3, 1, 2];

        Assert.Throws<ArgumentException>(() => HeapSort.Sort(keys.AsSpan(), new int[2]));
        Assert.Equal([3, 1, 2], keys);
    }
}
