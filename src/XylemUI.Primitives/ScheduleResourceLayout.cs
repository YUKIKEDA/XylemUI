namespace XylemUI.Primitives;

/// <summary>
/// The order of the columns of a schedule that has one for each resource in each of its days (design §13.1, "予定表の列の表示").
/// </summary>
public enum ScheduleResourceLayout
{
    /// <summary>The days one after another, each with the columns of all the resources.</summary>
    DaysFirst,

    /// <summary>The resources one after another, each with the columns of all the days.</summary>
    ResourcesFirst,
}
