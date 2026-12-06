namespace XylemUI.Theme.Fluent.Tests;

/// <summary>
/// The records of XylemUI.Theme.Fluent have the ToString of design §0.1 ("record の文字").
/// </summary>
[Collection(RecordTextGroup.Name)]
public sealed class RecordTextTests
{
    /// <summary>
    /// Every record of the assembly writes the compiler's text of its values while the switch is on, and its type's name when it
    /// is off; the assembly's switch has the attribute NativeAOT reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The assembly XylemUI.Theme.Fluent.
    ///
    /// Steps:
    /// - Run <see cref="RecordTextChecks.Check"/> on it.
    ///
    /// Expected:
    /// - No record has the compiler's ToString, each value text starts with the type's name and an opening brace, each text with
    ///   the switch off is the type's name, and RecordText.IsEnabled has its FeatureSwitchDefinition.
    /// </remarks>
    [Fact]
    public void EveryRecord_WritesItsValuesOrItsName() => RecordTextChecks.Check(typeof(FluentTheme).Assembly, []);

    /// <summary>
    /// The value types of row TH2 in Theme.Fluent (design §13.2, "値の型の文字列") write their values under the JIT.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme of the measured blue, and a button style with a background only.
    ///
    /// Steps:
    /// - Call <c>ToString</c> on the theme, its six token groups, its sizes and their stroke widths, one of its shadows, one of its
    ///   text styles, and the button style.
    ///
    /// Expected:
    /// - The button style and the text style return the compiler's whole text; each of the others starts with its name and its
    ///   first member (#242424 for the first foreground, the theme's three own values before it) and ends with the closing brace.
    /// </remarks>
    [Fact]
    public void ToString_RowTh2Types_WriteTheirValues()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, Color.FromRgb(0x0078D4));
        var style = new ButtonStyle { Background = new Paint(Color.FromRgb(0x123456)) };

        // Packed is red in the lowest byte: 0xFF563412.
        Assert.Equal(
            "ButtonStyle { Background = Paint { Color = Color { R = 18, G = 52, B = 86, A = 255, Packed = 4283839506 }, Gradient =  }, "
                + "Border = , Foreground = , Radius = , Hovered = , Pressed = , Disabled = , Checked = , IconColor =  }",
            style.ToString()
        );
        Assert.Equal("FluentTextStyle { FontSize = 14, LineHeight = 20, Weight = FontWeight { Value = 400 } }", theme.Typography.Body1.ToString());
        (string Text, string Start)[] texts =
        [
            (
                theme.ToString(),
                "FluentTheme { Variant = Light, Density = Standard, Accent = Color { R = 0, G = 120, B = 212, A = 255, Packed = 4292114432 }, "
                    + "Colors = FluentColors { ColorNeutralForeground1 = "
            ),
            (theme.Colors.ToString(), "FluentColors { ColorNeutralForeground1 = Color { R = 36, G = 36, B = 36, A = 255, "),
            (theme.Spacing.ToString(), "FluentSpacing { SpacingHorizontalNone = 0, "),
            (theme.Sizes.ToString(), "FluentSizes { StrokeWidths = FluentStrokeWidths { StrokeWidthThin = 1, "),
            (theme.Sizes.StrokeWidths.ToString(), "FluentStrokeWidths { StrokeWidthThin = 1, "),
            (theme.Radii.ToString(), "FluentRadii { BorderRadiusNone = 0, "),
            (
                theme.Typography.ToString(),
                "FluentTypography { Body1 = FluentTextStyle { FontSize = 14, LineHeight = 20, Weight = FontWeight { Value = 400 } }, "
            ),
            (theme.Shadows.ToString(), "FluentShadows { Shadow2 = FluentShadow { Ambient = BoxShadow { Color = Color { "),
            (theme.Shadows.Shadow4.ToString(), "FluentShadow { Ambient = BoxShadow { Color = Color { "),
        ];
        foreach ((string text, string start) in texts)
        {
            Assert.StartsWith(start, text, StringComparison.Ordinal);
            Assert.EndsWith(" }", text, StringComparison.Ordinal);
        }
    }
}
