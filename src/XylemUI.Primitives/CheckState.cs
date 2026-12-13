namespace XylemUI.Primitives;

/// <summary>
/// The state of a check of three states (design §13.1, "The list and data group", "Tree").
/// </summary>
public enum CheckState : byte
{
    /// <summary>
    /// Not checked.
    /// </summary>
    Unchecked,

    /// <summary>
    /// Checked.
    /// </summary>
    Checked,

    /// <summary>
    /// Some of the node's children checked and some not, or one of them mixed.
    /// </summary>
    Mixed,
}
