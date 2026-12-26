namespace HundoBuddy.Tennis;

/// <summary>What hides the delay of the line.</summary>
internal static partial class TennisNumbers
{
    // The ball that flies away: the slowest it may be shown, how long it flies at real speed first, how long a change of speed takes.
    public static double SlowestRate = 0.60, FullFor = 0.060, Ease = 0.060;

    // The ball that comes: how long it slides onto its true way, and the largest gap (m) that is hidden like that.
    public static double Blend = 0.070, MostBlend = 0.6;

    // The friend's bat: the longest look ahead with its own speed.
    public static double ShowAhead = 0.040;
}
