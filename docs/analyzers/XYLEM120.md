# XYLEM120: An effect, a cleanup, or an element is made after an await

Severity: Warning. Design: `docs/design/02-architecture.md` §2.2, "Analyzers"; §2.3.

## What it reports

In an async method, an async lambda, or an async local function, a call written after the first `await` of one of these:

- `Effect.Create`
- `Scope.OnCleanup`
- a function that makes an element: a static method that returns `Element` and is not an extension method (the functions of
  `Elements`, the primitives' `Button`, an app's own)

```csharp
async Task OpenAsync()
{
    await LoadAsync();
    Effect.Create(() => title.Set(name.Get())); // XYLEM120: no scope owns it
}
```

The current scope lasts only while a call runs, and the continuation after an `await` has none. There `Scope.OnCleanup` and the
functions that make elements throw `InvalidOperationException`, and `Effect.Create` makes an effect that no scope owns, which stays
after the view is gone.

Run the code in a lambda given to `Scope.Run` with the scope it belongs to, or set a signal and let the view react to it.

"After the first `await`" is the order in which the code runs as it is written: the operand of an `await` comes before it, the
body of an `await foreach` comes after it, and a call whose argument holds the `await` comes after it too, since a call runs
after its arguments (`Text(await LoadTitleAsync())` makes the text in the continuation). An `await using` awaits `DisposeAsync`
where the resource ends: what is written after an `await using (...) { }` statement, or after the block that holds an
`await using var` declaration, comes after it.

## What it reports that does not fail

- A call after an `await using` whose `DisposeAsync` completes at once (returns a completed `ValueTask`): no continuation runs,
  as after any `await` that completes at once.
- A call in a later `case` of a `switch` whose earlier `case` holds an `await using var` declaration: the end of that `case` is
  where the resource ends, and a later `case` is written after it.

## What it does not see

- A call inside a lambda or a local function, a lambda given to `Scope.Run` included: it runs when it is called, in its caller's
  scope. An async lambda or local function is checked as a function of its own.
- A call in a loop written before the `await` (from the second time round, it runs after the `await`).
- A call inside another method.
- An extension method that needs a scope (`For`, `Popup`, `Menu`, `Background` with an `IReadOnlySignal<T>`, and others).

## How to suppress it

- `#pragma warning disable XYLEM120` and `#pragma warning restore XYLEM120` around the call, with the reason in a comment.
- `[SuppressMessage("XylemUI", "XYLEM120", Justification = "...")]` on the member.
- In `.editorconfig`: `dotnet_diagnostic.XYLEM120.severity = none`.
