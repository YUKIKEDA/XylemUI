using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A line of the app's code.
/// </summary>
/// <param name="Method">The type and the method, as <c>App.Counter</c>.</param>
/// <param name="File">The full path of the file as the build wrote it, or <see langword="null"/> without the app's symbols.</param>
/// <param name="Line">The line, from 1; 0 without a file.</param>
/// <param name="Id">What the generator calls a line that makes a part: the member that has it, the method it calls, and its order there, which
/// a hot reload that moves the line leaves as it is. <see langword="null"/> for a line that was read from a stack.</param>
internal sealed record ChangePlace(string Method, string? File, int Line, string? Id = null)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ChangePlace";
        }

        var text = RecordText.Begin("ChangePlace");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the name of a method as its code has it: <c>App.Load</c> for what the compiler makes of a lambda, a local function, or an
    /// asynchronous method in <c>Load</c>.
    /// </summary>
    /// <param name="type">The name of the type that has the method.</param>
    /// <param name="method">The name of the method.</param>
    /// <returns>The type and the method.</returns>
    public static string NameOf(string type, string method)
    {
        int made = type.IndexOf("+<", StringComparison.Ordinal);
        string inner = method;
        if (made >= 0)
        {
            inner = method.StartsWith('<') ? method : type[(made + 1)..];
            type = type[..made];
        }

        // "<Load>b__0", "<Load>g__Next|3_0", "<Load>d__3"
        int end = inner.IndexOf('>', StringComparison.Ordinal);
        inner = inner.StartsWith('<') && end > 1 ? inner[1..end] : inner;
        type = type.Replace('+', '.');
        return type.Length == 0 ? inner : type + "." + inner;
    }
}
