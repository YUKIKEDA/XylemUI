using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What a pseudo-state lays over a node's look (design §2.13): only values that do not change the layout. A value that is set
/// replaces the one below it; <see langword="null"/> keeps it (design §5.0, "Opacity, transforms, and pseudo-states").
/// </summary>
public readonly record struct PaintStyle
{
    // Every value is kept plain, with one byte that says which are set, the colors packed and the ring's widths as halves: the runtime
    // aligns a field of a struct type to 8 bytes, and three nullables made the style 112 bytes, past its 104, and the state looks, which
    // hold three styles, past their 344 (design §2.13, "PaintStyle の詰め方"). A Paint? takes 24 bytes, its brush, its color, and its mark
    // each padded to 8: the two paints take 24 together here, which made room for the reference to the text's shadows (row T14). The
    // style is 80 bytes: three references, 32 bytes of plain fields, and the transform. The ring's insets take a byte of quarter pixels
    // each (Issue #1800), and the bytes have no room for one more: the opacity and the second ring's width keep "none" as the bits of
    // a NaN, which their init refuses, so the visibility (row G1) takes their two marks. Each is stored XOR the NaN's bits, so that
    // a default style reads every value as none, and the style's equality compares the bits, so that none equals none. A side's
    // inset is kept as its quarters plus one, 0 for none, so that it needs no mark either.
    private const byte HasForeground = 1;
    private const byte HasVisibility = 2;
    private const byte HasRing = 4;
    private const byte HasRingInside = 8;
    private const byte HasTransform = 16;
    private const byte VisibilityHidden = 32;
    private const byte HasBackground = 64;
    private const byte HasBorder = 128;

    // The bits of the NaN that stands for none; a stored value is its bits XOR these, so that none is stored as 0.
    private const uint NoOpacity = 0x7FC0_0000;
    private const ushort NoWidth = 0x7E00;

    // What a visibility that is neither Visible nor Hidden reads back as.
    private const Visibility Undefined = (Visibility)byte.MaxValue;

    private readonly GradientBrush? _backgroundBrush;
    private readonly GradientBrush? _borderBrush;
    private readonly uint _background;
    private readonly uint _border;
    private readonly uint _foreground;
    private readonly uint _opacity;
    private readonly uint _ringColor;
    private readonly uint _ringInside;
    private readonly Half _ringWidth;
    private readonly ushort _ringInsideWidth;
    private readonly byte _ringInset;
    private readonly byte _ringInsetLeft;
    private readonly byte _ringInsetRight;
    private readonly byte _set;
    private readonly Matrix3x2 _transform;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PaintStyle";
        }

        var text = RecordText.Begin("PaintStyle");
        return RecordText.End(text, PrintMembers(text));
    }

    private static Color Unpack(uint packed) => new((byte)packed, (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24));

    // A paint as its packed color, its brush, and the marks with its own; a bare null in the getters would convert to a Paint.
    private static (uint Color, GradientBrush? Brush, byte Set) PackedPaint(Paint? paint, byte mark, byte set)
    {
        Paint value = paint.GetValueOrDefault();
        return (value.Color.Packed, value.Gradient, Mark(set, mark, paint.HasValue));
    }

    // The flags with one set or cleared.
    private static byte Mark(byte set, byte flag, bool on) => on ? (byte)(set | flag) : (byte)(set & ~flag);

    // A ring's color, its inside color, its width and its inside width as halves, its insets as quarter pixels, and the flags with
    // the ring's, its inside color's, and its inside width's set or cleared.
    private static (uint Color, uint Inside, Half Width, ushort InsideWidth, byte Inset, byte Left, byte Right, byte Set) Pack(
        InnerRing? ring,
        byte set
    )
    {
        InnerRing value = ring.GetValueOrDefault();
        byte marked = Mark(set, HasRing, ring.HasValue);
        marked = Mark(marked, HasRingInside, value.Inside.HasValue);
        return (
            value.Color.Packed,
            value.Inside.GetValueOrDefault().Packed,
            (Half)value.Width,
            PackWidth(value.InsideWidth, nameof(XylemUI.InnerRing.InsideWidth)),
            Quarters(value.Inset, nameof(XylemUI.InnerRing.Inset)),
            Side(value.InsetLeft, nameof(XylemUI.InnerRing.InsetLeft)),
            Side(value.InsetRight, nameof(XylemUI.InnerRing.InsetRight)),
            marked
        );
    }

    // An opacity's bits XOR those of none; NaN is refused, since it would read back as none, and −0 is kept as 0, which it equals.
    private static uint PackOpacity(float? opacity, string name)
    {
        if (opacity is not { } given)
        {
            return 0;
        }

        if (float.IsNaN(given))
        {
            throw new ArgumentOutOfRangeException(name, given, "The opacity is not a number from 0 to 1.");
        }

        return BitConverter.SingleToUInt32Bits(given == 0 ? 0f : given) ^ NoOpacity;
    }

    // The second ring's width as the bits of a half XOR those of none; NaN is refused, and −0 is kept as 0.
    private static ushort PackWidth(float? width, string name)
    {
        if (width is not { } given)
        {
            return 0;
        }

        if (float.IsNaN(given))
        {
            throw new ArgumentOutOfRangeException(name, given, "The second ring's width is a number.");
        }

        return (ushort)(BitConverter.HalfToUInt16Bits((Half)(given == 0 ? 0f : given)) ^ NoWidth);
    }

    // An inset as a byte of quarter pixels.
    private static byte Quarters(float inset, string name)
    {
        float quarters = inset * 4;
        if (!(quarters is >= 0 and < byte.MaxValue) || quarters != MathF.Round(quarters))
        {
            throw new ArgumentOutOfRangeException(name, inset, "A ring's inset is from 0 to 63.5 in steps of 0.25.");
        }

        return (byte)quarters;
    }

    // A side's inset as its quarter pixels plus one; 0 for none.
    private static byte Side(float? inset, string name) => inset is { } given ? (byte)(Quarters(given, name) + 1) : (byte)0;

    // The marks with a visibility's: Visible is HasVisibility alone, Hidden both, and a value that is neither VisibilityHidden alone.
    private static byte WithVisibility(byte set, Visibility? value) =>
        Mark(
            Mark(set, HasVisibility, value is XylemUI.Visibility.Visible or XylemUI.Visibility.Hidden),
            VisibilityHidden,
            value is { } v && v != XylemUI.Visibility.Visible
        );

    /// <summary>
    /// Gets the background; <see langword="null"/> keeps the one below.
    /// </summary>
    public Paint? Background
    {
        get => (_set & HasBackground) != 0 ? new Paint(Unpack(_background), _backgroundBrush) : default(Paint?);
        init => (_background, _backgroundBrush, _set) = PackedPaint(value, HasBackground, _set);
    }

    /// <summary>
    /// Gets the color of the text, which the text leaves below take when they have none of their own; <see langword="null"/> keeps the
    /// one below.
    /// </summary>
    public Color? Foreground
    {
        get => (_set & HasForeground) != 0 ? Unpack(_foreground) : null;
        init => (_foreground, _set) = (value.GetValueOrDefault().Packed, Mark(_set, HasForeground, value.HasValue));
    }

    /// <summary>
    /// Gets the shadows of the text, which the text leaves below take when they have none of their own (design §4.8);
    /// <see langword="null"/> keeps the ones below, and <see cref="XylemUI.TextShadows.None"/> takes them away.
    /// </summary>
    public TextShadows? TextShadows { get; init; }

    /// <summary>
    /// Gets the paint of the border; <see langword="null"/> keeps the one below.
    /// </summary>
    public Paint? BorderPaint
    {
        get => (_set & HasBorder) != 0 ? new Paint(Unpack(_border), _borderBrush) : default(Paint?);
        init => (_border, _borderBrush, _set) = PackedPaint(value, HasBorder, _set);
    }

    /// <summary>
    /// Gets the opacity of the node and its subtree, from 0 to 1; <see langword="null"/> keeps the one below.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is NaN, which the style keeps for none (design §2.13, "PaintStyle の詰め方").</exception>
    public float? Opacity
    {
        get => _opacity != 0 ? BitConverter.UInt32BitsToSingle(_opacity ^ NoOpacity) : null;
        init => _opacity = PackOpacity(value, nameof(Opacity));
    }

    /// <summary>
    /// Gets the transform of the node and its subtree, about the node's center; <see langword="null"/> keeps the one below.
    /// </summary>
    public Matrix3x2? Transform
    {
        get => (_set & HasTransform) != 0 ? _transform : null;
        init => (_transform, _set) = (value.GetValueOrDefault(), Mark(_set, HasTransform, value.HasValue));
    }

    /// <summary>
    /// Gets the ring drawn just inside the border, which changes no layout; <see langword="null"/> keeps the one below, which is none
    /// unless a state below set one.
    /// </summary>
    public InnerRing? InnerRing
    {
        get => (_set & HasRing) != 0 ? Ring : null;
        init => (_ringColor, _ringInside, _ringWidth, _ringInsideWidth, _ringInset, _ringInsetLeft, _ringInsetRight, _set) = Pack(value, _set);
    }

    private InnerRing Ring => new(Unpack(_ringColor), (float)_ringWidth, RingInside, RingInsideWidth, _ringInset / 4f, RingInsetLeft, RingInsetRight);

    /// <summary>
    /// Gets the visibility that replaces the node's own (<see cref="ElementExtensions.Visibility(Element, XylemUI.Visibility)"/>)
    /// while the state holds (design §2.13, "状態の間だけ見せる", row G1); <see langword="null"/> keeps the one below. A hidden node
    /// keeps its place, and it and its subtree are neither drawn nor hit, take no focus, and are left out of the accessibility tree,
    /// as with <see cref="XylemUI.Visibility.Hidden"/>; but a node that its focused look or its group's focus-within look shows stays
    /// in the order of Tab while hidden, so that Shift+Tab from the next row does not pass it. The draw stage does not read it: a
    /// change of the states that changes what the looks resolve to sets the node's visibility then. A look of a state that the
    /// pointer's hit sets, such as the node's own hovered look, cannot show a hidden node, which takes no hit; a group's look or a
    /// look of the focus can. A value that is neither Visible nor Hidden reads back as <c>(Visibility)255</c>, which the setters that
    /// take the style refuse.
    /// </summary>
    public Visibility? Visibility
    {
        get => (_set & (HasVisibility | VisibilityHidden)) != 0 ? Shown : null;
        init => _set = WithVisibility(_set, value);
    }

    // Visible is HasVisibility alone, Hidden both marks; a value that is neither is VisibilityHidden alone, which reads back as
    // Undefined, so that the setters that take the look refuse it as they refuse the node's own.
    private Visibility Shown =>
        (_set & HasVisibility) == 0 ? Undefined
        : (_set & VisibilityHidden) != 0 ? XylemUI.Visibility.Hidden
        : XylemUI.Visibility.Visible;

    private Color? RingInside => (_set & HasRingInside) != 0 ? Unpack(_ringInside) : null;

    private float? RingInsideWidth => _ringInsideWidth != 0 ? (float)BitConverter.UInt16BitsToHalf((ushort)(_ringInsideWidth ^ NoWidth)) : null;

    private float? RingInsetLeft => _ringInsetLeft != 0 ? (_ringInsetLeft - 1) / 4f : null;

    private float? RingInsetRight => _ringInsetRight != 0 ? (_ringInsetRight - 1) / 4f : null;
}

