namespace XylemUI.TestSupport;

/// <summary>
/// The tests that keep signals for a hot reload (design §2.13, row H1a); they run one after another and beside no other test of
/// the project, since the switch and the table of keys are one for the process. The test projects that have such tests link this
/// file (<c>tests/Directory.Build.props</c>): xUnit reports a collection definition that no test uses (xUnit1073).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HotReloadGroup : ICollectionFixture<UiThreadFixture>
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "Hot reload";

    /// <summary>
    /// Turns the keeping of signals on with an empty table and no window, and off with an empty table and no window when the returned value is disposed.
    /// </summary>
    /// <returns>What turns it off.</returns>
    public static IDisposable KeepSignals()
    {
        HotReloadKeys.Clear();
        HotReload.Clear();
        KeptSignals.SetActive(true);
        return new Off();
    }

    private sealed class Off : IDisposable
    {
        public void Dispose()
        {
            KeptSignals.SetActive(false);
            HotReloadKeys.Clear();
            HotReload.Clear();
        }
    }
}
