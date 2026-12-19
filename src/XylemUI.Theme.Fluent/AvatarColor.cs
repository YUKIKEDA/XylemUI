namespace XylemUI.Theme.Fluent;

/// <summary>
/// The color of a Fluent avatar's initials or icon and of the face behind them (design §13.1, "Avatar"): the <c>color</c> of Fluent
/// v9's avatar. The ring of <see cref="AvatarActivity.Active"/> takes the color's ring color.
/// </summary>
public enum AvatarColor
{
    /// <summary>
    /// The default, gray: the background <c>colorNeutralBackground6</c>, the text <c>colorNeutralForeground3</c>, and the ring
    /// <c>colorBrandStroke1</c>.
    /// </summary>
    Neutral,

    /// <summary>
    /// The brand's: the background <c>colorBrandBackgroundStatic</c>, the text <c>colorNeutralForegroundStaticInverted</c>, and the
    /// ring <c>colorBrandStroke1</c>.
    /// </summary>
    Brand,

    /// <summary>
    /// One of the 30 named colors, chosen from <see cref="AvatarOptions.IdForColor"/>, else from <see cref="AvatarOptions.Name"/>,
    /// with Fluent's hash, so that a name takes the color a Fluent web app gives it.
    /// </summary>
    Colorful,

    /// <summary>
    /// Fluent's <c>dark-red</c>: the background <c>colorPaletteDarkRedBackground2</c>, the text <c>colorPaletteDarkRedForeground2</c>, and the
    /// ring <c>colorPaletteDarkRedBorderActive</c>.
    /// </summary>
    DarkRed,

    /// <summary>
    /// Fluent's <c>cranberry</c>: the background <c>colorPaletteCranberryBackground2</c>, the text <c>colorPaletteCranberryForeground2</c>, and the
    /// ring <c>colorPaletteCranberryBorderActive</c>.
    /// </summary>
    Cranberry,

    /// <summary>
    /// Fluent's <c>red</c>: the background <c>colorPaletteRedBackground2</c>, the text <c>colorPaletteRedForeground2</c>, and the
    /// ring <c>colorPaletteRedBorderActive</c>.
    /// </summary>
    Red,

    /// <summary>
    /// Fluent's <c>pumpkin</c>: the background <c>colorPalettePumpkinBackground2</c>, the text <c>colorPalettePumpkinForeground2</c>, and the
    /// ring <c>colorPalettePumpkinBorderActive</c>.
    /// </summary>
    Pumpkin,

    /// <summary>
    /// Fluent's <c>peach</c>: the background <c>colorPalettePeachBackground2</c>, the text <c>colorPalettePeachForeground2</c>, and the
    /// ring <c>colorPalettePeachBorderActive</c>.
    /// </summary>
    Peach,

    /// <summary>
    /// Fluent's <c>marigold</c>: the background <c>colorPaletteMarigoldBackground2</c>, the text <c>colorPaletteMarigoldForeground2</c>, and the
    /// ring <c>colorPaletteMarigoldBorderActive</c>.
    /// </summary>
    Marigold,

    /// <summary>
    /// Fluent's <c>gold</c>: the background <c>colorPaletteGoldBackground2</c>, the text <c>colorPaletteGoldForeground2</c>, and the
    /// ring <c>colorPaletteGoldBorderActive</c>.
    /// </summary>
    Gold,

    /// <summary>
    /// Fluent's <c>brass</c>: the background <c>colorPaletteBrassBackground2</c>, the text <c>colorPaletteBrassForeground2</c>, and the
    /// ring <c>colorPaletteBrassBorderActive</c>.
    /// </summary>
    Brass,

    /// <summary>
    /// Fluent's <c>brown</c>: the background <c>colorPaletteBrownBackground2</c>, the text <c>colorPaletteBrownForeground2</c>, and the
    /// ring <c>colorPaletteBrownBorderActive</c>.
    /// </summary>
    Brown,

    /// <summary>
    /// Fluent's <c>forest</c>: the background <c>colorPaletteForestBackground2</c>, the text <c>colorPaletteForestForeground2</c>, and the
    /// ring <c>colorPaletteForestBorderActive</c>.
    /// </summary>
    Forest,

    /// <summary>
    /// Fluent's <c>seafoam</c>: the background <c>colorPaletteSeafoamBackground2</c>, the text <c>colorPaletteSeafoamForeground2</c>, and the
    /// ring <c>colorPaletteSeafoamBorderActive</c>.
    /// </summary>
    Seafoam,

    /// <summary>
    /// Fluent's <c>dark-green</c>: the background <c>colorPaletteDarkGreenBackground2</c>, the text <c>colorPaletteDarkGreenForeground2</c>, and the
    /// ring <c>colorPaletteDarkGreenBorderActive</c>.
    /// </summary>
    DarkGreen,

    /// <summary>
    /// Fluent's <c>light-teal</c>: the background <c>colorPaletteLightTealBackground2</c>, the text <c>colorPaletteLightTealForeground2</c>, and the
    /// ring <c>colorPaletteLightTealBorderActive</c>.
    /// </summary>
    LightTeal,

