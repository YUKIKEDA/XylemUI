# XYLEM140: An override of a message of a dictionary overrides one of its two forms

Severity: Error. Design: `docs/design/04-text.md` §4.11, "書き手の版を上書きする時" and "部品の文言", "差し替え".

## What it reports

A class that overrides one form of a message of a generated dictionary of messages and not the other. A message with
placeholders has two forms: the string form returns a `string`, and the writer form writes the text into a `NodeTextWriter`. A
part reads one or the other: a label writes with the writer form, so that the frame path makes no string. A class that overrides
one form shows the dictionary's text where the part reads the other.

```csharp
public sealed class MyStrings(LocaleData tables) : AppStringsJa(tables)
{
    public override string Greeting(string name) => "ようこそ、" + name;   // XYLEM140: the writer form is not overridden
}
```

Override both:

```csharp
public sealed class MyStrings(LocaleData tables) : AppStringsJa(tables)
{
    public override string Greeting(string name) => "ようこそ、" + name;

    public override void Greeting(ref NodeTextWriter writer, string name)
    {
        writer.Write("ようこそ、");
        writer.Write(name);
    }
}
```

The rule finds a dictionary's base by the attribute the generator puts on it,
`[GeneratedCode("XylemUI.Generators", ...)]`, in the app's compilation or in a referenced assembly (`PrimitiveStrings`). The class
may derive from the base or from a locale's class (`PrimitiveStringsJa`). A message without placeholders is a property and has one
form. A method is a form of a message only when the base declares the other form beside it: the string form returns a `string`, and
the writer form returns nothing and takes a `NodeTextWriter` by `ref` first, then as many arguments. A virtual method the app adds
to the dictionary's partial class is no message, and its override is not reported.

## What it does not see

- A form overridden by one of the class's own bases: each class is judged alone. A class that derives from an app's class that
  overrides both forms, and overrides one again, is reported.

There is no code fix: the rule cannot write the other form's text, and a body that calls the overridden form would make a string
on the frame path.

## How to suppress it

- `#pragma warning disable XYLEM140` and `#pragma warning restore XYLEM140` around the member, with the reason in a comment.
- `[SuppressMessage("XylemUI", "XYLEM140", Justification = "...")]` on the member.
- In `.editorconfig`: `dotnet_diagnostic.XYLEM140.severity = none`.
