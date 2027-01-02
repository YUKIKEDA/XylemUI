using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace XylemUI;

/// <summary>
/// Throws the engine's exceptions from methods that are never inlined, so that the callers stay small (.cursor/rules/perf.mdc).
/// </summary>
internal static class ThrowHelper
{
    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> for an element that is no node.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowElementIsNoNode() => throw new InvalidOperationException("The element is no node (default).");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> for a call from a thread that is not the UI thread.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotOnUiThread() =>
        throw new InvalidOperationException(
            UiThread.IsInitialized
                ? "This API can only be called on the UI thread."
                : "This API can only be called on the UI thread, and no UI thread has been initialized."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a thread tries to become the UI thread and another thread already is.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowUiThreadAlreadyInitialized() => throw new InvalidOperationException("Another thread is already the UI thread.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a computed is read while it computes its own value.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowComputedReadsItself() =>
        throw new InvalidOperationException("A computed value was read while it computes its own value.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a signal is set while a computed computes.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowSetInsideComputed() =>
        throw new InvalidOperationException("A signal was set while a computed value computes; a computed value has no side effects.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a cleanup is registered with no current scope.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNoCurrentScope() =>
        throw new InvalidOperationException("A cleanup was registered with no current scope; register it inside Scope.Create or an effect.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a scope, an effect, or a cleanup is made while a computed computes.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowScopeInsideComputed() =>
        throw new InvalidOperationException(
            "A scope, an effect, or a cleanup was made while a computed value computes; a computed value has no side effects."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a scope, an effect, or a computed value is disposed while a computed
    /// computes.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowDisposeInsideComputed() =>
        throw new InvalidOperationException(
            "A scope, an effect, or a computed value was disposed while a computed value computes; a computed value has no side effects."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a cleanup is registered with a scope that is being disposed.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowCleanupWhileDisposing() =>
        throw new InvalidOperationException("A cleanup was registered with a scope that is being disposed; that scope runs no more cleanups.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a context is looked up while a computed computes.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowContextInsideComputed() =>
        throw new InvalidOperationException(
            "A context was looked up while a computed value computes; look it up where the computed value is made and read the result inside."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a context is looked up with no current scope.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowContextWithNoScope() =>
        throw new InvalidOperationException(
            "A context was looked up with no current scope; keep Scope.Current before an await and look it up inside Scope.Run."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a context has neither a provided value nor a default.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowContextHasNoValue() =>
        throw new InvalidOperationException("No value is provided for the context, and the context has no default value.");

    /// <summary>
    /// Throws <see cref="ArgumentException"/> when a <see cref="UiMessage"/> is posted as a type that is not its own.
    /// </summary>
    /// <param name="parameterName">The name of the message's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowMessagePostedAsBaseType(string parameterName) =>
        throw new ArgumentException(
            "A message is posted as its own type, which chooses its receivers; this one was posted as a base type.",
            parameterName
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when <see cref="UiDispatcher.Current"/> is read before a host set it.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNoCurrentDispatcher() =>
        throw new InvalidOperationException(
            "No UI dispatcher is set: a host sets UiDispatcher.Current when it starts (XylemApp.Run, or HeadlessSession's UI thread)."
        );

    /// <summary>
    /// Throws <see cref="ObjectDisposedException"/> when a disposed computed is used.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowComputedDisposed() => throw new ObjectDisposedException(null, "The computed value was disposed.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when the process's root wrapper is set a second time.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRootWrapperAlreadySet() =>
        throw new InvalidOperationException(
            "The root wrapper of the windows is set once in a process; an app chooses one theme with one [assembly: WindowTheme]."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when the process's root wrapper is set after a window read it.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRootWrapperSetAfterAWindow() =>
        throw new InvalidOperationException(
            "The root wrapper of the windows is set before the first window opens, as the module initializer of [assembly: WindowTheme] does."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a wrapper calls the window's root function a second time.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRootCalledTwice() =>
        throw new InvalidOperationException("The root wrapper calls the window's root function once; this is the second call.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a window core is connected a second time.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowWindowCoreConnectedTwice() =>
        throw new InvalidOperationException("The window core is connected once; this is the second call.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a window core is mounted before it was connected.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowWindowCoreNotConnected() => throw new InvalidOperationException("The window core is mounted before it was connected.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a window core is mounted a second time.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowWindowCoreMountedTwice() =>
        throw new InvalidOperationException("The window core is mounted once; this is the second call.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a wrapper returned without calling the window's root function.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRootNotCalled() =>
        throw new InvalidOperationException("The root wrapper calls the window's root function once; it returned without calling it.");

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for an appearance of the OS whose high contrast and high-contrast colors disagree.
    /// </summary>
    /// <param name="parameterName">The name of the appearance's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowContrastColorsDisagree(string parameterName) =>
        throw new ArgumentException("The appearance has high-contrast colors exactly while its high contrast is on.", parameterName);

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for a currency code that is not in the form of ISO 4217.
    /// </summary>
    /// <param name="isoCode">The code.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotACurrencyCode(string isoCode) =>
        throw new ArgumentException("The currency code '" + isoCode + "' is not three upper-case ASCII letters (ISO 4217).", nameof(isoCode));

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for <see cref="NumberOptions"/> whose digits a format cannot show.
    /// </summary>
    /// <param name="parameterName">The name of the options' parameter.</param>
    /// <param name="message">The condition that failed.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNumberOptionOutOfRange(string parameterName, string message) =>
        throw new ArgumentOutOfRangeException(parameterName, message);

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when text is parsed with a format that has no parsing.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNumberParseNotSupported() => throw new InvalidOperationException("A compact format does not parse text.");

    /// <summary>
    /// Throws <see cref="OverflowException"/> when a rounded number is outside the range of <see cref="decimal"/>.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRoundedNumberOverflow() => throw new OverflowException("The number the format shows is outside the range of decimal.");

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for a skeleton that is not one of the date formats a <see cref="DateFormatter"/> takes.
    /// </summary>
    /// <param name="skeleton">The skeleton.</param>
    /// <param name="kind">What the skeleton had to be: "one of Flutter's 41 date skeletons", "one of the 28 date skeletons of
    /// Flutter's 41", or "one of the 13 time skeletons of Flutter's 41".</param>
    /// <param name="parameterName">The name of the skeleton's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotASkeleton(string skeleton, string kind, string parameterName) =>
        throw new ArgumentException("The skeleton '" + skeleton + "' is not " + kind + ".", parameterName);

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for a value whose type a date format does not take: a date for a format with time fields,
    /// a time for a format with date fields, or a value with no offset for a format with a time zone.
    /// </summary>
    /// <param name="message">The condition that failed.</param>
    /// <param name="parameterName">The name of the value's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowDateValueNotTaken(string message, string parameterName) => throw new ArgumentException(message, parameterName);

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a range is formatted with a date skeleton joined with a time skeleton,
    /// which CLDR's <c>intervalFormats</c> have no patterns for.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowJoinedFormatRange() =>
        throw new InvalidOperationException(
            "A date skeleton joined with a time skeleton does not format ranges; only a format of one skeleton (FromSkeleton) does."
        );

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when text is parsed with a date format that does not parse it: a date takes
    /// the format of <c>yMd</c>, and a date and a time the format of <c>yMd</c> joined with <c>jm</c>.
    /// </summary>
    /// <param name="message">The condition that failed.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowDateParseNotSupported(string message) => throw new InvalidOperationException(message);

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for a range whose start is after its end.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowRangeStartAfterEnd() => throw new ArgumentException("The range's start is after its end.", "start");

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for a window control's mark that is none of its values.
    /// </summary>
    /// <param name="area">The mark.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotAWindowControlArea(WindowControlArea area) =>
        throw new ArgumentOutOfRangeException(nameof(area), area, "The window control area is none of Drag, Minimize, Maximize, and Close.");

    /// <summary>
    /// Throws <see cref="ArgumentException"/> for popup options that are modal and not of the standard kind.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowModalNotStandard() =>
        throw new ArgumentException("Only a popup of the standard kind (PopupShowMode.Standard) can be modal.", "options");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a write would give two items of a list signal equal keys.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowDuplicateListKey() =>
        throw new InvalidOperationException("Two items of the list would have equal keys; the list is unchanged.");

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for an index or a count outside a list.
    /// </summary>
    /// <param name="parameterName">The name of the parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowIndexOutOfRange(string parameterName) =>
        throw new ArgumentOutOfRangeException(parameterName, "The index or the count is outside the list.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a list signal changed while an enumerator read it.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowListChangedDuringEnumeration() =>
        throw new InvalidOperationException("The list changed after the enumerator was made.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a node is put under a node of another window, whose scope the child's outlives
    /// or not (design §2.7, "今の窓").
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowChildOfAnotherWindow() =>
        throw new InvalidOperationException("A child is a node of the same window as its parent; a MovableContent goes from place to place.");

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for a coordinate, a radius, or an angle that is NaN or infinite.
    /// </summary>
    /// <param name="parameterName">The name of the parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotFinite(string parameterName) =>
        throw new ArgumentOutOfRangeException(parameterName, "The value is not a finite number.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a path's first command is not one that starts a contour.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNoContour() => throw new InvalidOperationException("The path has no contour yet; call MoveTo before this command.");

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a path that does not change would be written again.
    /// </summary>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowPathDoesNotChange() =>
        throw new InvalidOperationException(
            "A path made by Build, Parse, Combine, or Transform does not change; pass one made with the constructor of PathGeometry."
        );

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for a value that is not one of <see cref="PathOperation"/>'s.
    /// </summary>
    /// <param name="parameterName">The name of the caller's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotAPathOperation(string parameterName) =>
        throw new ArgumentOutOfRangeException(parameterName, "The operation is not Union, Intersect, Difference, or Xor.");

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for a transform a path's points cannot be moved by.
    /// </summary>
    /// <param name="parameterName">The name of the caller's parameter.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowTransformNotFinite(string parameterName) =>
        throw new ArgumentOutOfRangeException(
            parameterName,
            "The transform has an element that is not a finite number, or it moves a point of the path out of the range of a float."
        );

    /// <summary>
    /// Throws <see cref="ArgumentOutOfRangeException"/> for an arc with a point that is not a finite number.
    /// </summary>
    /// <param name="parameterName">The name of the caller's first radius.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowArcTooLarge(string parameterName) =>
        throw new ArgumentOutOfRangeException(parameterName, "The arc reaches past the largest finite coordinate.");

    /// <summary>
    /// Throws <see cref="FormatException"/> for a text that is not SVG path data.
    /// </summary>
    /// <param name="position">The index of the first character that is wrong.</param>
    [DoesNotReturn]
    [StackTraceHidden]
    internal static void ThrowNotPathData(int position) =>
        throw new FormatException($"The text is not SVG path data at position {position.ToString(CultureInfo.InvariantCulture)}.");
}
