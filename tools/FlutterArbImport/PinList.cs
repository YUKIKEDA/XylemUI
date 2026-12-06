using System.Security.Cryptography;

namespace XylemUI.Tools.FlutterArbImport;

/// <summary>
/// The files of Flutter that flutter-l10n.lock pins (design §4.11, "取り込みの道具"): the commit they are taken from, and the SHA-256
/// of each file with its path in Flutter's repository.
/// </summary>
internal sealed class PinList
{
    private PinList(string commit, IReadOnlyList<(string Path, string Sha256)> files)
    {
        Commit = commit;
        Files = files;
    }

    /// <summary>
    /// Gets the commit of Flutter, in full.
    /// </summary>
    public string Commit { get; }

    /// <summary>
    /// Gets each pinned file: its path in Flutter's repository and its SHA-256 in lower case, in the order of the list.
    /// </summary>
    public IReadOnlyList<(string Path, string Sha256)> Files { get; }

    /// <summary>
    /// Reads a pin list. A line that starts with # is a comment.
    /// </summary>
    /// <param name="path">The list.</param>
    /// <returns>The pins.</returns>
    /// <exception cref="InvalidDataException">The list has no commit line, a line of another shape, or no file.</exception>
    public static PinList Read(string path)
    {
        string? commit = null;
        var files = new List<(string Path, string Sha256)>();
        foreach (string line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2)
            {
                throw new InvalidDataException(path + " has a line of " + fields.Length + " fields, not 2: " + line);
            }

            if (fields[0] == "commit")
            {
                commit = fields[1];
            }
            else
            {
                files.Add((fields[1], fields[0].ToLowerInvariant()));
            }
        }

        if (commit is null || files.Count == 0)
        {
            throw new InvalidDataException(path + " has no commit line or no file.");
        }

        return new PinList(commit, files);
    }

    /// <summary>
    /// Returns a value indicating whether the bytes of a file have its pinned SHA-256.
    /// </summary>
    /// <param name="sha256">The pinned SHA-256.</param>
    /// <param name="bytes">The bytes of the file.</param>
    /// <returns><see langword="true"/> when the SHA-256 is the pinned one.</returns>
    public static bool Matches(string sha256, byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes)) == sha256;

    /// <summary>
    /// Stops the tool when the bytes of a file do not have its pinned SHA-256.
    /// </summary>
    /// <param name="path">The path of the file in Flutter's repository.</param>
    /// <param name="sha256">The pinned SHA-256.</param>
    /// <param name="bytes">The bytes of the file.</param>
    /// <exception cref="InvalidDataException">The SHA-256 differs.</exception>
    public static void Check(string path, string sha256, byte[] bytes)
    {
        string actual = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (actual != sha256)
        {
            throw new InvalidDataException(path + " has SHA-256 " + actual + ", not " + sha256 + " (flutter-l10n.lock).");
        }
    }
}
