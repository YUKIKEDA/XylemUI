using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection.Metadata;

namespace XylemUI;

/// <summary>
/// What the code that XylemUI's generator writes calls in place of <see cref="Signal.Create{T}"/> and
/// <see cref="Signal.CreateList{T, TKey}"/> (design §2.13, "ホットリロード", row H1a): while a hot reload rebuilds the windows, a
/// signal made where one was made before is that one, with its value. Not for apps to call.
/// </summary>
/// <remarks>
/// The generator gives each call a name (design §2.13, the table of call names); the scope it runs in and the number of the
/// signals of that name made there before complete the key. A call outside every keyed scope, or in an effect's scope, makes a new
/// signal and keeps nothing.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class KeptSignals
{
    /// <summary>
    /// The name of the feature switch. A NativeAOT publish sets it to false (<c>XylemUI.Core.targets</c>), so that the compiler
    /// takes <see cref="IsActive"/> as false and leaves out the keys and the tables.
    /// </summary>
    internal const string SwitchName = "XylemUI.HotReload.IsSupported";

    // Read on every call of the generated code, so a field and not the switch: the switch is a lookup in a table. The tests turn it
    // on and off (SetActive).
    private static bool s_active = AppContext.TryGetSwitch(SwitchName, out bool on) ? on : MetadataUpdater.IsSupported;

    /// <summary>
    /// Gets a value indicating whether signals are kept for a hot reload: when the runtime can apply updates
    /// (<see cref="MetadataUpdater.IsSupported"/>, a JIT run under <c>dotnet watch</c>), unless the switch says otherwise.
    /// </summary>
    [FeatureSwitchDefinition(SwitchName)]
    public static bool IsActive => s_active;

    /// <summary>
    /// Sets whether signals are kept, for the tests; the scopes made while it was off have no key.
    /// </summary>
    /// <param name="on">Whether signals are kept.</param>
    internal static void SetActive(bool on) => s_active = on;

    /// <summary>
    /// Returns the signal of the key, kept from the tree a hot reload rebuilds, or a new one that holds <paramref name="value"/>.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="call">The name the generator gave the call.</param>
    /// <param name="value">The first value of a new signal.</param>
    /// <param name="comparer">Decides whether a new value equals the current one; <see langword="null"/> for the default.</param>
    /// <returns>The signal.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Signal<T> Create<T>(string call, T value, IEqualityComparer<T>? comparer = null)
    {
        UiThread.VerifyAccess();
        if (HotReloadKeys.TakeKept(call, out HotReloadKeys.SignalKey key, out object? kept) && kept is Signal<T> same)
        {
            HotReloadKeys.Keep(key, same);
            return same;
        }

        var made = new Signal<T>(value, comparer);
        HotReloadKeys.Keep(key, made);
        return made;
    }

    /// <summary>
    /// Returns the list signal of the key, kept from the tree a hot reload rebuilds, or a new one that holds
    /// <paramref name="items"/>.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <param name="call">The name the generator gave the call.</param>
    /// <param name="items">The first items of a new list signal.</param>
    /// <param name="key">Returns an item's key.</param>
    /// <returns>The list signal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or two of <paramref name="items"/> have equal keys.</exception>
    [UiThreadOnly]
    public static ListSignal<T, TKey> CreateList<T, TKey>(string call, ReadOnlySpan<T> items, Func<T, TKey> key)
        where TKey : notnull
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(key);
        if (HotReloadKeys.TakeKept(call, out HotReloadKeys.SignalKey signalKey, out object? kept) && kept is ListSignal<T, TKey> same)
        {
            HotReloadKeys.Keep(signalKey, same);
            return same;
        }

        var made = new ListSignal<T, TKey>(items, key);
        HotReloadKeys.Keep(signalKey, made);
        return made;
    }
}
