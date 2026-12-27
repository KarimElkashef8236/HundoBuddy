using System;

namespace HundoBuddy.Tennis;

/// <summary>What there is to tell about a stroke.</summary>
internal struct StrokeFacts
{
    /// <summary>Metres per second across the face.</summary>
    public double Impact;
    /// <summary>How fast the ball gets away from the blade by itself, m/s along the normal.</summary>
    public double Away;
    /// <summary>Of the ball afterwards.</summary>
    public double Kmh, TurnsPerSecond;
    /// <summary>How far the help turned the ball. 0 also when it only made a serve faster or slower.</summary>
    public double HelpedDegrees;
    /// <summary>How the ball will end, with the help. See <see cref="Flight"/>.</summary>
    public byte Card;
}

/// <summary>
/// From the contact to the ball that leaves the bat, on the PC of the one who struck it.
///
/// The help only touches a ball that would be lost, and only by a few degrees and a little speed. It never changes the
/// spin, and never a ball in flight. A wild ball stays wild, so the player still learns from it. Only the hitter's PC
/// works this out and sends the result, so sines are allowed here.
/// </summary>
internal static class Stroke
{
    // Nobody strikes harder. More than this is the tracking that jumped.
    private const double MostSpeed = 45.0, MostSpin = 1000.0;

    private const double Away = 0.1;           // m/s, how fast the ball gets away from the blade at least.

    private const double Radians = Math.PI / 180.0;
    private const int Steps = 6;               // Of the help for a return, up and down.
    private const double InsideLine = 0.04;    // Metres. A ball that goes out sideways is turned to here.
    private const byte Lands = 0, NetAndLands = 1, OwnSide = 2, NetAndOwnSide = 3, NetAndOut = 5, WallFirst = 9;

    public static Bat BatOf(BatKind kind) => kind switch
    {
        BatKind.Spinny => Bat.Spinny,
        BatKind.Slow => Bat.Slow,
        BatKind.LongPimples => Bat.LongPimples,
        BatKind.Anti => Bat.Anti,
        _ => Bat.AllRound,
    };

    /// <summary>How much of the swing counts. That it isn't all with the slow bat is a help, no rubber, so "Real" has it all.</summary>
    public static double Share(BatKind kind, HelpLevel help) => kind == BatKind.Slow && help != HelpLevel.Off ? TennisNumbers.SlowShare : 1.0;

    /// <summary>The ball after the hit, with the help. False when bat and ball move apart. The result isn't packed yet.</summary>
    /// <remarks>
    /// The slow bat only counts a part of the swing, but it is drawn with all of it. So a ball that flees from it never leaves
    /// slower than the blade that one sees, or it would go through. Whether it only hops so little that it comes to lie on the
    /// bat is for the caller to say, see <see cref="OnBat"/>.
    /// </remarks>
    public static bool Strike(in Contact contact, Rubbers bat, Side by, HitKind kind, HelpLevel help, out Launch launch, out StrokeFacts facts)
    {
        BatKind rubber = bat.Of(contact.IsRed);
        double share = Share(rubber, help);
        // A ball that came in over the rim starts on the face, or it would be in the blade and fall through.
        V3 from = contact.Deep > 0.0 ? V3.Add(contact.Ball, contact.Normal, contact.Deep) : contact.Ball;
        launch = new Launch { P = from, V = contact.BallSpeed, W = contact.BallSpin, By = by, Kind = kind };
        facts = default;
        if (!(V3.Dot(contact.PointSpeed - contact.BallSpeed, contact.Normal) > 0.0))
        {
            return false;
        }
        Ball.RacketHit(BatOf(rubber), ref launch.V, ref launch.W, contact.Normal, contact.BladeSpeed * share, contact.Turning * share, contact.Arm);
        GiveWay(ref launch.V, contact, share);
        facts.Away = V3.Dot(launch.V - contact.PointSpeed, contact.Normal);
        if (facts.Away < Away)
        {
            launch.V = V3.Add(launch.V, contact.Normal, Away - facts.Away);
        }
        launch.V = Shortened(launch.V, MostSpeed);
        launch.W = Shortened(launch.W, MostSpin);
        if (kind == HitKind.Serve)
        {
            HelpServe(ref launch, help, out facts.HelpedDegrees);
        }
        else if (kind != HitKind.Toss)
        {
            Help(ref launch, help, out facts.HelpedDegrees);
        }
        facts.Impact = contact.Impact;
        facts.Kmh = launch.V.Len * 3.6;
        facts.TurnsPerSecond = launch.W.Len / (2.0 * Math.PI);
        facts.Card = Flight.CardOf(launch, false, out _);
        return true;
    }

    /// <summary>The same touch for a ball that comes to lie: how it begins to roll is less than what three pictures tremble.</summary>
    public static void Softly(ref Contact contact, Rubbers bat, Side by, HelpLevel help, out Launch launch)
    {
        contact = contact.Calmed();
        Strike(contact, bat, by, HitKind.Toss, help, out launch, out _); // Nobody aims with it.
    }

