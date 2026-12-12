namespace XylemUI.Primitives.Tests;

// The persistent set the tree writes for its open nodes and its checks (row P02e3, design §13.1, questions 20 and 22).
public sealed class PersistentSetTests
{
    /// <summary>
    /// Random adds and removes leave the set equal to a hash set that took the same steps, the sets before each step unchanged, and
    /// each new set naming the set it was made from and the key it changed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty persistent set and an empty <see cref="HashSet{T}"/> of numbers; seeds 1 to 3.
    ///
    /// Steps:
    /// - 5,000 steps: add or remove a random number below 2,000; keep every 500th set with a copy of the hash set at that step.
    ///
    /// Expected:
    /// - After each step the count, the membership of 3 random numbers, and every 500th step the enumeration agree with the hash set; a
    ///   step that changed the set names the set before as its origin and the number as its key, and one that did not returns the same
    ///   set. At the end each kept set still holds exactly the numbers of its copy.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomSteps_MatchHashSet_AndKeepTheSetsBefore(int seed)
    {
        var random = new Random(seed);
        PersistentSet<int> set = PersistentSet<int>.Empty(null);
        var model = new HashSet<int>();
        var kept = new List<(PersistentSet<int> Set, int[] Keys)>();
        for (int step = 0; step < 5_000; step++)
        {
            int key = random.Next(2_000);
            bool add = random.Next(3) != 0;
            PersistentSet<int> next = add ? set.With(key) : set.Without(key);
            bool changed = add ? model.Add(key) : model.Remove(key);
            if (changed)
            {
                Assert.Same(set, next.Origin);
                Assert.Equal(key, next.Changed);
            }
            else
            {
                Assert.Same(set, next);
            }

            set = next;
            Assert.Equal(model.Count, set.Count);
            for (int i = 0; i < 3; i++)
            {
                int probe = random.Next(2_000);
                Assert.Equal(model.Contains(probe), set.Contains(probe));
            }

            if (step % 500 == 0)
            {
                Assert.Equal(model.Order(), set.Order());
                kept.Add((set, [.. model]));
            }
        }

        foreach ((PersistentSet<int> old, int[] keys) in kept)
        {
            Assert.Equal(keys.Order(), old.Order());
        }
    }

    /// <summary>
    /// Keys whose hashes are equal share the deepest node: they are added, found, and removed one by one; a set made from a hash set
    /// takes its comparer; and the set compares with other sets.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A comparer that gives every string the same hash and compares them ignoring case.
    ///
    /// Steps:
    /// - Make a set of a hash set of "a", "b", "c" with that comparer; add "D"; remove "B"; remove "x".
    ///
    /// Expected:
    /// - The set finds "A", "C", and "d", not "b"; it has 3 keys; removing "x" returns the same set; it equals the set of "a", "c",
    ///   "d", is a proper subset of it with "e", and overlaps "c".
    /// </remarks>
    [Fact]
    public void EqualHashes_ShareANode_AndTheComparerIsTheHashSets()
    {
        var comparer = new OneHash();
        PersistentSet<string> set = PersistentSet<string>.Of(new HashSet<string>(["a", "b", "c"], comparer)).With("D").Without("B");

        Assert.True(set.Contains("A"));
        Assert.True(set.Contains("C"));
        Assert.True(set.Contains("d"));
        Assert.False(set.Contains("b"));
        Assert.Equal(3, set.Count);
        Assert.Same(set, set.Without("x"));
        Assert.True(set.SetEquals(["a", "c", "d"]));
        Assert.True(set.IsProperSubsetOf(["a", "c", "d", "e"]));
        Assert.True(set.Overlaps(["c"]));
    }

    // Gives every string one hash, and compares ignoring case.
    private sealed class OneHash : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(string obj) => 7;
    }
}
