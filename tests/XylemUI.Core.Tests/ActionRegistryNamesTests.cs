using XylemUI.Testing;
using XylemUI.TestSupport;

namespace XylemUI.Tests;

// The names of the registry read beside other threads in it (Issue #1781): a read of the made list takes no lock. The tests
// start the other threads themselves and run beside no other test of the project (Issue #1891): a name that another class's
// test or a loading assembly registers would make the list again, so that a read waits for the lock or allocates.
[Collection(ActionNamesGroup.Name)]
public sealed class ActionRegistryNamesTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Reading the made list returns it while another thread holds the registry's lock, and allocates nothing (Issue #1781).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of names is made. Another thread holds the registry's lock until this one tells it to let go, or for 10 seconds.
    ///
    /// Steps:
    /// - Read the names; read them 1,000 times under the Zero-Alloc check; tell the other thread to let go.
    ///
    /// Expected:
    /// - The reads return the made list while the other thread still holds the lock, and allocate nothing. Before the change a read
    ///   waited for the lock, and returned only when the other thread let go after the 10 seconds.
    /// </remarks>
    [Fact]
    public void Names_WhileAnotherThreadHoldsTheLock_ReturnsTheMadeList()
    {
        IReadOnlyList<string> made = ActionRegistry.Names;
        using var holding = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        bool held = false;
        var holder = new Thread(() =>
        {
            lock (ActionRegistry.Gate)
            {
                Volatile.Write(ref held, true);
                holding.Set();
                _ = letGo.Wait(Patience);
                Volatile.Write(ref held, false);
            }
        })
        {
            IsBackground = true,
        };
        holder.Start();
        Assert.True(holding.Wait(Patience, TestContext.Current.CancellationToken));

        IReadOnlyList<string> read = ActionRegistry.Names;
        bool heldAfterRead = Volatile.Read(ref held);
        _ = PerformanceAssert.DoesNotAllocate(1_000, static run => _ = ActionRegistry.Names);
        bool heldAfterReads = Volatile.Read(ref held);
        letGo.Set();
        holder.Join();

        Assert.Same(made, read);
        Assert.Equal((true, true), (heldAfterRead, heldAfterReads));
    }

    /// <summary>
    /// Reading the made list allocates nothing while another thread takes and lets go of the registry's lock in a loop (Issue
    /// #1781: a first wait on the lock makes its wait event).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of names is made. Another thread looks up a name that no action has, in a loop, until this one stops it.
    ///
    /// Steps:
    /// - Read the names 1,000 times under the Zero-Alloc check; stop the other thread.
    ///
    /// Expected:
    /// - The reads allocate nothing, and the other thread looked up at least once.
    /// </remarks>
    [Fact]
    public void Names_WhileAnotherThreadFightsForTheLock_AllocatesNothing()
    {
        _ = ActionRegistry.Names;
        using var started = new ManualResetEventSlim();
        bool stop = false;
        long lookups = 0;
        var fighter = new Thread(() =>
        {
            started.Set();
            while (!Volatile.Read(ref stop))
            {
                _ = ActionRegistry.TryCreate("test::issue1781::none", out _);
                lookups++;
            }
        })
        {
            IsBackground = true,
        };
        fighter.Start();
        Assert.True(started.Wait(Patience, TestContext.Current.CancellationToken));

        _ = PerformanceAssert.DoesNotAllocate(1_000, static run => _ = ActionRegistry.Names);
        Volatile.Write(ref stop, true);
        fighter.Join();

        Assert.True(lookups > 0);
    }

    /// <summary>
    /// A registration of a new name on another thread still leads to a new list that holds it, and the list read before keeps its
    /// names (Issue #1781: the read of the made list takes no lock).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of names is made.
    ///
    /// Steps:
    /// - Register <c>Later</c> under a new name on another thread and wait for it; read the names.
    ///
    /// Expected:
    /// - Another list, which holds the new name; the list read before does not.
    /// </remarks>
    [Fact]
    public void Names_AfterARegistrationOnAnotherThread_IsANewListWithTheName()
    {
        IReadOnlyList<string> before = ActionRegistry.Names;
        var registrar = new Thread(static () => ActionRegistry.Register("test::issue1781::later", typeof(Later), static () => new Later()));
        registrar.Start();
        registrar.Join();

        IReadOnlyList<string> after = ActionRegistry.Names;

        Assert.NotSame(before, after);
        Assert.Contains("test::issue1781::later", after);
        Assert.DoesNotContain("test::issue1781::later", before);
    }

    private sealed class Later : IAction;
}
