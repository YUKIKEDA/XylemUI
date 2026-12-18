namespace XylemUI.Theme.Fluent;

public static partial class Fluent
{
    // The ring and the shadow of an avatar with an activity, Fluent's ::before and ::after of the root (useAvatarStyles.styles.ts
    // lines 36 to 57): behind the face, with the face's corners, their margin moving from 0 to 2 ring widths out over
    // durationUltraSlow, along curveEasyEaseMax toward active and curveDecelerateMin toward inactive (lines 45 to 49 and 169 to
    // 178). The ring is a border of the ring width (lines 54 to 57), which keeps its width as the margin moves. The box is the
    // grown one; its draw function reads the animation's value and draws the shadow and the ring where the margin is, and the box
    // is drawn again when the value or the theme changes, by giving it the other of two draw functions (the scroll bar's way,
    // ScrollBarPiece). The margin moves no layout. Where the OS asks for less motion, the animation jumps to its end.
    private sealed class AvatarHalo
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly IReadOnlySignal<AvatarActivity> _activity;
        private readonly AvatarOptions _options;
        private readonly int _size;
        private readonly float _outset;
        private readonly bool _ringed;
        private readonly bool _shadowed;
        private readonly Animation _grow;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private Color _ringColor;
        private float _ringWidth;
        private float _radius;
        private FluentShadow _cast;
        private bool _started;
        private bool _flip;

        public AvatarHalo(
            IReadOnlySignal<FluentTheme> theme,
            AvatarOptions options,
            IReadOnlySignal<AvatarActivity> activity,
            bool ringed,
            bool shadowed
        )
        {
            _theme = theme;
            _activity = activity;
            _options = options;
            _size = options.Size ?? 32;
            _ringed = ringed;
            _shadowed = shadowed;

            // Without a ring the margin's ring width is 0 (calc's fallback, line 45), and the shadow stays at the face.
            _outset = ringed ? 2 * RingWidth(_size, theme.Get()) : 0;
            _grow = Animation.Create(FluentMotion.DurationUltraSlow, FluentMotion.CurveEasyEaseMax);
            _one = Draw;
            _other = DrawAgain;
            Element = Elements.Box().Absolute(-_outset, -_outset, -_outset, -_outset).Draw(_one);
            _ = Effect.Create(Follow);

            // The theme's values are looked up on a change of the theme, not in each frame's draw.
            _ = Effect.Create(() =>
            {
                FluentTheme current = _theme.Get();
                _ringColor = AvatarColors(current.Colors, ColorOf(_options)).Ring;
                _ringWidth = RingWidth(_size, current);
                _radius = AvatarRadius(_size, _options.Shape, current.Radii);
                _cast = AvatarShadow(_size, current.Shadows);
                Repaint();
            });
            _ = Effect.Create(() =>
            {
                _ = _grow.Value.Get();
                Repaint();
            });
        }

        public Element Element { get; }

        // The margin's target: out when active, at the face otherwise; the first activity is taken as it is.
        private void Follow()
        {
            AvatarActivity now = _activity.Get();
            float target = now == AvatarActivity.Active ? 1 : 0;
            if (!_started)
            {
                _started = true;
                _grow.Set(target);
                return;
            }

            Curve curve = now == AvatarActivity.Inactive ? FluentMotion.CurveDecelerateMin : FluentMotion.CurveEasyEaseMax;
            _grow.AnimateTo(target, FluentMotion.DurationUltraSlow, curve);
        }

        private void Repaint()
        {
            _flip = !_flip;
            _ = Element.Draw(_flip ? _other : _one);
        }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        // The box where the margin is now: the grown box with what is left of the margin taken off each side. The circle's corners
        // are half its width (borderRadiusCircular, inherited); the square's are the face's (lines 46 and 119 to 122).
        private void Paint(DrawingContext context, Rect box)
        {
            float inside = _outset * (1 - _grow.Value.Get());
            float x = box.X + inside;
            float y = box.Y + inside;
            float width = box.Width - (2 * inside);
            float height = box.Height - (2 * inside);
            var radii = new CornerRadii(_options.Shape == AvatarShape.Circular ? width / 2 : _radius);
            if (_shadowed)
            {
                context.DrawShadow(x, y, width, height, radii, _cast.Ambient);
                context.DrawShadow(x, y, width, height, radii, _cast.Key);
            }

            if (_ringed)
            {
                float w = _ringWidth;
                context.FillRect(
                    x,
                    y,
                    width,
                    height,
                    new Paint(default(Color)),
                    radii,
                    new Border(new BorderWidths(w, w, w, w), new Paint(_ringColor))
                );
            }
        }
    }
}
