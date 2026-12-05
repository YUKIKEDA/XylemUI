using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An exception that the framework caught and went on from, as <see cref="ErrorReporting.Handler"/> receives it (design §2.2.2,
/// "未処理の例外の行き先").
/// </summary>
/// <param name="Exception">The exception.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="Owner">
/// The name of the effect that threw, or of the scope that owns the handler, the receiver, or the part that threw (the name
/// <see cref="ScopeTracker"/> shows); <see langword="null"/> when the source has none.
/// </param>
public readonly record struct ErrorReport(Exception Exception, ExceptionSource Source, string? Owner)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ErrorReport";
        }

        var text = RecordText.Begin("ErrorReport");
        return RecordText.End(text, PrintMembers(text));
    }
}
