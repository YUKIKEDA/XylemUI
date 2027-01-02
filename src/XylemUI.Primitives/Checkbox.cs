using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The check box (design §13.1, "The selection group", "Checkbox").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a check box (design §13.1, "Checkbox"): a box that holds the content, takes the focus, and turns its value at a press
    /// anywhere on it, at the up of Space, and at its access text's key. While the value is <see langword="true"/>, the box has the
    /// checked pseudo-state (<see cref="ElementExtensions.Checked"/>). The plus and the equals key check it and the minus key
    /// unchecks it, with Shift or no modifier. Enter goes on to its ancestors. It has no look: the app or a theme puts the box and the
    /// mark in the content.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <returns>The check box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element Checkbox(Element content, Signal<bool> isChecked)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        RequireScope(nameof(Checkbox));
        return new CheckboxState(content, isChecked, null, threeState: false).Element;
    }

    /// <summary>
    /// Makes a check box of two states, as <see cref="Checkbox(Element, Signal{bool})"/> does, that a press on a focusable node
    /// inside it, or on a node inside one, does not turn: Fluent v9's selectable card, which does not turn at a press on a button
    /// in it (design §13.1, "Card", "中の部品の押下").
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <returns>The check box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    internal static Element CheckboxOverFocusables(Element content, Signal<bool> isChecked)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        RequireScope(nameof(Checkbox));
        return new CheckboxState(content, isChecked, null, threeState: false, passesFocusables: true).Element;
    }

    /// <summary>
    /// Makes a check box whose value can be mixed (design §13.1, "Checkbox"): <see langword="null"/> is mixed. With
    /// <see cref="CheckboxOptions.ThreeState"/>, the user turns it unchecked, checked, mixed, and unchecked again, and the plus,
    /// equals, and minus keys do nothing; without it, the user turns it between unchecked and checked, and a press from mixed checks
    /// it. A mixed value has no pseudo-state: the look reads the value. The rest is as the check box of two states.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether it is checked, <see langword="null"/> for mixed, written both ways.</param>
    /// <param name="options">How it turns; two states when <see langword="null"/>.</param>
    /// <returns>The check box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element Checkbox(Element content, Signal<bool?> isChecked, CheckboxOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        RequireScope(nameof(Checkbox));
        return new CheckboxState(content, null, isChecked, options?.ThreeState ?? false).Element;
    }

    // One check box: its value of two or three states, and the keys of the plus and the minus.
    private sealed class CheckboxState
    {
        private readonly Signal<bool>? _two;
        private readonly Signal<bool?>? _three;
        private readonly bool _threeState;
        private readonly UiTree _tree;
        private readonly NodeHandle _node;

        public CheckboxState(Element content, Signal<bool>? two, Signal<bool?>? three, bool threeState, bool passesFocusables = false)
        {
            (_two, _three, _threeState) = (two, three, threeState);
            Element box = Box(content).Focusable();
            (_tree, _node) = (box.Tree!, box.Node);
            _ = passesFocusables ? box.On(PointerEventKind.Click, EventPhase.Bubble, PressOverFocusables) : box.OnClick(Turn);

            // An access text in the content turns the value, as a press does (design §13.1, "Access keys").
            RegisterHost(_tree, _node, ButtonHost.Instance);
            Element = WithButtonKeys(box, acceptsEnter: false).On(KeyEventKind.Down, EventPhase.Bubble, Sign);
            FieldContext.AttachPart(Element);
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        // The value as three states: true, false, or null for mixed.
        private bool? Value => _two is { } two ? two.Get() : _three!.Get();

        // A press turns the value unless it is on a focusable node inside the box or on a node inside one (Fluent v9's
        // shouldRestrictTriggerAction, useCard.ts lines 62 to 77).
        private void PressOverFocusables(in PointerEvent e)
        {
            for (NodeHandle at = e.TargetNode; !at.IsNone && at != _node; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (_tree.Nodes.GetRef(at).Input is { Focusable: true })
                {
                    return;
                }
            }

            Turn();
        }

        // A press, Space, and the access key turn the value: with three states unchecked, checked, mixed; with two, mixed checks it.
        private void Turn()
        {
            if (_two is { } two)
            {
                two.Set(!two.Peek());
                return;
            }

            bool? value = _three!.Peek();
            _three.Set(
                value switch
                {
                    false => true,
                    true => _threeState ? null : false,
                    null => _threeState ? false : true,
                }
            );
        }

        // The plus and the equals key check, and the minus key unchecks, by the character typed, so that a layout that needs Shift for
        // the plus key has them too (Win32's check box, "Button Messages", WM_CHAR). Not with three states.
        private void Sign(in KeyEvent e)
        {
            if (e.TargetNode != _node || _threeState || (e.Modifiers & ~KeyModifiers.Shift) != 0)
            {
                return;
            }

            bool check;
            if (e.KeyChar.Value is '+' or '=')
            {
                check = true;
            }
            else if (e.KeyChar.Value == '-')
            {
                check = false;
            }
            else
            {
                return;
            }

            e.StopPropagation();
            if (_two is { } two)
            {
                two.Set(check);
            }
            else
            {
                _three!.Set(check);
            }
        }

        // The checked pseudo-state while the value is true, and the check box's state to assistive technology.
        private void Show()
        {
            bool? value = Value;
            if (!_tree.Nodes.IsAlive(_node))
            {
                return;
            }

            _tree.SetPseudoState(_node, PseudoState.Checked, on: value == true);
            _tree.SetPartAccessibility(
                _node,
                value switch
                {
                    true => Roles.CheckedCheckBox,
                    false => Roles.CheckBox,
                    null => Roles.MixedCheckBox,
                }
            );
        }
    }
}
