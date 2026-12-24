using System.Net;

namespace XylemUI.Tools.FlutterArbImport;

/// <summary>
/// Downloads a file and asks again after a wait when the server refuses for the moment. In a run whose cache is empty the tool asks
/// raw.githubusercontent.com for every file of the list, and the server answers some runs with 429 (Issue #1837). The tests link this
/// file and give it answers and a wait of their own.
/// </summary>
internal static class RetryingDownload
{
    /// <summary>
    /// The number of requests for one file, the first included.
    /// </summary>
    public const int Tries = 5;

    /// <summary>
    /// The longest wait the tool does for a <c>Retry-After</c>. The gate's job has a time limit, so a longer one ends the download.
    /// </summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns the bytes of a URL. A 408, a 429, a 5xx, a timeout, and a request without an answer are tried again after the
    /// answer's <c>Retry-After</c>, or, without one, after 10, 20, 40, and 80 seconds.
    /// </summary>
    /// <param name="client">The client that sends the requests.</param>
    /// <param name="url">The URL.</param>
    /// <param name="wait">Waits for a time, as <see cref="Task.Delay(TimeSpan)"/> does.</param>
    /// <param name="log">Where each wait is written, with its reason.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The answer is another error, the last try failed, or the server asks for a wait longer
    /// than <see cref="LongestWait"/>.</exception>
    public static async Task<byte[]> Get(HttpClient client, Uri url, Func<TimeSpan, Task> wait, TextWriter log)
    {
        TimeSpan next = FirstWait;
        for (int attempt = 1; ; attempt++)
        {
            string failure;
            Exception? cause = null;
            TimeSpan? asked = null;
            bool passing = true;
            try
            {
                using HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }

                failure = (int)response.StatusCode + " (" + response.ReasonPhrase + ")";
                passing = response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                asked = RetryAfter(response);
            }
            catch (HttpRequestException exception)
            {
                failure = exception.Message;
                cause = exception;
            }
            catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
            {
                failure = exception.Message;
                cause = exception;
            }

            if (asked > LongestWait)
            {
                failure += ", Retry-After " + (int)asked.Value.TotalSeconds + " s";
                passing = false;
            }

            if (!passing || attempt == Tries)
            {
                throw new InvalidDataException("The download of " + url + " failed at try " + attempt + ": " + failure, cause);
            }

            TimeSpan time = asked ?? next;
            log.WriteLine("    failed: " + failure + "; try " + (attempt + 1) + " of " + Tries + " in " + Math.Ceiling(time.TotalSeconds) + " s");
            await wait(time).ConfigureAwait(false);
            next *= 2;
        }
    }

    // The wait of a Retry-After, which is a number of seconds or a date; null for a time that has passed, which gives no wait.
    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        TimeSpan? time = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - (response.Headers.Date ?? DateTimeOffset.UtcNow));
        return time > TimeSpan.Zero ? time : null;
    }
}
