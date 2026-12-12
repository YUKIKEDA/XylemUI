using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B3's stepper writes for Windows (design §13.1, "The container group", the accessibility table, and "How it is checked"),
// as a real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// UIA reads a stepper's step that is done as described "Completed" and one in error as described "Error", in its
    /// FullDescription; a step with neither state has no description (design §13.1, "The container group", round 2's question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA stepper", whose locale is English whatever the user's languages are, with a stepper of the steps
    ///   "s0" (done), "s1" (in error), and "s2" (no state), "s1" selected.
    ///
    /// Steps:
    /// - On the client's thread, read the FullDescription of each step by its automation id.
    ///
    /// Expected:
    /// - "Completed"; "Error"; an empty description.
    /// </remarks>
    [Fact]
    public void Stepper_StepStates_AreReadByUiaAsFullDescriptions() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(["s0", "s1", "s2"]);
            var selected = Signal.Create("s1");
            using var window = new TestWindow(
                () =>
                    Stepper(
                        items,
                        s => s,
                        selected,
                        look => Box().Width(40).Height(20).TestId(look.Item.Get()),
                        _ => Box().Width(50).Height(20),
                        new StepperOptions<string>
                        {
                            State = s =>
                                s switch
                                {
                                    "s0" => StepState.Completed,
                                    "s1" => StepState.Error,
                                    _ => StepState.None,
                                },
                        }
                    ),
                new WindowOptions("UIA stepper", 300, 200)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            object?[] read = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return new[]
                {
                    client.ReadById("s0", FullDescriptionId),
                    client.ReadById("s1", FullDescriptionId),
                    client.ReadById("s2", FullDescriptionId),
                };
            });

            Assert.Equal(("Completed", "Error"), (read[0], read[1]));
            Assert.True(string.IsNullOrEmpty(read[2] as string));
        });
}
