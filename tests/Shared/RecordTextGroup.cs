namespace XylemUI.TestSupport;

/// <summary>
/// The tests that check the text of records, or turn its switch off; they run one after another and beside no other test of the
/// project, since the switch is one for the process (design §0.1, "record の文字"). The test projects of the seven shipped
/// assemblies link this file, each of which has such tests (<c>tests/Directory.Build.props</c>).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RecordTextGroup
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "Record text";
}
