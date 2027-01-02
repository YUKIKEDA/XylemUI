namespace XylemUI;

/// <summary>
/// A row of a keymap (design §7, "Shortcuts and actions"): the keys, pressed one after another, the action they ask for, and the
/// condition on the contexts of the focused node and its ancestors.
/// </summary>
public sealed class KeyBinding
{
    private readonly Keystroke[] _keystrokes;
    private readonly string? _actionName;
    private readonly KeyValuePair<string, string>[]? _arguments;
    private IAction? _action;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeyBinding"/> class.
    /// </summary>
    /// <param name="keystrokes">The keys, in the order they are pressed.</param>
    /// <param name="action">The action; <see langword="null"/> takes the keys' binding away, unless the row waits for it.</param>
    /// <param name="context">The condition's text; <see langword="null"/> for none.</param>
    /// <param name="predicate">The condition; <see langword="null"/> for none.</param>
    /// <param name="order">The row's place in the precedence at one depth (<see cref="Order"/>).</param>
    /// <param name="actionName">The name the row was added by; <see langword="null"/> for a row added with an action.</param>
    /// <param name="arguments">The arguments of a row added by a name whose action is not registered yet, to make it with.</param>
    internal KeyBinding(
        Keystroke[] keystrokes,
        IAction? action,
        string? context,
        KeyContextPredicate? predicate,
        long order,
        string? actionName = null,
        KeyValuePair<string, string>[]? arguments = null
    )
    {
        _keystrokes = keystrokes;
        _action = action;
        _actionName = actionName;
        _arguments = arguments;
        Context = context;
        Predicate = predicate;
        Order = order;
        IsLeftToNativeView = order < Keymap.AddedRows && (context == CoreKeyBindings.WindowContext || !IsShortcut(keystrokes[0]));
    }

    /// <summary>
    /// Gets the keys, in the order they are pressed.
    /// </summary>
    public IReadOnlyList<Keystroke> Keystrokes => _keystrokes;

    /// <summary>
    /// Gets the action the keys ask for; <see langword="null"/> for a row that takes the keys' binding away where it applies.
    /// </summary>
    /// <remarks>
    /// A row added by a name whose action belongs to a part that was not made yet has none until the part is first made (design §7,
    /// "<c>KeyBinding.ActionName</c>"); meanwhile it does not take the keys' binding away, and the next row is tried.
    /// </remarks>
    public IAction? Action => Volatile.Read(ref _action);

    /// <summary>
    /// Gets the name of the action (design §7, "<c>KeyBinding.ActionName</c>"): the name the row was added by, or the registered
    /// name of its action's type; <see langword="null"/> for a row that takes the keys' binding away and for an action type with
    /// no name. A row whose action waits for its part has the name already, so a screen of the keys can show it.
    /// </summary>
    public string? ActionName => _actionName ?? (Action is { } action && ActionRegistry.TryGetName(action.GetType(), out string? name) ? name : null);

    /// <summary>
    /// Gets a value indicating whether the row was added by a name whose part was not made yet: until the part is, it has no
    /// action, and it is tried as a row whose action nobody handles, never as one that takes the keys' binding away.
    /// </summary>
    internal bool Waited => _arguments is not null;

    /// <summary>
    /// Gets the arguments a waiting row's action is made with.
    /// </summary>
    internal ReadOnlySpan<KeyValuePair<string, string>> Arguments => _arguments;

    /// <summary>
    /// Gets or sets the keymap the row is in, which is told when a waiting row gets its action.
    /// </summary>
    internal Keymap? Owner { get; set; }

    /// <summary>
    /// Gets the condition, in its text form; <see langword="null"/> for a row that applies everywhere.
    /// </summary>
    public string? Context { get; }

    /// <summary>
    /// Gets the keys as an array, which the matching walks.
    /// </summary>
    internal Keystroke[] Steps => _keystrokes;

    /// <summary>
    /// Gets the condition; <see langword="null"/> for a row that applies everywhere.
    /// </summary>
    internal KeyContextPredicate? Predicate { get; }

    /// <summary>
    /// Gets the row's place in the precedence at one depth: a greater one wins. A default row's place is fixed by its package, its
    /// group, and its index in the group, whenever the group is added (<see cref="KeymapDefaults"/>); a row added to the keymap comes
    /// after every default row, in the order the rows were added.
    /// </summary>
    internal long Order { get; }

