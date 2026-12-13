namespace XylemUI.Tests;

// The list signal of row P02e3 (design §3.4, "並びの一部の差し替え"): its reads, Splice and Set, equal keys, and the key table.
[Collection(UiThreadGroup.Name)]
public sealed class ListSignalTests(UiThreadFixture ui)
{
    private static long _sink;

    /// <summary>
    /// A new list reads its items in order through every read member, and Get returns the list itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the 200 numbers 0 to 199, each its own key: more than one leaf of 64.
    ///
    /// Steps:
    /// - Read Count, each index, IndexOf of each key and of a missing key, the struct enumerator, the IEnumerable enumerator, and Get.
    ///
    /// Expected:
    /// - Count is 200; index i and IndexOf(i) give i; the missing key gives -1; both enumerators give 0 to 199; Get returns the same
    ///   object as the list.
    /// </remarks>
    [Fact]
    public void CreateList_ReadsItemsInOrder() =>
        ui.Invoke(() =>
        {
            int[] items = Enumerable.Range(0, 200).ToArray();
            ListSignal<int, int> list = Signal.CreateList<int, int>(items, x => x);

            Assert.Equal(200, list.Count);
            for (int i = 0; i < 200; i++)
            {
                Assert.Equal(i, list[i]);
                Assert.Equal(i, list.IndexOf(i));
            }

            Assert.Equal(-1, list.IndexOf(200));
            var read = new List<int>();
            foreach (int item in list)
            {
                read.Add(item);
            }

            Assert.Equal(items, read);
            Assert.Equal(items, ((IEnumerable<int>)list).ToArray());
            Assert.Same(list, list.Get());
            Assert.Null(list.Violation());
        });

    /// <summary>
    /// Random splices leave the list equal to a plain list that took the same splices, and the tree and its key table sound.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 3,000 rows and a <see cref="List{T}"/> with the same rows; seeds 1 to 4.
    ///
    /// Steps:
    /// - 400 splices at random places: inserts of 0 to 300 rows, removals of 0 to 300 rows, both at once, the same key put back at
    ///   its place, and one insert of 70,000 rows that takes more than one insertion step; now and then a Set of the whole list.
    ///
    /// Expected:
    /// - After each step Count, 20 random indices, and IndexOf of 20 random keys (present and removed) agree with the plain list; every
    ///   tenth step the whole enumeration agrees; the tree's check finds nothing.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Splice_RandomSequence_MatchesPlainList(int seed) =>
        ui.Invoke(() =>
        {
            var random = new Random(seed);
            var model = Enumerable.Range(0, 3_000).ToList();
            int nextKey = 3_000;
            ListSignal<int, int> list = Signal.CreateList<int, int>(model.ToArray(), x => x);
            for (int step = 0; step < 400; step++)
            {
                int start = random.Next(model.Count + 1);
                int remove = random.Next(Math.Min(300, model.Count - start) + 1);
                int[] insert;
                int kind = random.Next(10);
                if (step == 200)
                {
                    insert = Enumerable.Range(nextKey, 70_000).ToArray();
                }
                else if (kind == 0 && remove > 0)
                {
                    // The same keys put back where they were.
                    insert = model.GetRange(start, remove).ToArray();
                }
                else if (kind == 1)
                {
                    insert = [];
                }
                else
                {
                    insert = Enumerable.Range(nextKey, random.Next(301)).ToArray();
                }

                nextKey += insert.Length;
                if (kind == 2 && step % 50 == 7)
                {
                    model = Enumerable.Range(nextKey, random.Next(5_000)).ToList();
                    nextKey += model.Count;
                    list.Set(model.ToArray());
                }
                else
                {
                    list.Splice(start, remove, insert);
                    model.RemoveRange(start, remove);
                    model.InsertRange(start, insert);
                }

                Assert.Equal(model.Count, list.Count);
                for (int k = 0; k < 20 && model.Count > 0; k++)
                {
                    int index = random.Next(model.Count);
                    Assert.Equal(model[index], list[index]);
                    int key = random.Next(nextKey);
                    Assert.Equal(model.IndexOf(key), list.IndexOf(key));
                }

                if (step % 10 == 0)
                {
                    Assert.Equal(model, list.ToArray());
                }

                Assert.Null(list.Violation());
            }
        });

