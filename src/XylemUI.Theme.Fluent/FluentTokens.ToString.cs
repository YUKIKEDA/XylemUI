// The tool writes FluentTokens.g.cs, so the ToString of the token records is written here, beside it.
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <content>
/// The text of <see cref="FluentColors"/>.
/// </content>
public sealed partial record FluentColors
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentColors";
        }

        var text = RecordText.Begin("FluentColors");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The text of <see cref="FluentSpacing"/>.
/// </content>
public sealed partial record FluentSpacing
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentSpacing";
        }

        var text = RecordText.Begin("FluentSpacing");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The text of <see cref="FluentStrokeWidths"/>.
/// </content>
public sealed partial record FluentStrokeWidths
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentStrokeWidths";
        }

        var text = RecordText.Begin("FluentStrokeWidths");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The text of <see cref="FluentRadii"/>.
/// </content>
public sealed partial record FluentRadii
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentRadii";
        }

        var text = RecordText.Begin("FluentRadii");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The text of <see cref="FluentTypography"/>.
/// </content>
public sealed partial record FluentTypography
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentTypography";
        }

        var text = RecordText.Begin("FluentTypography");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The text of <see cref="FluentShadows"/>.
/// </content>
public sealed partial record FluentShadows
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentShadows";
        }

        var text = RecordText.Begin("FluentShadows");
        return RecordText.End(text, PrintMembers(text));
    }
}
