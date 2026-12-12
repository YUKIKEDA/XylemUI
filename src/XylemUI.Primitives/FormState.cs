using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The state of a form that an app makes and gives to <see cref="Primitive.Form"/> (design §13.1, "文字の入力の組", "`Form`"): the
/// fields made inside the form register with it, and it validates, resets, and clears them together.
/// </summary>
public sealed class FormState
{
    private readonly List<FieldEntry> _fields = [];
    private readonly List<NodeHandle> _pathA = [];
    private readonly List<NodeHandle> _pathB = [];
    private readonly Comparison<FieldEntry> _inTreeOrder;
    private int _registered;

    /// <summary>
    /// Initializes a new instance of the <see cref="FormState"/> class.
    /// </summary>
    /// <param name="timing">When the validations of the form's fields run by themselves, unless a validation gives its own
    /// (design §13.1, "いつ見せるか").</param>
    public FormState(ValidationTiming timing = ValidationTiming.OnSubmit)
    {
        Timing = timing;
        _inTreeOrder = Compare;
    }

    /// <summary>
    /// Gets the key of the nearest form around the code that runs; <see langword="null"/> outside a form.
    /// </summary>
    internal static Context<FormState?> Key { get; } = new(null);

    /// <summary>
    /// Gets when the validations of the form's fields run by themselves, unless a validation gives its own.
    /// </summary>
    internal ValidationTiming Timing { get; }

    /// <summary>
    /// Runs the validation of every field registered, in the order of the tree, and moves the focus to the node of the first field that
    /// shows an error of a part or of its validation (design §13.1, "`Form`").
    /// </summary>
    /// <returns><see langword="true"/> when no field shows an error.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool Validate()
    {
        UiThread.VerifyAccess();
        FieldEntry[] fields = [.. _fields];
        Array.Sort(fields, _inTreeOrder);
        FieldEntry? first = null;
        foreach (FieldEntry field in fields)
        {
            if (!field.Run() && first is null)
            {
                first = field;
            }
        }

        first?.FocusTarget();
        return first is null;
    }

    /// <summary>
    /// Resets the validation of every field registered (<see cref="FieldValidation.Reset"/>): each value goes back to the one its
    /// validation was made with, and the errors go.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Reset()
    {
        UiThread.VerifyAccess();
        foreach (FieldEntry field in _fields.ToArray())
        {
            field.Validation?.Reset();
        }
    }

    /// <summary>
    /// Takes away the error of every field's validation, and the state that runs it at each change, the values kept.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void ClearErrors()
    {
        UiThread.VerifyAccess();
        foreach (FieldEntry field in _fields.ToArray())
        {
            field.Validation?.ClearErrors();
        }
    }

    /// <summary>
    /// Registers a field made inside the form.
    /// </summary>
    /// <param name="field">The field.</param>
    internal void Register(FieldEntry field)
    {
        field.Order = ++_registered;
        _fields.Add(field);
    }

    /// <summary>
    /// Takes away a field that is disposed.
    /// </summary>
    /// <param name="field">The field.</param>
    internal void Unregister(FieldEntry field) => _ = _fields.Remove(field);

    // The order of two fields' nodes in the tree: the node met first in a walk from the root, an ancestor before its descendants.
    // Nodes of no common root (a popup's) keep the order they registered in.
    private int Compare(FieldEntry a, FieldEntry b)
    {
        if (ReferenceEquals(a, b))
        {
            return 0;
        }

        UiTree tree = a.Tree;
        if (tree != b.Tree || !tree.Nodes.IsAlive(a.Target) || !tree.Nodes.IsAlive(b.Target))
        {
            return a.Order.CompareTo(b.Order);
        }

        PathOf(tree, a.Target, _pathA);
        PathOf(tree, b.Target, _pathB);
        if (_pathA[0] != _pathB[0])
        {
            return a.Order.CompareTo(b.Order);
        }

        int shared = 1;
        while (shared < _pathA.Count && shared < _pathB.Count && _pathA[shared] == _pathB[shared])
        {
            shared++;
        }

        if (shared == _pathA.Count || shared == _pathB.Count)
        {
            // One node holds the other, or both are one node (two fields that relate to one node): the holder first.
            return shared == _pathA.Count && shared == _pathB.Count ? a.Order.CompareTo(b.Order)
                : shared == _pathA.Count ? -1
                : 1;
        }

        for (NodeHandle at = tree.Nodes.GetRef(_pathA[shared]).NextSibling; !at.IsNone; at = tree.Nodes.GetRef(at).NextSibling)
        {
            if (at == _pathB[shared])
            {
                return -1;
            }
        }

        return 1;
    }

    // The nodes from the root of a node's tree down to the node.
    private static void PathOf(UiTree tree, NodeHandle node, List<NodeHandle> path)
    {
        path.Clear();
        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            path.Add(at);
        }

        path.Reverse();
    }
}
