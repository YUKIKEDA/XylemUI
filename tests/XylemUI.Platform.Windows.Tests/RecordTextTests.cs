namespace XylemUI.Platform.Windows.Tests;

/// <summary>
/// The records of XylemUI.Platform.Windows have the ToString of design §0.1 ("record の文字").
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
    /// - The assembly XylemUI.Platform.Windows.
    ///
    /// Steps:
    /// - Run <see cref="RecordTextChecks.Check"/> on it.
    ///
    /// Expected:
    /// - No record has the compiler's ToString, each value text starts with the type's name and an opening brace, each text with
    ///   the switch off is the type's name, and RecordText.IsEnabled has its FeatureSwitchDefinition.
    /// </remarks>
    [Fact]
    public void EveryRecord_WritesItsValuesOrItsName() => RecordTextChecks.Check(typeof(Win32Host).Assembly, []);
}
