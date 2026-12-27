using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// The connection of an agent's recording, which stays open from <c>invalidations_start</c> to <c>invalidations_stop</c>: the app ends a
/// recording whose connection closes, so that none outlives the agent (design §12.6).
/// </summary>
internal sealed class KeptConnection : IAsyncDisposable
{
    // An agent may call two tools at once.
    private readonly SemaphoreSlim _turn = new(1);
    private AppConnection? _connection;

    /// <summary>
    /// Starts a recording. One that goes on ends first, and what it has is lost.
    /// </summary>
    /// <param name="connect">Connects to the app.</param>
    /// <param name="fields">Writes the fields of the request.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>The app's result.</returns>
    /// <exception cref="ToolException">The app does not record.</exception>
    public async Task<JsonElement> StartAsync(Func<Task<AppConnection>> connect, Action<Utf8JsonWriter> fields, CancellationToken cancellation)
    {
        await _turn.WaitAsync(cancellation);
        try
        {
            if (_connection is not null)
            {
                // Asked and not only closed: the app may see the end of a connection after the next request on another.
                try
                {
                    _ = await StopNowAsync(cancellation);
                }
                catch (ToolException)
                {
                    // That app is gone, and its recording with it.
                }
            }

            AppConnection connection = await connect();
            try
            {
                JsonElement result = await connection.AskAsync(AppCommand.StartInvalidations, fields, cancellation);
                _connection = connection;
                return result;
            }
            finally
            {
                if (_connection is null)
                {
                    await connection.DisposeAsync();
                }
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>
    /// Ends the recording.
    /// </summary>
    /// <param name="cancellation">Stops the wait.</param>
    /// <returns>The app's result.</returns>
    /// <exception cref="ToolException">None was started, or the app is gone.</exception>
    public async Task<JsonElement> StopAsync(CancellationToken cancellation)
    {
        await _turn.WaitAsync(cancellation);
        try
        {
            return await StopNowAsync(cancellation);
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _turn.Dispose();
    }

    private async Task<JsonElement> StopNowAsync(CancellationToken cancellation)
    {
        await using AppConnection connection = _connection
            ?? throw new ToolException(ExitCode.Failed, "failed", "No recording goes on; " + AppCommand.StartInvalidations + " starts one.");
        _connection = null;
        return await connection.AskAsync(AppCommand.StopInvalidations, static _ => { }, cancellation);
    }
}
