using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The expander (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes an expander (design §13.1, "Expander"): a header that opens and closes the content below it, or above it with
    /// <see cref="ExpandDirection.Up"/>. A click on the header, Enter, and Space while it has the focus write the opposite of
    /// <paramref name="isExpanded"/>, and the content opens and closes as the signal changes: its height goes from nothing to the
    /// content's with the options' motion, at once without one or with less motion. The content is made the first time it opens and
    /// kept after: once it has closed, it is hidden (it takes no room, Tab and assistive technology skip it) and the scope it was
    /// made in is paused, so that its effects run when it opens again. Opening it scrolls no box. The header is a disclosure for
    /// assistive technology, with its open state, inside a heading when the options give a level. The expander has no look.
    /// </summary>
    /// <param name="isExpanded">Whether the content is open.</param>
    /// <param name="header">The header's content: a node of the current tree with no parent.</param>
    /// <param name="content">Makes the content: a node of the current tree with no parent. A function that throws, or that returns
    /// a node the expander cannot take, is reported, and the content is the error node.</param>
    /// <param name="options">The direction, the heading's level, and the motion; the defaults when <see langword="null"/>.</param>
    /// <returns>The expander's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1, or the direction is no value of
    /// <see cref="ExpandDirection"/>.</exception>
    /// <exception cref="ArgumentException">The header is no node, is of another window, or has a parent.</exception>
    public static Element Expander(Signal<bool> isExpanded, Element header, Func<Element> content, ExpanderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isExpanded);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(Expander));
        ExpandDirection direction = options?.Direction ?? ExpandDirection.Down;
        if (direction > ExpandDirection.Up)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The direction is a value of ExpandDirection.");
        }

        int level = HeadingLevelOf(options?.HeadingLevel, nameof(options));
        Element button = DisclosureButton(
            Box(header),
            () => isExpanded.Set(!isExpanded.Peek()),
            () => isExpanded.Set(true),
            () => isExpanded.Set(false)
        );
        DisclosureParts? parts = options?.Frame is { } frame ? Framed(button, isExpanded, null, frame) : null;
        var expansion = new Expansion(button.Tree!, content, options?.Motion, nameof(Expander), parts);
        Element top = InHeading(button, level);
        Element expander = direction == ExpandDirection.Up ? Column(expansion.Clip, top) : Column(top, expansion.Clip);
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;
        _ = Scope.Create(
            () =>
            {
                expansion.Attach();
                _ = Effect.Create(() =>
                {
                    bool open = isExpanded.Get();
                    expansion.Show(open);
                    tree.SetPartAccessibility(node, open ? Roles.DisclosureOpen : Roles.DisclosureClosed);
                });
            },
            nameof(Expander)
        );
        return expander;
    }

    // The level of a heading from the options: 0 for none.
    private static int HeadingLevelOf(int? level, string paramName) =>
        level switch
        {
            null => 0,
            >= 1 => level.Value,
            _ => throw new ArgumentOutOfRangeException(paramName, level, "The heading's level is 1 or more."),
        };

    // Makes a node the header of an expander or an accordion's section: it takes the focus and clicks, Enter and Space click it as
    // they do a button (the part's own handlers, design §13.1, "Keys"), an access text in it clicks it, and assistive technology's
    // Expand and Collapse open and close it.
    private static Element DisclosureButton(Element box, Action toggle, Action expand, Action collapse)
    {
        Element button = box.Focusable().OnClick(toggle).OnExpand(expand).OnCollapse(collapse);
        RegisterHost(button.Tree!, button.Node, ButtonHost.Instance);
        return WithButtonKeys(button, acceptsEnter: true);
    }

    // Puts a theme's frame between a header's button and the box that holds its content (design §13.1, "実装の 7b の作り"): the
    // content moves into a new box, which the frame holds, and the frame becomes the button's only child.
    private static DisclosureParts Framed(
        Element button,
        IReadOnlySignal<bool> isOpen,
        IReadOnlySignal<bool>? stays,
        Func<DisclosureParts, Element> frame
    )
    {
        UiTree tree = button.Tree!;
        Element holder = Box();
        NodeHandle child = tree.Nodes.GetRef(button.Node).FirstChild;
        if (!child.IsNone)
        {
            tree.DetachChildren(button.Node);
            tree.AppendChild(holder.Node, child);
        }

        var parts = new DisclosureParts(button, holder, isOpen, stays);
        Element made = frame(parts);
        ErrorNode.Verify(tree, made, "The frame of a header must return a node of the same window with no parent.");
        tree.AppendChild(button.Node, made.Node);
        return parts;
    }

    // Puts a header inside a heading of a level, or leaves it alone with none (design §13.1, "a11y").
    private static Element InHeading(Element button, int level)
    {
        if (level == 0)
        {
            return button;
        }

        Element heading = Box(button);
        heading.Tree!.SetPartAccessibility(heading.Node, new AccessibilityInfo { Role = SemanticsRole.Heading, Level = level });
        return heading;
    }

    /// <summary>
    /// The content of an expander or of an accordion's section, and its opening and closing (design §13.1, "Expander"): a box that
    /// clips the content, whose height factor (<see cref="LayoutStyle.HeightFactor"/>) moves from 0 to 1 as it opens; the content
    /// stays at the box's top in either direction, as the factor leaves it (design §3.2, "The height factor"). The box has
    /// no padding and no border, which would keep the height from 0; the content is in a box of its own inside it, made in a scope
    /// of its own the first time it opens. The box is hidden, and the scope paused, once it has closed.
    /// </summary>
    internal sealed class Expansion : Ticking
    {
        private readonly UiTree _tree;
        private readonly Func<Element> _content;
        private readonly ExpandMotion? _motion;
        private readonly string _part;
        private readonly string? _maker;
        private readonly DisclosureParts? _parts;
        private ScopeRef _owner;
        private ScopeHandle _scope;

        // The content's box, inside the clipping box; none until the content is made.
        private NodeHandle _panel;
        private bool _built;
        private bool _shown;

        // The factor now, and the move it is in: from, to, and when it started.
        private float _value;
        private float _from;
        private float _to;
        private bool _started;
        private TimeSpan _start;

        /// <summary>
        /// Initializes a new instance of the <see cref="Expansion"/> class: its box, hidden and closed, in the current scope.
        /// </summary>
        /// <param name="tree">The tree.</param>
        /// <param name="content">Makes the content.</param>
        /// <param name="motion">The motion; <see langword="null"/> for none.</param>
        /// <param name="part">The part's name, for what is reported.</param>
        /// <param name="parts">The header's parts a theme dressed, told of each change of the factor; <see langword="null"/> for
        /// none.</param>
        public Expansion(UiTree tree, Func<Element> content, ExpandMotion? motion, string part, DisclosureParts? parts = null)
        {
            (_tree, _content, _motion, _part, _parts) = (tree, content, motion, part, parts);
            _maker = Scope.NameOf(Scope.CurrentRef);
            Clip = Column();
            ref readonly LayoutStyle style = ref tree.WrittenStyleOf(Clip.Node);
            tree.SetStyle(
                Clip.Node,
                style with
                {
                    OverflowX = Overflow.Clip,
                    OverflowY = Overflow.Clip,
                    MinHeight = Length.Px(0),
                    HeightFactor = 0,
                    Hidden = true,
                }
            );
        }

        /// <summary>
        /// Gets the box that clips the content.
        /// </summary>
        public Element Clip { get; }

        /// <summary>
        /// Ties the expansion to the current scope: the content is made in a scope under it, and its disposal stops the motion.
        /// </summary>
        public void Attach()
        {
            _owner = Scope.CurrentRef;
            Scope.OnCleanup(Stop);
        }

        /// <summary>
        /// Opens or closes the content: at once the first time, with no motion, or with less motion; else from where it is.
        /// </summary>
        /// <param name="open">Whether the content opens.</param>
        public void Show(bool open)
        {
            bool first = !_shown;
            _shown = true;
            if (open)
            {
                if (!_built)
                {
                    Build();
                }

                Scope.Resume(_scope);
                SetHidden(hidden: false);
            }

            float to = open ? 1 : 0;
            _from = _value;
            _to = to;
            if (first || _motion is null || _tree.WindowOfPart(_panel).Animations.ReduceMotion || _value == to)
            {
                Stop();
                _value = to;
                Move(to);
                Arrived();
                return;
            }

            _started = false;
            _tree.WindowOfPart(_panel).Animations.Add(this);
        }

        /// <inheritdoc/>
        internal override bool Tick(TimeSpan now)
        {
            if (!_started)
            {
                _started = true;
                _start = now;
            }

            ExpandMotion motion = _motion!;
            bool opening = _to > _from;
            TimeSpan length = (opening ? motion.ExpandDuration : motion.CollapseDuration) * Math.Abs(_to - _from);
            double progress = (now - _start) / length;
            if (progress < 1)
            {
                Curve curve = opening ? motion.ExpandCurve : motion.CollapseCurve;
                _value = _from + ((_to - _from) * curve.Transform((float)progress));
                Move(Math.Clamp(_value, 0, 1));
                return true;
            }

            _value = _to;
            Move(_to);
            Arrived();
            return false;
        }

        private void Stop() => LeaveClock();

        // Writes the factor, and tells the theme's frame of it.
        private void Move(float factor)
        {
            _tree.SetHeightFactor(Clip.Node, factor);
            _parts?.Moved?.Invoke(factor);
        }

        // A content that has closed hides, which takes the focus out of it, and its scope pauses.
        private void Arrived()
        {
            if (_to == 0)
            {
                SetHidden(hidden: true);
                if (_built)
                {
                    Scope.Pause(_scope);
                }
            }
        }

        // Makes the content in a scope of its own under the part's, with the window as the current one, and with no effect reading what
        // the content reads, as a stack's child is made. The content's box does not shrink, so that the clipping box cuts it. Its
        // last cleanup takes the content out of it first, so that its removal frees only what the content's scope owns.
        private void Build()
        {
            UiWindow? previousWindow = UiWindow.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
            {
                throw new InvalidOperationException($"The scope of {_part} was disposed.");
            }

            UiWindow.Current = _tree.WindowOfPart(Clip.Node);
            ReactiveRuntime.Current = null;
            try
            {
                _scope = Scope.Create(
                    () =>
                    {
                        Element element;
                        try
                        {
                            element = _content();
                            ErrorNode.Verify(_tree, element, $"The content of {_part} must return a node of the same window with no parent.");
                        }
                        catch (Exception exception) when (exception is not InvariantViolationException)
                        {
                            element = ErrorNode.Create(_tree, exception, _maker);
                        }

                        Element panel = Box(element);
                        NodeHandle node = panel.Node;
                        ref readonly LayoutStyle style = ref _tree.WrittenStyleOf(node);
                        _tree.SetStyle(node, style with { FlexShrink = 0 });
                        _panel = node;
                        UiTree tree = _tree;
                        Scope.OnCleanup(() =>
                        {
                            if (tree.Nodes.IsAlive(node))
                            {
                                tree.WindowOfPart(node).Focus.Lose(node);
                                tree.DetachChildren(node);
                            }
                        });
                    },
                    _part + " content"
                );
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiWindow.Current = previousWindow;
                Scope.Exit(previousScope);
            }

            _built = true;
            _tree.AppendChild(Clip.Node, _panel);
        }

        private void SetHidden(bool hidden)
        {
            LayoutStyle style = _tree.WrittenStyleOf(Clip.Node);
            if (style.Hidden != hidden)
            {
                _tree.SetStyle(Clip.Node, style with { Hidden = hidden });
            }
        }
    }
}
