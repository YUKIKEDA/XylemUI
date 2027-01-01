namespace XylemUI.Primitives;

/// <summary>
/// A theme's look of the choices in the question which occurrences of a repeating appointment a change applies to. It is a virtual
/// method and not a delegate, so that NativeAOT leaves the look out of an app where nothing asks (<see cref="ScheduleScopes{TKey}"/>).
/// </summary>
internal abstract class ScheduleScopeLook
{
    /// <summary>
    /// Makes a choice, in a radio group.
    /// </summary>
    /// <param name="scope">Its value.</param>
    /// <param name="text">Its text.</param>
    /// <param name="enabled">Whether it can be chosen.</param>
    /// <returns>The choice.</returns>
    public abstract Element Choice(RecurrenceScope scope, Element text, bool enabled);
}