/// <summary>
/// The looks of a node's pseudo-states. Only a node given one has it (<see cref="NodeVisual.States"/>), so that a node with a
/// background alone does not hold two styles (PR #319's review).
/// </summary>
internal sealed class PseudoStyles
{
    /// <summary>
    /// Gets or sets what the hovered state lays over the node's look; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Hovered { get; internal set; }

    // The pressed and the disabled looks are kept as a value and a mark each, not as PaintStyle?, whose mark takes 8 bytes with its
    // padding: the two marks, the group looks' mark, and the reference to the group looks fit in the bytes saved, and the object
    // stays at 344 bytes (design §2.13, "親の状態に従う子の見た目"; WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds).
    private PaintStyle _pressed;
    private PaintStyle _disabled;
    private bool _hasPressed;
    private bool _hasDisabled;

    /// <summary>
    /// Gets or sets what the pressed state lays over the hovered one; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Pressed
    {
        get => _hasPressed ? _pressed : null;
        internal set => (_pressed, _hasPressed) = (value.GetValueOrDefault(), value.HasValue);
    }

    /// <summary>
    /// Gets a value indicating whether the pressed state has a look, read without copying the look out.
    /// </summary>
    public bool HasPressed => _hasPressed;

    /// <summary>
    /// Gets or sets the looks of the checked, the open, and the drag-over states, made the first time one is set: they live apart, so
    /// that a node with a hovered look alone holds a reference, not three styles.
    /// </summary>
    public RareStyles? Rare { get; internal set; }