    /// <summary>
    /// Gets a value indicating whether a native view that has the keyboard keeps the row's keys (design §7, "WebView にフォーカスがある時"): a
    /// default row of the window itself, with the context <see cref="CoreKeyBindings.WindowContext"/>, and a part's default row that does not
    /// start with Control, Alt, or Windows held or with F1 to F24, such as the arrows and Esc. The app's own rows are never left to the view.
    /// </summary>
    internal bool IsLeftToNativeView { get; }

    /// <summary>
    /// Gives a waiting row its action, once.
    /// </summary>
    /// <param name="action">The action, made by the row's name and arguments.</param>
    /// <returns>Whether the row was waiting.</returns>
    internal bool Resolve(IAction action) => _arguments is not null && Interlocked.CompareExchange(ref _action, action, null) is null;

    /// <summary>
    /// Returns the keys in the text form <see cref="Keymap.Bind"/> reads.
    /// </summary>
    /// <returns>The text, as <c>ctrl-k ctrl-s</c>.</returns>
    public override string ToString() => string.Join(' ', _keystrokes.Select(static step => step.ToString()));

    private static bool IsShortcut(Keystroke first) =>
        (first.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0 || first.Key is >= Key.F1 and <= Key.F24;
}

/// <summary>
/// The key bindings of an app (design §7, "Shortcuts and actions"): rows of keys, an action, and a condition. A key that goes down
/// is looked up here before the key handlers and the text input get it; the action of the row that wins is dispatched from the
/// focused node.
/// </summary>
/// <remarks>
/// A row whose condition is true deeper in the tree wins, and a row with no condition counts as the deepest. At the same depth a
/// row added later wins, so an app adds its users' rows after its own. A row with no action takes the keys' binding away: the rows
/// it wins over are not tried. When the action of the winning row is not handled, the next row is tried. The keymap belongs to
/// the UI thread.
/// </remarks>
public sealed class Keymap
{
    /// <summary>
    /// The place of the first row added to the keymap: above every default row, whose place is below 2^60.
    /// </summary>
    internal const long AddedRows = 1L << 62;

    private static Keymap? _default;

    // Taken by a change of the rows only: a key press reads the array, which a change replaces.
    private readonly Lock _rowsGate = new();
    private KeyBinding[] _bindings = [];
    private long _nextOrder = AddedRows;

    // While a group of default rows is added: the place of its first row, and the count of its rows so far; -1 otherwise.
    private long _groupPlace = -1;
    private int _groupRows;

    // While a group of default rows is added: its rows so far, shown when the group ends, and the rows do not tell their change
    // one by one.
    private KeyBinding[]? _staged;
    private bool _quiet;
    private Signal<int>? _version;
    private int _versionValue;

    // While a group of default rows is added: by the constructor, when the keymap is not given to a tree yet, so any thread may
    // make it, or by a group registered later, under the lock of the default rows.
    private bool _building;

    /// <summary>
    /// Initializes a new instance of the <see cref="Keymap"/> class with the default rows of the packages the app references
    /// (<see cref="RegisterDefaults"/>), in the order the packages depend on each other. The rows added after them win over them.
    /// </summary>
    /// <remarks>
    /// Any thread can make a keymap. Its rows are added and taken out on the UI thread.
    /// </remarks>
    public Keymap()
        : this(KeymapDefaults.Shared) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Keymap"/> class with the default rows of a set, which also gives it the groups
    /// registered with the set later.
    /// </summary>
    /// <param name="defaults">The default rows.</param>
    internal Keymap(KeymapDefaults defaults) => defaults.Fill(this);

    /// <summary>
    /// Gets the keymap of the app's windows. It is made when it is first read, on the UI thread.
    /// </summary>
    public static Keymap Default => _default ??= new Keymap();

    /// <summary>
    /// Registers a method that adds a package's default rows to every keymap made after the call (design §7, "The default keys
    /// and actions"). The module initializer the source generator writes for an app calls it for each package the app references
    /// that names such a method with <see cref="DefaultKeyBindingsAttribute"/>; code does not call it. It can be called from any
    /// thread.
    /// </summary>
    /// <param name="add">The method.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void RegisterDefaults(Action<Keymap> add) => KeymapDefaults.Shared.RegisterPackage(add);

    /// <summary>
    /// Gets the rows, in their precedence at one depth: the default rows by their package, their group, and their index in it, then
    /// the rows added to the keymap, in the order they were added.
    /// </summary>
    public IReadOnlyList<KeyBinding> Bindings => _bindings;

    /// <summary>
    /// Gets the rows as an array, which a change replaces, so that the matching walks one that does not change under it.
    /// </summary>
    internal KeyBinding[] Rows => _bindings;

