namespace XylemUI.Primitives;

/// <content>
/// The page stack (design §13.1, "The page stack").
/// </content>
public static partial class Primitive
{
    // The page whose content runs: what GuardBack adds a guard to.
    private static readonly Context<PageGuards> PageOf = new();

    /// <summary>
    /// Makes a page stack (design §13.1, "The page stack"): a box that shows the last of its pages, on a <see cref="Stack"/> whose
    /// selected key is the last page's. A page is made the first time it is last, and kept after: while pages above it show, it is
    /// hidden and its scope paused, so that it shows again as it was. A page that leaves the list is taken out and its scope
    /// disposed, as a stack's child is. Going back takes the last page off the list and writes the list to
    /// <paramref name="pages"/>: Alt+Left and the browser's back key (<see cref="PageStackActions.GoBack"/>) from a node in the
    /// stack that has the focus, and the mouse's first extra button (<see cref="PointerButton.XButton1"/>) over the stack. A stack
    /// of one page, or none, cannot go back, and leaves them to the page stacks around it. A guard of the last page can stop it
    /// (<see cref="GuardBack"/>). There is no forward history. A page shown takes the focus, but the first, made with the stack:
    /// the node in it that had the focus last, else its first node that can. The stack has no look and no role of its own.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key, which tells the pages apart.</typeparam>
    /// <param name="pages">The pages, the first at the bottom; the stack writes it to go back.</param>
    /// <param name="key">The function that gives a page's key; the keys of the pages differ.</param>
    /// <param name="content">Makes a page's content from its signal, as a <see cref="Stack"/>'s child is made.</param>
    /// <param name="options">How the page shown changes; at once when <see langword="null"/>.</param>
    /// <returns>The stack's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element PageStack<T, TKey>(
        Signal<IReadOnlyList<T>> pages,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> content,
        PageStackOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(PageStack));
        return new PageStackState<T, TKey>(pages, key, options).Build(content);
    }

    /// <summary>
    /// Adds a guard to the page whose content runs (design §13.1, "The page stack", question 7; Flutter's <c>PopScope</c>): while
    /// <paramref name="canGoBack"/> is false, going back from that page, by a key, the mouse, or a back button, does not take it
    /// off, and calls <paramref name="blocked"/> instead. The guards of a page all have to let it go. The guard lasts as long as the
    /// current scope. The app's own writes to the pages are not guarded.
    /// </summary>
    /// <param name="canGoBack">Whether going back may take the page off now.</param>
    /// <param name="blocked">What is called when going back was asked and this guard stopped it.</param>
    /// <exception cref="InvalidOperationException">No page's content runs: the current scope is in no page stack's page.</exception>
    public static void GuardBack(IReadOnlySignal<bool> canGoBack, Action blocked)
    {
        ArgumentNullException.ThrowIfNull(canGoBack);
        ArgumentNullException.ThrowIfNull(blocked);
        RequireScope(nameof(GuardBack));
        if (!PageOf.TryUse(out PageGuards? page))
        {
            throw new InvalidOperationException("GuardBack is called in a page of a page stack; the current scope is in none.");
        }

        var guard = new BackGuard(canGoBack, blocked);
        page.Guards.Add(guard);
        Scope.OnCleanup(() => page.Guards.Remove(guard));
    }

    /// <summary>
    /// One page stack: its pages, the guards of each page made, and the stack it shows them on.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key.</typeparam>
    private sealed class PageStackState<T, TKey>(Signal<IReadOnlyList<T>> pages, Func<T, TKey> key, PageStackOptions? options)
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly Dictionary<TKey, PageGuards> _guards = [];

        public Element Build(Func<IReadOnlySignal<T>, Element> content)
        {
            IReadOnlySignal<TKey> last = Computed.Create(() =>
            {
                IReadOnlyList<T> list = pages.Get();
                return list.Count == 0 ? default! : key(list[^1]);
            });
            StackState<T, TKey> stack = StackState<T, TKey>.Create(
                pages,
                key,
                last,
                item => Page(item, content),
                options: null,
                motionOf: options is null ? null : MotionOf,
                focusOnEveryShow: true
            );
            return stack
                .Element.PartKeyContext(PrimitiveKeyBindings.PageStackContext)
                .OnActionsOf<PageStackActions.GoBack>(Act, _ => pages.Get().Count > 1)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down);
        }

        // A page's content, with its guards found by GuardBack.
        private Element Page(IReadOnlySignal<T> item, Func<IReadOnlySignal<T>, Element> content)
        {
            TKey k = key(item.Get());
            var page = new PageGuards();
            _guards[k] = page;
            Scope.OnCleanup(() => _guards.Remove(k));
            return PageOf.Provide(page, () => content(item), "Page");
        }

        // A new last page that was in the list before goes back; a new one goes on.
        private ShowMotion? MotionOf(IReadOnlyList<T>? before, IReadOnlyList<T> after)
        {
            if (before is null || after.Count == 0)
            {
                return null;
            }

            TKey top = key(after[^1]);
            for (int i = 0; i < before.Count; i++)
            {
                if (Keys.Equals(key(before[i]), top))
                {
                    return options!.PopMotion;
                }
            }

            return options!.PushMotion;
        }

        private void Act(in ActionEvent<PageStackActions.GoBack> e)
        {
            if (!GoBack())
            {
                e.Propagate();
            }
        }

        // The mouse's back button over the stack; a stack that cannot go back leaves it to the stacks around.
        private void Down(in PointerEvent e)
        {
            if (e.Button == PointerButton.XButton1 && GoBack())
            {
                e.StopPropagation();
            }
        }

        // Takes the last page off unless a guard stops it; false when there is no page below the last.
        private bool GoBack()
        {
            IReadOnlyList<T> list = pages.Get();
            if (list.Count < 2)
            {
                return false;
            }

            if (_guards.TryGetValue(key(list[^1]), out PageGuards? page) && page.Stops())
            {
                return true;
            }

            var next = new T[list.Count - 1];
            for (int i = 0; i < next.Length; i++)
            {
                next[i] = list[i];
            }

            pages.Set(next);
            return true;
        }
    }

    // The guards a page's content added (GuardBack).
    private sealed class PageGuards
    {
        public List<BackGuard> Guards { get; } = [];

        // Whether a guard stops going back now; each guard that does is told.
        public bool Stops()
        {
            bool stops = false;
            for (int i = 0; i < Guards.Count; i++)
            {
                BackGuard guard = Guards[i];
                if (!guard.CanGoBack.Get())
                {
                    stops = true;
                    guard.Blocked();
                }
            }

            return stops;
        }
    }

    private sealed record BackGuard(IReadOnlySignal<bool> CanGoBack, Action Blocked);
}
