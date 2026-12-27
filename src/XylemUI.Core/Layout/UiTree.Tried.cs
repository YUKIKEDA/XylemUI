using XylemUI.Text;

namespace XylemUI;

/// <content>
/// What the app wrote while the developer tools try other values in its place (design §12.6, "動いているアプリの値を変えて試す").
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// Gets the values that the developer tools try on the tree's nodes (design §12.6).
    /// </summary>
    internal TriedStyles Tried => _tried ??= new TriedStyles();

    /// <summary>
    /// Returns the layout style that the app wrote to a node, which code that changes a part of it starts from: with a value tried by
    /// the developer tools (design §12.6), the node's own has that one, and writing it back would make it the app's.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The style.</returns>
    internal ref readonly LayoutStyle WrittenStyleOf(NodeHandle node)
    {
        if (TriedStyles.IsActive && _tried?.Find<LayoutStyle>(node, StyleSlot.Layout) is { } slot)
        {
            return ref slot.App;
        }

        return ref Nodes.GetRef(node).Layout.Style;
    }

    /// <summary>
    /// Returns the states a node is in: with a state whose look the developer tools have the node show, the node's own has that one too.
    /// What a press or a key does reads it here; the draw stage reads the node's.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The states.</returns>
    internal PseudoState WrittenStatesOf(NodeHandle node) =>
        TriedStyles.IsActive && _tried?.Find<PseudoState>(node, StyleSlot.States) is { } slot ? slot.App : Nodes.GetRef(node).Pseudo;

    /// <summary>
    /// Has a node show the look of a state it is not in, or no longer. No handler runs, and neither the focus nor what assistive technology
    /// is told changes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="state">The state: <see cref="PseudoState.Hovered"/> or <see cref="PseudoState.Pressed"/>.</param>
    /// <param name="on">Whether it shows the look.</param>
    internal void ShowLookOf(NodeHandle node, PseudoState state, bool on)
    {
        PseudoState states = WrittenStatesOf(node);
        if (on)
        {
            Tried.Set(node, StyleSlot.States, state.ToString(), shown => shown | state, states);
        }
        else if (!Tried.Unset(node, StyleSlot.States, state.ToString()))
        {
            return;
        }

        Nodes.GetRef(node).Pseudo = Tried.Keep(node, StyleSlot.States, states);
        Invalidation.Invalidate(this, node, ChangeKind.Color);
    }

    /// <summary>
    /// Returns the size or the weight that a node gives its text or the texts below it, not the ones it takes from its ancestors.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="field"><see cref="TextStyleFields.Size"/> or <see cref="TextStyleFields.Weight"/>.</param>
    /// <returns>The style with that field, or with none when the node gives none.</returns>
    internal InheritedTextStyle OwnTextStyleOf(NodeHandle node, TextStyleFields field)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        InheritedTextStyle own = n.Text is { } leaf
            ? new InheritedTextStyle
            {
                Fields = n.TextOwnFields,
                Size = leaf.Style.Size,
                Weight = leaf.Style.Font.Weight,
            }
            : HeldTextStyleOf(node);
        own.Fields &= field;
        return own;
    }

    /// <summary>
    /// Writes the app's size or weight of a node's text again, once a value was tried or taken away: with a value given and nothing tried,
    /// as <see cref="SetTextStyleField"/> does; with neither, the node gives none again, and takes its ancestors'.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="field"><see cref="TextStyleFields.Size"/> or <see cref="TextStyleFields.Weight"/>.</param>
    /// <param name="value">The app's value, or no field.</param>
    internal void WriteTextStyleField(NodeHandle node, TextStyleFields field, in InheritedTextStyle value)
    {
        InheritedTextStyle shown = ShownTextStyle(node, in value, field);
        if (shown.Fields != TextStyleFields.None)
        {
            SetShownTextStyle(node, in shown);
            return;
        }

        TextStyleTables tables = _textStyles ??= new TextStyleTables();
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.Text is not null)
        {
            n.TextOwnFields &= ~field;
        }
        else if (tables.Held.TryGetValue(node, out InheritedTextStyle held))
        {
            held.Fields &= ~field;
            if (held.Fields == TextStyleFields.None)
            {
                _ = tables.Held.Remove(node);
                n.TextStyleMarks &= ~TextStyleMarks.Holds;
            }
            else
            {
                tables.Held[node] = held;
            }
        }

        InheritedTextStyle outer = OuterTextStyleOf(node);
        ResolveTextStyles(node, in outer, field);
    }

    // The fields of a text style with the tried size and weight laid over the app's, for the fields asked for.
    private InheritedTextStyle ShownTextStyle(NodeHandle node, in InheritedTextStyle value, TextStyleFields asked)
    {
        InheritedTextStyle shown = value;
        if (!TriedStyles.IsActive || _tried is not { } tried)
        {
            return shown;
        }

        if ((asked & TextStyleFields.Size) != 0)
        {
            float? size = tried.Keep<float?>(node, StyleSlot.FontSize, (value.Fields & TextStyleFields.Size) != 0 ? value.Size : null);
            shown.Size = size.GetValueOrDefault();
            shown.Fields = size.HasValue ? shown.Fields | TextStyleFields.Size : shown.Fields & ~TextStyleFields.Size;
        }

        if ((asked & TextStyleFields.Weight) != 0)
        {
            FontWeight? weight = tried.Keep<FontWeight?>(
                node,
                StyleSlot.FontWeight,
                (value.Fields & TextStyleFields.Weight) != 0 ? value.Weight : null
            );
            shown.Weight = weight.GetValueOrDefault();
            shown.Fields = weight.HasValue ? shown.Fields | TextStyleFields.Weight : shown.Fields & ~TextStyleFields.Weight;
        }

        return shown;
    }

    // What a setter writes: the app's value, which is kept, or the one the developer tools try in its place. The setters of a whole style
    // ask the store themselves: a publish without the tools then copies no style for it.
    private T Shown<T>(NodeHandle node, StyleSlot slot, T app) => TriedStyles.IsActive && _tried is { } tried ? tried.Keep(node, slot, app) : app;
}