    // Beside its middle the bat gives way, and the ball gets less back. A few per cent, but it is there. Not in RacketHit, which
    // the computer turns round to find its stroke.
    private static void GiveWay(ref V3 speed, in Contact contact, double share)
    {
        double up = Math.Max(0.0, contact.Along) / 0.056, aside = contact.Across / 0.060;
        double gives = TennisNumbers.GivesAtTip * up * up + TennisNumbers.GivesAside * aside * aside;
        if (gives > 0.0)
        {
            V3 blade = contact.PointSpeed * share;
            double came = V3.Dot(blade - contact.BallSpeed, contact.Normal), goes = V3.Dot(speed - blade, contact.Normal);
            speed = V3.Add(speed, contact.Normal, (goes - gives * came) / (1.0 + gives) - goes);
        }
    }

    private static V3 Shortened(V3 v, double most)
    {
        double size = v.Len;
        return size > most ? v * (most / size) : v;
    }

    /// <summary>
    /// Returns: the smallest change that lets a near miss land. First sideways towards the line, as far as allowed, then up
    /// and down in six steps. A ball that is too long also gets slower, one in the net only goes higher.
    /// </summary>
    /// <returns>Whether it changed the ball.</returns>
    internal static bool Help(ref Launch launch, HelpLevel help, out double degrees)
    {
        degrees = 0.0;
        if (help == HelpLevel.Off)
        {
            return false;
        }
        byte card = Flight.CardOf(launch, out V3 at);
        if (card == Lands || card == NetAndLands || card == WallFirst)
        {
            return false;
        }
        bool isALot = help == HelpLevel.ALot;
        double most = isALot ? TennisNumbers.ALotTurn : TennisNumbers.LittleTurn;
        double slower = isALot ? TennisNumbers.ALotSlow : TennisNumbers.LittleSlow;
        double near = isALot ? TennisNumbers.ALotNear : TennisNumbers.LittleNear;
        bool isNet = card == OwnSide || card == NetAndOwnSide || card == NetAndOut;
        double way = -Sides.Sign(launch.By), sideways = 0.0;
        if (!isNet)
        {
            if (Math.Max(at.x * way - Ball.HalfLength, Math.Abs(at.y) - Ball.HalfWidth) > near)
            {
                return false;
            }
            double over = Math.Abs(at.y) - (Ball.HalfWidth - InsideLine);
            if (over > 0.0)
            {
                double angle = Math.Atan2(over, Math.Max(0.5, Math.Abs(at.x - launch.P.x))) / Radians;
                sideways = Math.Min(most, angle) * (at.y > 0.0 ? -1.0 : 1.0) * (launch.V.x > 0.0 ? 1.0 : -1.0);
            }
        }
        // A ball that only has to be turned sideways is first tried with that alone.
        for (int step = sideways == 0.0 ? 1 : 0; step <= Steps; step++)
        {
            for (int k = 0; k < (isNet || step == 0 ? 1 : 2); k++)
            {
                double up = most * step / Steps * (isNet || k == 1 ? 1.0 : -1.0), turned = Math.Sqrt(up * up + sideways * sideways);
                if (turned > most + 1e-9)
                {
                    continue;
                }
                Launch trial = launch;
                trial.V = Turned(launch.V, up, sideways, isNet ? 1.0 : 1.0 - slower * step / Steps);
                if (Flight.CardOf(trial, false, out _) <= NetAndLands)
                {
                    launch = trial;
                    degrees = turned;
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Serves: rings of small changes, smallest first, up or down and faster or slower together. A serve has to hit two
    /// courts and fails far more often, so its help may do more.
    /// </summary>
    /// <returns>Whether it changed the ball.</returns>
    internal static bool HelpServe(ref Launch launch, HelpLevel help, out double degrees)
    {
        degrees = 0.0;
        if (help == HelpLevel.Off || Flight.CardOf(launch, false, out _) == Lands)
        {
            return false;
        }
        bool isALot = help == HelpLevel.ALot;
        double most = isALot ? TennisNumbers.ServeTurnALot : TennisNumbers.ServeTurn;
        double change = isALot ? TennisNumbers.ServeChangeALot : TennisNumbers.ServeChange;
        int rings = isALot ? 4 : 3;
        for (int ring = 1; ring <= rings; ring++)
        {
            for (int k = 0; k < Ways; k++)
            {
                double up = most * ring / rings * RingUp[k];
                Launch trial = launch;
                trial.V = Turned(launch.V, up, 0.0, 1.0 + change * ring / rings * RingFaster[k]);
                if (Flight.CardOf(trial, false, out _) == Lands)
                {
                    launch = trial;
                    degrees = Math.Abs(up);
                    return true;
                }
            }
        }
        return false;
    }

    private const int Ways = 8;
    private static readonly double[] RingUp = { 1, -1, 0, 0, 1, -1, 1, -1 }, RingFaster = { 0, 0, -1, 1, -1, -1, 1, 1 };

    /// <summary>The same speed turned up and to the side, in degrees, and made this many times as fast.</summary>
    private static V3 Turned(V3 v, double up, double sideways, double faster)
    {
        double flat = Math.Sqrt(v.x * v.x + v.y * v.y), size = v.Len * faster;
        double height = Math.Atan2(v.z, flat) + up * Radians, along = Math.Atan2(v.y, v.x) + sideways * Radians;
        return new V3(size * Math.Cos(height) * Math.Cos(along), size * Math.Cos(height) * Math.Sin(along), size * Math.Sin(height));
    }
}
