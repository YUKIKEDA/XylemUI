using System.Diagnostics;
using System.Reflection;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The groups of the parts (design §7, "使わない部品の動作を exe に入れない", Issue #1604): an app that makes every part has the
// default rows it had before the groups, in the same order, whichever part it makes first.
public sealed class PartGroupsTests
{
    /// <summary>
    /// The rows of every part's group are the default rows from before the groups, at the same places, whether the groups come
    /// before the keymap or after it, from the first to the last or the other way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>DefaultKeyRows.txt</c>: the rows of a keymap made at commit e2943291, before the groups, with every package's
    ///   <c>AddDefaults</c>, one line a row (keys, condition, the action's name and its arguments).
    /// - Every group registered, so that each action type has its name.
    ///
    /// Steps:
    /// - Register the packages of Core and Primitives in a set of default rows, then every part's group from the first to the
    ///   last, and make a keymap.
    /// - In a second set, register the packages, make the keymap, then register the groups from the last to the first.
    ///
    /// Expected:
    /// - Both keymaps list the lines of the file, in its order.
    /// </remarks>
    [UiFact]
    public void EveryPartsRows_AreTheRowsBeforeTheGroups_InTheirOrder_WhicheverPartComesFirst()
    {
        PrimitiveGroups.RegisterAll();
        string[] expected = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "DefaultKeyRows.txt"));

        var first = new KeymapDefaults();
        first.RegisterPackage(CoreKeyBindings.AddDefaults);
        first.RegisterPackage(PrimitiveKeyBindings.AddDefaults);
        PrimitiveGroups.AddAll(first, reverse: false);
        var before = new Keymap(first);

        var second = new KeymapDefaults();
        second.RegisterPackage(CoreKeyBindings.AddDefaults);
        second.RegisterPackage(PrimitiveKeyBindings.AddDefaults);
        var after = new Keymap(second);
        PrimitiveGroups.AddAll(second, reverse: true);

        Assert.Equal(expected, Lines(before));
        Assert.Equal(expected, Lines(after));
    }

    /// <summary>
    /// A part's first handler brings its group: after a slider is made, the keymaps have its rows and its actions can be made by
    /// their names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A keymap made before the slider.
    ///
    /// Steps:
    /// - Show a slider in a headless app.
    ///
    /// Expected:
    /// - The keymap made before has the slider's <c>pageup</c> row, and <c>slider::IncreaseLarge</c> is made by its name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartMade_BringsItsRowsAndActions()
    {
        var keymap = new Keymap();
        Signal<double> value = Signal.Create(0.0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Primitive.Slider(value));
        _ = app.PumpAndSettle();

        Assert.Contains(keymap.Bindings, static row =>
            row.ToString() == "pageup" && row.Context == PrimitiveKeyBindings.SliderContext && row.Action is SliderActions.IncreaseLarge
        );
        Assert.True(ActionRegistry.TryCreate("slider::IncreaseLarge", out IAction? action));
        _ = Assert.IsType<SliderActions.IncreaseLarge>(action);
    }

    // A row as the file writes it: the keys, the condition, the action's name, and its arguments by name.
    /// <summary>
    /// Each part, made first in a process of its own, brings its group: before it, no action of the group can be made and no row
    /// names one; after it, every action can be made and the rows that name them are the rows from before the groups. An app's
    /// node that takes <c>text::Copy</c>, a type derived from the base that registers the group, brings the text group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The probe <c>XylemUI.Fixtures.PartGroups</c>, built, with its table of the 35 parts and the app's node, each with the
    ///   prefix of its group's action names, and <c>DefaultKeyRows.txt</c>.
    ///
    /// Steps:
    /// - Run the probe with no argument under the dotnet host: it runs itself once for each entry, which makes the part in a
    ///   headless app with no window and checks it.
    ///
    /// Expected:
    /// - The exit code is 0, and the output ends with "failed: 0".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task EveryPart_MadeFirstInItsProcess_BringsItsRowsAndActions()
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        string probe = Path.Combine(
            RepositoryRoot(),
            "tests",
            "Fixtures",
            "XylemUI.Fixtures.PartGroups",
            "bin",
            Configuration,
            "net10.0",
            "XylemUI.Fixtures.PartGroups.dll"
        );
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(probe);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync(cancel);
        string output = await process.StandardOutput.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);

        Assert.True(process.ExitCode == 0, output + await error);
        Assert.EndsWith("failed: 0", output.TrimEnd(), StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }

    private static IEnumerable<string> Lines(Keymap keymap) =>
        keymap.Bindings.Select(static row =>
        {
            IAction? action = row.Action;
            string name =
                action is null ? "(none)"
                : ActionRegistry.TryGetName(action.GetType(), out string? named) ? named
                : action.GetType().FullName!;
            string values = action is null
                ? string.Empty
                : string.Join(
                    ",",
                    action
                        .GetType()
                        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .Where(static p => p.CanWrite && p.SetMethod!.IsPublic)
                        .OrderBy(static p => p.Name, StringComparer.Ordinal)
                        .Select(p => p.Name + "=" + p.GetValue(action))
                );
            return $"{row} | {row.Context} | {name} {values}".TrimEnd();
        });
}
