namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent description list puts each value (design §13.1, "残りの 5 つのテーマだけの部品", question 17).
/// </summary>
public enum DescriptionListLayout : byte
{
    /// <summary>
    /// Beside its key: the keys are in one column as wide as the longest key, as in Ant Design's bordered horizontal descriptions.
    /// The default.
    /// </summary>
    Horizontal,

    /// <summary>
    /// Below its key, the key smaller, as libadwaita's property row.
    /// </summary>
    Stacked,
}
