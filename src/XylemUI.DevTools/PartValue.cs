namespace XylemUI;

/// <summary>
/// A <see cref="StyleValue"/> that is a part of what one setter of the tree writes.
/// </summary>
/// <typeparam name="T">The type of what the setter takes.</typeparam>
/// <param name="name">The name.</param>
/// <param name="part">The setter.</param>
/// <param name="format">Writes the value as text; <see langword="null"/> when there is none.</param>
/// <param name="parse">Reads a text, and returns what lays its value over the app's; it checks it against the app's value now, and a later
/// one that cannot take it stays as it is.</param>
/// <param name="code">The call of the chain, from the value's text.</param>
internal sealed class PartValue<T>(
    string name,
    StylePart<T> part,
    Func<T, string?> format,
    Func<StyleText, T, Func<T, T>> parse,
    Func<StyleText, string> code
) : StyleValue(name)
{
    /// <inheritdoc/>
    public override string? AppValueOf(UiTree tree, NodeHandle node) => format(part.AppValueOf(tree, node));

    /// <inheritdoc/>
    public override string Try(UiTree tree, NodeHandle node, string text)
    {
        T app = part.AppValueOf(tree, node);
        Func<T, T> change = parse(new StyleText(Name, text), app);
        string written = format(change(app)) ?? "null";
        tree.Tried.Set(node, part.Slot, Name, change, app);
        part.Write(tree, node, app);
        return written;
    }

    /// <inheritdoc/>
    public override bool Undo(UiTree tree, NodeHandle node)
    {
        T app = part.AppValueOf(tree, node);
        if (!tree.Tried.Unset(node, part.Slot, Name))
        {
            return false;
        }

        part.Write(tree, node, app);
        return true;
    }

    /// <inheritdoc/>
    public override string CodeOf(string text) => code(new StyleText(Name, text));
}
