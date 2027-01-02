using System.Collections.Concurrent;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// A UI thread's queue that runs when a test says.
/// </summary>
internal sealed class QueueContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posts = new();

    public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

    public void Drain()
    {
        while (_posts.TryDequeue(out (SendOrPostCallback Callback, object? State) post))
        {
            post.Callback(post.State);
        }
    }

    // Runs with this as the current context.
    public void Run(Action body)
    {
        SynchronizationContext? before = Current;
        SetSynchronizationContext(this);
        try
        {
            body();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }
}
