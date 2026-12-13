namespace XylemUI.Primitives;

/// <content>
/// The page stack (design §13.1, "The page stack").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a page stack (design §13.1, "The page stack"): a box that shows the last of its pages, on a <see cref="Stack"/> whose
    /// selected key is the last page's. A page is made the first time it is last, and kept after: while pages above it show, it is
    /// hidden and its scope paused, so that it shows again as it was. A page that leaves the list is taken out and its scope
    /// disposed, as a stack's child is. Going back takes the last page off the list and writes the list to
    /// <paramref name="pages"/>: Alt+Left and the browser's back key (<see cref="PageStackActions.GoBack"/>) from a node in the
    /// stack that has the focus, and the mouse's first extra button (<see cref="PointerButton.XButton1"/>) over the stack. A stack
    /// of one page, or none, cannot go back, and leaves them to the page stacks around it. There is no forward history. A page shown
    /// takes the focus, but the first, made with the stack: the node in it that had the focus last, else its first node that can.
    /// The stack has no look and no role of its own.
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
    /// One page stack: its pages and the stack it shows them on.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key.</typeparam>
    private sealed class PageStackState<T, TKey>(Signal<IReadOnlyList<T>> pages, Func<T, TKey> key, PageStackOptions? options)
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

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
                content,
                options: null,
                motionOf: options is null ? null : MotionOf,
                focusOnEveryShow: true
            );
            return stack
                .Element.PartKeyContext(PrimitiveKeyBindings.PageStackContext)
                .OnActionsOf<PageStackActions.GoBack>(Act, _ => pages.Get().Count > 1)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down);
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

        // Takes the last page off; false when there is no page below the last.
        private bool GoBack()
        {
            IReadOnlyList<T> list = pages.Get();
            if (list.Count < 2)
            {
                return false;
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
}
