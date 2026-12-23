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
    /// - <c>DefaultKeyRows.txt</c>: the rows of a keymap made at main's commit f7dc0c88, without the groups, with every package's
    ///   <c>AddDefaults</c>, one line a row (keys, condition, the action's name and its arguments). A row bound to
    ///   <c>secondary</c> is written so, because its key is Control on Windows and Linux and the command key on macOS.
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
        string secondary = OperatingSystem.IsMacOS() ? "win-" : "ctrl-";
        string[] expected =
        [
            .. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "DefaultKeyRows.txt"))
                .Select(row => row.Replace("secondary-", secondary, StringComparison.Ordinal)),
        ];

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
