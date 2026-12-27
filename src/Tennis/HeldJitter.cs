using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// How much the bat trembles while it is only held: the noise of this very headset, in this very light. No table can say it.
/// Until somebody has held the bat still for a moment nobody knows it, and it is 0.
///
/// The controller's angle trembles as well as its place, so the edge of the blade does more than its middle. Both are measured.
/// </summary>
internal sealed class HeldJitter
{
    /// <summary>The place near the edge that is looked at, in the blade's axes.</summary>
    internal static readonly V3 Aside = new(0.0, 0.05, 0.05);

    private const double Still = 0.30;       // m/s. A hand that only holds the bat sways slower than this.
    private const double StillFor = 0.25;    // Seconds of that, or it may be the end of a stroke.
    private const double Remembers = 1.5;    // Seconds of holding, about.
    private const double KnownAfter = 0.20;  // Seconds of holding that make a first number.

    private const double Changed = 1.5;      // Times. Less than that isn't worth another line in the log.
    private const double NextLine = 60.0;    // Seconds.

    private double _still, _seconds, _middle, _aside; // The last two: squares, times seconds.

    /// <summary>Metres for the middle of the blade, or 0 as long as it isn't known.</summary>
    public double Size => At(0.0);

    /// <summary>The same so many metres from the middle.</summary>
    public double At(double arm)
    {
        double share = arm * arm / V3.Dot(Aside, Aside);
        return _seconds >= KnownAfter ? Math.Sqrt((_middle + Math.Max(0.0, _aside - _middle) * share) / _seconds) : 0.0;
    }

    /// <summary>Whether this goes into the log: when it is known at last, and when it has changed clearly.</summary>
    /// <param name="told">What was written there last, 0 for nothing, and when.</param>
    public static bool IsNews(double trembles, double now, ref double told, ref double toldAt)
    {
        bool isNew = trembles > 0.0 && (told <= 0.0 || (now - toldAt >= NextLine && (trembles > Changed * told || trembles < told / Changed)));
        told = isNew ? trembles : told;
        toldAt = isNew ? now : toldAt;
        return isNew;
    }

    /// <summary>Something came in between: the bat has to be held still anew. What is known stays known.</summary>
    public void Interrupt() => _still = 0.0;

    /// <summary>Once for each picture.</summary>
    /// <param name="seconds">Since the last one.</param>
    /// <param name="speed">m/s, how fast the bat is.</param>
    /// <param name="middle">Metres that the middle of the blade was off a steady way.</param>
    /// <param name="aside">And the place near its edge.</param>
    public void See(double seconds, double speed, double middle, double aside)
    {
        if (!(speed < Still) || !(middle < TennisNumbers.MostJitter) || !(aside < 2.0 * TennisNumbers.MostJitter))
        {
            _still = 0.0;
            return;
        }
        _still += seconds;
        if (_still < StillFor)
        {
            return;
        }
        double keeps = Math.Exp(-seconds / Remembers);
        _seconds = _seconds * keeps + seconds;
        _middle = _middle * keeps + middle * middle * seconds;
        _aside = _aside * keeps + aside * aside * seconds;
    }
}
