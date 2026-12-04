namespace XylemUI.TestSupport;

/// <summary>
/// The tests that share the UI thread; they run one after another. Only the test projects that have such tests link this file
/// (<c>tests/Directory.Build.props</c>): xUnit reports a collection definition that no test uses (xUnit1073).
/// </summary>
[CollectionDefinition(Name)]
public sealed class UiThreadGroup : ICollectionFixture<UiThreadFixture>
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "UI thread";
}
