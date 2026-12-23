namespace XylemUI;

/// <summary>
/// The default rows of the keymaps (design §7, "The default keys and actions", and "使わない部品の動作を exe に入れない"): the
/// packages in the order they were registered, and the groups of rows each package adds. A group can be registered after keymaps
/// were made; each keymap gets it once, with its rows at their fixed places, so the row that wins does not depend on when a group
/// came.
/// </summary>
/// <remarks>
/// A row's place is its package's index, its group's number, and its index in the group (<see cref="KeyBinding.Order"/>). The set
/// holds the keymaps it filled weakly. Registering takes the set's lock and each keymap's; a key press takes neither, since it
/// reads a keymap's array of rows, which a change replaces.
/// </remarks>
internal sealed class KeymapDefaults
{
    // A package's index and a group's number each take 20 bits of a row's place, and the row's index in its group the last 20.
    private const int Bits = 20;
    private const int Limit = 1 << Bits;

    private readonly Lock _gate = new();
    private readonly List<WeakReference<Keymap>> _keymaps = [];

    // The groups registered for a package before the package: an app built without the generator registers its packages itself,
    // maybe after a part was made.
    private readonly List<(Action<Keymap> Package, int Number, Action<Keymap> Add)> _early = [];
    private Action<Keymap>[] _packages = [];
    private Group[] _groups = [];

    /// <summary>
    /// Gets the set the keymaps of the app use.
    /// </summary>
    public static KeymapDefaults Shared { get; } = new();

    /// <summary>
    /// Gets the number of the registered packages.
    /// </summary>
    public int PackageCount => Volatile.Read(ref _packages).Length;

    /// <summary>
    /// Registers a package with the method that adds its first group of rows, number 0. A package registered again is left as it
    /// was.
    /// </summary>
    /// <param name="add">The method; it also names the package.</param>
    public void RegisterPackage(Action<Keymap> add)
    {
        ArgumentNullException.ThrowIfNull(add);
        lock (_gate)
        {
            if (Array.IndexOf(_packages, add) >= 0)
            {
                return;
            }

            if (_packages.Length == Limit)
            {
                throw new InvalidOperationException($"No more than {Limit} packages can register default rows.");
            }

            _packages = [.. _packages, add];
            Insert(new Group(_packages.Length - 1, 0, add));
            for (int i = 0; i < _early.Count; i++)
            {
                if (_early[i].Package == add)
                {
                    Insert(new Group(_packages.Length - 1, _early[i].Number, _early[i].Add));
                    _early.RemoveAt(i--);
                }
            }
        }
    }

    /// <summary>
    /// Registers another group of a registered package's rows, which every keymap made before and after gets at its fixed place.
    /// A group registered again is left as it was.
    /// </summary>
    /// <param name="package">The method the package is registered with; a group of a package not registered yet is added when the
    /// package is.</param>
    /// <param name="number">The group's number in the package, from 1; a greater one wins at one depth.</param>
    /// <param name="add">Adds the group's rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is below 1 or above the limit.</exception>
    /// <exception cref="InvalidOperationException">The number has another method.</exception>
    public void RegisterGroup(Action<Keymap> package, int number, Action<Keymap> add)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(add);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(number, Limit);
        lock (_gate)
        {
            int index = Array.IndexOf(_packages, package);
            if (index < 0)
            {
                foreach ((Action<Keymap> early, int earlyNumber, Action<Keymap> earlyAdd) in _early)
                {
                    if (early == package && earlyNumber == number)
                    {
                        if (earlyAdd != add)
                        {
                            throw new InvalidOperationException($"The group {number} of a package's default rows has another method.");
                        }

                        return;
                    }
                }

                _early.Add((package, number, add));
                return;
            }

            foreach (Group group in _groups)
            {
                if (group.Package == index && group.Number == number)
                {
                    if (group.Add != add)
                    {
                        throw new InvalidOperationException($"The group {number} of a package's default rows has another method.");
                    }

                    return;
                }
            }

            Insert(new Group(index, number, add));
        }
    }

    /// <summary>
    /// Adds every registered group to a new keymap, in the order of their places, and holds the keymap to give it the groups
    /// registered later.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    public void Fill(Keymap keymap)
    {
        lock (_gate)
        {
            foreach (Group group in _groups)
            {
                keymap.AddGroup(group.Place, group.Add);
            }

            _keymaps.Add(new WeakReference<Keymap>(keymap));
        }
    }

    // Keeps the groups in the order of their places and gives the new one to the keymaps alive, dropping those that are not.
    private void Insert(Group group)
    {
        int at = _groups.Length;
        while (at > 0 && _groups[at - 1].Place > group.Place)
        {
            at--;
        }

        var groups = new Group[_groups.Length + 1];
        Array.Copy(_groups, groups, at);
        groups[at] = group;
        Array.Copy(_groups, at, groups, at + 1, _groups.Length - at);
        _groups = groups;
        for (int i = _keymaps.Count - 1; i >= 0; i--)
        {
            if (_keymaps[i].TryGetTarget(out Keymap? keymap))
            {
                keymap.AddGroup(group.Place, group.Add);
            }
            else
            {
                _keymaps.RemoveAt(i);
            }
        }
    }

    // A plain struct: nothing compares two groups by their values.
    private readonly struct Group(int package, int number, Action<Keymap> add)
    {
        public int Package { get; } = package;

        public int Number { get; } = number;

        public Action<Keymap> Add { get; } = add;

        public long Place => ((long)Package << (2 * Bits)) | ((long)Number << Bits);
    }
}
