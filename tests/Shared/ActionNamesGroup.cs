namespace XylemUI.TestSupport;

/// <summary>
/// The tests that read the action registry's list of names twice and expect the same list, or read it under the Zero-Alloc check;
/// they run one after another and beside no other test of the project (Issue #1891). The registry is one for the process: a test
/// of another class that registers a new name, or the module initializer of an assembly that loads meanwhile, makes the list again
/// between two reads, as it should. The test projects that have such tests link this file (<c>tests/Directory.Build.props</c>):
/// xUnit reports a collection definition that no test uses (xUnit1073).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ActionNamesGroup
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "Action names";
}
