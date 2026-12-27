namespace XylemUI;

/// <summary>
/// A tried value that the tools took away by themselves, and why (design §12.6, "ホットリロードの後").
/// </summary>
/// <param name="value">The value.</param>
/// <param name="app">The app's value then.</param>
/// <param name="reason">Why, as the reply tells it: one of the constants.</param>
internal sealed class DroppedValue(TriedValue value, string? app, string reason)
{
    /// <summary>
    /// The app's code gives another value since a hot reload.
    /// </summary>
    public const string CodeChanged = "code_changed";

    /// <summary>
    /// The part was not found after a hot reload, or it cannot be told from others.
    /// </summary>
    public const string NotFound = "not_found";

    /// <summary>
    /// The item of the row is no longer in the list.
    /// </summary>
    public const string ItemGone = "item_gone";

    /// <summary>
    /// Gets the value.
    /// </summary>
    public TriedValue Value { get; } = value;

    /// <summary>
    /// Gets the app's value when the tried one was taken away.
    /// </summary>
    public string? App { get; } = app;

    /// <summary>
    /// Gets why.
    /// </summary>
    public string Reason { get; } = reason;
}
