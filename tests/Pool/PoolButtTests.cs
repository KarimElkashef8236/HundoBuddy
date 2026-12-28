using System;
using System.Reflection;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>The butt is lifted for a jump or a masse, and the bridge rises with it: nobody has to know of a button for that.</summary>
internal static class PoolButtTests
{
    private const double Degree = Math.PI / 180;
    private static readonly double[] Rates = { 72, 90, 120 };

    public static void Run()
    {
        MadeUpHands.With(HandMagnet.Strong, All);
        All();
    }

    private static void All()
    {
        Strikes();
        Flat();
        Raising();
        Still();
        Grip();
        Mirrored();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check($"raised butt, {MadeUpHands.Magnet}: {name}", ok, detail);

    /// <summary>Somebody who points down at the middle of the ball, so many degrees steep. The bridge hand lies on the cloth.</summary>
    private static MadeUpHands Steep(int seed, double behind, double degrees, double lead = 0)
    {
        var hands = new MadeUpHands(seed * 7 + 1) { Tremble = MadeUpHands.Rough / 2, Rate = Rates[seed % 3], Now = seed % 97 * 0.0013 };
        hands.Lead = lead * 2 / hands.Rate;
        hands.PutBall(-0.6, 0);
        hands.BridgeBehind = behind;
        hands.LineHigh = hands.Radius + Math.Tan(degrees * Degree) * behind;
        hands.FistBehind = Math.Min(0.9, Math.Max(0.45, 0.32 / Math.Cos(degrees * Degree)));
        return hands;
    }

    /// <summary>
    /// With the bridge 10 to 22 cm behind the ball and the butt 15 to 50 degrees high every stroke strikes, and in the
    /// middle. With 0.8.0 none did from 30, 20 and 12 degrees on. Close to the ball a cue of 20 degrees still draws it.
    /// </summary>
    private static void Strikes()
    {
        string wrong = "";
        int all = 0, struck = 0;
        double worst = 0, worstSpeed = 0, worstSteep = 0;
        foreach (double lead in new[] { 0.0, 1 })
        {
            foreach (double behind in new[] { 0.10, 0.15, 0.22 })
            {
                foreach (double degrees in new[] { 15.0, 20, 30, 40, 50 })
                {
                    foreach (double speed in new[] { 3.0, 5 })
                    {
                        double high = 0, fast = 0, steep = 0;
                        int count = 0;
                        for (int i = 0; i < 24; i++)
                        {
                            MadeUpHands hands = Steep(i, behind, degrees, lead);
                            hands.Until(hands.Swing(speed, i % 2 == 0 ? MadeUpHands.Kind.Faster : MadeUpHands.Kind.Even) + 0.3);
                            all++;
                            if (hands.Strikes.Count != 1)
                            {
                                continue;
                            }
                            count++;
                            high += hands.Strikes[0].High / hands.Radius;
                            fast += hands.Strikes[0].Speed / speed;
                            steep += Math.Asin(-hands.Strikes[0].Way.z) / Degree;
                        }
                        struck += count;
                        (high, fast, steep) = (high / count, fast / count - 1, steep / count - degrees);
                        bool draws = behind * Math.Tan(degrees * Degree) < 0.040;
                        bool isRight = count == 24 && (draws ? high < 0.05 && high > -0.5 : Math.Abs(high) < 0.05) && Math.Abs(fast) < 0.13 && Math.Abs(steep) < 2;
                        wrong += isRight ? "" : $" {behind} m {degrees} deg {speed} m/s: {count}, high {high:0.00}, speed {100 * fast:0} %, {steep:0.0} deg;";
                        (worst, worstSpeed, worstSteep) = (draws ? worst : Math.Max(worst, Math.Abs(high)), Math.Max(worstSpeed, Math.Abs(fast)), Math.Max(worstSteep, Math.Abs(steep)));
                    }
                }
            }
        }
        Check("every stroke from 15 to 50 degrees strikes the middle of the ball", wrong == "", wrong != "" ? wrong :
            $"{struck} of {all}, {worst:0.00} of the radius beside it, {100 * worstSpeed:0} % too fast or slow, {worstSteep:0.0} degrees off at the most");
    }

    /// <summary>
    /// A cue that lies as usual, high and low on the ball, with an arm that swings from its elbow: every picture is the
    /// same to the last digit as if the bridge couldn't rise at all.
    /// </summary>
    private static void Flat()
    {
        FieldInfo highest = typeof(PoolStroke).GetField("_highest", BindingFlags.Static | BindingFlags.NonPublic);
        object usual = highest.GetValue(null);
        int strikes = 0, other = 0, pictures = 0, all = 0;
        try
        {
            for (int i = 0; i < 160; i++)
            {
                double behind = 0.10 + 0.05 * (i % 5), high = -0.45 + 0.07 * (i % 13);
                var tips = new System.Collections.Generic.List<V3>[2];
                for (int turn = 0; turn < 2; turn++)
                {
                    highest.SetValue(null, turn == 0 ? usual : 0.0);
                    MadeUpHands hands = Steep(i, behind, 0);
                    hands.LineHigh = null;
                    hands.High = high * hands.Radius;
                    hands.FistBehind = 0.72;
                    if (Math.Asin(-hands.Line(out _).z) / Degree > 8)
                    {
                        break;
                    }
                    var seen = tips[turn] = new System.Collections.Generic.List<V3>();
                    hands.Seen = (_, view, _) => seen.Add(view.Tip);
                    double touch = hands.Swing(1 + i % 4, MadeUpHands.Kind.Even);
                    hands.Beside = Swinging(hands, touch);
                    hands.Until(touch + 0.2);
                    strikes += hands.Strikes.Count;
                    all++;
                }
                for (int at = 0; tips[1] != null && at < tips[1].Count; at++, pictures++)
                {
                    other += (tips[0][at] - tips[1][at]).Len == 0 ? 0 : 1;
                }
            }
        }
        finally
        {
            highest.SetValue(null, usual);
        }
        Check("with a flat cue nothing changes", all > 150 && strikes == all && other == 0, $"{strikes} of {all} strikes, {other} of {pictures} pictures are others");
    }

    /// <summary>An elbow 35 cm over the fist: taken back 25 cm, the fist is 9 cm higher. At the ball it is where he aimed.</summary>
    private static Func<double, V3> Swinging(MadeUpHands hands, double touch)
    {
        double at = hands.Forward(touch);
        return time =>
        {
            double back = hands.Forward(time) - at;
            return new V3(0, 0, back < 0 ? Math.Min(0.10, back * back / 0.7) : 0);
        };
    }

    /// <summary>
    /// He puts the bridge down as usual and lifts the butt then, quickly or slowly, around the bridge that he sees. While he
    /// does that nothing strikes, the cue never jumps, and the stroke after it hits the ball.
    /// </summary>
    private static void Raising()
    {
        int early = 0, struck = 0, all = 0;
        double fastest = 0, worst = 0, nearest = 1;
        string wrong = "";
        for (int i = 0; i < 240; i++)
        {
            double degrees = 20 + 30 * (i % 7) / 6.0, behind = 0.10 + 0.03 * (i % 5), takes = 0.25 + 0.25 * (i % 4), from = 0.6;
            MadeUpHands hands = Steep(i, behind, degrees, i % 2);
            V3 line = hands.Line(out V3 bridge), low = new(bridge.x, 0, CueClearance.BridgeHeight(hands.Scene, bridge.x, 0));
            V3 end = V3.Add(bridge, line, -hands.FistBehind) - low;
            double first = 5 * Degree, last = Math.Atan2(end.z, -end.x), far = end.Len;
            hands.Beside = time =>
            {
                double part = Math.Max(0, Math.Min(1, (time - from) / takes)), angle = first + (last - first) * part * part * (3 - 2 * part);
                return part >= 1 ? default : new V3(-far * Math.Cos(angle), 0, far * Math.Sin(angle)) - end;
            };
            double swings = from + takes + 0.4, touch = hands.Swing(4, i % 2 == 0 ? MadeUpHands.Kind.Faster : MadeUpHands.Kind.Even, swings);
            V3 tip = default;
            hands.Seen = (input, view, _) =>
            {
                if (input.Shown > hands.Stands && input.Shown < swings)
                {
                    fastest = Math.Max(fastest, (view.Tip - tip).Len / input.Seconds);
                    nearest = Math.Min(nearest, view.Behind);
                }
                tip = view.Tip;
            };
            hands.Until(swings);
            early += hands.Strikes.Count;
            hands.Until(touch + 0.2);
            all++;
            struck += hands.Strikes.Count;
            double high = hands.Strikes.Count == 1 ? Math.Abs(hands.Strikes[0].High) / hands.Radius : 1;
            wrong += high < (behind * Math.Tan(degrees * Degree) < 0.040 ? 0.5 : 0.12) ? "" : $" {behind:0.00} m {degrees:0} deg in {takes} s: {hands.Strikes.Count} {high:0.00}";
            worst = Math.Max(worst, high);
        }
        Check("lifting the butt strikes nothing, and the stroke after it hits", early == 0 && struck == all && wrong == "",
            $"{early} by mistake, {struck} of {all} meant, {worst:0.00} of the radius beside the middle at the most{wrong}");
        Check("meanwhile the tip stays behind the ball and moves no faster than the hand", nearest > 0.005 && fastest < 3,
            $"{1000 * nearest:0} mm behind it at the least, {fastest:0.0} m/s at the most");
    }

    /// <summary>In the stroke itself the bridge stands. The fist swings up at the back of it as an arm does.</summary>
    private static void Still()
    {
        double worst = 0, beside = 0;
        int strikes = 0;
        for (int i = 0; i < 90; i++)
        {
            MadeUpHands hands = Steep(i, 0.15, 15 + i % 3 * 15);
            double touch = hands.Swing(2 + i % 4, MadeUpHands.Kind.Even), first = double.NaN;
            hands.Beside = Swinging(hands, touch);
            hands.Seen = (input, view, _) =>
            {
                if (input.Shown > touch - 0.12 && hands.Strikes.Count == 0)
                {
                    first = double.IsNaN(first) ? view.Bridge.z : first;
                    worst = Math.Max(worst, Math.Abs(view.Bridge.z - first));
                }
            };
            hands.Until(touch + 0.2);
            strikes += hands.Strikes.Count;
            beside = hands.Strikes.Count == 1 ? Math.Max(beside, Math.Abs(hands.Strikes[0].High) / hands.Radius) : 1;
        }
        Check("in the stroke the bridge stands still, though an arm swings", strikes == 90 && worst < 0.001 && beside < 0.15,
            $"{strikes} strikes, it moves {1000 * worst:0.0} mm and the tip is {beside:0.00} of the radius beside the middle at the most");
    }

    /// <summary>With the grip the bridge is as high as that hand, however the butt is held. So a steep cue can also point low.</summary>
    private static void Grip()
    {
        string found = "";
        bool isRight = true;
        foreach (double high in new[] { -0.4, 0.0, 0.3 })
        {
            double sum = 0, height = 0;
            int strikes = 0;
            for (int i = 0; i < 24; i++)
            {
                MadeUpHands hands = Steep(i, 0.15, 30);
                hands.LineHigh += high * hands.Radius;
                hands.High = high * hands.Radius;
                hands.IsGripped = true;
                hands.Disturb = (double time, ref CueInput input) => input.IsHighHeld &= time < 1.2; // Letting go of it later changes nothing.
                double touch = hands.Swing(3, MadeUpHands.Kind.Even, 1.5);
                hands.Until(1.5);
                height = Math.Max(height, Math.Abs(hands.View.Bridge.z - hands.LineHigh.Value));
                hands.Until(touch + 0.2);
                strikes += hands.Strikes.Count;
                sum += hands.Strikes.Count == 1 ? hands.Strikes[0].High / hands.Radius / Math.Cos(30 * Degree) : 0;
            }
            isRight &= strikes == 24 && Math.Abs(sum / 24 - high) < 0.05 && height < 0.002;
            found += $" {high}: {strikes} strikes at {sum / 24:0.00};";
        }
        Check("with the grip it is as high as the hand, and can point low", isRight, found);
    }

    /// <summary>The same hands in a mirror give the same shot in a mirror.</summary>
    private static void Mirrored()
    {
        double worst = 0;
        int strikes = 0;
        for (int i = 0; i < 30; i++)
        {
            var found = new CueStrike[2];
            for (int left = 0; left < 2; left++)
            {
                MadeUpHands hands = Steep(i, 0.15, 10 + i);
                hands.Side = 0.3 * hands.Radius;
                bool isLeft = left == 1;
                hands.Disturb = (double _, ref CueInput input) =>
                {
                    if (isLeft)
                    {
                        input.Grip.y = -input.Grip.y;
                        input.GripNow.y = -input.GripNow.y;
                        input.Alone.y = -input.Alone.y;
                        input.Bridge.y = -input.Bridge.y;
                    }
                };
                hands.Until(hands.Swing(3, MadeUpHands.Kind.Even) + 0.2);
                strikes += hands.Strikes.Count;
                found[left] = hands.Strikes.Count == 1 ? hands.Strikes[0] : default;
            }
            worst = Math.Max(worst, Math.Abs(found[0].Side + found[1].Side) + Math.Abs(found[0].High - found[1].High) + Math.Abs(found[0].Speed - found[1].Speed)
                + Math.Abs(found[0].Way.y + found[1].Way.y));
        }
        Check("a left-handed player gets the mirrored shot", strikes == 60 && worst < 1e-9, $"{strikes} strikes, {worst:0.0e0} off");
    }
}
