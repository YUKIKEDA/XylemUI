namespace XylemUI.Primitives.Tests;

// What a tree select that chooses many shows of its checked nodes (row B2b, design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select";
// Issue #1595's question 9), and what its search matches. The roots are a and b; a has a1 and a2, a1 has a1x and a1y, and b has b1.
public sealed class TreeSelectFilterTests
{
    private static readonly Dictionary<string, string[]> Children = new()
    {
        ["a"] = ["a1", "a2"],
        ["a1"] = ["a1x", "a1y"],
        ["b"] = ["b1"],
    };

    /// <summary>
    /// Each of the three ways shows the checked nodes as rc-tree-select's <c>formatStrategyValues</c> does, in the tree's order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The checks of a, a1, a1x, a1y, a2 (all of a), and b1 (all of b, whose own key is checked too).
    ///
    /// Steps:
    /// - Read the nodes shown by Children, Parents, and All.
    ///
    /// Expected:
    /// - Children: a1x a1y a2 b1; Parents: a b; All: a a1 a1x a1y a2 b b1.
    /// </remarks>
    [Fact]
    public void Shown_FollowsTheWay()
    {
        var set = new HashSet<string> { "a", "a1", "a1x", "a1y", "a2", "b", "b1" };

        Assert.Equal(["a1x", "a1y", "a2", "b1"], Shown(set, TreeSelectShown.Children));
        Assert.Equal(["a", "b"], Shown(set, TreeSelectShown.Parents));
        Assert.Equal(["a", "a1", "a1x", "a1y", "a2", "b", "b1"], Shown(set, TreeSelectShown.All));
    }

    /// <summary>
    /// A node some of whose children are checked shows none of itself, and the children's choice ignores those that cannot be
    /// chosen; a node whose parent cannot be chosen shows under Parents.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a1 cannot be chosen.
    ///
    /// Steps:
    /// - Read Children with a1x checked; read Children with a, a2 checked (a1 not); read Parents with a1, a1x, a1y checked.
    ///
    /// Expected:
    /// - a1x; a2 (a's other child cannot be chosen, so a counts as full and does not show); a1 a1x a1y (the children show too,
    ///   since their parent cannot be chosen).
    /// </remarks>
    [Fact]
    public void Shown_PassesOverNodesThatCannotBeChosen()
    {
        static bool Enabled(string s) => s != "a1";

        Assert.Equal(["a1x"], Shown(["a1x"], TreeSelectShown.Children, Enabled));
        Assert.Equal(["a2"], Shown(["a", "a2"], TreeSelectShown.Children, Enabled));
        Assert.Equal(["a1", "a1x", "a1y"], Shown(["a1", "a1x", "a1y"], TreeSelectShown.Parents, Enabled));
    }

    /// <summary>
    /// The search matches a text that holds it, ignoring case.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Match "Tokyo" against "tok", "KYO", "", and "osaka".
    ///
    /// Expected:
    /// - Matches, matches, matches, no match.
    /// </remarks>
    [Fact]
    public void Matches_IgnoresCase()
    {
        Assert.Equal([true, true, true, false], new[] { "tok", "KYO", string.Empty, "osaka" }.Select(s => TreeSelectFilter.Matches("Tokyo", s)));
    }

    private static List<string> Shown(IReadOnlySet<string> set, TreeSelectShown shown, Func<string, bool>? enabled = null)
    {
        var into = new List<string>();
        TreeSelectFilter.Shown<string, string>(
            ["a", "b"],
            s => s,
            s => Children.TryGetValue(s, out string[]? c) ? c : null,
            set.Contains,
            enabled ?? (_ => true),
            shown,
            into
        );
        return into;
    }

    private static List<string> Shown(string[] keys, TreeSelectShown shown, Func<string, bool> enabled) =>
        Shown(new HashSet<string>(keys), shown, enabled);
}
