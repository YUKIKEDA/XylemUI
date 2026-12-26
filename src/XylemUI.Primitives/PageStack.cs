using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The page stack (design §13.1, "The page stack").
/// </content>
public static partial class Primitive
{
    // The page whose content runs: what GuardBack adds a guard to, and the stack a back button in it goes back in.
    private static readonly Context<PageGuards> PageOf = new();

    /// <summary>
    /// Makes a page stack (design §13.1, "The page stack"): a box that shows the last of its pages, on a <see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/> whose
    /// selected key is the last page's. A page is made the first time it is last, and kept after: while pages above it show, it is
    /// hidden and its scope paused, so that it shows again as it was. A page that leaves the list is taken out and its scope
    /// disposed, as a stack's child is. Going back takes the last page off the list and writes the list to
    /// <paramref name="pages"/>: Alt+Left and the browser's back key (<see cref="PageStackActions.GoBack"/>) from a node in the
    /// stack that has the focus, and the mouse's first extra button (<see cref="PointerButton.XButton1"/>) over the stack. A stack
    /// of one page, or none, cannot go back, and leaves them to the page stacks around it. A guard of the last page can stop going
    /// back (<see cref="GuardBack"/>), and a <see cref="BackButton"/> in its pages, or joined to it by
    /// <see cref="PageStackOptions.Link"/>, goes back as the keys do. There is no forward history. A page shown takes the focus, but
    /// the first, made with the stack: the node in it that had the focus last, else its first node that can. The page
    /// shown fills the stack's height where the stack has one, as a stack's child does; else the stack is as tall as the page. The
    /// stack has no look and no role of its own.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key, which tells the pages apart.</typeparam>
    /// <param name="pages">The pages, the first at the bottom; the stack writes it to go back.</param>
    /// <param name="key">The function that gives a page's key; the keys of the pages differ.</param>
    /// <param name="content">Makes a page's content from its signal, as a <see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/>'s child is made.</param>
    /// <param name="options">How the page shown changes, and the link to a back button outside the pages; at once and with no link
    /// when <see langword="null"/>.</param>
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
    /// Adds a guard to the page of a page stack whose content runs (design §13.1, "The page stack", questions 7 and 13; Flutter's
    /// <c>PopScope</c>): while <paramref name="canGoBack"/> is false, going back from that page by a back key or the mouse's back
    /// button does not take the page off; <paramref name="blocked"/> is called instead, and the key or the button does not go on
    /// to the page stacks around. Going back takes a page off only when all its guards let it. A guard lasts as long as the
    /// current scope. The app's own writes to the pages are not guarded.
    /// </summary>
    /// <param name="canGoBack">Whether going back may take the page off now.</param>
    /// <param name="blocked">What is called when going back was asked and this guard stopped it.</param>
    /// <exception cref="InvalidOperationException">
    /// No window's root function is running, there is no current scope, or the current scope is in no page of a page stack.
    /// </exception>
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
        page.Add(guard);
        Scope.OnCleanup(() => page.Remove(guard));
    }

    /// <summary>
    /// Makes a back button (design §13.1, "The page stack", "Back button"): a <see cref="Button(Element, Action)"/> that goes back
    /// in a page stack as its back keys do, a guard of the last page stopping it as it stops them. The stack is the one that holds
    /// <paramref name="link"/> (<see cref="PageStackLink"/>), or, without a link, the innermost one whose page the button is in.
    /// While the stack has no page below its last, or no stack holds the link, the button stays where it is and cannot be used; a
    /// guard that stops going back does not disable it. Its tooltip reads Back in the window's language, and assistive technology
    /// reads it as a button of that name; the app's name wins.
    /// </summary>
    /// <param name="content">What the button shows; the theme gives it an arrow.</param>
    /// <param name="link">The link the page stack outside holds; <see langword="null"/> finds the page stack the button is in.</param>
    /// <returns>The button.</returns>
    /// <exception cref="InvalidOperationException">
    /// No window's root function is running, there is no current scope, or <paramref name="link"/> is <see langword="null"/> and the
    /// current scope is in no page of a page stack.
    /// </exception>
    public static Element BackButton(Element content, PageStackLink? link = null)
    {
        RequireScope(nameof(BackButton));
        PageStackHandle? inPage = null;
        if (link is null)
        {
            inPage = PageOf.TryUse(out PageGuards? page)
                ? page.Stack
                : throw new InvalidOperationException("BackButton without a link is made in a page of a page stack; the current scope is in none.");
        }

        Element button = Button(content, () => _ = (link is null ? inPage : link.Holder())?.GoBack());
        _ = button.Disabled(Computed.Create(() => (link is null ? inPage : link.Holder()) is not { } stack || !stack.CanGoBack()));
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;

        // The effect goes with the scope that made the node, which frees it: it never runs for a freed node.
        _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().BackButtonTooltip }));

        // The tooltip of the owner's decision on PR #1395, as a tab's close button shows Close: Flutter's BackButton passes the text
        // as its IconButton's tooltip (material/action_buttons.dart line 54), and WinUI's NavigationView has
        // NavigationBackButtonToolTip.
        return button.Tooltip(() => Elements.Text(() => strings.Get().BackButtonTooltip));
    }

    /// <summary>
    /// One page stack: its pages, the guards of each page made, and the stack it shows them on.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key.</typeparam>
    private sealed class PageStackState<T, TKey>(Signal<IReadOnlyList<T>> pages, Func<T, TKey> key, PageStackOptions? options) : PageStackHandle
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly Dictionary<TKey, PageGuards> _guards = [];

        public Element Build(Func<IReadOnlySignal<T>, Element> content)
        {
            if (options?.Link is { } link)
            {
                link.Hold(this);
                Scope.OnCleanup(() => link.Release(this));
            }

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
                focusOnEveryShow: true,
                delayOf: options is null || options.PopDelay == TimeSpan.Zero ? null : DelayOf
            );
            return stack
                .Element.PartKeyContext(PrimitiveKeyBindings.PageStackContext)
                .OnActionsOf<PageStackActions.GoBack>(Act, _ => CanGoBack())
                .On(PointerEventKind.Down, EventPhase.Bubble, Down);
        }

        // A page's content, in a scope where GuardBack finds the page's guards.
        private Element Page(IReadOnlySignal<T> item, Func<IReadOnlySignal<T>, Element> content)
        {
            TKey k = key(item.Get());
            var page = new PageGuards(this);
            _guards[k] = page;
            Scope.OnCleanup(() => _guards.Remove(k));
            return PageOf.Provide(page, () => content(item), "Page");
        }

        // Flutter's DefaultTransitionDelegate (widgets/navigator.dart lines 1228 and 1262): a new last page goes on; a last page that
        // left the list, under a page that was in it, goes back; a page that only moved to the end changes at once.
        private ShowMotion? MotionOf(IReadOnlyList<T>? before, IReadOnlyList<T> after)
        {
            if (before is null || after.Count == 0)
            {
                return null;
            }

            if (!Has(before, key(after[^1])))
            {
                return options!.PushMotion;
            }

            return Has(after, key(before[^1])) ? null : options!.PopMotion;
        }

        // The page below waits as the page taken off would leave, going back only (PageStackOptions.PopDelay).
        private TimeSpan DelayOf(IReadOnlyList<T>? before, IReadOnlyList<T> after) =>
            before is not null && after.Count > 0 && Has(before, key(after[^1])) && !Has(after, key(before[^1])) ? options!.PopDelay : TimeSpan.Zero;

        private bool Has(IReadOnlyList<T> list, TKey k)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (Keys.Equals(key(list[i]), k))
                {
                    return true;
                }
            }

            return false;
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

        public override bool CanGoBack() => pages.Get().Count > 1;

        // Takes the last page off unless a guard of it stops that (question 13: a stop is taken, not left to the stacks around);
        // false when there is no page below the last.
        public override bool GoBack()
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

    // A page of a stack, and the guards its content added (GuardBack).
    private sealed class PageGuards(PageStackHandle stack)
    {
        // The guards that stopped going back, told after all are read, as a blocked function may add or remove guards. One buffer
        // on each thread for every page, used as a stack, as the layout's scratch is: a page is made for each going on, and a
        // buffer of its own would be allocated at its first stop. A blocked function that goes back again tells its guards above
        // the ones being told.
        [ThreadStatic]
        private static BackGuard?[]? _told;

        [ThreadStatic]
        private static int _top;

        private readonly List<BackGuard> _guards = [];

        public PageStackHandle Stack { get; } = stack;

        public void Add(BackGuard guard) => _guards.Add(guard);

        public void Remove(BackGuard guard) => _guards.Remove(guard);

        // Whether a guard stops going back now; each guard that does is told.
        public bool Stops()
        {
            _told ??= new BackGuard?[4];
            int start = _top;
            int end = start;
            foreach (BackGuard guard in _guards)
            {
                if (guard.CanGoBack.Get())
                {
                    continue;
                }

                if (end == _told.Length)
                {
                    Array.Resize(ref _told, end * 2);
                }

                _told[end++] = guard;
            }

            _top = end;
            try
            {
                for (int i = start; i < end; i++)
                {
                    _told[i]!.Blocked();
                }
            }
            finally
            {
                // The buffer keeps no guard of a page that may be disposed.
                _told.AsSpan(start, end - start).Clear();
                _top = start;
            }

            return end > start;
        }
    }

    // One guard: whether it lets the page go now, and what it calls when it stops it. A class, not a record: a guard is told apart
    // by reference, so that the list removes the guard whose scope was disposed and not another with the same signal and function.
    private sealed class BackGuard(IReadOnlySignal<bool> canGoBack, Action blocked)
    {
        public IReadOnlySignal<bool> CanGoBack { get; } = canGoBack;

        public Action Blocked { get; } = blocked;
    }
}
