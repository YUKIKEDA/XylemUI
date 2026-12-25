namespace Gallery;

/// <summary>
/// The code of a sample as the card shows it (design §13.3, "ソースコード"): the body of the sample's method, cut out of its file,
/// which the build puts into the assembly, with the indent of the body taken off. No text is written by hand.
/// </summary>
internal static class SampleSource
{
    /// <summary>
    /// Returns the body of a sample's method.
    /// </summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The lines between the method's braces, without their common indent.</returns>
    /// <exception cref="InvalidOperationException">The file is not in the assembly, or holds no block body of that method.</exception>
    public static string Of(GallerySample sample)
    {
        using Stream stream =
            typeof(SampleSource).Assembly.GetManifestResourceStream("Samples/" + sample.File)
            ?? throw new InvalidOperationException($"The sample file {sample.File} is not in the Gallery's assembly.");
        using var reader = new StreamReader(stream);
        string[] lines = reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n');
        return Body(lines, sample.Method) ?? throw new InvalidOperationException($"{sample.File} holds no block body of {sample.Method}.");
    }

    // The lines between the line after the method's signature that holds its opening brace and the closing brace at the same indent.
    private static string? Body(string[] lines, string method)
    {
        string signature = " " + method + "()";
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains(signature, StringComparison.Ordinal) || i + 1 >= lines.Length || lines[i + 1].Trim() != "{")
            {
                continue;
            }

            string close = lines[i + 1].Replace("{", "}", StringComparison.Ordinal);
            int end = Array.IndexOf(lines, close, i + 2);
            if (end < 0)
            {
                return null;
            }

            string[] body = lines[(i + 2)..end];
            int indent = body.Where(static l => l.Trim().Length > 0).Min(static l => l.Length - l.TrimStart().Length);
            return string.Join('\n', body.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart()));
        }

        return null;
    }
}
