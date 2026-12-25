namespace XylemUI;

/// <summary>
/// The names of the app's actions (design §7, "Shortcuts and actions"): each name gives a function that makes the action, and
/// each action type its name. A keymap and a menu refer to an action by its name.
/// </summary>
/// <remarks>
/// The source generator of <c>XylemUI.Generators</c> writes the calls of <see cref="Register"/> for the types that carry
/// <see cref="ActionAttribute"/>, in the app's module initializer; nothing is found by reflection. The table belongs to the UI
/// thread's process: it is written before the app's first window, and read after.
/// </remarks>
public static class ActionRegistry
{
    /// <summary>
    /// The lock of the tables; internal for the tests that hold it while another thread reads the names (Issue #1781).
    /// </summary>
    internal static readonly Lock Gate = new();
    private static readonly Dictionary<string, Func<IAction>> ByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<Type, string> ByType = [];
    private static readonly Dictionary<string, ActionArgumentSetter> Setters = new(StringComparer.Ordinal);
    private static readonly Dictionary<Type, Func<IAction, IAction, bool>> Comparers = [];
    private static readonly Dictionary<string, Func<string>> Titles = new(StringComparer.Ordinal);

    // The names of the actions of parts, registered when the part is first made, and the shapes of their arguments
    // (Declare); and the rows added by such a name before, by the name.
    private static readonly Dictionary<string, string?> Declared = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<KeyBinding>> Waiting = new(StringComparer.Ordinal);
    private static System.Collections.ObjectModel.ReadOnlyCollection<string>? _names;

    /// <summary>
    /// Gets the names of the registered actions, in ordinal order (design §13.1, "the menu and toolbar group": the command palette
    /// lists the actions from them).
    /// </summary>
    /// <remarks>
    /// The list is made again only after a registration adds a name; reading it again returns the same list and allocates nothing.
    /// A list read before a registration keeps the names it had. The names of the parts' actions are in it from the module
    /// initializer on, before the parts are made (<see cref="TryCreate(string, out IAction?)"/>). A read of the made list takes no
    /// lock, so that another thread in the registry does not make it wait: the first wait on a lock makes the lock's wait event,
    /// which a CI run counted as 280 bytes in one read (Issue #1781).
    /// </remarks>
    public static IReadOnlyList<string> Names => Volatile.Read(ref _names) ?? MakeNames();

    // Makes the list under the lock; a registration that adds a name sets it to null under the same lock, and a list made after
    // that registration holds its name.
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> MakeNames()
    {
        lock (Gate)
        {
            System.Collections.ObjectModel.ReadOnlyCollection<string>? made = _names;
            if (made is null)
            {
                string[] names = [.. Declared.Keys, .. ByName.Keys.Where(static name => !Declared.ContainsKey(name))];
                Array.Sort(names, StringComparer.Ordinal);
                made = Array.AsReadOnly(names);
                Volatile.Write(ref _names, made);
            }

            return made;
        }
    }

