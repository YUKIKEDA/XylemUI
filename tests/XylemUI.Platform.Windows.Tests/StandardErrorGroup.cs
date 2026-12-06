namespace XylemUI.Platform.Windows.Tests;

/// <summary>
/// The tests that point the process's standard error at a file of their own (<c>SetStdHandle</c>), run apart from every other
/// test of this project: a test beside them that wrote to the standard error would write into their file, and its own output
/// would be lost.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StandardErrorGroup : ICollectionFixture<UiThreadFixture>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "Standard error";
}
