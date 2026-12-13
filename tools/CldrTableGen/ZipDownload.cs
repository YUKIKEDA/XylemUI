using System.Security.Cryptography;

namespace XylemUI.Tools.CldrTableGen;

/// <summary>
/// Tries the URLs of the cldr-json line in turn, as vendor/build.ps1 does, until one gives the zip with the lock's SHA-256 (design
/// §4.11, "How the tables are made"). The tests of the generator link this file and give it a fetch of their own, so that a timeout
/// is tried without the network (PR #925's review).
/// </summary>
internal static class ZipDownload
{
    /// <summary>
    /// Fetches each URL in turn and returns the first bytes that match. A URL whose request fails, times out, or gives other bytes is
    /// written to the log, and the next one is tried.
    /// </summary>
    /// <param name="urls">The URLs, in the order to try them.</param>
    /// <param name="fetch">Fetches the bytes of a URL, as <see cref="HttpClient.GetByteArrayAsync(Uri)"/> does.</param>
    /// <param name="matches">Returns whether bytes are the zip of the lock.</param>
    /// <param name="log">Where each try is written.</param>
    /// <returns>The bytes of the first URL that matched, or <see langword="null"/> when none did.</returns>
    /// <exception cref="TaskCanceledException">A request was cancelled by anything but its timeout.</exception>
    public static async Task<byte[]?> FirstMatching(
        IEnumerable<string> urls,
        Func<Uri, Task<byte[]>> fetch,
        Func<byte[], bool> matches,
        TextWriter log
    )
    {
        foreach (string url in urls)
        {
            log.WriteLine("download " + url);
            byte[] bytes;
            try
            {
                bytes = await fetch(new Uri(url)).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                log.WriteLine("    failed: " + exception.Message);
                continue;
            }
            catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
            {
                // HttpClient's timeout (100 seconds by default) ends the request with a TaskCanceledException whose inner exception is
                // a TimeoutException: that is what the documentation of HttpClient.Timeout says for .NET 5 and later, not seen in a
                // run here. Nothing else cancels the request, so the next URL is tried.
                log.WriteLine("    timed out: " + exception.Message);
                continue;
            }

            if (matches(bytes))
            {
                return bytes;
            }

            log.WriteLine("    SHA-256 " + Convert.ToHexStringLower(SHA256.HashData(bytes)) + " is not the lock's");
        }

        return null;
    }
}