    /// <summary>
    /// Adds a row.
    /// </summary>
    /// <param name="keystrokes">The keys, as <c>ctrl-shift-p</c>; keys pressed one after another have a space between them, as
    /// <c>ctrl-k ctrl-s</c>.</param>
    /// <param name="action">The action; <see langword="null"/> takes the keys' binding away where the row applies.</param>
    /// <param name="context">The condition, as <c>Editor &amp;&amp; mode == full</c>; <see langword="null"/> applies everywhere.</param>
    /// <returns>The row, which <see cref="Remove"/> takes out again.</returns>
    /// <exception cref="FormatException">The keys or the condition are not written in their text form.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public KeyBinding Bind(string keystrokes, IAction? action, string? context = null) => Add(keystrokes, action, context, null, null);

    // Adds a row of an action, or of a name whose action waits for its part (`arguments` is then not null).
    private KeyBinding Add(string keystrokes, IAction? action, string? context, string? actionName, KeyValuePair<string, string>[]? arguments)
    {
        ArgumentNullException.ThrowIfNull(keystrokes);
        if (!(_building && _rowsGate.IsHeldByCurrentThread))
        {
            UiThread.VerifyAccess();
        }

        var steps = new List<Keystroke>();
        foreach (Range part in keystrokes.AsSpan().Split(' '))
        {
            ReadOnlySpan<char> text = keystrokes.AsSpan(part);
            if (text.IsEmpty)
            {
                continue;
            }

            steps.Add(Keystroke.Parse(text));
        }

        if (steps.Count == 0)
        {
            throw new FormatException("A key binding has at least one keystroke; write it as 'ctrl-shift-p'.");
        }

        KeyContextPredicate? predicate = context is null ? null : KeyContextPredicate.Parse(context);
        KeyBinding binding;
        lock (_rowsGate)
        {
            long order = _groupPlace < 0 ? _nextOrder++ : _groupPlace + _groupRows++;
            binding = new KeyBinding([.. steps], action, context, predicate, order, actionName, arguments) { Owner = this };

            // A default row goes before the first row with a greater place; a row added to the keymap goes last. A group's rows
            // are staged and shown together when the group ends, so a key never sees half a group.
            KeyBinding[] rows = _staged ?? _bindings;
            int at = rows.Length;
            while (at > 0 && rows[at - 1].Order > order)
            {
                at--;
            }

            var added = new KeyBinding[rows.Length + 1];
            Array.Copy(rows, added, at);
            added[at] = binding;
            Array.Copy(rows, at, added, at + 1, rows.Length - at);
            if (_staged is not null)
            {
                _staged = added;
            }
            else
            {
                _bindings = added;
            }
        }

        if (!_quiet)
        {
            Changed();
        }

        // After the row is in: the action may have been registered meanwhile, and then the row gets it at once.
        if (arguments is not null)
        {
            ActionRegistry.Wait(binding);
        }

        return binding;
    }

    /// <summary>
    /// Adds a row whose action is made by its name (design §7, "Actions with arguments made by name"), as a row of a user's
    /// keymap file is.
    /// </summary>
    /// <param name="keystrokes">The keys, as <see cref="Bind"/> reads them.</param>
    /// <param name="actionName">The name of the action, as <c>editor::GoToLine</c>.</param>
    /// <param name="arguments">The action's arguments: the names of its properties and their values as text.</param>
    /// <param name="context">The condition; <see langword="null"/> applies everywhere.</param>
    /// <returns>The row.</returns>
    /// <remarks>
    /// The action of a part that was not made yet in the process is not registered yet (design §7, "使わない部品の動作を exe に入れない"):
    /// the row is added with its name, and its arguments are checked against the names and kinds the table of names holds. It
    /// waits, without an action (<see cref="KeyBinding.Action"/>), until the part is first made, and its keys meanwhile try the
    /// next row.
    /// </remarks>
    /// <exception cref="FormatException">
    /// The keys or the condition are not written in their text form, no action has the name, or an argument is not one of the
    /// action's.
    /// </exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public KeyBinding BindByName(
        string keystrokes,
        string actionName,
        ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
        string? context = null
    )
    {
        if (ActionRegistry.TryCreate(actionName, arguments, out IAction? action, out string? error))
        {
            return Add(keystrokes, action, context, actionName, null);
        }

        return ActionRegistry.CanWait(actionName, arguments, out string? argumentError)
            ? Add(keystrokes, null, context, actionName, arguments.ToArray())
            : throw new FormatException(argumentError ?? error);
    }

