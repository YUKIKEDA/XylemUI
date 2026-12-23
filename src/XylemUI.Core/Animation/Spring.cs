using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A damped spring that moves an <see cref="Animation"/>'s value toward a target and carries its speed when the target changes
/// (design §2.14): Flutter's <c>SpringDescription</c> and GPUI's <c>SpringConfig</c>.
/// </summary>
/// <param name="Stiffness">How hard the spring pulls, per unit of distance; finite and above 0.</param>
/// <param name="Damping">How much it slows, per unit of speed; finite and 0 or more.</param>
/// <param name="Mass">The mass it moves; finite and above 0. The default value of the type has 0, and an animation refuses it.</param>
public readonly record struct Spring(float Stiffness, float Damping, float Mass = 1)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "Spring";
        }

        var text = RecordText.Begin("Spring");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a spring that settles without overshooting in about a third of a second: critically damped, stiffness 300, mass 1
    /// (damping 2√300).
    /// </summary>
    public static Spring Default { get; } = new(300, 2 * MathF.Sqrt(300), 1);

    /// <summary>
    /// Throws when the spring cannot settle: a stiffness or a mass of 0 or less, a negative damping, or a value that is not finite.
    /// The default value of the type is such a spring, with a mass of 0.
    /// </summary>
    /// <param name="name">The name of the parameter that gave the spring.</param>
    /// <exception cref="ArgumentOutOfRangeException">The spring cannot settle.</exception>
    internal void Verify(string name)
    {
        bool valid = float.IsFinite(Stiffness) && Stiffness > 0 && float.IsFinite(Damping) && Damping >= 0 && float.IsFinite(Mass) && Mass > 0;
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(
                name,
                this,
                "A spring has a finite stiffness and a finite mass above 0, and a finite damping of 0 or more."
            );
        }
    }

    /// <summary>
    /// Moves a position and a speed by a time toward a target along the spring's exact motion, so that the result does not depend on
    /// the frames' rate and a long time costs no more than a short one (GPUI's <c>SpringConfig::step</c> and <c>propagator</c>, zed
    /// v1.25.3 <c>crates/gpui/src/spring.rs</c> lines 43 to 51 and 87 to 140: the state-transition matrix of the damped oscillator,
    /// in its three cases).
    /// </summary>
    /// <param name="position">The position; moved.</param>
    /// <param name="velocity">The speed, per second; moved.</param>
    /// <param name="target">Where the spring is at rest.</param>
    /// <param name="seconds">The time, 0 or more.</param>
    internal void Step(ref float position, ref float velocity, float target, double seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        // GPUI's tolerance around critical damping, where the other two cases divide by a number near 0.
        const double Tolerance = 1e-4;
        double omega = Math.Sqrt(Stiffness / Mass);
        double zeta = Damping / (2 * Math.Sqrt(Stiffness * Mass));
        double x = position - target;
        double v = velocity;
        double t = seconds;
        double a;
        double b;
        double c;
        double d;
        if (zeta < 1 - Tolerance)
        {
            double decay = zeta * omega;
            double damped = omega * Math.Sqrt(1 - (zeta * zeta));
            double e = Math.Exp(-decay * t);
            (double sine, double cosine) = Math.SinCos(damped * t);
            double sineOverFrequency = sine / damped;
            a = e * (cosine + (decay * sineOverFrequency));
            b = e * sineOverFrequency;
            c = -e * omega * omega * sineOverFrequency;
            d = e * (cosine - (decay * sineOverFrequency));
        }
        else if (zeta > 1 + Tolerance)
        {
            double root = Math.Sqrt((zeta * zeta) - 1);
            double sum = zeta + root;
            double slow = -omega / sum;
            double fast = -omega * sum;
            double denominator = slow - fast;
            double slowE = Math.Exp(slow * t);
            double fastE = Math.Exp(fast * t);
            a = ((-fast * slowE) + (slow * fastE)) / denominator;
            b = (slowE - fastE) / denominator;
            c = slow * fast * (fastE - slowE) / denominator;
            d = ((slow * slowE) - (fast * fastE)) / denominator;
        }
        else
        {
            double e = Math.Exp(-omega * t);
            a = e * (1 + (omega * t));
            b = e * t;
            c = -e * omega * omega * t;
            d = e * (1 - (omega * t));
        }

        position = (float)(target + (a * x) + (b * v));
        velocity = (float)((c * x) + (d * v));
    }

    /// <summary>
    /// Returns whether a position and a speed are at rest at a target: within 1/1,000 of it, and slower than 1/1,000 a second.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="velocity">The speed.</param>
    /// <param name="target">The target.</param>
    /// <returns><see langword="true"/> at rest.</returns>
    internal static bool IsSettled(float position, float velocity, float target) =>
        MathF.Abs(position - target) < 1e-3f && MathF.Abs(velocity) < 1e-3f;
}