    /// <summary>
    /// Gets or sets the looks of the focus states, made the first time one is set: a node with a hovered look alone does not hold
    /// three more styles.
    /// </summary>
    public FocusStyles? Focus { get; internal set; }

    /// <summary>
    /// Gets or sets what the disabled state lays over every other look, the last and the strongest (design §2.13);
    /// <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Disabled
    {
        get => _hasDisabled ? _disabled : null;
        internal set => (_disabled, _hasDisabled) = (value.GetValueOrDefault(), value.HasValue);
    }

    /// <summary>
    /// Gets or sets the looks the node takes from the nearest ancestor marked with their group's key, made the first time one is set
    /// (design §2.13, "親の状態に従う子の見た目"); <see langword="null"/> for none. The object stays when its looks are cleared.
    /// </summary>
    public GroupStyles? Group { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="Group"/> holds a look: the one mark the draw stage reads to resolve the
    /// node's look while the node itself is in no state (design §2.13, question 21).
    /// </summary>
    public bool Grouped { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether a look of the node's own states sets <see cref="PaintStyle.Visibility"/>: a change of
    /// the node's states then sets its visibility again (design §2.13, "状態の間だけ見せる"). The mark fits the padding, as
    /// <see cref="GroupShows"/> does.
    /// </summary>
    public bool OwnShows { get; internal set; }

    /// <summary>
    /// Gets or sets a value indicating whether a look of <see cref="Group"/> sets <see cref="PaintStyle.Visibility"/>: the node is
    /// counted on its mark (<see cref="NodeInput.GroupShowDependents"/>), so that a change of the mark's states sets its visibility
    /// again.
    /// </summary>
    public bool GroupShows { get; internal set; }

    /// <summary>
    /// Returns whether a look of the node's own states sets <see cref="PaintStyle.Visibility"/>. Off the frame path: the setters of
    /// the looks call it.
    /// </summary>
    /// <returns>Whether one does.</returns>
    public bool AnyOwnShows()
    {
        foreach (PseudoState state in WindowFrames.LookOrder)
        {
            if (Of(state)?.Visibility is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether one state has a look. It tests each style where it is, without copying it out.
    /// </summary>
    /// <param name="state">One state.</param>
    /// <returns>Whether the state has a look.</returns>
    public bool Has(PseudoState state) =>
        state switch
        {
            PseudoState.Hovered => Hovered is not null,
            PseudoState.Pressed => _hasPressed,
            PseudoState.Checked => Rare?.Checked is not null,
            PseudoState.Selected => Rare?.Selected is not null,
            PseudoState.Open => Rare?.Open is not null,
            PseudoState.DragOver => Rare?.DragOver is not null,
            PseudoState.Focused => Focus?.Focused is not null,
            PseudoState.FocusVisible => Focus?.FocusVisible is not null,
            PseudoState.FocusWithin => Focus?.FocusWithin is not null,
            PseudoState.Disabled => _hasDisabled,
            _ => false,
        };

    /// <summary>
    /// Returns the look of one state, or <see langword="null"/>. Not inlined, so that the copy it returns is the only one in its
    /// caller's frame: the draw stage reads every look through it (Issue #1541).
    /// </summary>
    /// <param name="state">One state.</param>
    /// <returns>The look, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public PaintStyle? Of(PseudoState state) =>
        state switch
        {
            PseudoState.Hovered => Hovered,
            PseudoState.Pressed => Pressed,
            PseudoState.Checked => Rare?.Checked,
            PseudoState.Selected => Rare?.Selected,
            PseudoState.Open => Rare?.Open,
            PseudoState.DragOver => Rare?.DragOver,
            PseudoState.Focused => Focus?.Focused,
            PseudoState.FocusVisible => Focus?.FocusVisible,
            PseudoState.FocusWithin => Focus?.FocusWithin,
            PseudoState.Disabled => Disabled,
            _ => null,
        };
}

/// <summary>
/// The looks of the states few nodes have (design §2.13), apart from <see cref="PseudoStyles"/>: the checked and the selected ones
/// over the node's own look and under the hovered one, and the open and the drag-over ones over the pressed one, in this order.
/// </summary>
internal sealed class RareStyles
{
    /// <summary>
    /// Gets or sets what the checked state lays over the node's own look, under the hovered and the pressed ones (design §13.1, "The
    /// pseudo-state Checked"); <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Checked { get; internal set; }

    /// <summary>
    /// Gets or sets what the selected state lays over the checked look, under the hovered and the pressed ones (design §2.13);
    /// <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Selected { get; internal set; }

    /// <summary>
    /// Gets or sets what the open state lays over the pressed one (design §7.3, "The anchor's Open"); <see langword="null"/> for
    /// nothing.
    /// </summary>
    public PaintStyle? Open { get; internal set; }

    /// <summary>
    /// Gets or sets what the drag-over state lays over the open one (design §7, "Drag and drop"); <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? DragOver { get; internal set; }
}

/// <summary>
/// The looks of a node's focus states (design §2.13), laid over the pressed one in this order: focus within, focused, focus visible.
/// </summary>
internal sealed class FocusStyles
{
    /// <summary>
    /// Gets or sets what the focus-within state lays over the pressed one; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? FocusWithin { get; internal set; }

    /// <summary>
    /// Gets or sets what the focused state lays over the focus-within one; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Focused { get; internal set; }

    /// <summary>
    /// Gets or sets what the focus-visible state lays over the focused one; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? FocusVisible { get; internal set; }
}

/// <summary>
/// The looks a node takes from the state of its nearest ancestor marked with one key (design §2.13, "親の状態に従う子の見た目"): each
/// lies just under the node's own look of the same state. A node holds the looks of one key; a look written with another key clears
/// these and takes that key (question 15). The rare and the focus states' looks live apart, as in <see cref="PseudoStyles"/>, so that
/// a node with a hovered and a pressed group look holds two styles.
/// </summary>
internal sealed class GroupStyles
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GroupStyles"/> class for one key.
    /// </summary>
    /// <param name="key">The key of the ancestor's mark.</param>
    public GroupStyles(StateGroup key) => Key = key;

    /// <summary>
    /// Gets or sets the key of the ancestor's mark whose states the looks follow.
    /// </summary>
    public StateGroup Key { get; internal set; }

    /// <summary>
    /// Gets or sets what the marked ancestor's hovered state lays under the node's own hovered look; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Hovered { get; internal set; }

    /// <summary>
    /// Gets or sets what the marked ancestor's pressed state lays under the node's own pressed look; <see langword="null"/> for nothing.
    /// </summary>
    public PaintStyle? Pressed { get; internal set; }

    /// <summary>
    /// Gets or sets the looks of the marked ancestor's checked, selected, open, and drag-over states, made the first time one is set.
    /// </summary>
    public RareStyles? Rare { get; internal set; }

    /// <summary>
    /// Gets or sets the looks of the marked ancestor's focus states, made the first time one is set.
    /// </summary>
    public FocusStyles? Focus { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether any state has a look.
    /// </summary>
    public bool Any =>
        Hovered is not null
        || Pressed is not null
        || (Rare is { } rare && (rare.Checked is not null || rare.Selected is not null || rare.Open is not null || rare.DragOver is not null))
        || (Focus is { } focus && (focus.FocusWithin is not null || focus.Focused is not null || focus.FocusVisible is not null));

    /// <summary>
    /// Returns whether a look of a state sets <see cref="PaintStyle.Visibility"/>. Off the frame path: the setter of the looks calls
    /// it.
    /// </summary>
    /// <returns>Whether one does.</returns>
    public bool AnyShows()
    {
        foreach (PseudoState state in WindowFrames.LookOrder)
        {
            if (Of(state)?.Visibility is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Clears every look, for a look written with another key.
    /// </summary>
    public void Clear()
    {
        Hovered = null;
        Pressed = null;
        Rare = null;
        Focus = null;
    }

    /// <summary>
    /// Returns the look of one state, or <see langword="null"/>. Not inlined, as <see cref="PseudoStyles.Of"/> (Issue #1541).
    /// </summary>
    /// <param name="state">One of the nine states a group passes on.</param>
    /// <returns>The look, or <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public PaintStyle? Of(PseudoState state) =>
        state switch
        {
            PseudoState.Hovered => Hovered,
            PseudoState.Pressed => Pressed,
            PseudoState.Checked => Rare?.Checked,
            PseudoState.Selected => Rare?.Selected,
            PseudoState.Open => Rare?.Open,
            PseudoState.DragOver => Rare?.DragOver,
            PseudoState.FocusWithin => Focus?.FocusWithin,
            PseudoState.Focused => Focus?.Focused,
            PseudoState.FocusVisible => Focus?.FocusVisible,
            _ => null,
        };

    /// <summary>
    /// Sets the look of one state.
    /// </summary>
    /// <param name="state">One of the nine states a group passes on.</param>
    /// <param name="style">The look, or <see langword="null"/>.</param>
    public void Set(PseudoState state, PaintStyle? style)
    {
        switch (state)
        {
            case PseudoState.Hovered:
                Hovered = style;
                break;
            case PseudoState.Pressed:
                Pressed = style;
                break;
            case PseudoState.Checked:
                (Rare ??= new RareStyles()).Checked = style;
                break;
            case PseudoState.Selected:
                (Rare ??= new RareStyles()).Selected = style;
                break;
            case PseudoState.Open:
                (Rare ??= new RareStyles()).Open = style;
                break;
            case PseudoState.DragOver:
                (Rare ??= new RareStyles()).DragOver = style;
                break;
            case PseudoState.FocusWithin:
                (Focus ??= new FocusStyles()).FocusWithin = style;
                break;
            case PseudoState.Focused:
                (Focus ??= new FocusStyles()).Focused = style;
                break;
            default:
                (Focus ??= new FocusStyles()).FocusVisible = style;
                break;
        }
    }
}