    /// <summary>
    /// Takes a row out.
    /// </summary>
    /// <param name="binding">The row <see cref="Bind"/> returned.</param>
    /// <returns>Whether the row was in the keymap.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool Remove(KeyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        UiThread.VerifyAccess();
        lock (_rowsGate)
        {
            int index = Array.IndexOf(_bindings, binding);
            if (index < 0)
            {
                return false;
            }

            if (binding.Waited)
            {
                ActionRegistry.StopWaiting(binding);
            }

            if (_bindings.Length == 1)
            {
                // The last row out leaves the shared empty array the keymap starts with, not a new one of length 0.
                _bindings = [];
            }
            else
            {
                var removed = new KeyBinding[_bindings.Length - 1];
                Array.Copy(_bindings, removed, index);
                Array.Copy(_bindings, index + 1, removed, index, removed.Length - index);
                _bindings = removed;
            }
        }

        Changed();
        return true;
    }

    /// <summary>
    /// Throws when no default rows are registered (design §7, "The default keys and actions"): an app with none has no Tab, no
    /// Esc, and no keys in its parts. An app's start calls it.
    /// </summary>
    /// <exception cref="InvalidOperationException">No method was registered with <see cref="RegisterDefaults"/>.</exception>
    internal static void RequireDefaults() => RequireDefaults(KeymapDefaults.Shared.PackageCount);

    /// <summary>
    /// Throws when a count of registered methods is none; <see cref="RequireDefaults()"/> with the count given, for a test.
    /// </summary>
    /// <param name="registered">The number of methods registered with <see cref="RegisterDefaults"/>.</param>
    /// <exception cref="InvalidOperationException">The count is 0.</exception>
    internal static void RequireDefaults(int registered)
    {
        if (registered == 0)
        {
            throw new InvalidOperationException(
                "No default key bindings are registered, so Tab, Esc, and the keys of the parts would do nothing. The source generator "
                    + "of XylemUI.Core registers them in the app's module initializer; an app built without it calls "
                    + "Keymap.RegisterDefaults(CoreKeyBindings.AddDefaults), and the same for each package of parts it uses, before it starts. An app or a "
                    + "test that wants no default keys registers a method that adds none."
            );
        }
    }

    /// <summary>
    /// Reads the count of the keymap's changes, so that the reading computation runs again when a row is added or taken out.
    /// </summary>
    internal void TrackChanges() => _ = (_version ??= Signal.Create(0)).Get();

    /// <summary>
    /// Adds the rows of a group of default rows, each at its fixed place (<see cref="KeyBinding.Order"/>). The set of default rows
    /// calls it under its lock, once a group for each keymap.
    /// </summary>
    /// <param name="place">The place of the group's first row.</param>
    /// <param name="add">Adds the group's rows.</param>
    internal void AddGroup(long place, Action<Keymap> add)
    {
        // The whole group under the keymap's lock, which Bind takes again on this thread: a row the UI thread adds meanwhile waits,
        // and does not take a default row's place. The rows are shown together at the end; a key press reads the rows from before
        // until then. The change is told once, after the group, and on the UI thread alone: a keymap read by a tree is changed on
        // it. A group whose method throws adds none of its rows.
        bool changed;
        lock (_rowsGate)
        {
            bool building = _building;
            _building = true;
            _groupPlace = place;
            _groupRows = 0;
            _quiet = true;
            _staged = _bindings;
            try
            {
                add(this);
                changed = !ReferenceEquals(_staged, _bindings);
                _bindings = _staged;
            }
            finally
            {
                _staged = null;
                _quiet = false;
                _groupPlace = -1;
                _building = building;
            }
        }

        if (changed)
        {
            ChangedLater();
        }
    }

    /// <summary>
    /// Tells that a waiting row got its action, which changes the keys an action shows.
    /// </summary>
    internal void RowResolved() => ChangedLater();

    private void Changed() => _version?.Set(unchecked(++_versionValue));

    // A change of a group or of a waiting row, which a part's first handler brings, maybe while a computed value computes: told at
    // once when a signal can be set, else after the current work on the UI thread. A keymap no tree reads, off the UI thread, is
    // read again when a tree first reads it.
    private void ChangedLater()
    {
        if (_version is null || !UiThread.CheckAccess())
        {
            return;
        }

        if (ReactiveRuntime.CanSet)
        {
            Changed();
        }
        else
        {
            SynchronizationContext.Current?.Post(static keymap => ((Keymap)keymap!).Changed(), this);
        }
    }
}