    /// <summary>
    /// Fluent's <c>teal</c>: the background <c>colorPaletteTealBackground2</c>, the text <c>colorPaletteTealForeground2</c>, and the
    /// ring <c>colorPaletteTealBorderActive</c>.
    /// </summary>
    Teal,

    /// <summary>
    /// Fluent's <c>steel</c>: the background <c>colorPaletteSteelBackground2</c>, the text <c>colorPaletteSteelForeground2</c>, and the
    /// ring <c>colorPaletteSteelBorderActive</c>.
    /// </summary>
    Steel,

    /// <summary>
    /// Fluent's <c>blue</c>: the background <c>colorPaletteBlueBackground2</c>, the text <c>colorPaletteBlueForeground2</c>, and the
    /// ring <c>colorPaletteBlueBorderActive</c>.
    /// </summary>
    Blue,

    /// <summary>
    /// Fluent's <c>royal-blue</c>: the background <c>colorPaletteRoyalBlueBackground2</c>, the text <c>colorPaletteRoyalBlueForeground2</c>, and the
    /// ring <c>colorPaletteRoyalBlueBorderActive</c>.
    /// </summary>
    RoyalBlue,

    /// <summary>
    /// Fluent's <c>cornflower</c>: the background <c>colorPaletteCornflowerBackground2</c>, the text <c>colorPaletteCornflowerForeground2</c>, and the
    /// ring <c>colorPaletteCornflowerBorderActive</c>.
    /// </summary>
    Cornflower,

    /// <summary>
    /// Fluent's <c>navy</c>: the background <c>colorPaletteNavyBackground2</c>, the text <c>colorPaletteNavyForeground2</c>, and the
    /// ring <c>colorPaletteNavyBorderActive</c>.
    /// </summary>
    Navy,

    /// <summary>
    /// Fluent's <c>lavender</c>: the background <c>colorPaletteLavenderBackground2</c>, the text <c>colorPaletteLavenderForeground2</c>, and the
    /// ring <c>colorPaletteLavenderBorderActive</c>.
    /// </summary>
    Lavender,

    /// <summary>
    /// Fluent's <c>purple</c>: the background <c>colorPalettePurpleBackground2</c>, the text <c>colorPalettePurpleForeground2</c>, and the
    /// ring <c>colorPalettePurpleBorderActive</c>.
    /// </summary>
    Purple,

    /// <summary>
    /// Fluent's <c>grape</c>: the background <c>colorPaletteGrapeBackground2</c>, the text <c>colorPaletteGrapeForeground2</c>, and the
    /// ring <c>colorPaletteGrapeBorderActive</c>.
    /// </summary>
    Grape,

    /// <summary>
    /// Fluent's <c>lilac</c>: the background <c>colorPaletteLilacBackground2</c>, the text <c>colorPaletteLilacForeground2</c>, and the
    /// ring <c>colorPaletteLilacBorderActive</c>.
    /// </summary>
    Lilac,

    /// <summary>
    /// Fluent's <c>pink</c>: the background <c>colorPalettePinkBackground2</c>, the text <c>colorPalettePinkForeground2</c>, and the
    /// ring <c>colorPalettePinkBorderActive</c>.
    /// </summary>
    Pink,

    /// <summary>
    /// Fluent's <c>magenta</c>: the background <c>colorPaletteMagentaBackground2</c>, the text <c>colorPaletteMagentaForeground2</c>, and the
    /// ring <c>colorPaletteMagentaBorderActive</c>.
    /// </summary>
    Magenta,

    /// <summary>
    /// Fluent's <c>plum</c>: the background <c>colorPalettePlumBackground2</c>, the text <c>colorPalettePlumForeground2</c>, and the
    /// ring <c>colorPalettePlumBorderActive</c>.
    /// </summary>
    Plum,

    /// <summary>
    /// Fluent's <c>beige</c>: the background <c>colorPaletteBeigeBackground2</c>, the text <c>colorPaletteBeigeForeground2</c>, and the
    /// ring <c>colorPaletteBeigeBorderActive</c>.
    /// </summary>
    Beige,

    /// <summary>
    /// Fluent's <c>mink</c>: the background <c>colorPaletteMinkBackground2</c>, the text <c>colorPaletteMinkForeground2</c>, and the
    /// ring <c>colorPaletteMinkBorderActive</c>.
    /// </summary>
    Mink,

    /// <summary>
    /// Fluent's <c>platinum</c>: the background <c>colorPalettePlatinumBackground2</c>, the text <c>colorPalettePlatinumForeground2</c>, and the
    /// ring <c>colorPalettePlatinumBorderActive</c>.
    /// </summary>
    Platinum,

    /// <summary>
    /// Fluent's <c>anchor</c>: the background <c>colorPaletteAnchorBackground2</c>, the text <c>colorPaletteAnchorForeground2</c>, and the
    /// ring <c>colorPaletteAnchorBorderActive</c>.
    /// </summary>
    Anchor,
}
