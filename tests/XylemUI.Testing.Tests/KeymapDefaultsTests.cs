using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The default rows in groups with fixed places (design §7, "使わない部品の動作を exe に入れない", Issue #1604): a group can come
// after a keymap was made, and the row that wins is the same whatever order the groups came in. Each test has its own set of
// default rows, so the app's shared one is left as it is.
public sealed class KeymapDefaultsTests
{
    /// <summary>
    /// Groups of default rows give a keymap the same rows, at the same places, whether they were registered before it was made
    /// or after, and in any order; a key finds the same row in both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two sets of default rows, each with one package whose first group binds <c>ctrl-p</c> to <c>Pick(0)</c> in
    ///   <c>Editor</c>, and the groups 1 (<c>ctrl-p</c> to 1, <c>ctrl-q</c> to 11), 2 (<c>ctrl-p</c> to 2), and 3 (<c>ctrl-q</c>
    ///   to 3, <c>ctrl-p</c> to 30 in <c>Pane</c>), all in <c>Editor</c> but the last.
    ///
    /// Steps:
    /// - The first set: register the groups 1, 2, 3, then make a keymap and add the app's row <c>ctrl-q</c> to 100 in
    ///   <c>Editor</c>. The second set: make the keymap, add the app's row, then register the groups 3, 1, 2.
    /// - In an app of a focused leaf in <c>Editor</c> under a parent in <c>Pane</c>, with each keymap, press Ctrl+P and Ctrl+Q.
    ///
    /// Expected:
    /// - Both keymaps list the same rows (keys, condition, action) at the same places, the app's row last.
    /// - With each, Ctrl+P picks 2 (the group with the greatest number among the rows in <c>Editor</c>, the deeper context) and
    ///   Ctrl+Q picks 100 (the app's row wins over every default row, though the groups came after it in the second set).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_RegisteredInAnyOrderAndAfterTheKeymap_GiveTheSameRowsAndWinners()
    {
        var before = new KeymapDefaults();
        before.RegisterPackage(Package);
        before.RegisterGroup(Package, 1, GroupOne);
        before.RegisterGroup(Package, 2, GroupTwo);
        before.RegisterGroup(Package, 3, GroupThree);
        var early = new Keymap(before);
        _ = early.Bind("ctrl-q", new Pick(100), "Editor");

        var after = new KeymapDefaults();
        after.RegisterPackage(Package);
        var late = new Keymap(after);
        _ = late.Bind("ctrl-q", new Pick(100), "Editor");
        after.RegisterGroup(Package, 3, GroupThree);
        after.RegisterGroup(Package, 1, GroupOne);
        after.RegisterGroup(Package, 2, GroupTwo);

        Assert.Equal(Rows(early), Rows(late));
        Assert.Equal(early.Rows.Select(static row => row.Order), late.Rows.Select(static row => row.Order));
        Assert.Equal(100, ((Pick)late.Bindings[^1].Action!).Number);
        Assert.Equal([2, 100], await Press(early));
        Assert.Equal([2, 100], await Press(late));
    }

    /// <summary>
    /// A group registered again adds nothing, a group comes to a keymap once (so a default row the app took out stays out), a group
    /// of a package that is not registered yet comes when the package does, and a second method for a group's number is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A set of default rows with the package of the test above and its group 1; a keymap made from it.
    ///
    /// Steps:
    /// - Take the group's <c>ctrl-q</c> row out of the keymap. Register the group 1 again, then the group 2.
    /// - Register the group 1 of a second package, whose method adds the rows of the group 3, before the package; then the package.
    /// - Register the group 1 with the method of the group 2.
    ///
    /// Expected:
    /// - After the first step, the keymap has the package's row, the group 1's <c>ctrl-p</c> row, and the group 2's row: no
    ///   <c>ctrl-q</c> row came back.
    /// - The second package's group adds nothing before the package, and its rows after the package's own, below none of the first
    ///   package's.
    /// - The last throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    [UiFact]
    public void Group_RegisteredAgain_IsAddedOnce_BeforeItsPackage_Waits_AndASecondMethod_IsRefused()
    {
        var defaults = new KeymapDefaults();
        defaults.RegisterPackage(Package);
        defaults.RegisterGroup(Package, 1, GroupOne);
        var keymap = new Keymap(defaults);
        Assert.True(keymap.Remove(keymap.Bindings.Single(static row => ((Pick)row.Action!).Number == 11)));

        defaults.RegisterGroup(Package, 1, GroupOne);
        defaults.RegisterGroup(Package, 2, GroupTwo);
        Assert.Equal([0, 1, 2], keymap.Bindings.Select(static row => ((Pick)row.Action!).Number));

        defaults.RegisterGroup(SecondPackage, 1, GroupThree);
        Assert.Equal(3, keymap.Bindings.Count);
        defaults.RegisterPackage(SecondPackage);

        Assert.Equal([0, 1, 2, 50, 3, 30], keymap.Bindings.Select(static row => ((Pick)row.Action!).Number));
        _ = Assert.Throws<InvalidOperationException>(() => defaults.RegisterGroup(Package, 1, GroupTwo));
    }

    /// <summary>
    /// A key press neither waits for a group that another thread is adding to the keymap nor allocates: it reads the keymap's
    /// rows as they were before the group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a focused leaf in <c>Editor</c> under a parent in <c>Pane</c>, which handles <c>Pick</c>, with a keymap of a
    ///   set of default rows whose package binds <c>ctrl-p</c> to 0.
    ///
    /// Steps:
    /// - On a thread of the pool, register a group whose method adds <c>ctrl-p</c> to 1 and then waits, holding the locks, until
    ///   the test lets it go.
    /// - While it waits, under <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 times: press Ctrl+P. Then let the group go and
    ///   press Ctrl+P again.
    ///
    /// Expected:
    /// - Each press while the group waits picks 0, allocates nothing, and returns; after the group, Ctrl+P picks 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_WhileAGroupIsAddedOnAnotherThread_NeitherWaitsNorAllocates()
    {
        var defaults = new KeymapDefaults();
        defaults.RegisterPackage(Package);
        var keymap = new Keymap(defaults);
        var picked = new List<int>(2_100);
        await using HeadlessApp app = await StartAsync(keymap, picked);
        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task adding = Task.Run(() => defaults.RegisterGroup(Package, 1, map =>
            {
                _ = map.Bind("ctrl-p", new Pick(1), "Editor");
                inside.Set();
                release.Wait();
            }));
        Assert.True(inside.Wait(TimeSpan.FromSeconds(10)));
        var ctrlP = new KeyInput(KeyEventKind.Down, Key.P, PhysicalKey.None, default, KeyModifiers.Control, false, TimeSpan.Zero);

        int runs = PerformanceAssert.DoesNotAllocate(1_000, _ => app.Input.Handle(ctrlP));
        release.Set();
        await adding;
        _ = app.Input.Handle(ctrlP);

        Assert.Equal(runs, picked.Count(static number => number == 0));
        Assert.Equal(1, picked[^1]);
        Assert.Equal(runs + 1, picked.Count);
    }

    private static void Package(Keymap keymap) => _ = keymap.Bind("ctrl-p", new Pick(0), "Editor");

    private static void SecondPackage(Keymap keymap) => _ = keymap.Bind("ctrl-r", new Pick(50), "Editor");

    private static void GroupOne(Keymap keymap)
    {
        _ = keymap.Bind("ctrl-p", new Pick(1), "Editor");
        _ = keymap.Bind("ctrl-q", new Pick(11), "Editor");
    }

    private static void GroupTwo(Keymap keymap) => _ = keymap.Bind("ctrl-p", new Pick(2), "Editor");

    private static void GroupThree(Keymap keymap)
    {
        _ = keymap.Bind("ctrl-q", new Pick(3), "Editor");
        _ = keymap.Bind("ctrl-p", new Pick(30), "Pane");
    }

    private static IEnumerable<string> Rows(Keymap keymap) =>
        keymap.Bindings.Select(static row => $"{row} {row.Context} {((Pick)row.Action!).Number}");

    // Presses Ctrl+P and Ctrl+Q in an app with the keymap and returns the numbers picked.
    private static async Task<List<int>> Press(Keymap keymap)
    {
        var picked = new List<int>();
        await using HeadlessApp app = await StartAsync(keymap, picked);
        _ = app.Keyboard.Press(Key.P, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.Q, KeyModifiers.Control);
        return picked;
    }

    private static async Task<HeadlessApp> StartAsync(Keymap keymap, List<int> picked)
    {
        Element leaf = default;
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                leaf = Box().Width(10).Height(10).Focusable().KeyContext("Editor");
                return Column(Column(leaf).KeyContext("Pane").OnAction((in ActionEvent<Pick> e) => picked.Add(e.Action.Number)));
            },
            new HeadlessOptions { Keymap = keymap }
        );
        Assert.True(app.Focus(leaf));
        _ = app.PumpAndSettle();
        return app;
    }

    private sealed record Pick(int Number) : IAction;
}
