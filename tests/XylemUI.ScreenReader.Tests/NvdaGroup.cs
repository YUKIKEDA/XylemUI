namespace XylemUI.ScreenReader.Tests;

/// <summary>
/// The tests that run a sample under NVDA, one at a time: two runs would take the foreground and NVDA's focus from each other.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NvdaGroup
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "NVDA";
}
