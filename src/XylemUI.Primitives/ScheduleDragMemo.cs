using System.Diagnostics.CodeAnalysis;

namespace XylemUI.Primitives;

/// <summary>
/// What a drag has made at each place the pointer has been in, so that a pointer that comes back makes nothing new (design §13.1,
/// "予定表", "ドラッグ"): at most <see cref="Bound"/> places, whose room is taken at the start of the first drag, so that no frame of
/// a drag grows the table.
/// </summary>
/// <typeparam name="TKey">The place.</typeparam>
/// <typeparam name="TValue">What the drag made there.</typeparam>
internal sealed class ScheduleDragMemo<TKey, TValue>
    where TKey : notnull
{
    /// <summary>
    /// The places kept. A place past them drops them all: a drag across a week of half hours in 3 rows comes to about 1,000.
    /// </summary>
    public const int Bound = 1024;

    private readonly Dictionary<TKey, TValue> _made = [];

    /// <summary>
    /// Gets the places kept now.
    /// </summary>
    public int Count => _made.Count;

    /// <summary>
    /// Gets the places the table has room for.
    /// </summary>
    public int Capacity => _made.Capacity;

    /// <summary>
    /// Drops what an earlier drag made, and takes the room of <see cref="Bound"/> places if the table does not have it yet.
    /// </summary>
    public void Start()
    {
        _made.Clear();
        if (_made.Capacity < Bound)
        {
            _ = _made.EnsureCapacity(Bound);
        }
    }

    /// <summary>
    /// Drops everything kept, and keeps the room.
    /// </summary>
    public void Clear() => _made.Clear();

    /// <summary>
    /// Finds what the drag made at a place.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="made">What the drag made there, when it has been there.</param>
    /// <returns><see langword="true"/> if the drag has been at the place.</returns>
    public bool TryGet(TKey place, [MaybeNullWhen(false)] out TValue made) => _made.TryGetValue(place, out made);

    /// <summary>
    /// Keeps what the drag made at a place; when <see cref="Bound"/> places are kept already, drops them first.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="made">What the drag made there.</param>
    public void Add(TKey place, TValue made)
    {
        if (_made.Count == Bound)
        {
            _made.Clear();
        }

        _made[place] = made;
    }
}
