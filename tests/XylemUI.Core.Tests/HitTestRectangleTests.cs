using System.Numerics;
using XylemUI.Tests;

namespace XylemUI.Core.Tests;

// The hit test that drops a region by its rectangle before it reads the region's radii and clips (roadmap row HT1, design §5.0, "Hit
// testing"), compared with the rule it replaced: the distance to the rounded rectangle and every clip for each region. The rule is
// copied here as it was in DisplayList.Hits.cs before the row, and must not follow a change of that file.
public sealed class HitTestRectangleTests
{
    private const int Seeds = 400;

    /// <summary>
    /// Every point hits the node it hit when each region was tested with the distance to its rounded rectangle and all its clips.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 400 display lists, each from its own seed, at scale 1, 1.25, 1.5, or 1.75. A list has 1 to 24 regions, which may be square,
    ///   rounded, empty, or, in one list of 8, up to 3e38 wide and tall, and in another of 8 up to between 2^18 and 2^26, around the
    ///   2^22 up to which a region is dropped by its edges alone, inside random nested clips (square, rounded, and cutting out; past
    ///   two rounded ones, a clip's layer), moves, rotations, scales, a scale by 0, opacity groups, and spans that write no regions.
    ///
    /// Steps:
    /// - Test 60 random points, a point that is not a number on one axis and then on both, and infinite ones; then, for each region,
    ///   its corners, the middles of its edges, its center, and the points 4 pixels past its edges and corners, moved by its transform,
    ///   each exactly, one float below, and one above on each axis.
    ///
    /// Expected:
    /// - Each point hits the same node as with the old rule. Over all the lists, a point on the edge of a square region outside every
    ///   clip hit it, a point one float past it missed, a rounded corner, a clip, and a clip's layer each made a point inside a
    ///   region's rectangle miss it, and a point that is not a number hit a region.
    /// </remarks>
    [Fact]
    public void HitTest_RandomLists_HitsWhatTheDistanceToEveryRegionHits()
    {
        var seen = new Seen();
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            var list = new DisplayList();
            list.Reset(1 + (random.Next(4) * 0.25f));
            int regions = 1 + random.Next(24);
            float reach = (seed % 8) switch
            {
                0 => MathF.Pow(10, 4 + (random.NextSingle() * 34.4f)),
                4 => MathF.Pow(2, 18 + (random.NextSingle() * 8)),
                _ => 200,
            };
            int next = 0;
            while (next < regions)
            {
                WriteScope(list, random, regions, reach, 0, ref next);
            }

            foreach (Vector2 point in Points(list, random))
            {
                NodeHandle expected = OldRule.HitTestAt(list, point, seen);
                NodeHandle actual = list.HitTestAt(point);
                if (expected != actual)
                {
                    Assert.Fail($"Seed {seed}, point {point.X:R}, {point.Y:R}: {actual}, not {expected}.");
                }
            }
        }