    /// <summary>
    /// Adds an action type under its name, with the function that gives it its arguments.
    /// </summary>
    /// <remarks>
    /// The method is not generic: a generic one would bring each action type its own delegate type and closure class into a
    /// NativeAOT binary, about 300 bytes an action (Issue #1604).
    /// </remarks>
    /// <param name="name">The name, unique among the app's actions.</param>
    /// <param name="actionType">The type of the action, which <paramref name="create"/> makes.</param>
    /// <param name="create">Makes an action of the type with its default arguments.</param>
    /// <param name="set">Sets an argument of an action of the type from its text; <see langword="null"/> for an action with none.</param>
    /// <exception cref="ArgumentException">The name is empty, or, in a debug build, <paramref name="create"/> makes another type.</exception>
    /// <exception cref="InvalidOperationException">Another type has the name, or the type has another name.</exception>
    public static void Register(string name, Type actionType, Func<IAction> create, ActionArgumentSetter? set = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(actionType);
        ArgumentNullException.ThrowIfNull(create);
        List<KeyBinding>? rows = null;

        // The type is not checked against what create makes in a release build: only the generated table calls this, and it
        // passes typeof of the type it news. A debug build checks it, which makes an action once.
#if DEBUG
        if (create().GetType() != actionType)
        {
            throw new ArgumentException($"The action '{name}' is made as another type than '{actionType}'.", nameof(create));
        }
#endif
        lock (Gate)
        {
            if (ByType.TryGetValue(actionType, out string? existing))
            {
                // The same table can be registered twice: by the app's module initializer and by a test's.
                if (existing == name)
                {
                    return;
                }

                throw new InvalidOperationException($"The action type '{actionType}' is registered as '{existing}' and cannot also be '{name}'.");
            }

            if (ByName.ContainsKey(name))
            {
                throw new InvalidOperationException($"The action name '{name}' is registered for another type than '{actionType}'.");
            }

            ByName.Add(name, create);
            ByType.Add(actionType, name);
            if (!Declared.ContainsKey(name))
            {
                Volatile.Write(ref _names, null);
            }

            if (set is not null)
            {
                Setters.Add(name, set);
            }

            // The rows that wait for the name get their actions below, out of the lock: making one runs the setter, and telling a
            // keymap sets a signal.
            _ = Waiting.Remove(name, out rows);
        }

        if (rows is not null)
        {
            foreach (KeyBinding row in rows)
            {
                Give(row);
            }
        }
    }

    /// <summary>
    /// Declares the names of the actions of a package's parts, which are registered when the part is first made (design §7,
    /// "使わない部品の動作を exe に入れない"), with the names and kinds of their arguments: <see cref="Names"/> lists them from the
    /// start, and a row added by such a name waits for its action. The table the source generator writes for
    /// <c>XylemUI.Primitives</c> calls it.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <param name="shapes">For each name, its arguments as <c>name:kind</c> separated by commas, an enum's kind as
    /// <c>enum=A|B</c>; <see langword="null"/> for an action with none.</param>
    internal static void Declare(string[] names, string?[] shapes)
    {
        lock (Gate)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Declared[names[i]] = shapes[i];
            }

