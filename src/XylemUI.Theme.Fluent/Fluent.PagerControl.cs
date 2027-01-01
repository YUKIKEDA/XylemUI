using System.Globalization;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent pager control (design §13.1, "The navigation group", "Theme"). Fluent v9 has no such part, so the sizes are WinUI's, in
// Fluent's colors: X is controls/dev/PagerControl/PagerControl.xaml, R PagerControl_themeresources.xaml, and D
// CommonStyles/Button_themeresources.xaml, at microsoft-ui-xaml 3f2cbed9.
public static partial class Fluent
{
    // R lines 40 to 85: the buttons that go to an end or a page next to the selected one.
    private const float PagerEdge = 40;

    // The icons of those buttons: those of Fluent v9's CarouselButton, a subtle button of the medium size
    // (useCarouselButton.tsx lines 99 to 117), whose icons are 20. X gives the glyphs no size.
    private const float PagerIcon = 20;

    // The least width of the select of the page: WinUI's ComboBoxThemeMinWidth (ComboBox/ComboBox_themeresources.xaml lines 321 and 571),
    // which X's combo box keeps. Fluent v9's 250 is for a field of its own line, not for one inside a sentence.
    private const float PagerSelectWidth = 64;

    /// <summary>
    /// Makes a pager control (<see cref="Primitive.PagerControl(IReadOnlySignal{int}, Signal{int}, PagerControlOptions?)"/>) with WinUI's sizes in Fluent 2's colors, as Fluent v9 has no such
    /// part (design §13.1, "The navigation group", "Theme"): the buttons to the ends and the next pages are 40, with an icon of 20;
    /// the page buttons are at least 32 wide, 5 apart, and a bar of 2 in the brand's color under the selected one slides to the page
    /// selected next; and the field of the page is <see cref="NumberBox(Signal{double?}, NumberBoxOptions?, InputAppearance, NumberBoxSize)"/> or
    /// <see cref="Select{T}(Signal{T}, IReadOnlySignal{IReadOnlyList{T}}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>,
    /// at least 64 wide.
    /// </summary>
    /// <param name="pageCount">The number of pages; -1 when it is not known, when the next button never stops.</param>
    /// <param name="selected">The selected page, from 0, written both ways.</param>
    /// <param name="options">How the page shows, the buttons, and the looks; Fluent's where a look is <see langword="null"/>. A page
    /// button the app makes shows by itself that it is selected: the bar lies under the theme's page buttons alone.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pageCount"/> or <paramref name="selected"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="options"/> is not one of its type's.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element PagerControl(IReadOnlySignal<int> pageCount, Signal<int> selected, PagerControlOptions? options = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        PagerControlOptions given = options ?? new PagerControlOptions();
        var bar = new PagerBar(theme);
        return Primitive
            .PagerControl(
                pageCount,
                selected,
                given with
                {
                    PageButton = given.PageButton ?? (look => PageButton(theme, look, bar)),
                    EllipsisLook = given.EllipsisLook ?? (() => PagerEllipsis(theme)),
                    FirstIcon = given.FirstIcon ?? (static () => Primitive.Icon(FluentIcons.Previous20Regular, PagerIcon)),
                    PreviousIcon = given.PreviousIcon ?? (static () => Primitive.Icon(FluentIcons.ChevronLeft20Regular, PagerIcon)),
                    NextIcon = given.NextIcon ?? (static () => Primitive.Icon(FluentIcons.ChevronRight20Regular, PagerIcon)),
                    LastIcon = given.LastIcon ?? (static () => Primitive.Icon(FluentIcons.Next20Regular, PagerIcon)),
                },
                new PagerControlDress
                {
                    Edge = (button, _) =>
                    {
                        _ = button.Width(PagerEdge).Height(PagerEdge).Padding((PagerEdge - PagerIcon) / 2);
                        DressPagerButton(theme, button);
                    },
                    NumberBox = static (value, range) => NumberBox(value, range),
                    Select = static (value, pages, number) => Select(value, pages, number).MinWidth(PagerSelectWidth),
                    Text = text => DressPagerText(theme, text),
                    Panel = static panel => panel.Gap(5).AlignItems(AlignItems.Center),
                }
            )
            .AlignItems(AlignItems.Center);
    }

    // The button of a page: R line 86's least size, with the padding of WinUI's default button (D lines 152 to 168), which R's style
    // leaves out.
    private static Element PageButton(IReadOnlySignal<FluentTheme> theme, PageButtonLook look, PagerBar bars)
    {
        Element number = Elements.Text((look.Index + 1).ToString(CultureInfo.InvariantCulture));
        Element button = Elements.Row(number).JustifyContent(JustifyContent.Center).MinWidth(32).MinHeight(20).Padding(11, 5, 11, 6).Unselectable();
        DressPagerText(theme, button);
        DressPagerButton(theme, button);
        bars.Follow(button, look.IsSelected);
        return button;
    }

    // The place pages are left out at: X's SymbolIcon More (PagerControl.cpp lines 734 to 738).
    private static Element PagerEllipsis(IReadOnlySignal<FluentTheme> theme)
    {
        Element icon = Primitive.Icon(FluentIcons.MoreHorizontal20Regular, PagerIcon);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = icon.Foreground(t.Colors.ColorNeutralForeground2);
        });
        return Centered(icon).MinWidth(32);
    }

    // A button's colors: the subtle button's, whose ground is clear at rest as R's is.
    private static void DressPagerButton(IReadOnlySignal<FluentTheme> theme, Element button) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
            _ = button
                .Background(looks.Background)
                .Foreground(looks.Foreground)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.FocusVisible);
        });

    // Fluent's body text, which R leaves to the default of 14.
    private static void DressPagerText(IReadOnlySignal<FluentTheme> theme, Element text) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle body = t.Typography.Body1;
            _ = text.Foreground(t.Colors.ColorNeutralForeground1).FontSize(body.FontSize).LineHeight(body.LineHeight).FontWeight(body.Weight);
        });

    /// <summary>
    /// The bar under the selected page's button (X line 163): 2 high with a radius of 1 and as wide as the button, which slides and
    /// stretches to the page selected next. WinUI moves it with a RepositionThemeTransition, whose time and curve are not in its
    /// source, so it moves as Fluent v9's selected tab does and the theme's tabs with it: durationSlow along curveDecelerateMax
    /// (react-tabs' useTabAnimatedIndicator.styles.ts lines 23 to 34). With reduced motion it is there at once. The selected page's
    /// button draws it, from the boxes of the layout of the frame, so that it starts where it was also when the row leaves out other
    /// pages and the buttons move.
    /// </summary>
    private sealed class PagerBar
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly Animation _slide = Animation.Create(FluentMotion.DurationSlow, FluentMotion.CurveDecelerateMax, 1);

        // The button of the selected page; and where the bar was drawn last and where its slide began, along the row.
        private PagerMark? _selected;
        private (float X, float Width)? _drawn;
        private (float X, float Width) _from;

        public PagerBar(IReadOnlySignal<FluentTheme> theme)
        {
            _theme = theme;
            _ = Effect.Create(() =>
            {
                _ = _slide.Value.Get();
                _ = _theme.Get();
                _selected?.Redraw();
            });
        }

        /// <summary>
        /// Draws the bar under a button while its page is selected.
        /// </summary>
        /// <param name="button">The button.</param>
        /// <param name="isSelected">Whether its page is selected.</param>
        public void Follow(Element button, IReadOnlySignal<bool> isSelected)
        {
            var mark = new PagerMark(this, button);
            _ = Effect.Create(() =>
            {
                if (isSelected.Get())
                {
                    Select(mark);
                }
                else if (_selected == mark)
                {
                    _selected = null;
                }

                mark.Redraw();
            });
            Scope.OnCleanup(() => _selected = _selected == mark ? null : _selected);
        }

        private void Select(PagerMark mark)
        {
            _selected = mark;
            if (_drawn is { } drawn)
            {
                _from = drawn;
                _slide.Set(0);
                _slide.Forward();
            }
        }

        private void Draw(PagerMark mark, DrawingContext context, Rect box)
        {
            if (mark != _selected || !Primitive.TryLaidOutBox(mark.Button, out Rect place))
            {
                return;
            }

            float left = 1 - (_drawn is null ? 1 : Primitive.Read(_slide.Value));
            float x = place.X + ((_from.X - place.X) * left);
            float width = place.Width + ((_from.Width - place.Width) * left);
            _drawn = (x, width);
            Color color = Primitive.Read(_theme).Colors.ColorCompoundBrandBackground;
            context.FillLine(box.X + x - place.X, box.Y + box.Height - 2, width, 2, LineAxis.Height, color, new CornerRadii(1), fromEnd: true);
        }

        /// <summary>
        /// One page's button, which draws the bar.
        /// </summary>
        private sealed class PagerMark
        {
            private readonly DrawFunc _one;
            private readonly DrawFunc _other;
            private bool _flip;

            public PagerMark(PagerBar bar, Element button)
            {
                Button = button;
                _one = (context, box) => bar.Draw(this, context, box);
                _other = (context, box) => bar.Draw(this, context, box);
            }

            public Element Button { get; }

            /// <summary>
            /// Draws the button again, by giving it its other draw function.
            /// </summary>
            public void Redraw()
            {
                _flip = !_flip;
                _ = Button.Draw(_flip ? _other : _one);
            }
        }
    }
}
