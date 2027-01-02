using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.E2E;

// The drags of a schedule's columns (row SC12, design §13.1, "予定表の列の表示", "測ること"): the week of 30 resources of
// ScheduleCost.Columns.cs, without a look, with an app that lets every change and takes none. Timed, in the stages of the other scenes,
// are the frames of a drag of the first appointment Tab stops at: to the next column, and back to its own a slot down, by turns, which
// asks the app each time; of its end, a slot out and back; with the pointer at the right or the left edge, which scrolls the columns,
// 40 frames at each by turns; and of a trace over the free time before 6:00, a slot longer and back. A step that asked nothing, a
// scroll that did not move, or a trace that gave no new appointment throws.
internal static partial class ScheduleCost
{
    public static int RunColumnsDrag()
    {
        UiThread.Initialize();
        using var report = new Report("schedule-columns-drag");
        using var scene = ScheduleScene.Columns(fluent: false, a11y: false, people: 30, days: 7, drags: true);
        scene.MeasureColumnsDrag(report, "drag_");
        return 0;
    }

    private sealed partial class ScheduleScene
    {
        public void MeasureColumnsDrag(Report report, string prefix)
        {
            ScrollState columns = RowsOf();
            Rect box = FirstColumnBox();
            Vector2 start = columns.OffsetValue;
            int slot = (int)box.Height / 2;
            int width = (int)box.Width;
            (int x, int y) = ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));

            Press(x, y, x, y + slot);
            int side = 0;
            Measure(report, prefix + "columns_", samples: 501, sample =>
            {
                int asked = _asked;
                side = 1 - side;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, x + (side * width), y + slot)));
                Require(_asked == asked + 1, "The drag did not come to another column.");
                return stage;
            });
            Release(x, y);

            int end = (int)(box.Y + box.Height) - 2;
            Press(x, end, x, end + slot);
            side = 0;
            Measure(report, prefix + "end_", samples: 501, sample =>
            {
                int asked = _asked;
                side = 1 - side;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, x, end + (slot * (1 + side)))));
                Require(_asked == asked + 1, "The drag did not come to another slot.");
                return stage;
            });
            Release(x, end);

            int moved = 0;
            Press(x, y, x + 20, y);
            Measure(report, prefix + "edge_", samples: 501, sample =>
            {
                Vector2 before = columns.OffsetValue;
                int edge = ((sample + 100) / 40) % 2 == 0 ? (int)ColumnsWidth - 5 : (int)box.X + 3;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, edge, y)));
                moved += columns.OffsetValue != before ? 1 : 0;
                return stage;
            });
            Require(moved > 300, $"The edges scrolled in {moved} frames of 601.");
            Release(x, y);

            // Two hours before 6:00 is a free time, and the slot after it.
            columns.ScrollTo(start - new Vector2(0, 2 * box.Height));
            _frames.RunFrame();
            _draft = null;
            int free = (int)box.Y + 2;
            Press(x, free, x, free + slot);
            int longer = 0;
            Measure(report, prefix + "trace_", samples: 501, sample =>
            {
                longer = 1 - longer;
                return Time(() => _input.Handle(Mouse(PointerInputKind.Move, x, free + (slot * longer))));
            });
            Release(x, free + (slot * longer));
            Require(_draft is not null, "The trace gave no new appointment.");
        }

        // The box of the appointment that Tab stops at: an hour high, where the slot has half of it.
        private Rect FirstColumnBox()
        {
            float slot = float.MaxValue;
            for (int i = 0; i < 20; i++)
            {
                _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
                _frames.RunFrame();
                Rect box = _tree.WindowBoxOf(_tree.MainWindow.Focus.Focused);
                if (box.Height > 1.5f * slot)
                {
                    return box;
                }

                slot = box.Height;
            }

            throw new InvalidOperationException("Tab stopped at no appointment.");
        }
    }
}
