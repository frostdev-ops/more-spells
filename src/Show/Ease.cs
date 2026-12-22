// SPDX-License-Identifier: MIT
namespace MoreSpells;

/// <summary>How a value gets from one place to another over time. Everything takes and gives 0 to 1.</summary>
internal static class Ease
{
    internal static double Clamp(double u) => u > 0 ? Math.Min(u, 1) : 0;   // NaN gives 0

    /// <summary>Slow at both ends (smoothstep).</summary>
    internal static double Soft(double u) => Clamp(u) is var x ? x * x * (3 - 2 * x) : 0;

    /// <summary>Slower still at both ends, so a long move has no visible start or stop.</summary>
    internal static double Softer(double u) => Clamp(u) is var x ? x * x * x * (x * (6 * x - 15) + 10) : 0;

    /// <summary>How far <paramref name="t"/> is from <paramref name="from"/> to <paramref name="to"/>.</summary>
    internal static double Over(double t, double from, double to) => Clamp((t - from) / (to - from));

    internal static double Mix(double a, double b, double u) => a + (b - a) * u;
}
