using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A color's hex field and number fields (row B2b, design §13.1, "選ぶ組の残り", "色の選択") in a headless window of the "en" locale:
// when they read their text, what they read, the text they go back to, the hue a gray keeps, and the hue's wrap. A focusable box
// comes after the fields, so that Tab takes the focus out of them.
public sealed class ColorFieldTests
{
    /// <summary>
    /// The hex field shows the color and reads its text at Enter and when the focus leaves it, not while it is typed; the text then
    /// shows the color in capitals.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hex field of red.
    ///
    /// Steps:
    /// - Read the text; type "#0f0" and read the color before Enter; press Enter; type "00f" and press Tab.
    ///
    /// Expected:
    /// - "#FF0000"; red while typing; then green and "#00FF00"; then blue and "#0000FF".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hex_ReadsAtEnterAndLeaving()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1));
        await using Scene scene = await Scene.StartAsync(() => ColorHexField(color));

        string? shown = scene.Text(SemanticsRole.Edit);
        _ = scene.App.Focus(scene.Field(SemanticsRole.Edit));
        ReplaceText(scene, "#0f0");
        Color typing = color.Peek().ToColor();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (Color green, string? greenText) = (color.Peek().ToColor(), scene.Text(SemanticsRole.Edit));
        ReplaceText(scene, "00f");
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("#FF0000", new Color(255, 0, 0)), (shown, typing));
        Assert.Equal((new Color(0, 255, 0), "#00FF00"), (green, greenText));
        Assert.Equal((new Color(0, 0, 255), "#0000FF"), (color.Peek().ToColor(), scene.Text(SemanticsRole.Edit)));
    }

    /// <summary>
    /// Text the field cannot read goes back to the color's, and the color does not change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hex field of red.
    ///
    /// Steps:
    /// - Type "#12345" and press Enter.
    ///
    /// Expected:
    /// - Red, and the text "#FF0000".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hex_TextItCannotRead_GoesBack()
    {
        var color = Signal.Create(new HsvColor(0, 1, 1));
        await using Scene scene = await Scene.StartAsync(() => ColorHexField(color));

        _ = scene.App.Focus(scene.Field(SemanticsRole.Edit));
        ReplaceText(scene, "#12345");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new Color(255, 0, 0), "#FF0000"), (color.Peek().ToColor(), scene.Text(SemanticsRole.Edit)));
    }

    /// <summary>
    /// Digits without the alpha keep the color's alpha, digits with it set it, and a field that includes the alpha writes it last; a
    /// gray keeps the color's hue.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hex field that includes the alpha, of the hue 200 at the alpha 0.5.
    ///
    /// Steps:
    /// - Read the text; type "#808080" and press Enter; read the color and the text; type "#11223344" and press Enter.
    ///
    /// Expected:
    /// - "#00AAFF80"; then the gray 128 at the alpha 128, the hue 200, and "#80808080"; then the alpha 0x44.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hex_KeepsTheAlphaAndTheHueOfAGray()
    {
        var color = Signal.Create(new HsvColor(200, 1, 1, 0.5f));
        await using Scene scene = await Scene.StartAsync(() => ColorHexField(color, new ColorHexFieldOptions { IncludeAlpha = true }));

        string? shown = scene.Text(SemanticsRole.Edit);
        _ = scene.App.Focus(scene.Field(SemanticsRole.Edit));
        ReplaceText(scene, "#808080");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (HsvColor gray, string? grayText) = (color.Peek(), scene.Text(SemanticsRole.Edit));
        ReplaceText(scene, "#11223344");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("#00AAFF80", shown);
        Assert.Equal((new Color(128, 128, 128, 128), 200f, "#80808080"), (gray.ToColor(), gray.Hue, grayText));
        Assert.Equal(new Color(0x11, 0x22, 0x33, 0x44), color.Peek().ToColor());
    }

    /// <summary>
    /// A number field of a channel of sRGB shows it, writes it, and keeps the alpha; one that makes a gray keeps the hue.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A red, a green, and a blue field of the hue 60, the saturation and the value 0.5, the alpha 0.25: (128, 128, 64).
    ///
    /// Steps:
    /// - Read the three texts; type 128 in the blue field and press Enter; read the color; type 0 in the green field and press Enter.
    ///
    /// Expected:
    /// - "128", "128", "64"; then the gray 128 at the alpha 64 and the hue 60 kept; then the magenta (128, 0, 128) at the hue 300 and
    ///   the alpha 0.25.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Number_OfSrgb_WritesItsChannel_AndAGrayKeepsTheHue()
    {
        var color = Signal.Create(new HsvColor(60, 0.5f, 0.5f, 0.25f));
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                ColorNumberField(color, ColorComponent.Red),
                ColorNumberField(color, ColorComponent.Green),
                ColorNumberField(color, ColorComponent.Blue)
            )
        );
        string?[] shown = [scene.Text(SemanticsRole.SpinButton, 0), scene.Text(SemanticsRole.SpinButton, 1), scene.Text(SemanticsRole.SpinButton, 2)];

        void Write(int index, string text)
        {
            _ = scene.App.Focus(scene.Field(SemanticsRole.SpinButton, index));
            ReplaceText(scene, text);
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
        }

        Write(2, "128");
        HsvColor gray = color.Peek();
        Write(1, "0");

        Assert.Equal(["128", "128", "64"], shown);
        Assert.Equal((new Color(128, 128, 128, 64), 60f), (gray.ToColor(), gray.Hue));
        Assert.Equal((new Color(128, 0, 128, 64), 300f, 0.25f), (color.Peek().ToColor(), color.Peek().Hue, color.Peek().Alpha));
    }

    /// <summary>
    /// The hue's number field goes on from the other end, and an emptied field puts the color's number back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hue field of the hue 359.
    ///
    /// Steps:
    /// - Press Up; empty the field and press Enter.
    ///
    /// Expected:
    /// - The hue 0; then still 0, and the text "0".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Number_OfTheHue_Wraps_AndAnEmptyFieldGoesBack()
    {
        var color = Signal.Create(new HsvColor(359, 1, 1));
        await using Scene scene = await Scene.StartAsync(() => ColorNumberField(color, ColorComponent.Hue));

        _ = scene.App.Focus(scene.Field(SemanticsRole.SpinButton));
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.PumpAndSettle();
        float wrapped = color.Peek().Hue;
        ReplaceText(scene, string.Empty);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0f, wrapped);
        Assert.Equal((0f, "0"), (color.Peek().Hue, scene.Text(SemanticsRole.SpinButton)));
    }

    private static void ReplaceText(Scene scene, string text)
    {
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        if (text.Length > 0)
        {
            _ = scene.App.Keyboard.Type(text);
        }

        _ = scene.App.PumpAndSettle();
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        public static async Task<Scene> StartAsync(Func<Element> fields)
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(fields(), Box().Width(20).Height(20).Focusable()),
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 600,
                    Height = 400,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app);
        }

        public Element Field(SemanticsRole role, int index = 0) => App.FindByRole(role)[index];

        public string? Text(SemanticsRole role, int index = 0) => App.AccessibilityOf(Field(role, index)).Value;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
