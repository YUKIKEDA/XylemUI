// The tool writes FluentTokens.g.cs, so the ToString of the token records is written here, beside it.
namespace XylemUI.Theme.Fluent;

/// <content>
/// The text of <see cref="FluentColors"/>.
/// </content>
public sealed partial record FluentColors
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentColors</c>.</returns>
    public override string ToString() => nameof(FluentColors);
}

/// <content>
/// The text of <see cref="FluentSpacing"/>.
/// </content>
public sealed partial record FluentSpacing
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentSpacing</c>.</returns>
    public override string ToString() => nameof(FluentSpacing);
}

/// <content>
/// The text of <see cref="FluentStrokeWidths"/>.
/// </content>
public sealed partial record FluentStrokeWidths
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentStrokeWidths</c>.</returns>
    public override string ToString() => nameof(FluentStrokeWidths);
}

/// <content>
/// The text of <see cref="FluentRadii"/>.
/// </content>
public sealed partial record FluentRadii
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentRadii</c>.</returns>
    public override string ToString() => nameof(FluentRadii);
}

/// <content>
/// The text of <see cref="FluentTypography"/>.
/// </content>
public sealed partial record FluentTypography
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentTypography</c>.</returns>
    public override string ToString() => nameof(FluentTypography);
}

/// <content>
/// The text of <see cref="FluentShadows"/>.
/// </content>
public sealed partial record FluentShadows
{
    /// <summary>
    /// Returns the type's name, not its values (design §13.2, "値の型の文字列").
    /// </summary>
    /// <returns><c>FluentShadows</c>.</returns>
    public override string ToString() => nameof(FluentShadows);
}
