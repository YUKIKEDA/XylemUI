namespace XylemUI;

/// <summary>
/// An action: a named thing the user asks an app to do, apart from the key or the menu item that asks for it (design §7,
/// "Shortcuts and actions"). A type that implements it is a class, so that dispatching one allocates nothing; its fields are the
/// action's arguments.
/// </summary>
/// <remarks>
/// A handler added with <see cref="ElementExtensions.OnAction{TAction}"/> receives the action when it is dispatched from the
/// focused node. <see cref="ActionAttribute"/> gives the type the name a keymap and a menu refer to it by.
/// </remarks>
public interface IAction
{
    /// <summary>
    /// Registers the group of default rows and actions the action belongs to (design §7, "使わない部品の動作を exe に入れない"): a
    /// part's group is registered when a handler of one of its actions is first added, so the actions and the default keys of a
    /// part an app never makes are not in its executable. The implementation here does nothing: an app's actions need none. It is
    /// internal: only Core calls it, and only <c>XylemUI.Primitives</c>, which sees Core's internals, implements it.
    /// </summary>
    /// <remarks>
    /// <see cref="UiTree.AddActionHandler{TAction}"/> calls it, which <see cref="ElementExtensions.OnAction{TAction}"/> and
    /// <see cref="ElementExtensions.OnActionsOf{TAction}"/> go through. The base types of the actions of <c>XylemUI.Primitives</c>
    /// implement it, and the types that derive from them inherit the implementation. It runs once a group in a process; a call after
    /// the first reads one static field.
    /// </remarks>
    internal static virtual void RegisterGroup() { }
}

/// <summary>
/// Names the table of an assembly's actions that the source generator of <c>XylemUI.Generators</c> wrote, and the names in it. An
/// app's generated module initializer calls the table of each assembly it references, and the generator reads the names to refuse
/// one that two assemblies give. Code does not write this attribute.
/// </summary>
/// <param name="table">The generated class, whose static <c>Register</c> method adds the assembly's actions.</param>
/// <param name="names">The names of the assembly's actions.</param>
[AttributeUsage(AttributeTargets.Assembly)]
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class ActionTableAttribute(Type table, string[] names) : Attribute
{
    /// <summary>
    /// Gets the generated class.
    /// </summary>
    public Type Table { get; } = table;

    /// <summary>
    /// Gets the names of the assembly's actions.
    /// </summary>
    public IReadOnlyList<string> Names { get; } = names;
}

/// <summary>
/// Names the class of a package that adds the package's default key bindings (design §7, "The default keys and actions"): a
/// public static class with a method <c>public static void AddDefaults(Keymap keymap)</c>. The source generator of
/// <c>XylemUI.Generators</c> reads it from the assemblies an app references and registers the methods in the app's module
/// initializer, a package after the packages it references.
/// </summary>
/// <param name="type">The class with the <c>AddDefaults</c> method.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class DefaultKeyBindingsAttribute(Type type) : Attribute
{
    /// <summary>
    /// Gets the class with the <c>AddDefaults</c> method.
    /// </summary>
    public Type Type { get; } = type;
}

/// <summary>
/// Gives an action its name (design §7, "Shortcuts and actions"). The source generator of <c>XylemUI.Generators</c> reads it and
/// adds the type to the table <see cref="ActionRegistry"/> is filled from. The type's public properties that can be set are the
/// action's arguments: a keymap's row sets them by their names, and the generator writes the comparison of them that finds the
/// keys of an action with arguments (design §7, "Menu items that name actions"), for a class and for a record alike. A type
/// without the attribute is compared by its type alone.
/// </summary>
/// <param name="name">The name, as <c>editor::Save</c>: unique among the actions of an app.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ActionAttribute(string name) : Attribute
{
    /// <summary>
    /// Gets the name of the action.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the message dictionary that holds the action's title (design §13.1, "The command palette", "The title"): a class that
    /// <see cref="MessagesAttribute"/> declares. It is given with <see cref="Title"/>, or not at all.
    /// </summary>
    public Type? TitleMessages { get; init; }

    /// <summary>
    /// Gets the name of the dictionary's message that is the action's title, written with <see langword="nameof"/>: a message
    /// without parameters. The command palette, the menus, and their export read it through <see cref="ActionRegistry.TitleOf"/>;
    /// an action without it is titled by its name made readable (<c>mail::MarkAsRead</c> is <c>mail: mark as read</c>).
    /// </summary>
    public string? Title { get; init; }
}

/// <summary>
/// Marks a package of XylemUI whose actions are registered by groups, when a part is first made (design §7, "使わない部品の動作を exe
/// に入れない"): the source generator of <c>XylemUI.Generators</c> writes, for the package's module initializer, the names of its actions
/// and the shapes of their arguments alone, and a method for each class that holds actions, which the package's groups call. The
/// attribute is internal: a library outside XylemUI registers all of its actions in the module initializer.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ActionGroupsAttribute : Attribute;
