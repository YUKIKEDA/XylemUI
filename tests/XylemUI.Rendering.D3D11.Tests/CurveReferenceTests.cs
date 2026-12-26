using System.Numerics;

namespace XylemUI.Rendering.D3D11.Tests;

// The reference the ellipses are compared with, against its own definition.
public sealed class CurveReferenceTests
{
    /// <summary>
    /// The reference's distance to an ellipse, which takes the points it samples from a table, is to the bit the one that works each
    /// point out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An ellipse at (40.5, 30.25): a common one, a circle of a pixel, and one a hundred times as wide as high.
    ///
    /// Steps:
    /// - At 24 places in and around it, take the reference's distance, and the distance made without the table: the nearest of 4,096
    ///   points, each worked out, refined by the same search.
    ///
    /// Expected:
    /// - The same bits at each place.
    /// </remarks>
    [Theory]
    [InlineData(30f, 22f)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(100f, 1f)]
    public void Ellipse_FromItsTable_IsTheSameBits(float width, float height)
    {
        var center = new Vector2(40.5f, 30.25f);
        var radii = new Vector2(width, height);
        for (int i = 0; i < 24; i++)
        {
            Vector2 p = center + (radii * new Vector2(((i % 6) - 2.7f) * 0.5f, ((i / 6) - 1.4f) * 0.8f));

            float distance = CurveReference.Ellipse(p, center, radii);

            Assert.Equal(BitConverter.SingleToInt32Bits(Computed(p - center, radii)), BitConverter.SingleToInt32Bits(distance));
        }
    }

    private static float Computed(Vector2 q, Vector2 radii)
    {
        const int Samples = 4096;
        int best = 0;
        for (int i = 1; i < Samples; i++)
        {
            if (Distance(i * MathF.Tau / Samples) < Distance(best * MathF.Tau / Samples))
            {
                best = i;
            }
        }

        float low = (best - 1) * MathF.Tau / Samples;
        float high = (best + 1) * MathF.Tau / Samples;
        for (int i = 0; i < 60; i++)
        {
            float a = low + ((high - low) / 3);
            float b = high - ((high - low) / 3);
            (low, high) = Distance(a) < Distance(b) ? (low, b) : (a, high);
        }

        float distance = Distance((low + high) / 2);
        float inside = (q.X * q.X / (radii.X * radii.X)) + (q.Y * q.Y / (radii.Y * radii.Y));
        return inside > 1 ? distance : -distance;

        float Distance(float t) => Vector2.Distance(q, new Vector2(radii.X * MathF.Cos(t), radii.Y * MathF.Sin(t)));
    }
}
