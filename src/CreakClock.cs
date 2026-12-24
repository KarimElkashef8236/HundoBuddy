using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Decides when the hull groans.
///
/// How often on average, in an hour, by depth as a share of the ship's crush depth:
///                                 below 50 %   50 %   75 %   90 %   100 %
///   while the depth changes            0         8     19     33      47
///   at the same depth for 5 minutes    0         3      6     11      16
/// A fast dive (over 2.5 m/s, deeper than 100 m) brings one soon and then about two a minute, for as long as it lasts.
/// There are always at least 20 seconds in between. Beyond the crush depth the game makes sounds of its own.
///
/// One game decides, the one that moves the ship. Everyone else aboard keeps a clock that is always slower, and that
/// starts again with every groan that arrives. It only runs out when nobody decides: the other player is off the ship,
/// has no HundoBuddy, or has the groaning turned off. From then on that clock runs like any other.
/// </summary>
internal sealed class CreakClock
{
    internal const float Quiet = 0.5f, Least = 20f;
    private const float RareGap = 480f, OftenGap = 75f, DiveGap = 28f;
    private const float FastSink = 2.5f, FastFor = 4f, FastBelow = 100f;
    private const float SameDepth = 10f, SettledAfter = 300f, SettledSlower = 3f;
    private const float Patience = 1.3f; // More than the difference between the longest and the shortest wait.

    private float _left, _since, _sinking, _depth, _settled;
    private bool _patient;

    /// <summary>Whether the ship has been going down fast for a while.</summary>
    public bool DivingFast { get; private set; }

    /// <summary>You just came aboard.</summary>
    public void Board(float depth, bool patient, float chance)
    {
        _depth = depth;
        _settled = 0f;
        _sinking = 0f;
        DivingFast = false;
        Restart(patient, chance);
    }

    /// <summary>The hull just groaned, whoever decided it.</summary>
    /// <param name="chance">A random number from 0 to 1.</param>
    public void Restart(bool patient, float chance)
    {
        _patient = patient;
        _since = 0f;
        _left = 0.4f + 1.2f * chance + (patient ? Patience : 0f);
    }

    /// <summary>True when the hull should groan now. Called about once a second.</summary>
    /// <param name="sinking">How fast the ship goes down, in metres a second.</param>
    /// <param name="crushing">Whether the game itself is crushing the hull now.</param>
    public bool Tick(float seconds, float depth, float crushDepth, float sinking, bool crushing)
    {
        _since += seconds;
        if (Mathf.Abs(depth - _depth) > SameDepth)
        {
            _depth = depth;
            _settled = 0f;
        }
        _settled += seconds;

        _sinking = sinking > FastSink && depth > FastBelow ? _sinking + seconds : 0f;
        bool fast = _sinking >= FastFor;
        if (fast && !DivingFast)
        {
            _left = Mathf.Min(_left, 0.3f + (_patient ? Patience : 0f));
        }
        DivingFast = fast;

        if (crushing)
        {
            return false;
        }
        float perSecond = 1f / Gap(depth / Mathf.Max(crushDepth, 1f)) / (_settled > SettledAfter ? SettledSlower : 1f);
        _left -= seconds * (fast ? Mathf.Max(perSecond, 1f / DiveGap) : perSecond);
        return _left <= 0f && _since >= Least;
    }

    /// <summary>The usual seconds between two groans at this share of the crush depth. Endless in shallow water.</summary>
    internal static float Gap(float share) => share < Quiet
        ? float.PositiveInfinity
        : RareGap * Mathf.Pow(OftenGap / RareGap, (Mathf.Min(share, 1f) - Quiet) / (1f - Quiet));

    /// <summary>0 a creak, 1 a groan, 2 a heavy one. Heavy ones are rare, and only near the limit or in a fast dive.</summary>
    internal static int Level(float share, bool divingFast, float chance)
    {
        float heavy = 0.25f * Mathf.Clamp01((share - 0.8f) / 0.2f) + (divingFast ? 0.1f : 0f);
        float medium = 0.6f * Mathf.Clamp01((share - 0.5f) / 0.5f) + (divingFast ? 0.2f : 0f);
        return chance < heavy ? 2 : chance < heavy + medium ? 1 : 0;
    }
}