    /// <summary>
    /// A splice that would give two items equal keys throws and leaves the list unchanged; one that puts a removed key back passes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 99, each its own key, read by an effect.
    ///
    /// Steps:
    /// - Insert 5 at 0 (the key of an item outside the range); insert 200 and 200 at 0 (equal keys among the new items); replace
    ///   [50, 60) with 1 and 300 (1 lies outside the range); Set with two equal keys.
    /// - Then replace [10, 20) with 200 and 15 (15 lies inside the removed range).
    ///
    /// Expected:
    /// - The two bad splices and the bad Set throw <see cref="InvalidOperationException"/>; after each the items, the version, and
    ///   the effect's runs are as before, and the key table still finds every item.
    /// - The replacement of [10, 20) by 200 and 15 passes: 15 was in the removed range, and the list then holds 0 to 9, 200, 15, 20
    ///   to 99.
    /// </remarks>
    [Fact]
    public void Splice_EqualKeys_ThrowsAndLeavesTheListUnchanged() =>
        ui.Invoke(() =>
        {
            int[] items = Enumerable.Range(0, 100).ToArray();
            ListSignal<int, int> list = Signal.CreateList<int, int>(items, x => x);
            int runs = 0;
            using Effect effect = Effect.Create(() =>
            {
                runs++;
                _ = list.Get();
            });
            ulong version = list.Version;

            Assert.Throws<InvalidOperationException>(() => list.Splice(0, 0, [5]));
            Assert.Throws<InvalidOperationException>(() => list.Splice(0, 0, [200, 200]));
            Assert.Throws<InvalidOperationException>(() => list.Splice(50, 10, [1, 300]));
            Assert.Throws<InvalidOperationException>(() => list.Set([1, 2, 1]));

            Assert.Equal(version, list.Version);
            Assert.Equal(1, runs);
            Assert.Equal(items, list.ToArray());
            for (int i = 0; i < 100; i++)
            {
                Assert.Equal(i, list.IndexOf(i));
            }

            Assert.Equal(-1, list.IndexOf(200));
            Assert.Equal(-1, list.IndexOf(300));
            Assert.Null(list.Violation());

            list.Splice(10, 10, [200, 15]);

            int[] expected = [.. Enumerable.Range(0, 10), 200, 15, .. Enumerable.Range(20, 80)];
            Assert.Equal(expected, list.ToArray());
            Assert.Equal(11, list.IndexOf(15));
            Assert.Equal(2, runs);
            Assert.Null(list.Violation());
        });

    /// <summary>
    /// A list made from items with equal keys throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Create a list of 1, 2, 1 keyed by the item.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void CreateList_EqualKeys_Throws() =>
        ui.Invoke(() => Assert.Throws<InvalidOperationException>(() => Signal.CreateList<int, int>([1, 2, 1], x => x)));

