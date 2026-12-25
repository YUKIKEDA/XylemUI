namespace XylemUI.Primitives;

/// <summary>
/// What a part of a line of code is (design §13.1, "文書とコードの表示", "色分け"), which a <see cref="LineTokenizer"/> tells and the
/// theme gives a color.
/// </summary>
internal enum TokenKind : byte
{
    /// <summary>Text of no other kind, which a tokenizer need not write.</summary>
    Text,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>A word of the language.</summary>
    Keyword,

    /// <summary>A string or a character.</summary>
    String,

    /// <summary>An escape in a string.</summary>
    Escape,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A constant, the language's own (<c>null</c>, <c>true</c>) among them.</summary>
    Constant,

    /// <summary>The name of a type.</summary>
    Type,

    /// <summary>The name of a function.</summary>
    Function,

    /// <summary>The name of a variable or a parameter.</summary>
    Variable,

    /// <summary>The name of a property or a field.</summary>
    Property,

    /// <summary>An operator.</summary>
    Operator,

    /// <summary>A bracket or a separator.</summary>
    Punctuation,

    /// <summary>A tag of a markup language.</summary>
    Tag,

    /// <summary>The name of a tag's attribute.</summary>
    Attribute,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>Emphasized text.</summary>
    Emphasis,

    /// <summary>A link.</summary>
    Link,

    /// <summary>A line that a difference adds.</summary>
    Inserted,

    /// <summary>A line that a difference takes away.</summary>
    Deleted,

    /// <summary>Text the language does not take.</summary>
    Invalid,
}
