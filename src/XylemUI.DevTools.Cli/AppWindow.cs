namespace XylemUI.DevToolsCli;

/// <summary>
/// An open window of an app.
/// </summary>
/// <param name="Id">The number that <c>--window</c> takes.</param>
/// <param name="Title">Its title.</param>
internal sealed record AppWindow(int Id, string Title);
