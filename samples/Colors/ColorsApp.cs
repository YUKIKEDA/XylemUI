using System.Globalization;
using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Colors;

/// <summary>
/// The app of the check of row B2b's color picker (design §13.1, "色の選択のテーマ"): the Fluent picker of a blue with its opacity, as
/// wide as the window, and a line of text that says the color, so that what a screen reader reads and what each key does can be
/// compared.
/// </summary>
public static class ColorsApp
{
    /// <summary>
    /// Makes the root: the line of the color, then the picker.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var color = Signal.Create(new HsvColor(240, 1, 1));

        return Column(
                Text(
                    (ref text) =>
                    {
                        Color c = color.Get().ToColor();
                        text.Write(string.Create(CultureInfo.InvariantCulture, $"red {c.R}, green {c.G}, blue {c.B}, alpha {c.A}"));
                    }
                ),
                Fluent.ColorPicker(color, new ColorPickerOptions { IncludeAlpha = true })
            )
            .Padding(24)
            .Gap(12);
    }
}
