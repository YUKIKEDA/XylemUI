using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

// The Fluent key boxes (design §13.1, "キーの表記").
public static partial class Fluent
{
    /// <summary>
    /// Shows the keys of a row of a keymap, each in a box (design §13.1, "キーの表記"): each modifier and each key of each step is a
    /// box of <c>colorNeutralBackground1</c> with a border of <c>colorNeutralStroke1</c> and a bottom border twice as thick, corners
    /// <c>borderRadiusMedium</c>, and its name in <see cref="FluentTypography.Caption1"/>, as GTK's keycap. The names are those of
    /// <see cref="KeyDisplayExtensions.ToDisplayString(KeyBinding, PrimitiveStrings)"/> in the window's locale. To assistive
    /// technology the keys are one text whose name is that whole text (<c>Ctrl+Shift+P</c>); the boxes are left out.
    /// </summary>
    /// <param name="binding">The row.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="binding"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Keys(KeyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        Keystroke[] steps = [.. binding.Keystrokes];
        return KeyBoxes(_ => steps);
    }

    /// <summary>
    /// Shows the keys of one step, each in a box, as <see cref="Keys(KeyBinding)"/> does.
    /// </summary>
    /// <param name="keystroke">The step.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Keys(Keystroke keystroke)
    {
        Keystroke[] steps = [keystroke];
        return KeyBoxes(_ => steps);
    }

    /// <summary>
    /// Shows the keys that ask for an action in the window now, each in a box, as <see cref="Keys(KeyBinding)"/> does: the row that
    /// <see cref="ElementExtensions.KeyBindingFor(Element, IAction, Element?)"/> finds, followed when a row of the keymap is added or
    /// taken out, the focus moves, or a node's context changes, as a menu item's keys are (design §7, "メニュー"). With no row, it
    /// shows no box and has an empty name.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="from">The node the conditions are read at; <see langword="null"/> for the focused node.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Keys(IAction action, Element? from = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        return KeyBoxes(root => root.KeyBindingFor(action, from) is { } binding ? [.. binding.Keystrokes] : []);
    }

    // The boxes of the steps that steps reads, given the root, in a row that takes them again when what steps reads changes; then those
    // of the modifiers held with no key yet, which a shortcut input shows and the text does not have.
    private static Element KeyBoxes(Func<Element, Keystroke[]> steps, IReadOnlySignal<KeyModifiers>? held = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        Element root = Elements.Row().AlignItems(AlignItems.Center);
        Computed<Keystroke[]> shown = Computed.Create(() => steps(root));
        Computed<IReadOnlyList<KeyCap>> caps = Computed.Create<IReadOnlyList<KeyCap>>(() =>
            KeyCaps(shown.Get(), held?.Get() ?? KeyModifiers.None, strings.Get())
        );
        _ = root.For(caps, static cap => cap.Index, cap => KeyBox(theme, cap));
        _ = root.PartAccessible(
            Computed.Create(() => new AccessibilityInfo { Role = SemanticsRole.Text, Name = Primitive.ShortcutText(shown.Get(), strings.Get()) })
        );
        return root;
    }

    // A box for each modifier and for the key of each step, then for each modifier held, with the names and in the order the display
    // text has them (KeyDisplayExtensions.AddKeyNames).
    private static KeyCap[] KeyCaps(Keystroke[] steps, KeyModifiers held, PrimitiveStrings strings)
    {
        var caps = new List<KeyCap>();
        var names = new List<string>(5);
        foreach (Keystroke step in steps)
        {
            names.Clear();
            KeyDisplayExtensions.AddKeyNames(step, strings, names);
            Add();
        }

        names.Clear();
        KeyDisplayExtensions.AddModifierNames(held, strings, names);
        Add();
        return [.. caps];

        void Add()
        {
            for (int i = 0; i < names.Count; i++)
            {
                caps.Add(new KeyCap(caps.Count, names[i], StartsStep: i == 0 && caps.Count > 0));
            }
        }
    }

    // One box, after a room of spacingHorizontalXS from the box before it, or spacingHorizontalS when it starts a step. The box is
    // GTK's keycap (gtk/theme/Default/_common.scss lines 4349 to 4365: at least 20 wide, a border of 1, an inner shadow of 3 at
    // the bottom, and smaller text) in Fluent's tokens: the bottom's shadow is a bottom border of StrokeWidthThick.
    private static Element KeyBox(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<KeyCap> cap)
    {
        Element box = Elements
            .Row(Elements.Text(() => cap.Get().Name))
            .JustifyContent(JustifyContent.Center)
            .MinWidth(20)
            .Accessible(new AccessibilityInfo { Excluded = true });
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentSpacing spacing = current.Spacing;
            FluentStrokeWidths strokes = current.Sizes.StrokeWidths;
            FluentTextStyle text = current.Typography.Caption1;
            KeyCap value = cap.Get();
            float before =
                value.Index == 0 ? 0
                : value.StartsStep ? spacing.SpacingHorizontalS
                : spacing.SpacingHorizontalXS;
            _ = box.Margin(before, 0, 0, 0)
                .Padding(spacing.SpacingHorizontalSNudge - strokes.StrokeWidthThin, 0)
                .Border(
                    new BorderWidths(strokes.StrokeWidthThin, strokes.StrokeWidthThin, strokes.StrokeWidthThin, strokes.StrokeWidthThick),
                    c.ColorNeutralStroke1
                )
                .CornerRadius(current.Radii.BorderRadiusMedium)
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight)
                .FontWeight(text.Weight);
        });
        return box;
    }

    // One box: its place among the boxes, the name it shows, and whether it starts a step after the first.
    private readonly record struct KeyCap(int Index, string Name, bool StartsStep)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "KeyCap";
            }

            var text = RecordText.Begin("KeyCap");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
