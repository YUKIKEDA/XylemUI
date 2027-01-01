using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI.Tests;

/// <summary>
/// The records of XylemUI.Core have the ToString of design §0.1 ("record の文字").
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
    /// - The assembly XylemUI.Core, and a closed type of each of its open generic records: Handle, DropTargetOptions, and
    ///   EdgeInsets over int.
    ///
    /// Steps:
    /// - Run <see cref="RecordTextChecks.Check"/> on it.
    ///
    /// Expected:
    /// - No record has the compiler's ToString, each value text starts with the type's name and an opening brace, each text with
    ///   the switch off is the type's name, and RecordText.IsEnabled has its FeatureSwitchDefinition.
    /// </remarks>
    [Fact]
    public void EveryRecord_WritesItsValuesOrItsName() =>
        RecordTextChecks.Check(typeof(Rect).Assembly, [typeof(Handle<int>), typeof(DropTargetOptions<int>), typeof(EdgeInsets<int>)]);

    /// <summary>
    /// Under the JIT the switch is on, and a record writes the same text as the compiler's ToString.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No switch set by the test.
    ///
    /// Steps:
    /// - Read RecordText.IsEnabled, and the text of a rectangle, of a flex row's layout, and of a zoom's range.
    ///
    /// Expected:
    /// - IsEnabled is true; the rectangle writes its four values in the compiler's order, and the derived layout record writes its
    ///   own name and its flex properties; the range writes its two factors.
    /// </remarks>
    [Fact]
    public void ToString_SwitchOn_WritesTheCompilersText()
    {
        Assert.True(RecordText.IsEnabled);
        Assert.Equal("Rect { X = 1, Y = 2, Width = 3, Height = 4 }", new Rect(1, 2, 3, 4).ToString());
        Assert.StartsWith("Flex { Props = FlexProps { Direction = Row, ", LayoutAlgorithm.Flex.Row.ToString(), StringComparison.Ordinal);
        Assert.Equal("ZoomRange { Minimum = 0.5, Maximum = 4 }", new ZoomRange(0.5f, 4).ToString());
    }

    /// <summary>
    /// The value types of row TH2 in Core (design §13.2, "値の型の文字列") write their values under the JIT.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A color, a box shadow, an inner ring of 2 at an inset of 1 (Issue #1800), eight high-contrast colors that are one color, and an appearance with high contrast on, an accent
    ///   color, and those colors.
    ///
    /// Steps:
    /// - Call <c>ToString</c> on each, and on the appearance when it is boxed.
    ///
    /// Expected:
    /// - Each returns the compiler's text of its members, the color's computed <see cref="Color.Packed"/> included; the boxed
    ///   appearance returns the same text.
    /// </remarks>
    [Fact]
    public void ToString_RowTh2Types_WriteTheirValues()
    {
        var color = new Color(0x12, 0x34, 0x56, 0x78);
        var shadow = new BoxShadow(new Color(0, 0, 0, 0x40), new Vector2(0, 2), 4, 1, Inset: true);
        var ring = new InnerRing(new Color(0, 0, 0, 0x40), 2, Inset: 1);
        var one = new Color(0x10, 0x20, 0x30);
        var contrast = new HighContrastColors(one, one, one, one, one, one, one, one);
        var appearance = new SystemAppearance(ColorScheme.Dark, true, new Color(0x00, 0x78, 0xD4), contrast);
        object boxed = appearance;

        // Packed is red in the lowest byte: 0x78563412, 0x40000000, 0xFF302010, and 0xFFD47800.
        const string OneText = "Color { R = 16, G = 32, B = 48, A = 255, Packed = 4281344016 }";
        const string ContrastText =
            "HighContrastColors { Window = "
            + OneText
            + ", WindowText = "
            + OneText
            + ", Hotlight = "
            + OneText
            + ", GrayText = "
            + OneText
            + ", Highlight = "
            + OneText
            + ", HighlightText = "
            + OneText
            + ", ButtonFace = "
            + OneText
            + ", ButtonText = "
            + OneText
            + " }";
        const string AppearanceText =
            "SystemAppearance { Scheme = Dark, HighContrast = True, Accent = Color { R = 0, G = 120, B = 212, A = 255, Packed = 4292114432 }, Contrast = "
            + ContrastText
            + " }";
        Assert.Equal("Color { R = 18, G = 52, B = 86, A = 120, Packed = 2018915346 }", color.ToString());
        Assert.Equal(
            "BoxShadow { Color = Color { R = 0, G = 0, B = 0, A = 64, Packed = 1073741824 }, Offset = <0, 2>, BlurRadius = 4, Spread = 1, Inset = True }",
            shadow.ToString()
        );
        Assert.Equal(
            "InnerRing { Color = Color { R = 0, G = 0, B = 0, A = 64, Packed = 1073741824 }, Width = 2, Inside = , InsideWidth = , Inset = 1, InsetLeft = , InsetRight =  }",
            ring.ToString()
        );
        Assert.Equal(ContrastText, contrast.ToString());
        Assert.Equal(AppearanceText, appearance.ToString());
        Assert.Equal(AppearanceText, boxed.ToString());
    }

    /// <summary>
    /// The base of the messages, which apps derive from, has the form itself: a derived record that calls it gets its own name and
    /// members with the switch on, and the base's name with it off (design §0.1, "抽象の基底").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A message record of this file whose ToString returns the base's.
    ///
    /// Steps:
    /// - Read its text with the switch as the process has it, then with the switch off, and put the switch back in a finally.
    ///
    /// Expected:
    /// - "Probe { A = 7 }", then "UiMessage".
    /// </remarks>
    [Fact]
    public void UiMessageToString_EachBranch_WritesTheDerivedValuesOrTheBasesName()
    {
        var probe = new Probe(7);
        Assert.Equal("Probe { A = 7 }", probe.ToString());
        AppContext.SetSwitch(RecordText.SwitchName, false);
        try
        {
            Assert.Equal("UiMessage", probe.ToString());
        }
        finally
        {
            AppContext.SetSwitch(RecordText.SwitchName, true);
        }
    }

    /// <summary>
    /// The notification and its press write their values with the switch on, as every record does (the app's texts among them, as
    /// a text field's edit writes its text), and their names with it off, as a NativeAOT app writes them (design §0.1, "record の
    /// 文字"; §6.0.3, "通知").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A notification with arguments and a tag, and a press that started the app.
    ///
    /// Steps:
    /// - Read both texts with the switch as the process has it, then with the switch off, and put the switch back in a finally.
    ///
    /// Expected:
    /// - The compiler's text of each, then "AppNotification" and "NotificationActivation".
    /// </remarks>
    [Fact]
    public void NotificationToString_EachBranch_WritesTheValuesOrTheName()
    {
        var notification = new AppNotification("Mail", "3 new") { Arguments = "open=7", Tag = "mail" };
        var press = new NotificationActivation("open=7", LaunchedByNotification: true);
        string[] on = [notification.ToString(), press.ToString()];
        AppContext.SetSwitch(RecordText.SwitchName, false);
        string[] off;
        try
        {
            off = [notification.ToString(), press.ToString()];
        }
        finally
        {
            AppContext.SetSwitch(RecordText.SwitchName, true);
        }

        Assert.Equal(
            [
                "AppNotification { Title = Mail, Body = 3 new, Arguments = open=7, Tag = mail }",
                "NotificationActivation { Arguments = open=7, LaunchedByNotification = True }",
            ],
            on
        );
        Assert.Equal(["AppNotification", "NotificationActivation"], off);
    }

    private sealed record Probe(int A) : UiMessage
    {
        public override string ToString() => base.ToString();
    }
}
