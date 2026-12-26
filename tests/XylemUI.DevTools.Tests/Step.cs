namespace XylemUI.DevToolsTests;

// A step of a test that waits for a pipe. One that never ends fails the test after a minute, and says which step it was, instead of
// holding the whole run.
internal static class Step
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    // With a fake app, the failure says what that app was doing too.
    public static async Task<T> EndsAsync<T>(string name, Task<T> step, FakeApp? app = null)
    {
        try
        {
            return await step.WaitAsync(Limit, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException exception) when (!step.IsCompleted)
        {
            string doing = app is null ? string.Empty : " The app " + app.Doing + ".";
            throw new TimeoutException("\"" + name + "\" did not end in a minute." + doing, exception);
        }
    }
}