    /// <summary>
    /// A range outside the list throws <see cref="ArgumentOutOfRangeException"/> and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 9.
    ///
    /// Steps:
    /// - Splice at -1, at 11, with a count of -1, and with a range [5, 11); read the indices -1 and 10.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/>; the list still holds 0 to 9.
    /// </remarks>
    [Fact]
    public void Splice_RangeOutsideTheList_Throws() =>
        ui.Invoke(() =>
        {
            ListSignal<int, int> list = Signal.CreateList<int, int>(Enumerable.Range(0, 10).ToArray(), x => x);

            Assert.Throws<ArgumentOutOfRangeException>(() => list.Splice(-1, 0, [20]));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Splice(11, 0, [20]));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Splice(0, -1, [20]));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Splice(5, 6, []));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = list[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = list[10]);

            Assert.Equal(Enumerable.Range(0, 10), list.ToArray());
        });

    /// <summary>
    /// Splice and Set tell the readers once per batch; Set tells them without comparing; an empty splice tells nobody.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 9, read by an effect through Get.
    ///
    /// Steps:
    /// - An empty splice (no range, no items); two splices in one batch; a Set with the same items.
    ///
    /// Expected:
    /// - The empty splice changes neither the version nor the runs; the batch runs the effect once after both splices, which it
    ///   reads; the Set with the same items runs it again and advances the version.
    /// </remarks>
    [Fact]
    public void SpliceAndSet_TellReadersOncePerBatch() =>
        ui.Invoke(() =>
        {
            ListSignal<int, int> list = Signal.CreateList<int, int>(Enumerable.Range(0, 10).ToArray(), x => x);
            int runs = 0;
            int seenCount = 0;
            using Effect effect = Effect.Create(() =>
            {
                runs++;
                seenCount = list.Get().Count;
            });
            ulong version = list.Version;

            list.Splice(3, 0, []);
            Assert.Equal(version, list.Version);
            Assert.Equal(1, runs);

            ReactiveRuntime.Batch(() =>
            {
                list.Splice(0, 0, [10]);
                list.Splice(0, 2, []);
                Assert.Equal(1, runs);
            });
            Assert.Equal(2, runs);
            Assert.Equal(9, seenCount);

            int[] same = list.ToArray();
            ulong before = list.Version;
            list.Set(same);
            Assert.Equal(3, runs);
            Assert.NotEqual(before, list.Version);
        });

    /// <summary>
    /// A change of the list ends an enumeration that started before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 9; an enumerator moved to its first item.
    ///
    /// Steps:
    /// - Splice one item in; move the enumerator again.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void Enumerator_ListChanged_Throws() =>
        ui.Invoke(() =>
        {
            ListSignal<int, int> list = Signal.CreateList<int, int>(Enumerable.Range(0, 10).ToArray(), x => x);
            ListSignal<int, int>.Enumerator enumerator = list.GetEnumerator();
            Assert.True(enumerator.MoveNext());

            list.Splice(0, 0, [10]);

            InvalidOperationException? thrown = null;
            try
            {
                enumerator.MoveNext();
            }
            catch (InvalidOperationException e)
            {
                thrown = e;
            }

            Assert.NotNull(thrown);
        });

    /// <summary>
    /// A splice inside a computed value throws, as a signal's Set does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 9.
    ///
    /// Steps:
    /// - Read a computed value whose function splices the list.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>; the list still holds 0 to 9.
    /// </remarks>
    [Fact]
    public void Splice_InsideComputed_Throws() =>
        ui.Invoke(() =>
        {
            ListSignal<int, int> list = Signal.CreateList<int, int>(Enumerable.Range(0, 10).ToArray(), x => x);
            Computed<int> computed = Computed.Create(() =>
            {
                list.Splice(0, 0, [10]);
                return 0;
            });

            Assert.Throws<InvalidOperationException>(() => computed.Get());
            Assert.Equal(Enumerable.Range(0, 10), list.ToArray());
        });

    /// <summary>
    /// The key table of a list of a million rows makes no array of 85,000 bytes or more (design §3.4, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 1,000,000 rows keyed by long numbers.
    ///
    /// Steps:
    /// - Remove 10,000 rows from the middle and insert 10,000 new ones; read the key table's longest array.
    ///
    /// Expected:
    /// - The longest array is under 85,000 bytes; IndexOf finds a row before, inside, and after the change.
    /// </remarks>
    [Fact]
    public void KeyTable_MillionRows_StaysOutOfTheLargeObjectHeap() =>
        ui.Invoke(() =>
        {
            long[] items = new long[1_000_000];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = i;
            }

            ListSignal<long, long> list = Signal.CreateList<long, long>(items, x => x);
            long[] inserted = new long[10_000];
            for (int i = 0; i < inserted.Length; i++)
            {
                inserted[i] = 2_000_000 + i;
            }

            list.Splice(500_000, 10_000, inserted);

            Assert.True(list.LargestKeyTableArrayBytes() < 85_000, $"{list.LargestKeyTableArrayBytes()} bytes");
            Assert.Equal(1, list.IndexOf(1));
            Assert.Equal(500_005, list.IndexOf(2_000_005));
            Assert.Equal(999_999, list.IndexOf(999_999));
            Assert.Equal(-1, list.IndexOf(500_005));
        });

    /// <summary>
    /// Reading the list allocates nothing: the indexer, IndexOf, Count, and the struct enumerator (design §3.4, "読む側の割り当て").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows keyed by strings, so that the key comparer is not a value type's.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: read an index, IndexOf of a key, Count, and
    ///   enumerate 100 items.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    [Fact]
    public void Reads_AllocateNothing() =>
        ui.Invoke(() =>
        {
            string[] items = Enumerable.Range(0, 10_000).Select(i => "row" + i).ToArray();
            ListSignal<string, string> list = Signal.CreateList<string, string>(items, x => x);

            _ = PerformanceAssert.DoesNotAllocate(1_000, i =>
            {
                int index = (i * 37) & 8191;
                _sink += list[index].Length + list.IndexOf(items[index]) + list.Count;
                int read = 0;
                foreach (string item in list)
                {
                    _sink += item.Length;
                    if (++read == 100)
                    {
                        break;
                    }
                }
            });
        });

    /// <summary>
    /// In the counted mode the counts of counted items and the maps between their numbers and the indices agree with a plain list
    /// through random splices, the key table holds only the keys of the items not counted, and a source writes into the leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty list in the counted mode whose counted items are the numbers 0 and up, and whose other items are negative numbers;
    ///   the resolver gives a counted key's index from a plain list. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 300 splices at random places of 0 to 200 removed rows and 0 to 200 new rows, a third of them negative; half through the
    ///   public Splice and half through SpliceFrom with a source over an array; now and then a Set.
    ///
    /// Expected:
    /// - After each step the items equal the plain list's; CountedTotal, CountedBefore of 20 random indices, IndexOfCounted and
    ///   IndexOfUncounted of 20 random numbers, and IndexOf of 20 random keys of both kinds agree with the plain list; the tree's check,
    ///   which also checks the counted summaries and that the table holds one entry per item not counted, finds nothing.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CountedMode_RandomSplices_MatchPlainList(int seed) =>
        ui.Invoke(() =>
        {
            var random = new Random(seed);
            var model = new List<int>();
            int next = 1;
            var list = new ListSignal<int, int>(static x => x, static x => x >= 0, k => model.IndexOf(k));
            for (int step = 0; step < 300; step++)
            {
                int start = random.Next(model.Count + 1);
                int remove = random.Next(Math.Min(200, model.Count - start) + 1);
                int[] insert = new int[random.Next(201)];
                for (int i = 0; i < insert.Length; i++)
                {
                    insert[i] = random.Next(3) == 0 ? -next : next;
                    next++;
                }

                if (step % 40 == 39)
                {
                    model = [.. insert];
                    list.Set(insert);
                }
                else
                {
                    model.RemoveRange(start, remove);
                    model.InsertRange(start, insert);
                    if (step % 2 == 0)
                    {
                        list.Splice(start, remove, insert);
                    }
                    else
                    {
                        var source = new ArraySource(insert);
                        list.SpliceFrom(start, remove, ref source);
                    }
                }

                Assert.Equal(model, list.ToArray());
                int[] counted = [.. Enumerable.Range(0, model.Count).Where(i => model[i] >= 0)];
                int[] uncounted = [.. Enumerable.Range(0, model.Count).Where(i => model[i] < 0)];
                Assert.Equal(counted.Length, list.CountedTotal);
                for (int k = 0; k < 20; k++)
                {
                    int index = random.Next(model.Count + 1);
                    Assert.Equal(counted.Count(i => i < index), list.CountedBefore(index));
                    int n = random.Next(counted.Length + 2);
                    Assert.Equal(n < counted.Length ? counted[n] : -1, list.IndexOfCounted(n));
                    int u = random.Next(uncounted.Length + 2);
                    Assert.Equal(u < uncounted.Length ? uncounted[u] : -1, list.IndexOfUncounted(u));
                    int key = random.Next(next) * (random.Next(2) == 0 ? 1 : -1);
                    Assert.Equal(model.IndexOf(key), list.IndexOf(key));
                }

                Assert.Null(list.Violation());
            }
        });

    /// <summary>
    /// A key function that throws in a splice or a Set leaves the list as it was, its key table included, and a write of a list of
    /// the same type inside a splice's notice throws: the two would share the items staged.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 0 to 99 whose key function throws for -1; a second list of the same type; a listener on the first that writes the
    ///   second when told of a removal, once armed.
    ///
    /// Steps:
    /// - Replace [10, 20) with 200 and -1; Set 300 and -1. Read the items and every key's index; replace [10, 20) with 200.
    /// - Arm the listener and remove [0, 1).
    ///
    /// Expected:
    /// - The splice and the Set throw the key function's exception; the items are 0 to 99 and each key's index is its own; 200 is
    ///   not found; the good splice then passes and 200 is at 10.
    /// - The removal throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void KeyThrowsOrNestedWrite_LeavesTheListWhole() =>
        ui.Invoke(() =>
        {
            int[] items = Enumerable.Range(0, 100).ToArray();
            ListSignal<int, int> list = Signal.CreateList<int, int>(items, x => x < 0 ? throw new ArgumentException("No key.") : x);
            ListSignal<int, int> other = Signal.CreateList<int, int>([1, 2], x => x);

            Assert.Throws<ArgumentException>(() => list.Splice(10, 10, [200, -1]));
            Assert.Throws<ArgumentException>(() => list.Set([300, -1]));

            Assert.Equal(items, list.ToArray());
            for (int i = 0; i < 100; i++)
            {
                Assert.Equal(i, list.IndexOf(i));
            }

            Assert.Equal(-1, list.IndexOf(200));
            Assert.Null(list.Violation());
            list.Splice(10, 10, [200]);
            Assert.Equal(10, list.IndexOf(200));

            list.AddListener(new Writer(other));
            Assert.Throws<InvalidOperationException>(() => list.Splice(0, 1, []));
        });

    // Writes another list when told of a removal.
    private sealed class Writer(ListSignal<int, int> other) : IListSpliceListener
    {
        public void Removing(int start, int count) => other.Splice(0, 0, [3]);

        public void Inserted(int start, int count) { }
    }

    /// <summary>
    /// In the slot mode each item's slot names its leaf through random splices and Sets, so that the index of a slot agrees with a
    /// plain list, a removed item's slot names none, and the list keeps no key table.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty list in the slot mode over slots that are their own items, keyed by a number they hold; the resolver gives a key's
    ///   index from a plain list. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 300 splices at random places of 0 to 200 removed items and 0 to 200 new ones, half through the public Splice and half through
    ///   SpliceFrom; now and then a Set.
    ///
    /// Expected:
    /// - After each step the items equal the plain list's; IndexOfSlot of 20 random items made so far, and IndexOf of their keys, agree
    ///   with the plain list (-1 for an item removed); the tree's check, which checks each item's slot and that the key table is empty,
    ///   finds nothing.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SlotMode_RandomSplices_MatchPlainList(int seed) =>
        ui.Invoke(() =>
        {
            var random = new Random(seed);
            var model = new List<Slotted>();
            var made = new List<Slotted>();
            var list = new ListSignal<Slotted, int>(static x => x.Number, static x => x, k => model.FindIndex(x => x.Number == k));
            for (int step = 0; step < 300; step++)
            {
                int start = random.Next(model.Count + 1);
                int remove = random.Next(Math.Min(200, model.Count - start) + 1);
                Slotted[] insert = new Slotted[random.Next(201)];
                for (int i = 0; i < insert.Length; i++)
                {
                    insert[i] = new Slotted(made.Count);
                    made.Add(insert[i]);
                }

                if (step % 40 == 39)
                {
                    model = [.. insert];
                    list.Set(insert);
                }
                else
                {
                    model.RemoveRange(start, remove);
                    model.InsertRange(start, insert);
                    if (step % 2 == 0)
                    {
                        list.Splice(start, remove, insert);
                    }
                    else
                    {
                        var source = new SlottedSource(insert);
                        list.SpliceFrom(start, remove, ref source);
                    }
                }

                Assert.Equal(model, list.ToArray());
                for (int k = 0; k < 20 && made.Count > 0; k++)
                {
                    Slotted item = made[random.Next(made.Count)];
                    Assert.Equal(model.IndexOf(item), list.IndexOfSlot(item));
                    Assert.Equal(model.IndexOf(item), list.IndexOf(item.Number));
                }

                Assert.Null(list.Violation());
            }
        });

    // An item that is its own slot.
    private sealed class Slotted(int number) : ListSlot
    {
        public int Number { get; } = number;
    }

    // Gives the items of an array of slotted items.
    private struct SlottedSource(Slotted[] items) : IListSource<Slotted>
    {
        private int _next;

        public bool TryNext(out Slotted item)
        {
            if (_next == items.Length)
            {
                item = null!;
                return false;
            }

            item = items[_next++];
            return true;
        }
    }

    // Gives the items of an array, as a part that collects its rows gives them.
    private struct ArraySource(int[] items) : IListSource<int>
    {
        private int _next;

        public bool TryNext(out int item)
        {
            if (_next == items.Length)
            {
                item = 0;
                return false;
            }

            item = items[_next++];
            return true;
        }
    }
}
