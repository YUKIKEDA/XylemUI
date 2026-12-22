namespace XylemUI.Primitives;

/// <summary>
/// Which of the checked nodes a tree select that chooses many shows in its box (design §13.1, "選ぶ組の残り", "ツリーから選ぶ
/// Select"; Ant Design's <c>showCheckedStrategy</c>).
/// </summary>
public enum TreeSelectShown : byte
{
    /// <summary>
    /// The checked nodes below which not every node that can be chosen is checked: a node whose children are all checked shows its
    /// children, not itself (Ant's <c>SHOW_CHILD</c>, the default).
    /// </summary>
    Children,

    /// <summary>
    /// The checked nodes whose parent is not checked: a node whose children are all checked shows itself, not its children (Ant's
    /// <c>SHOW_PARENT</c>).
    /// </summary>
    Parents,

    /// <summary>
    /// Every checked node (Ant's <c>SHOW_ALL</c>).
    /// </summary>
    All,
}
