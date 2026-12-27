using System;

namespace HundoBuddy.Pool;

/// <summary>
/// The chalk on my tip. Only with the setting "Chalk matters", and each player has his own: every strike takes some of it
/// off, and touching the cube on the rail with the tip brings it back. Without the setting the tip is always fresh.
///
/// The physics gets <see cref="Friction"/> with the shot, so a tip without chalk slips on both PCs alike.
/// </summary>
internal sealed class CueChalk
{
    /// <summary>What is left of the friction of the tip after eight strikes. Fresh it is <see cref="CueKinds.Fresh"/>.</summary>
    public const double Bare = 0.42;

    private const int Strikes = 8;
    private const double Rolls = 1.03; // The tip still rolls along with the ball a little further out than the bare sum says.

    private double _left = 1;

    /// <summary>The setting.</summary>
    public bool Counts { get; set; }

    /// <summary>For the bar on the panel: 1 fresh, 0 bare. Below 0 the chalk doesn't count, and there is no bar.</summary>
    public double Left => Counts ? _left : -1;

    /// <summary>For <see cref="CueScene.Friction"/>.</summary>
    public double Friction => Counts ? Bare + (CueKinds.Fresh - Bare) * _left : CueKinds.Fresh;

    /// <summary>One strike less.</summary>
    public void Used() => _left = Counts ? Math.Max(0, _left - 1.0 / Strikes) : 1;

    /// <summary>The tip touches the cube, or a new game begins.</summary>
    public void Rub() => _left = 1;

    /// <summary>The part of the radius of the ball at which a tip with so much friction begins to slip: 0.53 fresh, 0.40 bare.</summary>
    public static double Slips(double friction) => Rolls * friction / Math.Sqrt(1 + friction * friction);
}
