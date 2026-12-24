using System.Net;
using System.Net.Http.Headers;
using XylemUI.Tools.FlutterArbImport;

namespace XylemUI.Primitives.Tests;

// The download of tools/FlutterArbImport (Issue #1837), which waits and asks again when the server refuses for the moment. The answers
// and the waits are the tests' own: nothing goes to the network, and no test waits.
public sealed class RetryingDownloadTests
{
    private static readonly Uri Url = new("https://example.invalid/material_ja.arb");
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    private readonly List<double> _waits = [];
    private string _log = string.Empty;
    private int _requests;

    /// <summary>
    /// After a 429 the download waits for the time of its <c>Retry-After</c>, given in seconds or as a date, and asks again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Answers in this order: 429 with Retry-After 7, 429 with Retry-After at 30 seconds after the answer's Date, the file.
    ///
    /// Steps:
    /// - Download the file.
    ///
    /// Expected:
    /// - The file's bytes after three requests, with waits of 7 and 30 seconds, and the log names the 429.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task TooManyRequests_WaitsForRetryAfter()
    {
        byte[] bytes = await Get(
            static () => Refusal(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromSeconds(7))),
            static () => Refusal(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(Now.AddSeconds(30))),
            File
        );

        Assert.Equal([1, 2, 3], bytes);
        Assert.Equal([7, 30], _waits);
        Assert.Equal(3, _requests);
        Assert.Contains("429", _log, StringComparison.Ordinal);
    }

    /// <summary>
    /// Without a <c>Retry-After</c> the waits grow, for a server's error, a refused connection, and a timeout alike.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Answers in this order: 503, a connection that fails, HttpClient's timeout, 429 with Retry-After 0, the file.
    ///
    /// Steps:
    /// - Download the file.
    ///
    /// Expected:
    /// - The file's bytes at the fifth request, with waits of 10, 20, 40, and 80 seconds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task PassingFailures_WithoutRetryAfter_WaitLongerEachTime()
    {
        byte[] bytes = await Get(
            static () => Refusal(HttpStatusCode.ServiceUnavailable, null),
            static () => throw new HttpRequestException("Connection refused"),
            static () => throw new TaskCanceledException("Timed out", new TimeoutException()),
            static () => Refusal(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.Zero)),
            File
        );

        Assert.Equal([1, 2, 3], bytes);
        Assert.Equal([10, 20, 40, 80], _waits);
    }

    /// <summary>
    /// A server that refuses every request ends the download at the last try, with the error the tool prints.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every answer is 429 without Retry-After.
    ///
    /// Steps:
    /// - Download the file.
    ///
    /// Expected:
    /// - InvalidDataException that names the URL and the 429, after five requests and four waits.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task EveryTryRefused_Throws()
    {
        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            Get(static () => Refusal(HttpStatusCode.TooManyRequests, null))
        );

        Assert.Contains(Url.ToString(), exception.Message, StringComparison.Ordinal);
        Assert.Contains("429", exception.Message, StringComparison.Ordinal);
        Assert.Equal(RetryingDownload.Tries, _requests);
        Assert.Equal(RetryingDownload.Tries - 1, _waits.Count);
    }

    /// <summary>
    /// A file that is not there, and a server that asks for a wait longer than the tool does, end the download at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every answer is a 404, or a 429 with Retry-After 301.
    ///
    /// Steps:
    /// - Download the file.
    ///
    /// Expected:
    /// - InvalidDataException after one request, without a wait.
    /// </remarks>
    /// <param name="status">The status of the answer.</param>
    /// <param name="retryAfter">The seconds of its Retry-After, or 0 for none.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData(HttpStatusCode.NotFound, 0)]
    [InlineData(HttpStatusCode.TooManyRequests, 301)]
    public async Task FailureThatNoWaitEnds_ThrowsAtOnce(HttpStatusCode status, int retryAfter)
    {
        _ = await Assert.ThrowsAsync<InvalidDataException>(() =>
            Get(() => Refusal(status, retryAfter > 0 ? new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfter)) : null))
        );

        Assert.Equal(1, _requests);
        Assert.Empty(_waits);
    }

    private static HttpResponseMessage File() => new(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };

    private static HttpResponseMessage Refusal(HttpStatusCode status, RetryConditionHeaderValue? retryAfter)
    {
        var response = new HttpResponseMessage(status);
        response.Headers.Date = Now;
        response.Headers.RetryAfter = retryAfter;
        return response;
    }

    // Downloads with the answers in their order, the last one again for every request after it.
    private async Task<byte[]> Get(params Func<HttpResponseMessage>[] answers)
    {
        using var client = new HttpClient(new Server(() => answers[Math.Min(_requests++, answers.Length - 1)]()));
        using var log = new StringWriter();
        byte[] bytes = await RetryingDownload.Get(
            client,
            Url,
            time =>
            {
                _waits.Add(time.TotalSeconds);
                return Task.CompletedTask;
            },
            log
        );
        _log = log.ToString();
        return bytes;
    }

    private sealed class Server(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer());
    }
}
