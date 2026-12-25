using XylemUI.TestSupport;

namespace XylemUI.Testing.Tests;

// The registry's list of names read as one list, beside no other test of the project (Issue #1891): the registry is one for the
// process, and a name that another class's test or a loading assembly registers between two reads makes the list again.
[Collection(ActionNamesGroup.Name)]
public sealed class ActionRegistryNamesTests
{
    /// <summary>
    /// The registry lists the names of its actions in ordinal order, makes the list again only when a registration adds a name, and
    /// reading the list again allocates nothing (design §13.1, "the menu and toolbar group": the command palette lists the actions
    /// from these names).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>Listed</c> is registered as <c>test::alpha</c> and then <c>ListedUpper</c> as <c>test::Beta</c>: the order they were
    ///   registered in and the order that ignores case put <c>test::alpha</c> first, and the ordinal order puts <c>test::Beta</c>
    ///   first. <c>test::Generated</c> is registered by the generator.
    ///
    /// Steps:
    /// - Read the names twice; register <c>Listed</c> again and read them; register <c>ListedLater</c> under a new name and read
    ///   them; read them 1,000 times under the Zero-Alloc check.
    ///
    /// Expected:
    /// - The names hold the three names and are in ordinal order, with <c>test::Beta</c> before <c>test::alpha</c>. The second
    ///   read, and the read after <c>Listed</c> again, return the same list. After the new name the list is another one that
    ///   holds it, and the list read before keeps its names. The reads allocate nothing.
    /// </remarks>
    [Fact]
    public void ActionRegistry_Names_ListsTheNamesInOrdinalOrderAndIsMadeAgainOnlyForANewName()
    {
        ActionRegistry.Register("test::alpha", typeof(Listed), static () => new Listed());
        ActionRegistry.Register("test::Beta", typeof(ListedUpper), static () => new ListedUpper());

        IReadOnlyList<string> names = ActionRegistry.Names;
        Assert.Contains("test::Generated", names);
        string[] pair = [.. names.Where(static n => n is "test::alpha" or "test::Beta")];
        Assert.Equal(["test::Beta", "test::alpha"], pair);
        Assert.Equal([.. names.Order(StringComparer.Ordinal)], names);
        Assert.Same(names, ActionRegistry.Names);

        ActionRegistry.Register("test::alpha", typeof(Listed), static () => new Listed());
        IReadOnlyList<string> again = ActionRegistry.Names;
        Assert.Same(names, again);

        ActionRegistry.Register("test::listedLater", typeof(ListedLater), static () => new ListedLater());
        IReadOnlyList<string> later = ActionRegistry.Names;
        Assert.NotSame(names, later);
        Assert.Contains("test::listedLater", later);
        Assert.DoesNotContain("test::listedLater", names);

        _ = PerformanceAssert.DoesNotAllocate(1_000, static run => _ = ActionRegistry.Names);
    }

    private sealed class Listed : IAction;

    private sealed class ListedUpper : IAction;

    private sealed class ListedLater : IAction;
}