            Volatile.Write(ref _names, null);
        }
    }

    /// <summary>
    /// Returns whether a row can wait for the action of a name: the name is declared and not registered yet, and each argument is
    /// one of the action's with a value of its kind (design §7, "引数の打ち間違い").
    /// </summary>
    /// <param name="name">The action's name.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="error">What was wrong with an argument; <see langword="null"/> when nothing was, or the name is not declared.</param>
    /// <returns>Whether the row can wait.</returns>
    internal static bool CanWait(string name, ReadOnlySpan<KeyValuePair<string, string>> arguments, out string? error)
    {
        string? shape;
        lock (Gate)
        {
            if (!Declared.TryGetValue(name, out shape) || ByName.ContainsKey(name))
            {
                error = null;
                return false;
            }
        }

        foreach (KeyValuePair<string, string> argument in arguments)
        {
            if (!ActionArgumentShapes.Takes(shape, argument.Key, argument.Value))
            {
                error = $"The action '{name}' has no argument '{argument.Key}' that takes '{argument.Value}'.";
                return false;
            }
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Holds a row added by a name until its action is registered; a row whose action was registered meanwhile gets it at once.
    /// </summary>
    /// <param name="row">The row.</param>
    internal static void Wait(KeyBinding row)
    {
        string name = row.ActionName!;
        lock (Gate)
        {
            if (!ByName.ContainsKey(name))
            {
                if (!Waiting.TryGetValue(name, out List<KeyBinding>? rows))
                {
                    rows = [];
                    Waiting.Add(name, rows);
                }

                rows.Add(row);
                return;
            }
        }

        Give(row);
    }

    /// <summary>
    /// Stops holding a row taken out of its keymap.
    /// </summary>
    /// <param name="row">The row.</param>
    internal static void StopWaiting(KeyBinding row)
    {
        lock (Gate)
        {
            if (Waiting.TryGetValue(row.ActionName!, out List<KeyBinding>? rows))
            {
                _ = rows.Remove(row);
            }
        }
    }

    // Makes a waiting row's action from its name and arguments, which CanWait checked, and tells its keymap.
    private static void Give(KeyBinding row)
    {
        if (TryCreate(row.ActionName!, row.Arguments, out IAction? action, out _) && row.Resolve(action))
        {
            row.Owner?.RowResolved();
        }
    }

    /// <summary>
    /// Makes the action of a name, with its default arguments.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="action">The action; <see langword="null"/> when no type has the name.</param>
    /// <returns>Whether a type has the name. A part's action is registered when the part is first made in the process (design §7,
    /// "使わない部品の動作を exe に入れない"); until then its name is in <see cref="Names"/>, and this returns false.</returns>
    public static bool TryCreate(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IAction? action)
    {
        ArgumentNullException.ThrowIfNull(name);
        Func<IAction>? create;
        lock (Gate)
        {
            _ = ByName.TryGetValue(name, out create);
        }

        action = create?.Invoke();
        return action is not null;
    }

    /// <summary>
    /// Makes the action of a name and gives it arguments (design §7, "Actions with arguments made by name"): each is the name
    /// of a property of the action, compared without case, and its value as text (a number in the invariant culture,
    /// <c>true</c> or <c>false</c>, the name of an enum's member, or the text itself).
    /// </summary>
    /// <param name="name">The action's name.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="action">The action; <see langword="null"/> when it could not be made.</param>
    /// <param name="error">What was wrong: no such action, an action of a part that was not made yet in the process, no such argument,
    /// or a value that is not of the argument's type.</param>
    /// <returns>Whether the action was made with every argument.</returns>
    public static bool TryCreate(
        string name,
        ReadOnlySpan<KeyValuePair<string, string>> arguments,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IAction? action,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? error
    )
    {
        ArgumentNullException.ThrowIfNull(name);
        Func<IAction>? create;
        ActionArgumentSetter? set;
        lock (Gate)
        {
            _ = ByName.TryGetValue(name, out create);
            _ = Setters.TryGetValue(name, out set);
        }

        action = null;
        if (create is null)
        {
            bool declared;
            lock (Gate)
            {
                declared = Declared.ContainsKey(name);
            }

            error = declared
                ? $"The action '{name}' belongs to a part that has not been made yet in this process, so it cannot be made."
                : $"No action is named '{name}'.";
            return false;
        }

        IAction made = create();
        foreach (KeyValuePair<string, string> argument in arguments)
        {
            if (set is null || !set(ref made, argument.Key, argument.Value))
            {
                error = $"The action '{name}' has no argument '{argument.Key}' that takes '{argument.Value}'.";
                return false;
            }
        }

        action = made;
        error = null;
        return true;
    }

    /// <summary>
    /// Gives an action type the function that reads its title from a message dictionary (design §13.1, "The command palette", "The
    /// title"). The source generator of <c>XylemUI.Generators</c> writes the call for each action whose <see cref="ActionAttribute"/>
    /// names a message, in the table it writes, after the type's registration: an app does not call this itself.
    /// </summary>
    /// <param name="actionType">The type of the action, registered before.</param>
    /// <param name="title">Reads the message in the dictionary of the locale the current scope resolves.</param>
    /// <exception cref="ArgumentNullException"><paramref name="actionType"/> or <paramref name="title"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The type is not registered.</exception>
    public static void Title(Type actionType, Func<string> title)
    {
        ArgumentNullException.ThrowIfNull(actionType);
        ArgumentNullException.ThrowIfNull(title);
        lock (Gate)
        {
            if (!ByType.TryGetValue(actionType, out string? name))
            {
                throw new InvalidOperationException($"The action type '{actionType}' is not registered and cannot be given a title.");
            }

            // The same table can be registered twice, as a name can.
            Titles[name] = title;
        }
    }

    /// <summary>
    /// Returns the title of an action (design §13.1, "The command palette", "The title"): the message its
    /// <see cref="ActionAttribute.Title"/> names, in the locale the current scope resolves, or else its name made readable, as
    /// <c>mail: mark as read</c> for <c>mail::MarkAsRead</c>. The command palette, the menus, and their export read the same title.
    /// </summary>
    /// <param name="name">The name of the action, registered or not.</param>
    /// <returns>The title. An effect that reads a title from a dictionary runs again when the locale changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The action's title is a message, and the calling thread is not the UI thread, a
    /// computed value is computing, or no scope provides the locale's tables.</exception>
    public static string TitleOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Func<string>? title;
        lock (Gate)
        {
            _ = Titles.TryGetValue(name, out title);
        }

        return title is null ? ActionNames.Humanize(name) : title();
    }

    /// <summary>
    /// Gives an action type the function that compares the arguments of two of its actions (design §7, "Menu items that name
    /// actions"): the keys shown for an action are those of a row whose action has the same arguments. The source generator of
    /// <c>XylemUI.Generators</c> writes one for each action type with arguments, the public properties that can be set, and it
    /// compares them all, in the table it writes: an app does not call this itself, since a comparison that leaves an argument
    /// out shows the keys of another row. A type given none
    /// is compared by the type alone.
    /// </summary>
    /// <param name="actionType">The type of the action.</param>
    /// <param name="same">Returns whether two actions of the type have the same arguments; it is given only actions of the type.</param>
    public static void Compare(Type actionType, Func<IAction, IAction, bool> same)
    {
        ArgumentNullException.ThrowIfNull(actionType);
        ArgumentNullException.ThrowIfNull(same);
        lock (Gate)
        {
            // The same table can be registered twice, as a name can.
            Comparers[actionType] = same;
        }
    }

    /// <summary>
    /// Returns whether two actions are of one type and have the same arguments; actions of a type that was given no comparison
    /// have.
    /// </summary>
    /// <param name="left">An action.</param>
    /// <param name="right">Another action.</param>
    /// <returns>Whether the keys of one are the keys of the other.</returns>
    internal static bool SameArguments(IAction left, IAction right)
    {
        Type type = left.GetType();
        if (type != right.GetType())
        {
            return false;
        }

        Func<IAction, IAction, bool>? same;
        lock (Gate)
        {
            _ = Comparers.TryGetValue(type, out same);
        }

        return same is null || same(left, right);
    }

    /// <summary>
    /// Gets the name of an action type.
    /// </summary>
    /// <param name="actionType">The type of the action.</param>
    /// <param name="name">The name; <see langword="null"/> when the type was not registered.</param>
    /// <returns>Whether the type was registered.</returns>
    public static bool TryGetName(Type actionType, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? name)
    {
        ArgumentNullException.ThrowIfNull(actionType);
        lock (Gate)
        {
            return ByType.TryGetValue(actionType, out name);
        }
    }
}

/// <summary>
/// Sets an argument of an action from its text (design §7, "Actions with arguments made by name"). The source generator of
/// <c>XylemUI.Generators</c> writes one for each action whose properties can be set.
/// </summary>
/// <param name="action">The action, of the type the setter was registered for; a record is replaced by a copy with the argument set.</param>
/// <param name="name">The argument's name, compared with the property's without case.</param>
/// <param name="value">The value, as text.</param>
/// <returns>Whether the action has the argument and the text is a value of its type.</returns>
public delegate bool ActionArgumentSetter(ref IAction action, ReadOnlySpan<char> name, ReadOnlySpan<char> value);
