using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// A hash map from keys to values that never makes an array of 85,000 bytes or more and never rebuilds all its buckets at once:
/// a linear hash whose buckets and entries live in segments under that size (design §3.4, "並びの一部の差し替え", question 24).
/// </summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <typeparam name="TValue">The type of the values.</typeparam>
/// <remarks>
/// The table grows by one bucket for each entry over its load: the bucket at the split position is divided between itself and a
/// new bucket at the end, so an insertion moves the entries of one bucket at most (Litwin's linear hashing).
/// </remarks>
internal sealed class SegmentedHashMap<TKey, TValue>
    where TKey : notnull
{
    /// <summary>
    /// The largest size of an array that stays out of the large object heap, with room for the array's header.
    /// </summary>
    private const int MaxSegmentBytes = 84_000;

    /// <summary>
    /// The number of buckets in each full bucket segment: 16,384 four-byte heads, 64 KB.
    /// </summary>
    private const int BucketSegmentLength = 1 << BucketSegmentShift;

    private const int BucketSegmentShift = 14;

    /// <summary>
    /// The number of buckets before any split.
    /// </summary>
    private const int InitialBuckets = 16;

    private static readonly int EntrySegmentShift = EntryShift();

    // Bucket b's first entry is _buckets[b >> BucketSegmentShift][b & mask] - 1, or none for 0.
    // The first segment starts small and doubles up to the full length, so a small map stays small.
    private int[][] _buckets = [new int[InitialBuckets]];
    private Entry[][] _entries = [];
    private int _entryCount;
    private int _freeList = -1;
    private int _bucketCount = InitialBuckets;

    // The number of buckets at the start of the round, and the next bucket to split in it.
    private int _roundBuckets = InitialBuckets;
    private int _split;

    /// <summary>
    /// Gets the number of keys in the map.
    /// </summary>
    internal int Count { get; private set; }

    /// <summary>
    /// Finds the value of a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The key's value, or the default when the key is not in the map.</param>
    /// <returns><see langword="true"/> when the key is in the map.</returns>
    internal bool TryGetValue(TKey key, out TValue value)
    {
        int hash = Hash(key);
        for (int i = Head(BucketOf(hash)); i >= 0; )
        {
            ref Entry entry = ref EntryAt(i);
            if (entry.Hash == hash && EqualityComparer<TKey>.Default.Equals(entry.Key, key))
            {
                value = entry.Value;
                return true;
            }

            i = entry.Next;
        }

        value = default!;
        return false;
    }

    /// <summary>
    /// Adds a key that is not in the map.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The key's value.</param>
    /// <returns><see langword="true"/> when the key was added; <see langword="false"/> when it was already in the map, which is left unchanged.</returns>
    internal bool TryAdd(TKey key, TValue value)
    {
        int hash = Hash(key);
        int bucket = BucketOf(hash);
        for (int i = Head(bucket); i >= 0; )
        {
            ref Entry entry = ref EntryAt(i);
            if (entry.Hash == hash && EqualityComparer<TKey>.Default.Equals(entry.Key, key))
            {
                return false;
            }

            i = entry.Next;
        }

        int slot = TakeEntry();
        ref Entry added = ref EntryAt(slot);
        added.Key = key;
        added.Value = value;
        added.Hash = hash;
        added.Next = Head(bucket);
        SetHead(bucket, slot);
        Count++;
        if (Count > _bucketCount * 2)
        {
            SplitOne();
        }

        return true;
    }

    /// <summary>
    /// Sets the value of a key that is in the map.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The new value.</param>
    internal void SetExisting(TKey key, TValue value)
    {
        int hash = Hash(key);
        for (int i = Head(BucketOf(hash)); i >= 0; )
        {
            ref Entry entry = ref EntryAt(i);
            if (entry.Hash == hash && EqualityComparer<TKey>.Default.Equals(entry.Key, key))
            {
                entry.Value = value;
                return;
            }

            i = entry.Next;
        }

        Invariant.Fail("A key that the map should hold is missing.");
    }

    /// <summary>
    /// Removes a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the key was in the map.</returns>
    internal bool Remove(TKey key)
    {
        int hash = Hash(key);
        int bucket = BucketOf(hash);
        int previous = -1;
        for (int i = Head(bucket); i >= 0; )
        {
            ref Entry entry = ref EntryAt(i);
            if (entry.Hash == hash && EqualityComparer<TKey>.Default.Equals(entry.Key, key))
            {
                if (previous < 0)
                {
                    SetHead(bucket, entry.Next);
                }
                else
                {
                    EntryAt(previous).Next = entry.Next;
                }

                entry = default;
                entry.Next = _freeList;
                _freeList = i;
                Count--;
                return true;
            }

            previous = i;
            i = entry.Next;
        }

        return false;
    }

    /// <summary>
    /// Gets the length of the longest array the map holds, in bytes: a test checks that it stays out of the large object heap.
    /// </summary>
    /// <returns>The length in bytes.</returns>
    internal int LargestArrayBytes()
    {
        int largest = Math.Max(_buckets.Length, _entries.Length) * nint.Size;
        foreach (int[]? segment in _buckets)
        {
            largest = Math.Max(largest, (segment?.Length ?? 0) * sizeof(int));
        }

        foreach (Entry[]? segment in _entries)
        {
            largest = Math.Max(largest, (segment?.Length ?? 0) * Unsafe.SizeOf<Entry>());
        }

        return largest;
    }

    private static int EntryShift()
    {
        int shift = 4;
        while ((2 << shift) * Unsafe.SizeOf<Entry>() < MaxSegmentBytes && shift < 14)
        {
            shift++;
        }

        return shift;
    }

    private static int Hash(TKey key) => EqualityComparer<TKey>.Default.GetHashCode(key) & int.MaxValue;

    private int BucketOf(int hash)
    {
        int bucket = (int)((uint)hash % (uint)_roundBuckets);
        return bucket < _split ? (int)((uint)hash % (uint)(_roundBuckets * 2)) : bucket;
    }

    private int Head(int bucket) => _buckets[bucket >> BucketSegmentShift][bucket & (BucketSegmentLength - 1)] - 1;

    private void SetHead(int bucket, int entry) => _buckets[bucket >> BucketSegmentShift][bucket & (BucketSegmentLength - 1)] = entry + 1;

    private ref Entry EntryAt(int index) => ref _entries[index >> EntrySegmentShift][index & ((1 << EntrySegmentShift) - 1)];

    private int TakeEntry()
    {
        if (_freeList >= 0)
        {
            int free = _freeList;
            _freeList = EntryAt(free).Next;
            return free;
        }

        int segment = _entryCount >> EntrySegmentShift;
        if (segment == _entries.Length)
        {
            Array.Resize(ref _entries, Math.Max(4, _entries.Length * 2));
        }

        if (segment == 0)
        {
            // The first segment starts small and doubles up to the full length, so a small map stays small.
            Entry[]? first = _entries[0];
            if (first is null || _entryCount == first.Length)
            {
                Array.Resize(ref _entries[0], Math.Min(1 << EntrySegmentShift, Math.Max(InitialBuckets, _entryCount * 2)));
            }
        }
        else
        {
            _entries[segment] ??= new Entry[1 << EntrySegmentShift];
        }

        return _entryCount++;
    }

    // Divides the bucket at the split position between itself and a new bucket at the end.
    private void SplitOne()
    {
        int newBucket = _bucketCount;
        int segment = newBucket >> BucketSegmentShift;
        if (segment == _buckets.Length)
        {
            Array.Resize(ref _buckets, _buckets.Length * 2);
        }

        if (segment == 0 && newBucket == _buckets[0].Length)
        {
            Array.Resize(ref _buckets[0], Math.Min(BucketSegmentLength, newBucket * 2));
        }

        _buckets[segment] ??= new int[BucketSegmentLength];
        int old = _split;
        int modulus = _roundBuckets * 2;
        int i = Head(old);
        int keep = -1;
        int move = -1;
        while (i >= 0)
        {
            ref Entry entry = ref EntryAt(i);
            int next = entry.Next;
            if ((int)((uint)entry.Hash % (uint)modulus) == old)
            {
                entry.Next = keep;
                keep = i;
            }
            else
            {
                entry.Next = move;
                move = i;
            }

            i = next;
        }

        SetHead(old, keep);
        SetHead(newBucket, move);
        _bucketCount++;
        _split++;
        if (_split == _roundBuckets)
        {
            _roundBuckets *= 2;
            _split = 0;
        }
    }

    private struct Entry
    {
        public TKey Key;
        public TValue Value;
        public int Hash;
        public int Next;
    }
}