        Assert.True(seen.OnSquareEdge > 0, "No point on the edge of a square region outside every clip hit it.");
        Assert.True(seen.PastSquareEdge > 0, "No point just past the edge of a square region outside every clip missed it.");
        Assert.True(seen.CutByCorner > 0, "No rounded corner made a point miss.");
        Assert.True(seen.CutByClip > 0, "No clip made a point inside a region's rectangle miss.");
        Assert.True(seen.CutByLayer > 0, "No clip around a clip's layer made a point miss.");
        Assert.True(seen.NotANumberHit > 0, "No point that is not a number hit a region.");
    }

    // Some regions, then perhaps a scope with more of them inside.
    private static void WriteScope(DisplayList list, Random random, int regions, float reach, int depth, ref int next)
    {
        int here = 1 + random.Next(3);
        for (int i = 0; i < here && next < regions; i++)
        {
            float x = Coordinate(random, reach);
            float y = Coordinate(random, reach);
            float width = random.Next(10) == 0 ? 0 : MathF.Abs(Coordinate(random, reach));
            float height = random.Next(10) == 0 ? 0 : MathF.Abs(Coordinate(random, reach));
            list.HitRegion(new NodeHandle(++next, 1), x, y, width, height, Radii(random));
        }

        if (depth == 5 || random.Next(4) == 0)
        {
            return;
        }

        bool suppressed = list.HitsSuppressed;
        bool scope = true;
        switch (random.Next(9))
        {
            case 0:
            case 1:
                list.PushClip(random.Next(-50, 100), random.Next(-50, 100), 50 + random.Next(200), 50 + random.Next(200), default);
                break;
            case 2:
            case 3:
                list.PushClip(
                    random.Next(-50, 100),
                    random.Next(-50, 100),
                    50 + random.Next(200),
                    50 + random.Next(200),
                    new CornerRadii(5 + random.Next(40))
                );
                break;
            case 4:
                list.PushClipOut(random.Next(-50, 100), random.Next(-50, 100), 20 + random.Next(100), 20 + random.Next(100), Radii(random));
                break;
            case 5:
                list.PushTransform(Matrix3x2.CreateTranslation(random.Next(-30, 30) * (random.Next(2) == 0 ? 1 : 0.3f), random.NextSingle() * 20));
                break;
            case 6:
                list.PushTransform(Matrix3x2.CreateRotation(random.NextSingle() * MathF.Tau, new Vector2(random.Next(200), random.Next(200))));
                break;
            case 7:
                list.PushTransform(Matrix3x2.CreateScale(random.Next(8) == 0 ? 0 : 0.3f + (random.NextSingle() * 2)));
                break;
            default:
                if (random.Next(2) == 0)
                {
                    list.PushOpacity(0.5f);
                }
                else
                {
                    scope = false;
                    list.HitsSuppressed = true;
                }

                break;
        }

        WriteScope(list, random, regions, reach, depth + 1, ref next);
        if (scope)
        {
            list.Pop();
        }

        list.HitsSuppressed = suppressed;
    }

    private static float Coordinate(Random random, float reach) =>
        random.Next(3) switch
        {
            0 => MathF.Round((random.NextSingle() - 0.3f) * reach),
            1 => (random.NextSingle() - 0.3f) * reach,
            _ => random.Next(-10, 200),
        };

    private static CornerRadii Radii(Random random) =>
        random.Next(4) switch
        {
            0 => new CornerRadii(random.Next(1, 40)),
            1 => new CornerRadii(random.Next(2) * 12, random.Next(2) * 30, random.Next(2) * 7.5f, random.Next(2) * 100),
            _ => default,
        };

    private static List<Vector2> Points(DisplayList list, Random random)
    {
        var points = new List<Vector2>
        {
            new(float.NaN, 50),
            new(50, float.NaN),
            new(float.NaN, -1e6f),
            new(float.NaN),
            new(float.PositiveInfinity, 50),
            new(float.NegativeInfinity, float.PositiveInfinity),
        };
        for (int i = 0; i < 60; i++)
        {
            points.Add(
                random.Next(2) == 0
                    ? new(random.Next(-60, 400) + 0.5f, random.Next(-60, 400) + 0.5f)
                    : new(random.NextSingle() * 400, random.NextSingle() * 400)
            );
        }

        foreach (HitTestEntry entry in list.HitEntries)
        {
            Matrix3x2 transform = entry.State >= 0 ? list.States[entry.State].Transform : Matrix3x2.Identity;
            float middleX = (entry.Left * 0.5f) + (entry.Right * 0.5f);
            float middleY = (entry.Top * 0.5f) + (entry.Bottom * 0.5f);
            foreach (float x in (ReadOnlySpan<float>)[entry.Left, middleX, entry.Right, entry.Left - 4, entry.Right + 4])
            {
                foreach (float y in (ReadOnlySpan<float>)[entry.Top, middleY, entry.Bottom, entry.Top - 4, entry.Bottom + 4])
                {
                    Vector2 at = transform.IsIdentity ? new Vector2(x, y) : Vector2.Transform(new Vector2(x, y), transform);
                    points.Add(at);
                    points.Add(new Vector2(MathF.BitDecrement(at.X), at.Y));
                    points.Add(new Vector2(MathF.BitIncrement(at.X), at.Y));
                    points.Add(new Vector2(at.X, MathF.BitDecrement(at.Y)));
                    points.Add(new Vector2(at.X, MathF.BitIncrement(at.Y)));
                }
            }
        }

        return points;
    }

    // What the points of the comparison met, so that a generator that stops making a case fails the test.
    private sealed class Seen
    {
        public int OnSquareEdge;
        public int PastSquareEdge;
        public int CutByCorner;
        public int CutByClip;
        public int CutByLayer;
        public int NotANumberHit;
    }

    // DisplayList.HitTestAt, Holds, InClips, RoundedRectDistance, and CornerArc as of main 1674c8b1, reading the list's records through
    // its spans, with the counts of Seen added.
    private static class OldRule
    {
        public static NodeHandle HitTestAt(DisplayList list, Vector2 physicalPoint, Seen seen)
        {
            ReadOnlySpan<HitTestEntry> entries = list.HitEntries;
            for (int i = entries.Length - 1; i >= 0; i--)
            {
                if (Holds(list, entries[i], physicalPoint, seen))
                {
                    seen.NotANumberHit += float.IsNaN(physicalPoint.X) || float.IsNaN(physicalPoint.Y) ? 1 : 0;
                    return entries[i].Node;
                }
            }

            return default;
        }

        private static bool Holds(DisplayList list, in HitTestEntry entry, Vector2 point, Seen seen)
        {
            Vector2 local = point;
            if (entry.State >= 0)
            {
                StateRecord state = list.States[entry.State];
                if (!InClips(list, state, point))
                {
                    if (state.Transform.IsIdentity && RectDistance(point, entry) <= 0)
                    {
                        seen.CutByClip++;
                    }

                    return false;
                }

                if (!state.Transform.IsIdentity)
                {
                    if (!Matrix3x2.Invert(state.Transform, out Matrix3x2 inverse))
                    {
                        return false;
                    }

                    local = Vector2.Transform(point, inverse);
                }
            }

            float distance = RoundedRectDistance(local, entry.Left, entry.Top, entry.Right - entry.Left, entry.Bottom - entry.Top, entry.Radii);
            if (entry.State < 0 && entry.Group < 0 && entry.Radii == default)
            {
                seen.OnSquareEdge += distance == 0 ? 1 : 0;
                seen.PastSquareEdge += distance is > 0 and < 0.01f ? 1 : 0;
            }

            if (distance > 0)
            {
                seen.CutByCorner += RectDistance(local, entry) <= 0 ? 1 : 0;
                return false;
            }

            for (int group = entry.Group; group >= 0; group = list.Groups[group].ClipLayer)
            {
                int around = list.Groups[group].State;
                if (around >= 0 && !InClips(list, list.States[around], point))
                {
                    seen.CutByLayer++;
                    return false;
                }
            }

            return true;
        }

        private static float RectDistance(Vector2 point, in HitTestEntry entry) =>
            RoundedRectDistance(point, entry.Left, entry.Top, entry.Right - entry.Left, entry.Bottom - entry.Top, default);

        private static bool InClips(DisplayList list, in StateRecord state, Vector2 point)
        {
            Vector4 rect = state.ClipRect;
            if (MathF.Max(MathF.Max(rect.X - point.X, point.X - rect.Z), MathF.Max(rect.Y - point.Y, point.Y - rect.W)) > 0)
            {
                return false;
            }

            foreach (ClipCommand clip in list.Clips.Slice(state.ClipStart, state.ClipCount))
            {
                float distance = RoundedRectDistance(Vector2.Transform(point, clip.Inverse), clip.X, clip.Y, clip.Width, clip.Height, clip.Radii);
                if (clip.Outside ? distance < 0 : distance > 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static float RoundedRectDistance(Vector2 p, float x, float y, float width, float height, in CornerRadii radii)
        {
            Vector2 halfSize = new(width * 0.5f, height * 0.5f);
            Vector2 fromCenter = p - (new Vector2(x, y) + halfSize);
            Vector2 edge = Vector2.Abs(fromCenter) - halfSize;
            Vector2 topLeft = -fromCenter - halfSize + new Vector2(radii.TopLeft);
            Vector2 bottomRight = fromCenter - halfSize + new Vector2(radii.BottomRight);
            bool falling = (topLeft.X > 0 && topLeft.Y > 0) || (bottomRight.X > 0 && bottomRight.Y > 0);
            Vector2 first = falling ? topLeft : new Vector2(fromCenter.X, -fromCenter.Y) - halfSize + new Vector2(radii.TopRight);
            Vector2 second = falling ? bottomRight : new Vector2(-fromCenter.X, fromCenter.Y) - halfSize + new Vector2(radii.BottomLeft);
            float d = CornerArc(MathF.Max(edge.X, edge.Y), first, falling ? radii.TopLeft : radii.TopRight);
            return CornerArc(d, second, falling ? radii.BottomRight : radii.BottomLeft);
        }

        private static float CornerArc(float d, Vector2 q, float radius) => q.X > 0 && q.Y > 0 && radius > 0 ? MathF.Max(d, q.Length() - radius) : d;
    }
}
