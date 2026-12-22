using System.Security.Cryptography;

namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// A file of data that a line of vendor/versions.lock pins: its version, its SHA-256, and the URLs to download it from.
/// </summary>
/// <param name="Name">The name the line begins with.</param>
/// <param name="Version">The version.</param>
/// <param name="Sha256">The SHA-256, in lower case.</param>
/// <param name="Urls">The URLs, to be tried in order.</param>
internal sealed record PinnedFile(string Name, string Version, string Sha256, IReadOnlyList<string> Urls)
{
    /// <summary>
    /// Reads the line of a name in a lock file.
    /// </summary>
    /// <param name="path">The lock file.</param>
    /// <param name="name">The name.</param>
    /// <returns>What the line pins.</returns>
    /// <exception cref="InvalidDataException">The file has no line of the name.</exception>
    public static PinnedFile Read(string path, string name)
    {
        foreach (string line in File.ReadLines(path))
        {
            string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 4 && fields[0] == name)
            {
                return new PinnedFile(name, fields[1], fields[2].ToLowerInvariant(), fields[3..]);
            }
        }

        throw new InvalidDataException(path + " has no " + name + " line.");
    }

    /// <summary>
    /// Returns the bytes of the file: from a path when one is given, else from the cache, which the first run downloads it into.
    /// </summary>
    /// <param name="path">The file to read in place of the download, or <see langword="null"/>.</param>
    /// <param name="cache">The path of the file in the cache.</param>
    /// <returns>The bytes, whose SHA-256 is the pinned one.</returns>
    /// <exception cref="InvalidDataException">The file at the path has another SHA-256, or no URL gave the pinned one.</exception>
    public async Task<byte[]> Load(string? path, string cache)
    {
        if (path is not null)
        {
            byte[] given = await File.ReadAllBytesAsync(path);
            string actual = Hash(given);
            return actual == Sha256
                ? given
                : throw new InvalidDataException(path + " has SHA-256 " + actual + ", not " + Sha256 + " (the " + Name + " line).");
        }

        if (File.Exists(cache))
        {
            byte[] cached = await File.ReadAllBytesAsync(cache);
            if (Hash(cached) == Sha256)
            {
                return cached;
            }
        }

        using var client = new HttpClient();
        foreach (string url in Urls)
        {
            Console.WriteLine("download " + url);
            try
            {
                byte[] bytes = await client.GetByteArrayAsync(new Uri(url));
                if (Hash(bytes) == Sha256)
                {
                    _ = Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
                    await File.WriteAllBytesAsync(cache, bytes);
                    return bytes;
                }

                Console.WriteLine("    its SHA-256 is not the lock's");
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                Console.WriteLine("    failed: " + exception.Message);
            }
        }

        throw new InvalidDataException("No URL of the " + Name + " line gave the file with its SHA-256.");
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
