using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.E2E;

// The drags of a timeline (row SC9, design §13.1, "予定表のタイムライン", "測ること"): the week of 300 resources of ScheduleCost.Timeline.cs,
// without a look, with an app that lets every change and takes none. Timed, in the stages of the other scenes, are the frames of a
// drag of the first appointment Tab stops at, 6:00 to 7:00 of the first resource: a slot to the right in its row, and two slots to
// the right in the row below, by turns, which asks the app each time; of its start and of its end, a slot out and back; with the
// pointer at the right or the left edge of the time, which scrolls it, 40 frames at each by turns; and of a trace over the free time
// before 6:00, a slot longer and back. Then, "two_", the first drag again where that appointment is of the first two resources, so
// that it shows in two rows (design §13.1, "測ること"). A step that asked nothing, a scroll that did not move, or a trace that gave
// no new appointment throws.
internal static partial class ScheduleCost
{
    public static int RunTimelineDrag()
    {
        UiThread.Initialize();
        using var report = new Report("schedule-timeline-drag");
        using (var scene = ScheduleScene.Timeline("drag", a11y: false))
        {
            scene.MeasureTimelineDrag(report, "drag_", all: true);
        }

        using (var scene = ScheduleScene.Timeline("drag-two", a11y: false))
        {
            scene.MeasureTimelineDrag(report, "two_", all: false);
        }

        return 0;
    }

    private sealed partial class ScheduleScene
    {
        // How far the time moves right for the drags of the edges: four hours of the default width.
        private const int Away = 240;

        public void MeasureTimelineDrag(Report report, string prefix, bool all)
        {
            ScrollState rows = RowsOf();
            (Rect box, float pitch) = FirstBox();
            Vector2 start = rows.OffsetValue;
            float slot = box.Width / 2;
            (int x, int y) = ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));

            Press(x, y, x + (int)slot, y);
            int down = 0;
            Measure(report, prefix + "rows_", samples: 501, sample =>
            {
                int asked = _asked;
                down = 1 - down;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, x + (int)(slot * (1 + down)), y + (int)(down * pitch))));
                Require(_asked == asked + 1, "The drag did not come to another row.");
                return stage;
            });
            Release(x, y);
            if (!all)
            {
                return;
            }

            // The edges are dragged with the box away from the ends of the time shown, where a drag scrolls: the box is at the left end of
            // the time first, and a pointer past it would scroll the time under it between the frames measured.
            rows.ScrollTo(start - new Vector2(Away, 0));
            _frames.RunFrame();
            foreach (
                (string name, int at, int way) in new[] { ("start_", (int)box.X + Away + 2, -1), ("end_", (int)(box.X + box.Width) + Away - 2, 1) }
            )
            {
                Press(at, y, at + (way * (int)slot), y);
                int side = 0;
                Measure(report, prefix + name, samples: 501, sample =>
                {
                    int asked = _asked;
                    side = 1 - side;
                    Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, at + (way * (int)slot * (1 + side)), y)));
                    Require(_asked == asked + 1, $"The drag of the {name[..^1]} at {at} did not come to another slot in sample {sample}.");
                    return stage;
                });
                Release(at, y);
            }

            rows.ScrollTo(start);
            _frames.RunFrame();

            // The time starts where 6:00 is at first; the window is 960 wide.
            int moved = 0;
            Press(x, y, x + (int)slot, y);
            Measure(report, prefix + "edge_", samples: 501, sample =>
            {
                Vector2 before = rows.OffsetValue;
                int edge = ((sample + 100) / 40) % 2 == 0 ? 955 : (int)box.X + 3;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, edge, y)));
                moved += rows.OffsetValue != before ? 1 : 0;
                return stage;
            });
            Require(moved > 300, $"The edges scrolled in {moved} frames of 601.");
            Release(x, y);
            rows.ScrollTo(start - new Vector2(4 * box.Width, 0));
            _frames.RunFrame();

            // 3:00 to 3:30 of the first resource, and the slot after.
            int free = (int)(box.X + box.Width + 2);
            _draft = null;
            Press(free, y, free + (int)slot, y);
            int longer = 0;
            Measure(report, prefix + "trace_", samples: 501, sample =>
            {
                longer = 1 - longer;
                return Time(() => _input.Handle(Mouse(PointerInputKind.Move, free + (int)(slot * longer), y)));
            });
            Release(free + (int)(slot * longer), y);
            Require(_draft is not null, "The trace gave no new appointment.");
            rows.ScrollTo(start);
            _frames.RunFrame();
        }

        // The box of the appointment that Tab stops at after the first heading, and how far the next row's is below it.
        private (Rect Box, float Pitch) FirstBox()
        {
            Rect widest = default;
            for (int i = 0; i < 20; i++)
            {
                _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
                _frames.RunFrame();
                Rect box = _tree.WindowBoxOf(_tree.MainWindow.Focus.Focused);
                if (box.Width > widest.Width)
                {
                    widest = box;
                }
                else if (widest.Width > 0 && box.Width < widest.Width / 2 && box.Y > widest.Y)
                {
                    PressKey(Key.Down);
                    _frames.RunFrame();
                    Rect next = _tree.WindowBoxOf(_tree.MainWindow.Focus.Focused);
                    PressKey(Key.Up);
                    _frames.RunFrame();
                    Require(next.Y > box.Y, "Down did not come to the next row.");
                    return (box, next.Y - box.Y);
                }
            }

            throw new InvalidOperationException("Tab stopped at no appointment after a heading.");
        }

        private void PressKey(Key key) =>
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));

        private void Press(int x, int y, int toX, int toY)
        {
            _input.Handle(Mouse(PointerInputKind.Move, x, y));
            _input.Handle(Mouse(PointerInputKind.Down, x, y));
            _input.Handle(Mouse(PointerInputKind.Move, toX, toY));
            _frames.RunFrame();
        }

        private void Release(int x, int y)
        {
            _input.Handle(Mouse(PointerInputKind.Up, x, y));
            _frames.RunFrame();
        }
    }
}
