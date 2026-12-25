namespace XylemUI.Tests;

/// <summary>
/// Tests of the phrase made from an action's name (design §13.1).
/// </summary>
public sealed class ActionNamesTests
{
    /// <summary>
    /// A name of each writing style becomes words in lower case with one space between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names of one part in PascalCase, camelCase, and snake_case, with a word of one capital, and with
    ///   underscores in a row or before a capital.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - Each capital and each underscore begins one word, and no space is doubled.
    /// </remarks>
    [Theory]
    [InlineData("Water", "water")]
    [InlineData("WaterThePlants", "water the plants")]
    [InlineData("waterThePlants", "water the plants")]
    [InlineData("water_the_plants", "water the plants")]
    [InlineData("PlantATree", "plant a tree")]
    [InlineData("Water__The_Plants", "water the plants")]
    public void Humanize_OnePart_GivesWordsInLowerCase(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));

    /// <summary>
    /// Each separator of namespaces becomes a colon after the word before it, with a space after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names with one and two namespaces, one of them ending with an underscore, and a name with a single
    ///   colon, which separates nothing.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - One colon for each separator, next to the word before it. The single colon stays in its word.
    /// </remarks>
    [Theory]
    [InlineData("garden::Water", "garden: water")]
    [InlineData("rose_garden::northBed::PullWeeds", "rose garden: north bed: pull weeds")]
    [InlineData("garden_::Water", "garden: water")]
    [InlineData("garden:water", "garden:water")]
    public void Humanize_Namespaces_EndWithAColon(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));

    /// <summary>
    /// An abbreviation stays in capitals, and gives its last capital to a word that follows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names with an abbreviation alone, at the start, in the middle, at the end, before an underscore, and
    ///   as a namespace.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - The abbreviation is one word in capitals, and the word after it is whole and in lower case.
    /// </remarks>
    [Theory]
    [InlineData("LED", "LED")]
    [InlineData("LEDLamp", "LED lamp")]
    [InlineData("DimLEDLamp", "dim LED lamp")]
    [InlineData("dimLED", "dim LED")]
    [InlineData("LED_lamp", "LED lamp")]
    [InlineData("LED::DimLamp", "LED: dim lamp")]
    public void Humanize_Abbreviation_StaysInCapitals(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));

    /// <summary>
    /// An abbreviation keeps the <c>s</c> of its plural, and an <c>s</c> that begins a longer word is not taken for one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names with an abbreviation and an <c>s</c> at the end, before a capital, an underscore, a digit, and a separator of
    ///   namespaces; and names where a word of two letters or more that begins with a capital and an <c>s</c> follows the
    ///   abbreviation.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - The plural is one word, with its <c>s</c> in lower case. The longer word is whole, and takes its capital.
    /// </remarks>
    [Theory]
    [InlineData("DimLEDs", "dim LEDs")]
    [InlineData("OpenURLs", "open URLs")]
    [InlineData("LEDsInRow", "LEDs in row")]
    [InlineData("LEDs_lamp", "LEDs lamp")]
    [InlineData("LEDs4Lamp", "LEDs4 lamp")]
    [InlineData("LEDs::Dim", "LEDs: dim")]
    [InlineData("LEDIsland", "LED island")]
    [InlineData("LEDUse", "LED use")]
    public void Humanize_PluralOfAnAbbreviation_IsOneWord(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));

    /// <summary>
    /// A digit or another character stays in the word where it stands and begins no word.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names with digits after a word, inside one, after an abbreviation, and at the start, and a name with
    ///   a hyphen.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - No space before the digit or the hyphen. A capital after a digit begins a word.
    /// </remarks>
    [Theory]
    [InlineData("Row12", "row12")]
    [InlineData("Row12Seeds", "row12 seeds")]
    [InlineData("row12b", "row12b")]
    [InlineData("LED4Lamp", "LED4 lamp")]
    [InlineData("3Seeds", "3 seeds")]
    [InlineData("Re-potPlant", "re-pot plant")]
    public void Humanize_DigitsAndOtherCharacters_StayInTheirWord(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));

    /// <summary>
    /// The phrase has no space at its ends, whatever the name begins or ends with.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty name, names of separators only, and names that begin and end with an underscore, a space,
    ///   or a separator of namespaces.
    ///
    /// Steps:
    /// - Make the phrase of each name.
    ///
    /// Expected:
    /// - The words alone, or an empty text when there is none. A separator with no word before it is a colon.
    /// </remarks>
    [Theory]
    [InlineData("", "")]
    [InlineData("__", "")]
    [InlineData("_Water_", "water")]
    [InlineData(" Water ", "water")]
    [InlineData("garden::", "garden:")]
    [InlineData("::Water", ": water")]
    public void Humanize_SeparatorsAtTheEnds_LeaveNoSpace(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));
}
