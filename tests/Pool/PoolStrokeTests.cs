using System;
using System.Collections.Generic;
using System.Text;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>From two hands to a cue and a strike.</summary>
internal static class PoolStrokeTests
{
    private const double Degree = Math.PI / 180;
    private static readonly double[] Rates = { 72, 90, 120 };
    private static readonly MadeUpHands.Kind[] Kinds = { MadeUpHands.Kind.Faster, MadeUpHands.Kind.Even, MadeUpHands.Kind.Slower };

    /// <summary>What was measured for 0.9.0, with its strong hand.</summary>
    public static void Run() => MadeUpHands.With(HandMagnet.Strong, All);

    /// <summary>The strokes themselves have to be as good with a calm hand. How the bridge comes to stand is in <see cref="PoolCalmTests"/>.</summary>
    internal static void Strokes()
    {
        Errors("a rough one that SteamVR guesses 22 ms ahead", MadeUpHands.Rough, 0.022, 0.07, 0.13);
        Seen();
        Spin();
        Ahead();
        Trials();
        Feathers();
        Breaks();
        Jabs();
        Creeps();
        SteadyHand();
        OverBall();
        BallBehind();
        Lost();
        Leaning();
        Settings();
        RealTouches();
        Push();
        Left();
        Disturbed();
        Garbage();
    }

    private static void Check(string name, bool ok, string detail = "") =>
        Program.Check(MadeUpHands.Magnet == HandMagnet.Strong ? name : $"{MadeUpHands.Magnet} {name}", ok, detail);

    private static void All()
    {
        Errors("a calm hand", MadeUpHands.Calm, 0, 0.026, 0.03);
        Errors("a rough one", MadeUpHands.Rough, 0, 0.05, 0.05);
        Errors("a rough one that SteamVR guesses 22 ms ahead", MadeUpHands.Rough, 0.022, 0.07, 0.13);
        Seen();
        Spin();
        Ahead();
        NoLead();
        Trials();
        Feathers();
        Breaks();
        Jabs();
        Creeps();
        Bridge();
        Rest();
        Hands();
        SteadyHand();
        HighBridge();
        OverBall();
        BallBehind();
        Lost();
        Leaning();
        Settings();
        Slips();
        Chalk();
        Follow();
        RealBalls();
        RealTouches();
        Push();
        Held();
        Left();
        Double();
        Sideways();
        Disturbed();
        Garbage();
    }

    private static MadeUpHands Hands(int seed, double tremble = MadeUpHands.Calm) => new(seed) { Tremble = tremble, Now = (seed % 97) * 0.0013 };

    /// <summary>Metres from the drawn tip to the ball, for any cue that was drawn.</summary>
    private static double Behind(MadeUpHands hands, V3 tip, V3 way) =>
        CueMoment.Behind(tip, way, new V3(hands.Ball.x, hands.Ball.y, hands.Radius), hands.Radius, Tip(hands), out _, out _);

    private static double Tip(MadeUpHands hands) => CueKinds.Of(hands.Scene.Table.Kind, hands.Scene.Cue).TipRadius;

    // ---------- How true a strike is ----------

    /// <summary>
    /// The main thing: the speed and the direction of the real hand come out, for a soft, a middle and a hard stroke that is
    /// still getting faster, even, or already slowing down, at 72, 90 and 120 uneven pictures a second of which 4 % are lost.
    /// </summary>
    /// <param name="spread">What the speed may be off, one standard deviation, and with what is always off as well.</param>
    private static void Errors(string who, double tremble, double lead, double spread, double whole)
    {
        double turned = 0;
        int strokes = 0, twice = 0, none = 0;
        // Seconds that a slow cue is drawn behind the hand: the real speed is the one of that moment.
        double[] speeds = { 0.3, 1, 2, 4, 8 }, later = { 0.024, 0.012, 0.004, 0, 0 };
        for (int at = 0; at < speeds.Length; at++)
        {
            double speed = speeds[at], worstSpread = 0, worst = 0, worstMean = 0;
            foreach (MadeUpHands.Kind kind in Kinds)
            {
                foreach (double rate in Rates)
                {
                    double sum = 0, squares = 0, ways = 0;
                    int count = 0;
                    for (int i = 0; i < 100; i++)
                    {
                        MadeUpHands hands = Hands(i * 7 + 1, tremble);
                        hands.Lead = lead;
                        hands.Rate = rate;
                        double touch = hands.Swing(speed, kind);
                        hands.Until(touch + 0.3);
                        strokes++;
                        none += hands.Strikes.Count == 0 ? 1 : 0;
                        twice += hands.Strikes.Count > 1 ? 1 : 0;
                        if (hands.Strikes.Count == 0)
                        {
                            continue;
                        }
                        CueStrike strike = hands.Strikes[0];
                        double off = strike.Speed / (lead > 0 ? hands.RealSpeed(strike.At - later[at]) : speed) - 1;
                        count++;
                        sum += off;
                        squares += off * off;
                        ways += Math.Pow(Math.Acos(Math.Min(1, V3.Dot(hands.Line(out _), strike.Way))) / Degree, 2);
                    }
                    double mean = sum / count, all = squares / count;
                    worstMean = Math.Max(worstMean, Math.Abs(mean));
                    worstSpread = Math.Max(worstSpread, Math.Sqrt(all - mean * mean));
                    worst = Math.Max(worst, Math.Sqrt(all));
                    turned = Math.Max(turned, Math.Sqrt(ways / count));
                }
            }
            Check($"stroke: {who} strikes at its own speed, {speed} m/s", worstSpread <= spread && worst <= whole,
                $"spread {100 * worstSpread:0.0} %, always off {100 * worstMean:0.0} %, together {100 * worst:0.0} %");
        }
        Check($"stroke: {who} strikes along its own line", turned < 0.15, $"{turned:0.000} degrees");
        // Three lost pictures in a row are a gap, and nobody knows what the hand did in it.
        Check($"stroke: {who} strikes once with each stroke", twice == 0 && none <= strokes / 100, $"{strokes} strokes, {none} went through, {twice} struck twice");
    }

    /// <summary>SteamVR leaves the measured place away now and then. Such a picture is no jump, and spoils no speed.</summary>
    private static void NoLead()
    {
        int strikes = 0, strokes = 0;
        double worst = 0, squares = 0;
        for (int i = 0; i < 400; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            (hands.Lead, hands.Rate) = (0.022, Rates[i % 3]);
            var chance = new System.Random(i);
            double part = i % 4 == 0 ? 0.5 : 0.1, speed = 0.4 * Math.Pow(12, i / 399.0);
            hands.Disturb = (double now, ref CueInput input) =>
            {
                if (chance.NextDouble() < part)
                {
                    (input.Lead, input.GripNow) = (0, input.Grip);
                }
            };
            hands.Until(hands.Swing(speed, Kinds[i % 3]) + 0.3);
            strokes++;
            strikes += hands.Strikes.Count;
            if (hands.Strikes.Count == 1)
            {
                double off = hands.Strikes[0].Speed / hands.RealSpeed(hands.Strikes[0].At) - 1;
                worst = Math.Max(worst, Math.Abs(off));
                squares += off * off;
            }
        }
        double all = Math.Sqrt(squares / strikes);
        Check("stroke: pictures without a measured place spoil no speed", strikes >= strokes - 4 && strikes <= strokes && all < 0.12 && worst < 0.45,
            $"{strikes} of {strokes} strike, {100 * all:0.0} % off, {100 * worst:0} % at the most");
    }

    /// <summary>What you see is what strikes: the drawn tip is at the ball at that moment, and moves with that speed.</summary>
    private static void Seen()
    {
        double worstPlace = 0, worstSpeed = 0, worstJump = 0, worstReal = 0;
        for (int i = 0; i < 300; i++)
        {
            MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
            hands.Rate = Rates[i % 3];
            hands.Side = hands.Between(-0.4, 0.4) * hands.Radius;
            hands.High = hands.Between(-0.3, 0.4) * hands.Radius;
            double angle = hands.Between(-Math.PI, Math.PI), speed = Math.Exp(hands.Between(Math.Log(0.3), Math.Log(6)));
            hands.Way = new V3(Math.Cos(angle), Math.Sin(angle), 0);
            double touch = hands.Swing(speed, Kinds[i % 3]);
            var tips = new List<CueMoment>();
            hands.Seen = (input, view, _) =>
            {
                tips.Add(new CueMoment { Time = input.Shown, Tip = view.Tip, Way = view.Way });
                if (view.State == CueState.Planted && input.Shown > hands.Stands && Math.Abs(view.Speed) < 0.02 && (input.Grip - view.Bridge).Len > 0.2)
                {
                    // Standing: the drawn cue has to be the one that the hands hold. With the fist at the bridge a tremble turns it far.
                    worstReal = Math.Max(worstReal, Math.Acos(Math.Min(1, V3.Dot(hands.Line(out V3 _), view.Way))) / Degree);
                }
            };
            hands.Until(touch + 0.15);
            if (hands.Strikes.Count != 1)
            {
                continue;
            }
            CueStrike strike = hands.Strikes[0];
            int after = tips.FindIndex(tip => tip.Time >= strike.At);
            CueMoment before = tips[after - 1], then = tips[after];
            CueMoment met = CueMoment.Between(before, then, (strike.At - before.Time) / (then.Time - before.Time));
            worstPlace = Math.Max(worstPlace, Math.Abs(Behind(hands, met.Tip, met.Way)));
            double drawn = V3.Dot(then.Tip - before.Tip, then.Way) / (then.Time - before.Time);
            worstSpeed = Math.Max(worstSpeed, Math.Abs(drawn - strike.Speed) / (0.03 + strike.Speed));
            for (int k = 1; k < tips.Count; k++)
            {
                // Nothing on the screen jumps: planting slides within a tenth of a second, and the swing is no faster than the hand.
                double most = Math.Max(1.3 * speed / 0.85, 4) * (tips[k].Time - tips[k - 1].Time) + 0.004;
                worstJump = Math.Max(worstJump, (tips[k].Tip - tips[k - 1].Tip).Len / most);
            }
        }
        Check("stroke: the drawn tip is at the ball when it strikes", worstPlace < 0.0001, $"{worstPlace * 1000:0.000} mm");
        Check("stroke: the drawn cue moves with the speed that strikes", worstSpeed < 0.25, $"{100 * worstSpeed:0} % at the most, from one picture to the next");
        Check("stroke: the drawn cue never jumps", worstJump < 1, $"{worstJump:0.00} of what a hand does");
        Check("stroke: the drawn cue points where the hands point", worstReal < 0.6, $"{worstReal:0.00} degrees at the most");
    }

    /// <summary>The place on the ball: right is right, high is high.</summary>
    private static void Spin()
    {
        double worst = 0;
        bool isEach = true;
        for (int i = 0; i < 200; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            hands.Side = hands.Between(-0.5, 0.5) * hands.Radius;
            hands.High = hands.Between(-0.3, 0.45) * hands.Radius; // Lower than that the rail lifts the butt.
            hands.Until(hands.Swing(1.5, MadeUpHands.Kind.Even) + 0.1);
            isEach &= hands.Strikes.Count == 1;
            if (hands.Strikes.Count == 1)
            {
                // Sideways and up are measured across the cue, which isn't level.
                V3 line = hands.Line(out V3 _), aim = V3.Add(V3.Add(new V3(0, 0, 0), new V3(hands.Way.y, -hands.Way.x, 0), hands.Side), new V3(0, 0, 1), hands.High);
                CueMoment.Behind(aim, line, default, hands.Radius, Tip(hands), out double side, out double high);
                worst = Math.Max(worst, Math.Max(Math.Abs(hands.Strikes[0].Side - side), Math.Abs(hands.Strikes[0].High - high)));
            }
        }
        Check("stroke: the tip meets the ball where the cue points, to 1.5 mm", isEach && worst < 0.0015, $"{worst * 1000:0.00} mm");
    }

    /// <summary>The sound has to know of a strike 64 ms before, and has to be taken back when he stops.</summary>
    private static void Ahead()
    {
        double worst = 0, worstSpeed = 0;
        int told = 0, strokes = 0, taken = 0, wrong = 0;
        foreach (double speed in new[] { 0.5, 1, 2, 4, 8 })
        {
            for (int i = 0; i < 60; i++)
            {
                MadeUpHands hands = Hands(i + 1);
                double touch = hands.Swing(speed, Kinds[i % 3]), at = 0, will = 0, since = 0;
                hands.Seen = (input, _, _) =>
                {
                    if (hands.Strikes.Count == 0 && hands.Stroke.WillStrike(0.064, out double when, out double fast, out bool _))
                    {
                        since = since > 0 ? since : input.Shown;
                        (at, will) = (when, fast);
                    }
                };
                hands.Until(touch + 0.1);
                strokes++;
                if (since > 0 && hands.Strikes.Count == 1)
                {
                    told++;
                    worst = Math.Max(worst, Math.Abs(at - hands.Strikes[0].At));
                    worstSpeed = Math.Max(worstSpeed, Math.Abs(will / hands.Strikes[0].Speed - 1));
                }
            }
        }
        for (int i = 0; i < 100; i++)
        {
            // He stops 4 mm before the ball, again and again.
            MadeUpHands hands = Hands(i + 1);
            hands.Forward = time => time < 0.6 ? 0 : -0.049 + 0.075 * Math.Cos(6 * (Math.Min(3.8, time) - 0.6) * (1 + 0.01 * i) + 0.858);
            bool will = false;
            hands.Seen = (_, _, _) =>
            {
                bool now = hands.Stroke.WillStrike(0.064, out _, out _, out _);
                taken += will && !now ? 1 : 0;
                will = now;
            };
            hands.Until(4);
            wrong += hands.Strikes.Count + (will ? 1 : 0);
        }
        Check("stroke: a strike is known before it comes", told >= strokes * 0.95 && worst < 0.012,
            $"{told} of {strokes}, the last word is off by {worst * 1000:0.0} ms and {100 * worstSpeed:0} % at the most");
        Check("stroke: a hand that stops takes its strike back", wrong == 0 && taken > 0, $"{taken} taken back in 100 hands with 30 trial strokes each");
    }

    /// <summary>The line of the ball is worked out for the speed that he tries.</summary>
    private static void Trials()
    {
        MadeUpHands hands = Hands(3);
        double first = hands.Stroke.TrialSpeed;
        hands.Forward = time => time < 0.6 ? 0 : -0.08 + 0.08 * Math.Cos(12 * (time - 0.6)) - 0.01;
        hands.Until(3);
        Check("stroke: the trial strokes tell how hard it will be", first == 2 && Math.Abs(hands.Stroke.TrialSpeed - 0.96) < 0.06 && hands.Strikes.Count == 0,
            $"{hands.Stroke.TrialSpeed:0.00} of 0.96 m/s");
    }

    /// <summary>
    /// Trial strokes that turn just before the ball, while SteamVR guesses 30 ms ahead: as if the hand never turned, and so
    /// the cue was drawn in the ball. Whoever aims so close must not strike.
    /// </summary>
    private static void Feathers()
    {
        string wrong = "", found = "";
        foreach (double lead in new[] { 0, 0.022, 0.030 })
        {
            foreach (double speed in new[] { 0.6, 1.0, 1.5 })
            {
                foreach (double before in new[] { 0.003, 0.005 })
                {
                    int struck = 0, all = 0;
                    for (int i = 0; i < 90; i++, all++)
                    {
                        MadeUpHands hands = Hands(i * 7 + 1, MadeUpHands.Rough / 2);
                        (hands.Lead, hands.Rate) = (lead, Rates[i % 3]);
                        double size = 0.05 + 0.05 * speed, turning = speed / size, gap = 0.03 - before;
                        hands.Forward = time => time < 0.7 ? 0 : gap - size + size * Math.Cos(turning * (time - 0.7)) - gap * Math.Exp(-6 * (time - 0.7));
                        hands.Until(0.7 + 8 * Math.PI / turning + 0.5); // Four of them.
                        struck += hands.Strikes.Count > 0 ? 1 : 0;
                    }
                    string one = $" {1000 * lead:0} ms {speed} m/s {1000 * before:0} mm: {struck}";
                    found += lead == 0.030 && speed >= 1 ? one : "";
                    wrong += struck > 0.05 * all ? one : "";
                }
            }
        }
        Check("stroke: a trial stroke that ends 3 mm before the ball strikes nothing", wrong == "", wrong == "" ? $"of 90 hands{found}" : wrong);
    }

    /// <summary>
    /// A hard stroke with the same guess, and with a far worse one: it strikes, and with its own speed. The hardest that an
    /// arm can do, and a guess of 50 ms, are taken for a jump of the tracking now and then. Without the mending 84 of 90
    /// strike at 10 m/s, and with four pictures 89, 90, 83 and 73 from 4 m/s on.
    /// </summary>
    private static void Breaks()
    {
        string wrong = "";
        double worst = 0;
        foreach (double speed in new[] { 3.0, 4, 6, 8, 10 })
        {
            foreach (double pictures in new[] { 2, 4 })
            {
                int struck = 0;
                double squares = 0;
                for (int i = 0; i < 90; i++)
                {
                    MadeUpHands hands = Hands(i * 7 + 1, MadeUpHands.Rough / 2);
                    hands.Rate = Rates[i % 3];
                    hands.Lead = pictures / hands.Rate;
                    hands.Until(hands.Swing(speed, Kinds[i / 3 % 3]) + 0.3);
                    struck += hands.Strikes.Count;
                    double off = hands.Strikes.Count == 1 ? hands.Strikes[0].Speed / hands.RealSpeed(hands.Strikes[0].At) - 1 : 0;
                    squares += off * off;
                }
                double all = Math.Sqrt(squares / 90);
                worst = pictures == 2 ? Math.Max(worst, all) : worst;
                int least = speed == 10 ? pictures == 2 ? 82 : 68 : pictures == 2 ? 90 : 78;
                wrong += struck >= least ? "" : $" {speed} m/s, {pictures} pictures ahead: {struck}";
            }
        }
        Check("stroke: a hard stroke still strikes, however far ahead its places were guessed", wrong == "" && worst < 0.12,
            wrong == "" ? $"its speed is off by {100 * worst:0.0} % at the most" : wrong);
    }

    /// <summary>A short push out of standing still, 3 cm to the ball: an arm can do that, and it isn't a jump of the tracking.</summary>
    private static void Jabs()
    {
        int struck = 0;
        double sum = 0, squares = 0;
        for (int i = 0; i < 300; i++)
        {
            MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
            hands.Rate = Rates[i % 3];
            double gains = 5 + 0.15 * i, stop = 1 + Math.Sqrt(0.16 / gains);
            hands.Forward = time => time < 1 ? 0 : time < stop ? 0.5 * gains * (time - 1) * (time - 1) : 0.08;
            hands.Until(stop + 0.3);
            struck += hands.Strikes.Count;
            double off = hands.Strikes.Count == 1 ? hands.Strikes[0].Speed / Math.Sqrt(0.06 * gains) - 1 : 0;
            sum += off;
            squares += off * off;
        }
        Check("stroke: a short push out of standing still strikes too", struck >= 285 && struck <= 300 && Math.Abs(sum / 300) < 0.15 && Math.Sqrt(squares / 300) < 0.2,
            $"{struck} of 300, {100 * sum / 300:0} % off, {100 * Math.Sqrt(squares / 300):0} % together");
    }

    /// <summary>
    /// While he aims his hand creeps nearer to the ball, and then he pushes without drawing back: a safety, or a soft poke.
    /// That has to strike as well, in the first shot and in every one after it.
    /// </summary>
    private static void Creeps()
    {
        int first = 0, second = 0, strokes = 0;
        for (int i = 0; i < 180; i++)
        {
            double creeps = 0.003 + 0.017 * (i % 6) / 5;
            strokes++;
            MadeUpHands hands = Hands(i + 1);
            hands.Forward = Creeping(hands.PlantAt, creeps);
            hands.Until(hands.PlantAt + 2.5);
            first += hands.Strikes.Count;

            hands = Hands(i + 1);
            hands.Until(hands.Swing(1, Kinds[i % 3]) + 0.5);
            int before = hands.Strikes.Count;
            double lets = hands.Now, plants = lets + 0.5;
            hands.Disturb = (double now, ref CueInput input) => input.IsPlantHeld = now > plants;
            hands.Forward = Creeping(plants, creeps);
            hands.Until(plants + 2.5);
            second += before == 1 ? hands.Strikes.Count - before : 1;
        }
        Check("stroke: a push out of a hand that creeps forward strikes, in the second shot as in the first", first >= strokes - 2 && second >= strokes - 2,
            $"{first} and {second} of {strokes}");
    }

    /// <summary>A second of aiming in which the hand creeps so far, and then half a sine of 24 cm with 1.2 m/s at its fastest.</summary>
    private static Func<double, double> Creeping(double plants, double creeps) => time => time < plants ? 0 : time < plants + 1 ? creeps * (time - plants)
        : creeps + 0.12 * (1 - Math.Cos(Math.Min(Math.PI, 10 * (time - plants - 1))));

    // ---------- The bridge ----------

    private static void Bridge()
    {
        MadeUpHands hands = Hands(5);
        double planted = 0;
        V3 place = default;
        bool stays = true;
        CueFeel all = CueFeel.None;
        hands.BridgeBeside = time => time < 1 ? default : new V3(0.05 * Math.Sin(9 * time), 0.05 * Math.Sin(7 * time), 0.03 * Math.Sin(5 * time));
        hands.Seen = (input, view, feel) =>
        {
            all |= feel;
            if ((feel & CueFeel.Planted) != 0)
            {
                planted = input.Shown;
            }
            if (view.State == CueState.Planted && input.Shown > planted + 0.12)
            {
                place = place.Len > 0 ? place : view.Bridge;
                stays &= (view.Bridge - place).Len < 0.002;
            }
        };
        hands.Until(0.15);
        bool wasLoose = hands.View.State == CueState.InBothHands;
        hands.Until(planted > 0 ? 0 : 0.35);
        double behind = hands.View.Behind;
        hands.Until(3);
        Check("stroke: the trigger plants the bridge", wasLoose && hands.View.State == CueState.Planted && planted > 0.19 && planted < 0.24, $"{planted:0.000} s");
        Check("stroke: then the tip is 3 cm behind the ball", Math.Abs(behind - 0.03) < 0.002, $"{behind * 100:0.00} cm");
        Check("stroke: the bridge stands still, whatever the hand does", stays);
        hands.BridgeBeside = _ => new V3(0, 0.45, 0);
        hands.Until(3.1);
        Check("stroke: a hand that goes away takes the bridge with it", hands.View.State != CueState.Planted);
        hands.BridgeBeside = null;
        hands.Until(3.5);
        bool isLoose = hands.View.State == CueState.InBothHands;
        hands.PlantAt = 3.7;
        hands.Until(4);
        Check("stroke: and it needs a new pull of the trigger", isLoose && hands.View.State == CueState.Planted);

        // The grip of the cue hand: the hand slides along the cue, and the cue stays.
        V3 tip = hands.View.Tip;
        double fist = (hands.View.Tip - hands.View.Grip).Len, worst = 0;
        hands.Forward = time => time < 4.1 ? 0 : -0.15 * Math.Min(1, (time - 4.1) / 0.5);
        hands.Disturb = (double time, ref CueInput input) => input.IsGripHeld = time > 4.05 && time < 4.8;
        hands.Seen = (_, view, _) => worst = Math.Max(worst, (view.Tip - tip).Len);
        hands.Until(4.78);
        Check("stroke: with the grip the hand slides along the cue", worst < 0.004 && Math.Abs((hands.View.Tip - hands.View.Grip).Len - fist - 0.15) < 0.004,
            $"the tip moved {worst * 1000:0.0} mm");
        hands.Seen = null;
        hands.Disturb = null;
        double touch = 5.5;
        hands.Forward = time => -0.15 - (time < 4.9 ? 0 : 0.1 * Math.Sin(Math.PI * Math.Min(1.5, (time - 4.9) / 0.5)));
        hands.Until(touch);
        Check("stroke: and strikes from there", hands.Strikes.Count == 1);

        // Without the trigger nothing strikes.
        MadeUpHands loose = Hands(6);
        loose.PlantAt = 100;
        loose.Until(loose.Swing(1, MadeUpHands.Kind.Even) + 0.5);
        Check("stroke: a cue in two loose hands strikes nothing", loose.Strikes.Count == 0 && loose.View.State == CueState.InBothHands);
    }

    private static void Rest()
    {
        // The bridge hand is far away from the line, the trigger is pulled, and the rest comes.
        MadeUpHands hands = Hands(7);
        hands.BridgeBeside = _ => new V3(-0.1, 0.6, 0);
        CueFeel all = CueFeel.None;
        hands.Seen = (_, _, feel) => all |= feel;
        double touch = hands.Swing(1.5, MadeUpHands.Kind.Even, 0.9);
        hands.Until(0.8);
        bool isThere = hands.View.State == CueState.OnRest && (all & CueFeel.RestCame) != 0;
        double behind = new V3(hands.View.Bridge.x - hands.Ball.x, hands.View.Bridge.y - hands.Ball.y, 0).Len;
        hands.Until(touch + 0.2);
        Check("stroke: too far for the hand: the rest stands there", isThere && Math.Abs(behind - 0.22) < 0.003, $"{behind * 100:0.0} cm behind the ball");
        Check("stroke: and strikes like a hand", hands.Strikes.Count == 1 && Math.Abs(hands.Strikes[0].Speed / 1.5 - 1) < 0.08);

        MadeUpHands one = Hands(8);
        one.Scene.IsOneHanded = true;
        one.PlantAt = 100;
        one.Disturb = (double time, ref CueInput input) => (input.IsTriggerHeld, input.IsBridgeSeen) = (time > 0.2, false);
        touch = one.Swing(1.5, MadeUpHands.Kind.Even, 0.9);
        one.Until(0.8);
        isThere = one.View.State == CueState.OnRest;
        one.Until(touch + 0.2);
        Check("stroke: one hand is enough with the setting", isThere && one.Strikes.Count == 1);

        MadeUpHands two = Hands(8);
        two.PlantAt = 100;
        two.Disturb = one.Disturb;
        two.Until(two.Swing(1.5, MadeUpHands.Kind.Even, 0.9) + 0.2);
        Check("stroke: and not without it", two.Strikes.Count == 0 && two.View.State == CueState.InOneHand);
    }

    /// <summary>When the cue lies in both hands, and that it doesn't flicker between the two.</summary>
    private static void Hands()
    {
        MadeUpHands hands = Hands(9, MadeUpHands.Rough);
        hands.PlantAt = 100;
        int changes = 0;
        CueState last = CueState.InBothHands;
        double worst = 0;
        V3 tip = default;
        // The bridge hand goes away slowly, over the border at 1.1 m, and comes back.
        hands.BridgeBeside = time => new V3(0.55 * 0.5 * (1 - Math.Cos(time)), 0, 0);
        hands.Seen = (input, view, _) =>
        {
            changes += view.State != last ? 1 : 0;
            worst = tip.Len > 0 ? Math.Max(worst, (view.Tip - tip).Len / Math.Max(0.008, input.Seconds)) : 0;
            (last, tip) = (view.State, view.Tip);
        };
        hands.Until(2 * Math.PI);
        Check("stroke: hands far apart hold the cue in one of them", changes == 2, $"{changes} changes");
        Check("stroke: and it slides from one to the other", worst < 3, $"{worst:0.0} m/s at the tip");
    }

    private static void SteadyHand()
    {
        // The fist swings 2 cm to the side while it strokes: 1.6 degrees.
        double[] off = new double[3];
        for (int i = 0; i < 3; i++)
        {
            MadeUpHands hands = Hands(11);
            hands.Scene.Steady = (SteadyHelp)i;
            double touch = hands.Swing(1.5, MadeUpHands.Kind.Even, 1.2);
            hands.Beside = time => new V3(0, time < 1.2 ? 0 : 0.02 * Math.Min(1, (time - 1.2) / (touch - 1.2)), 0);
            hands.Disturb = (double time, ref CueInput input) => input.IsTriggerHeld = time > 1.0;
            hands.Until(touch + 0.2);
            off[i] = hands.Strikes.Count == 1 ? Math.Abs(Math.Atan2(hands.Strikes[0].Way.y, hands.Strikes[0].Way.x)) / Degree : 100;
        }
        Check("stroke: steady takes half of a swing to the side away, locked takes all", off[0] > 1.3 && off[0] < 1.7
            && Math.Abs(off[1] / off[0] - 0.5) < 0.1 && off[2] < 0.1,
            $"{off[0]:0.00}, {off[1]:0.00} and {off[2]:0.00} degrees");

        // While he stands the line has to come back to the hand: he aims, and nothing lags behind for good.
        MadeUpHands slow = Hands(12);
        slow.Scene.Steady = SteadyHelp.Half;
        slow.Beside = time => new V3(0, time < 1 ? 0 : Math.Min(0.03, 0.03 * (time - 1)), 0);
        slow.Until(4.5);
        double left = Math.Abs(Math.Atan2(slow.View.Way.y, slow.View.Way.x) - Math.Atan2(-0.03, 0.72)) / Degree;
        Check("stroke: steady lets him aim", left < 0.15, $"{left:0.000} degrees left");
    }

    private static void HighBridge()
    {
        MadeUpHands hands = Hands(13);
        hands.BridgeBeside = _ => new V3(0, 0, 0.18);
        hands.Disturb = (double _, ref CueInput input) => input.IsHighHeld = true;
        hands.Until(0.6);
        double height = hands.View.Bridge.z;
        MadeUpHands low = Hands(13);
        low.BridgeBeside = hands.BridgeBeside;
        low.Until(0.6);
        Check("stroke: with the grip the bridge is as high as the hand", Math.Abs(height - 0.205) < 0.004 && Math.Abs(low.View.Bridge.z - 0.045) < 0.004,
            $"{height * 100:0.0} and {low.View.Bridge.z * 100:0.0} cm");
    }

    /// <summary>A ball right behind the cue ball: the cue passes over it.</summary>
    private static void OverBall()
    {
        MadeUpHands over = Hands(14);
        over.Scene.Layout.Put(3, over.Ball.x - 2 * over.Radius - 0.002, 0);
        double least = 1;
        over.Seen = (input, view, _) =>
        {
            if (view.State == CueState.Planted && input.Shown > over.Stands + 0.1)
            {
                V3 to = new V3(over.Ball.x - 2 * over.Radius - 0.002, 0, over.Radius) - view.Tip;
                double along = V3.Dot(to, view.Way);
                least = Math.Min(least, along < 0 ? Math.Sqrt(V3.Dot(to, to) - along * along) - over.Radius : to.Len - over.Radius);
            }
        };
        over.Until(over.Swing(1.5, MadeUpHands.Kind.Even) + 0.01);
        Check("stroke: the cue passes over a ball that is in the way", over.Strikes.Count == 1 && least > 0.004,
            $"{over.Strikes.Count} strikes, the middle of the cue {least * 1000:0.0} mm over the ball, lifted {Math.Asin(-over.View.Way.z) / Degree:0} degrees");
        MadeUpHands not = Hands(14);
        not.Scene.MayJump = false;
        not.Scene.Layout.Put(3, not.Ball.x - 2 * not.Radius - 0.002, 0);
        not.Until(not.Swing(1.5, MadeUpHands.Kind.Even) + 0.01);
        Check("stroke: a steep cue strikes only when that is allowed", not.Strikes.Count == 0 && not.View.Solid < 0.6);
    }

    /// <summary>
    /// A ball anywhere between the bridge and the cue ball: the cue is raised as much as it has to be, never more, and every
    /// stroke strikes. With 0.8.0 a ball 36 mm beside the line, which the cue all but passes, stood it up to 72 degrees and
    /// nothing could be struck, and so did one that lay less than a centimetre behind the cue ball.
    /// </summary>
    private static void BallBehind()
    {
        string wrong = "";
        int strikes = 0, all = 0;
        double steepest = 0;
        for (double behind = 0; behind < 0.215; behind += behind < 0.08 ? 0.0065 : 0.02)
        {
            for (double beside = 0; beside <= 0.0451; beside += 0.0025)
            {
                MadeUpHands hands = Hands(all + 1);
                double radius = hands.Radius, apart = Math.Sqrt(behind * behind + beside * beside), least = 1, steep = 0;
                if (apart < 2 * radius + 0.0003 || behind < radius)
                {
                    continue;
                }
                var ball = new V3(hands.Ball.x - behind, beside, radius);
                hands.Scene.Layout.Put(3, ball.x, ball.y);
                double touch = hands.Swing(2, Kinds[all % 3]);
                hands.Seen = (input, view, _) =>
                {
                    if (view.State == CueState.Planted && input.Shown > hands.Stands + 0.1 && input.Shown < touch)
                    {
                        double along = V3.Dot(ball - view.Tip, view.Way);
                        least = along < 0 ? Math.Min(least, Math.Sqrt(V3.Dot(ball - view.Tip, ball - view.Tip) - along * along) - radius) : least;
                        steep = Math.Max(steep, Math.Asin(-view.Way.z) / Degree);
                    }
                };
                hands.Until(touch + 0.1);
                all++;
                strikes += hands.Strikes.Count;
                steepest = Math.Max(steepest, steep);
                // 38 mm over the middle of that ball, and at 0.3 of the radius over the middle of the cue ball.
                double over = Math.Sqrt(Math.Max(0, 0.038 * 0.038 - beside * beside)), needs = Math.Asin(Math.Max(0, Math.Min(1, (over - 0.3 * radius) / behind))) / Degree;
                bool isRight = hands.Strikes.Count == 1 && least > 0.006 && steep < Math.Max(5, needs + 7)
                    && Math.Sqrt(Math.Pow(hands.Strikes[0].Side, 2) + Math.Pow(hands.Strikes[0].High, 2)) < 0.45 * radius;
                wrong += isRight || wrong.Length > 300 ? "" : $" {1000 * behind:0}/{1000 * beside:0} mm: {hands.Strikes.Count}, {steep:0} degrees for {needs:0}, {1000 * least:0.0} mm;";
            }
        }
        Check("stroke: over a ball behind the cue ball it is raised as little as it can be, and always strikes", wrong == "" && all > 150,
            $"{strikes} of {all}, at the most {steepest:0} degrees{wrong}");
    }

    // ---------- What goes wrong ----------

    private static void Lost()
    {
        // Two pictures without the hand, in the middle of the way to the ball: nobody notices.
        int struck = 0;
        double worst = 0;
        for (int i = 0; i < 200; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            hands.Missing = 0;
            double touch = hands.Swing(1.5, Kinds[i % 3]), from = touch - 0.09 + 0.0004 * i;
            hands.Disturb = (double time, ref CueInput input) => input.IsCueSeen = time < from || time > from + 0.030;
            hands.Until(touch + 0.2);
            struck += hands.Strikes.Count;
            worst = hands.Strikes.Count == 1 ? Math.Max(worst, Math.Abs(hands.Strikes[0].Speed / 1.5 - 1)) : worst;
        }
        Check("stroke: a moment without the hand is bridged", struck >= 196 && struck <= 200 && worst < 0.15,
            $"{struck} of 200 strikes, {100 * worst:0} % off at the most");

        MadeUpHands gone = Hands(21);
        int twice = 0;
        gone.Seen = (_, _, feel) => twice += (feel & CueFeel.LostTwice) != 0 ? 1 : 0;
        gone.Disturb = (double time, ref CueInput input) => input.IsCueSeen = time % 1 < 0.5;
        gone.Until(0.9);
        bool isLost = gone.View.State == CueState.Lost && gone.View.Solid < 0.95;
        gone.Until(1.3);
        bool isBack = gone.View.State == CueState.Planted;
        gone.Until(5);
        Check("stroke: a lost hand holds the cue still, and it comes back", isLost && isBack);
        Check("stroke: the second time it says how to hold it, once", twice == 1, $"{twice}");
        MadeUpHands bad = Hands(22);
        bad.Disturb = (double time, ref CueInput input) =>
        {
            input.Grip = time % 0.3 < 0.1 ? new V3(double.NaN, 0, 0) : input.Grip;
            input.GripNow = time % 0.7 < 0.1 ? new V3(double.PositiveInfinity, 0, 0) : input.GripNow;
            input.Bridge = time % 0.5 < 0.1 ? new V3(0, double.NaN, 0) : input.Bridge;
            input.Alone = time % 0.4 < 0.1 ? default : input.Alone;
            input.Lead = 0.02;
        };
        bool isNumber = true;
        bad.Seen = (_, view, _) => isNumber &= view.Tip.Len < 10 && Math.Abs(view.Way.Len - 1) < 1e-6 && view.Solid >= 0.5 && view.Behind < 10;
        bad.Until(4);
        Check("stroke: places that are no numbers never reach the picture", isNumber);
    }

    private static void Leaning()
    {
        MadeUpHands hands = Hands(23);
        int warned = 0;
        hands.Seen = (_, _, feel) => warned += (feel & CueFeel.Leans) != 0 ? 1 : 0;
        hands.PlantAt = 100;
        hands.BridgeBeside = time => new V3(0, 0, time < 1 ? 0.1 : -0.5 * Math.Min(0.4, time - 1));
        hands.Until(10);
        int first = warned;
        MadeUpHands sits = Hands(24);
        int other = 0;
        sits.Seen = (_, _, feel) => other += (feel & CueFeel.Leans) != 0 ? 1 : 0;
        sits.BridgeBeside = _ => new V3(0, 0, -0.3);
        sits.Until(5);
        Check("stroke: a hand that sinks into the table warns once", first == 1 && other == 0, $"{first}, and {other} for a hand in the lap");
    }

    private static void Settings()
    {
        int Strikes(Action<MadeUpHands> change)
        {
            int count = 0;
            for (int i = 0; i < 20; i++)
            {
                MadeUpHands hands = Hands(i + 1);
                change(hands);
                hands.Until(hands.Swing(1.5, Kinds[i % 3]) + 0.3);
                count += hands.Strikes.Count;
            }
            return count;
        }
        int plain = Strikes(_ => { });
        int turn = Strikes(hands => hands.Scene.MayStrike = false);
        int menu = Strikes(hands => hands.Disturb = (double time, ref CueInput input) => input.IsReady = time < 1);
        int none = Strikes(hands => hands.Scene.Layout.Take(PoolBalls.Cue));
        Check("stroke: only in the own turn, without a menu, and with a cue ball", plain == 20 && turn == 0 && menu == 0 && none == 0,
            $"{plain}, {turn}, {menu}, {none}");
        // Every table and cue has its own ball and tip.
        string wrong = "";
        foreach (TableSize table in Enum.GetValues(typeof(TableSize)))
        {
            foreach (CueKind cue in Enum.GetValues(typeof(CueKind)))
            {
                MadeUpHands hands = Hands(3);
                (hands.Scene.Table, hands.Scene.Cue) = (TablePlan.Of(table), cue);
                hands.Until(hands.Swing(2, MadeUpHands.Kind.Even) + 0.2);
                wrong += hands.Strikes.Count == 1 && Math.Abs(hands.Strikes[0].Speed / 2 - 1) < 0.05 && hands.Strikes[0].Cue == cue ? "" : $" {table} {cue}";
            }
        }
        Check("stroke: it strikes on every table with every cue", wrong == "", wrong);
        // A PC that only gets half of the pictures done: they come evenly, but far apart.
        int slow = 0;
        double worst = 0;
        for (int i = 0; i < 120; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            (hands.Rate, hands.Missing) = (i % 2 == 0 ? 45 : 36, 0);
            double speed = 0.3 * Math.Pow(20, i / 119.0);
            hands.Until(hands.Swing(speed, Kinds[i % 3]) + 0.2);
            slow += hands.Strikes.Count;
            worst = hands.Strikes.Count == 1 ? Math.Max(worst, Math.Abs(hands.Strikes[0].Speed / speed - 1)) : worst;
        }
        Check("stroke: it strikes with 36 and 45 pictures a second too", slow >= 114 && slow <= 120 && worst < 0.3, $"{slow} of 120, {100 * worst:0} % off at the most");
    }

    /// <summary>The red dot has to come where the real physics slips, on every table with every cue.</summary>
    private static void Slips()
    {
        string wrong = "";
        foreach (TableSize table in Enum.GetValues(typeof(TableSize)))
        {
            foreach (CueKind cue in new[] { CueKind.Usual, CueKind.LowSquirt, CueKind.Jump })
            {
                double full = Struck(table, cue, 0.48), red = Struck(table, cue, 0.52), far = Struck(table, cue, 0.60);
                wrong += red > 0.87 * full && far < 0.65 * full ? "" : $" {table} {cue} {full:0.00} {red:0.00} {far:0.00}";
            }
        }
        Check("stroke: the tip slips where the dot is red, and not before", wrong == "", wrong);
        wrong = "";
        foreach (TableSize table in Enum.GetValues(typeof(TableSize)))
        {
            // The same with a tip that has lost all its chalk: it holds until 0.40 of the radius, and not further.
            double full = Struck(table, CueKind.Usual, 0.36, CueChalk.Bare), red = Struck(table, CueKind.Usual, 0.39, CueChalk.Bare);
            double far = Struck(table, CueKind.Usual, 0.48, CueChalk.Bare);
            wrong += red > 0.87 * full && far < 0.55 * full ? "" : $" {table} {full:0.00} {red:0.00} {far:0.00}";
        }
        Check("stroke: and without chalk nearer to the middle", wrong == "", wrong);
    }

    /// <summary>Eight strikes take the chalk off, and the dot gets red earlier with each of them.</summary>
    private static void Chalk()
    {
        var chalk = new CueChalk();
        chalk.Used();
        bool isFresh = chalk.Friction == CueKinds.Fresh && chalk.Left < 0;
        chalk.Counts = true;
        double first = chalk.Left, least = 1;
        for (int i = 0; i < 12; i++)
        {
            chalk.Used();
            least = Math.Min(least, chalk.Left);
            isFresh &= i != 3 || Math.Abs(chalk.Friction - 0.51) < 1e-9;
        }
        double bare = chalk.Friction;
        chalk.Rub();
        Check("stroke: chalk goes with eight strikes and comes back from the cube", isFresh && first == 1 && least == 0 && Math.Abs(bare - 0.42) < 1e-9
            && chalk.Friction == CueKinds.Fresh && Math.Abs(CueChalk.Slips(0.60) - 0.53) < 0.001 && Math.Abs(CueChalk.Slips(0.42) - 0.40) < 0.002);
        double[] seen = new double[2];
        bool[] slips = new bool[2];
        double sent = 0;
        for (int i = 0; i < 2; i++)
        {
            MadeUpHands hands = Hands(3, 0);
            hands.Scene.Friction = i == 0 ? CueKinds.Fresh : CueChalk.Bare;
            hands.Side = 0.45 * (hands.Radius + CueKinds.Of(hands.Scene.Table.Kind, CueKind.Usual).TipRadius);
            double touch = hands.Swing(2, MadeUpHands.Kind.Even);
            int at = i;
            hands.Seen = (_, view, _) =>
            {
                if (hands.Strikes.Count == 0)
                {
                    seen[at] = view.FromMiddle;
                    slips[at] |= hands.Stroke.WillStrike(0.05, out double _, out double _, out bool isMiscue) && isMiscue;
                }
            };
            hands.Until(touch + 0.1);
            sent = hands.Strikes[0].Round().Friction;
        }
        Check("stroke: the dot and the sound know how much chalk there is", Math.Abs(seen[0] - 0.45) < 0.01 && seen[1] > 0.58 && !slips[0] && slips[1]
            && Math.Abs(sent - CueChalk.Bare) < 0.001, $"{seen[0]:0.00} and {seen[1]:0.00}");
    }

    /// <summary>m/s of the ball right after a strike with 2 m/s on its right side.</summary>
    private static double Struck(TableSize table, CueKind cue, double part, double friction = CueKinds.Fresh)
    {
        TableBody body = TableBodies.Of(table, ClothSpeed.Normal);
        var balls = new[] { new PoolBall { z = body.R, Mode = BallMode.Rest, Pocket = -1 } };
        var sim = new PoolSim(body);
        var stick = new CueStick(8);
        PoolStrike.Round(new V3(1, 0, 0), 2, part * (body.R + CueKinds.Of(table, cue).TipRadius), 0, cue, false, friction).ToStick(stick, table, body, balls[0]);
        sim.Start(balls, stick);
        while (sim.Tick * PoolSim.TickTime < 0.012 && sim.Step())
        {
        }
        return balls[0].vx;
    }

    // ---------- After the touch ----------

    /// <summary>
    /// A follow-through of 10 to 30 cm, still getting faster, even or slowing down, high and low: never a second touch. A slow
    /// one stays with the ball, see PoolPushTests.
    /// </summary>
    private static void Follow()
    {
        int touches = 0, strokes = 0, drawn = 0, draws = 0, slow = 0;
        double least = 1, most = 0, lowest = 1;
        string wrong = "";
        foreach (double speed in new[] { 0.3, 0.6, 1, 2, 4, 8 })
        {
            for (int i = 0; i < 90; i++)
            {
                MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
                hands.Rate = Rates[i / 3 % 3];
                hands.High = hands.Between(-0.3, 0.45) * hands.Radius;
                hands.Rolling = new MadeUpBall();
                hands.Scene.IsStrict = i % 5 == 0;
                hands.Scene.HasSecondTouch = i % 4 != 0;
                hands.Seen = (input, view, _) => lowest = input.Shown > hands.Stands ? Math.Min(lowest, view.Tip.z) : lowest;
                double touch = hands.Swing(speed, Kinds[i % 3]);
                hands.Until(touch + 0.7);
                double through = hands.Forward(touch + 0.7) - 0.03;
                (least, most) = (Math.Min(least, through), Math.Max(most, through));
                strokes += hands.Strikes.Count;
                bool isSlow = speed < 0.9;
                slow += isSlow ? hands.Touches.Count : 0;
                touches += isSlow ? 0 : hands.Touches.Count;
                wrong += !isSlow && hands.Touches.Count > 0 && wrong.Length < 200 ? $" {speed} {Kinds[i % 3]} {hands.High / hands.Radius:0.0} {hands.Scene.IsStrict}" : "";
            }
        }
        Check("stroke: a follow-through never touches twice", touches == 0 && strokes > 500,
            $"{strokes} strokes of {least * 100:0} to {most * 100:0} cm behind the ball, {touches} touches, {slow} with less than 0.9 m/s{wrong}");

        // From a high bridge the cue comes down steeply, and has to stop there.
        for (int i = 0; i < 40; i++)
        {
            MadeUpHands steep = Hands(i + 1);
            steep.Scene.Layout.Put(3, steep.Ball.x - 2 * steep.Radius - 0.002, 0);
            V3 last = default;
            double jump = 0;
            steep.Seen = (input, view, _) =>
            {
                lowest = input.Shown > steep.Stands ? Math.Min(lowest, view.Tip.z) : lowest;
                jump = steep.Strikes.Count > 0 ? Math.Max(jump, (view.Tip - last).Len / input.Seconds) : 0;
                last = view.Tip;
            };
            steep.Until(steep.Swing(1.5, Kinds[i % 3]) + 0.5);
            wrong += steep.Strikes.Count == 1 && jump < 4 ? "" : $" {steep.Strikes.Count} {jump:0.0}";
        }
        Check("stroke: the tip never goes into the cloth", lowest > 0.0065 && wrong == "", $"{lowest * 1000:0.0} mm over it at the least{wrong}");

        // Drawn back by another ball, it comes through the cue that still stands there.
        for (int i = 0; i < 200; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            hands.High = -0.45 * hands.Radius;
            hands.BridgeBehind = 0.17;
            hands.Rolling = new MadeUpBall { Other = 0.05 + 0.002 * i };
            hands.Scene.HasSecondTouch = i >= 25; // From 10 cm on.
            double touch = hands.Swing(2 + 0.01 * i, Kinds[i % 3]);
            hands.Until(touch + 1.5);
            touches += hands.Touches.Count;
            draws += hands.Strikes.Count;
            hands.Rolling.At(hands.Now, out _);
            drawn += hands.Rolling.Place < -0.05 ? 1 : 0;
        }
        Check("stroke: a ball that is drawn back never stops at the own cue", touches == 0 && drawn > 150,
            $"{drawn} of {draws} balls came back past the tip, {touches} touches");
    }

    /// <summary>The same with the real physics behind it, and a real ball in front that sends the cue ball back.</summary>
    private static void RealBalls()
    {
        var views = new BallView[PoolBalls.Most];
        int touches = 0, back = 0, strokes = 0;
        double least = 10, most = 0;
        for (int i = 0; i < 90; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            var run = new PoolRun();
            double start = 0;
            bool isDraw = i % 2 == 0;
            hands.High = (isDraw ? -0.45 : hands.Between(-0.2, 0.4)) * hands.Radius;
            hands.BridgeBehind = isDraw ? 0.17 : 0.25;
            hands.Rate = Rates[i / 2 % 3];
            if (isDraw)
            {
                hands.Scene.Layout.Put(1, hands.Ball.x + 0.15 + 0.004 * i, 0);
            }
            double speed = isDraw ? 1.5 + 0.02 * i : 0.9 + 0.045 * i, touch = hands.Swing(speed, Kinds[i % 3]);
            hands.Struck = strike =>
            {
                run.Start(hands.Scene.Table.Kind, ClothSpeed.Normal, hands.Scene.Layout, strike.Round(), null);
                while (!run.Work(1000))
                {
                }
                start = strike.At - PoolStrike.TouchAt;
                run.At(0.012, views);
                double from = views[0].Place.x;
                run.At(0.022, views);
                double gain = (views[0].Place.x - from) / 0.01 / strike.Speed;
                (least, most) = (Math.Min(least, gain), Math.Max(most, gain));
                hands.Scene.MayStrike = false;
                hands.Scene.Rolls = (double shown, out V3 place) =>
                {
                    run.At(Math.Max(0, shown - start), views);
                    place = views[0].Place;
                    return views[0].IsThere;
                };
            };
            hands.Until(touch + 2);
            run.At(100, views);
            back += isDraw && views[0].Place.x < hands.Ball.x - 0.05 ? 1 : 0;
            strokes += hands.Strikes.Count;
            touches += hands.Touches.Count;
        }
        Check("stroke: with the real balls there is no second touch either", touches == 0 && strokes == 90 && back > 25,
            $"{strokes} strokes, {back} of 45 came back past the tip, {touches} touches, the ball leaves with {least:0.00} to {most:0.00} of the tip's speed");
    }

    /// <summary>The real balls behind the cue, as the conductor has it: the film is made new with each touch.</summary>
    internal static PoolRun Real(MadeUpHands hands, ShotLog log = null)
    {
        var run = new PoolRun();
        double start = 0;
        void Film()
        {
            while (!run.Work(1000))
            {
            }
        }
        hands.Struck = strike =>
        {
            run.Start(hands.Scene.Table.Kind, ClothSpeed.Normal, hands.Scene.Layout, strike.Round(), log);
            Film();
            start = strike.At - PoolStrike.TouchAt;
            hands.Scene.MayStrike = false;
            hands.Scene.Rolls = (double shown, out V3 place) =>
            {
                place = run.CueBall(Math.Max(0, shown - start));
                return true;
            };
        };
        hands.Touched = touch =>
        {
            run.Touch(touch);
            Film();
        };
        return run;
    }

    /// <summary>
    /// The push and the cue that is held still once more, with the real physics making the film new each time. After about
    /// 30 cm the tip has come down so far that it slips off under the ball, as on a real table.
    /// </summary>
    private static void RealTouches()
    {
        int least = 100, most = 0, wrong = 0;
        double lowest = 10, highest = 0, deepest = 0;
        for (int i = 0; i < 60; i++)
        {
            MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
            hands.Rate = Rates[i % 3];
            PoolRun run = Real(hands);
            double gains = 5 + 0.06 * i, turn = 1.4, stop = Faster(hands, gains);
            hands.Seen = (input, view, _) =>
            {
                if (hands.Touches.Count > 0 && hands.Scene.Rolls(input.Shown, out V3 ball) && ball.x < hands.Ball.x + 0.2)
                {
                    deepest = Math.Max(deepest, CueMoment.Behind(view.Tip, view.Way, ball, hands.Radius, 0.0106, out double _, out double _) * -1);
                }
            };
            hands.Until(stop + 0.1);
            wrong += hands.Strikes.Count == 1 ? 0 : 1;
            least = Math.Min(least, hands.Touches.Count);
            most = Math.Max(most, hands.Touches.Count);
            hands.Scene.Rolls(stop + 0.03, out V3 from);
            hands.Scene.Rolls(stop + 0.05, out V3 to);
            double ratio = (to.x - from.x) / 0.02 / (gains * (stop - turn));
            (lowest, highest) = (Math.Min(lowest, ratio), Math.Max(highest, ratio));
        }
        Check("stroke: the real ball is carried along as well", wrong == 0 && least >= 3 && most <= 30 && lowest > 0.5 && highest < 1.4 && deepest < 0.008,
            $"{least} to {most} touches, it leaves with {lowest:0.00} to {highest:0.00} of the hand's speed, the tip is {deepest * 1000:0.0} mm in it at the most within 20 cm");
        int stopped = 0, met = 0;
        for (int i = 0; i < 20; i++)
        {
            MadeUpHands hands = Hands(i + 1, MadeUpHands.Calm);
            hands.Scene.IsPractice = true;
            PoolRun run = Real(hands);
            double touch = hands.Swing(1.6 + 0.02 * i, MadeUpHands.Kind.Slower);
            Func<double, double> swing = hands.Forward;
            double end = touch + 0.25, there = swing(end);
            hands.Forward = time => time < end ? swing(time) : there + (-0.02 - there) * 0.5 * (1 - Math.Cos(Math.PI * Math.Min(1, (time - end) / 0.4)));
            hands.Until(touch + 6);
            met += hands.Touches.Count > 0 ? 1 : 0;
            hands.Scene.Rolls(1000, out V3 place);
            stopped += hands.Touches.Count > 0 && Math.Abs(place.x - hands.Ball.x) < 0.25 ? 1 : 0;
        }
        Check("stroke: and it stops at a cue that is held still in practice", met >= 15 && stopped == met,
            $"{met} of 20 came back to the tip, {stopped} stopped near it");
    }

    /// <summary>From the turn at 1.4 s on evenly faster: 0.5 m/s at the ball, and 2 to 3 m/s a third of a second later.</summary>
    /// <returns>When he stops.</returns>
    private static double Faster(MadeUpHands hands, double gains)
    {
        double turn = 1.4, back = 0.5 * 0.5 / (2 * gains) - 0.03, stop = turn + 0.5 / gains + 0.35, most = gains * (stop - turn), end = -back + 0.5 * most * (stop - turn);
        hands.Forward = time => time < 0.7 ? 0 : time < turn ? -back * 0.5 * (1 - Math.Cos(Math.PI * (time - 0.7) / (turn - 0.7)))
            : time < stop ? -back + 0.5 * gains * (time - turn) * (time - turn) : end + 0.05 * (1 - Math.Exp(-(time - stop) * most / 0.05));
        return stop;
    }

    /// <summary>He goes on and gets faster: the ball is carried along, and leaves with the last of that speed.</summary>
    private static void Push()
    {
        int least = 100, most = 0, wrong = 0;
        double furthest = 0, close = 1, lowest = 10, highest = 0;
        for (int i = 0; i < 120; i++)
        {
            MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
            hands.Rate = Rates[i % 3];
            hands.Rolling = new MadeUpBall();
            double gains = 5 + 0.03 * i, turn = 1.4, stop = Faster(hands, gains);
            hands.Until(stop + 0.3);
            wrong += hands.Strikes.Count == 1 ? 0 : 1;
            least = Math.Min(least, hands.Touches.Count);
            most = Math.Max(most, hands.Touches.Count);
            for (int k = 1; k < hands.Touches.Count; k++)
            {
                close = Math.Min(close, hands.Touches[k].Seconds - hands.Touches[k - 1].Seconds);
            }
            hands.Rolling.At(stop + 0.02, out _);
            double ratio = hands.Rolling.Speed / (gains * (stop - turn));
            (lowest, highest) = (Math.Min(lowest, ratio), Math.Max(highest, ratio));
            furthest = Math.Max(furthest, hands.Rolling.Place);
        }
        Check("stroke: a hand that goes on and gets faster carries the ball along", wrong == 0 && least >= 3 && most <= 25 && close >= 0.0099,
            $"{least} to {most} touches, {close * 1000:0} ms apart at the least");
        Check("stroke: and the ball leaves as fast as the hand was", lowest > 0.6 && highest < 1.4, $"{lowest:0.00} to {highest:0.00} of it at the end");
    }

    /// <summary>The cue is taken back and held still, and the ball comes back from a cushion and runs against it.</summary>
    private static void Held()
    {
        int[] touches = new int[4];
        int moved = 0;
        double back = 1;
        for (int kind = 0; kind < 4; kind++)
        {
            for (int i = 0; i < 40; i++)
            {
                MadeUpHands hands = Hands(i + 1);
                hands.Rolling = new MadeUpBall { Cushion = 0.8 };
                hands.Scene.IsPractice = kind is 1 or 3;
                hands.Scene.IsStrict = kind == 2;
                double touch = hands.Swing(1.2 + 0.01 * i, MadeUpHands.Kind.Slower);
                Func<double, double> swing = hands.Forward;
                double end = touch + 0.25, there = swing(end);
                // Back to 5 cm behind the place where the ball lay, or the hand never stops moving.
                hands.Forward = time => time < end ? swing(time) : there + (-0.02 - there) * 0.5 * (1 - Math.Cos(Math.PI * Math.Min(1, (time - end) / 0.4)))
                    + (kind == 3 ? 0.04 * Math.Sin(8 * (time - end)) : 0);
                hands.Until(touch + 3);
                touches[kind] += hands.Touches.Count;
                moved += hands.Touches.FindAll(one => one.Speed != 0).Count;
                hands.Rolling.At(hands.Now, out _);
                back = kind == 1 ? Math.Min(back, hands.Rolling.Place) : back;
            }
        }
        Check("stroke: a cue that is held still does nothing in a match", touches[0] == 0, $"{touches[0]}");
        Check("stroke: in practice and with double hits it stops the ball", touches[1] == 40 && touches[2] == 40 && moved == 0 && back > -0.045,
            $"{touches[1]} and {touches[2]} of 40");
        Check("stroke: but not while it moves", touches[3] == 0, $"{touches[3]}");
    }

    /// <summary>
    /// The cue stays where the stroke ended, and the ball comes back to it. It stops there in practice and with double hits.
    /// When the cue is drawn back in time, or lifted off the bridge, it never does.
    /// </summary>
    private static void Left()
    {
        int[] touches = new int[6], strokes = new int[6];
        int moved = 0, late = 0;
        for (int kind = 0; kind < 6; kind++)
        {
            for (int i = 0; i < 90; i++)
            {
                MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
                hands.Rate = Rates[i / 2 % 3];
                hands.Rolling = new MadeUpBall { Cushion = 0.8 + 0.01 * i };
                hands.Scene.IsPractice = kind is 1 or 3 or 5;
                hands.Scene.IsStrict = kind is 2 or 4;
                double touch = hands.Swing(1.2 + 0.02 * i, Kinds[i % 3]), leaves = touch + hands.Between(0.15, 0.8), pace = hands.Between(0.12, 1.2);
                Func<double, double> swing = hands.Forward;
                if (kind is 3 or 4)
                {
                    // Back by 40 cm, evenly after a tenth of a second.
                    double Back(double time) => time < 0 ? 0 : time < 0.1 ? 5 * pace * time * time : Math.Min(0.4, pace * (time - 0.05));
                    hands.Forward = time => swing(time) - Back(time - leaves);
                    hands.Touched = _ => late += hands.Now > leaves + 0.1 && hands.RealSpeed(hands.Now) < -0.1 ? 1 : 0;
                }
                else if (kind == 5)
                {
                    hands.Disturb = (double time, ref CueInput input) => input.IsPlantHeld &= time < leaves;
                    hands.Touched = _ => late += hands.Now > leaves + 0.02 ? 1 : 0;
                }
                hands.Until(touch + 5);
                strokes[kind] += hands.Strikes.Count;
                touches[kind] += hands.Touches.Count > 0 ? 1 : 0;
                moved += hands.Touches.FindAll(one => one.Speed != 0).Count;
            }
        }
        Check("stroke: a cue that is left there does nothing in a match", touches[0] == 0 && strokes[0] == 90, $"{touches[0]} of {strokes[0]}");
        Check("stroke: in practice and with double hits the ball comes back to it and stops", touches[1] >= 85 && touches[2] >= 85 && moved == 0,
            $"{touches[1]} and {touches[2]} of 90");
        Check("stroke: a cue that is drawn back or lifted never touches it", late == 0 && strokes[3] + strokes[4] + strokes[5] == 270,
            $"{late} times, {touches[3]}, {touches[4]} and {touches[5]} of 90 before that");

        // As everybody does it who draws the ball: through it, a short stop, the cue back before the ball is there, and up.
        int met = 0, drawn = 0;
        for (int i = 0; i < 300; i++)
        {
            MadeUpHands hands = Hands(i + 1, i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough);
            hands.High = -0.45 * hands.Radius;
            hands.BridgeBehind = 0.17;
            hands.Rolling = new MadeUpBall { Other = 0.05 + 0.002 * i };
            hands.Scene.IsPractice = i % 2 == 0;
            hands.Scene.IsStrict = !hands.Scene.IsPractice;
            double touch = hands.Swing(2 + 0.01 * i, Kinds[i % 3]), stop = touch;
            Func<double, double> swing = hands.Forward;
            while (hands.RealSpeed(stop) > 0.01)
            {
                stop += 0.005;
            }
            double leaves = stop + hands.Between(0, 0.2), pace = hands.Between(0.4, 1.5);
            hands.Forward = time => swing(Math.Min(time, stop)) - (time < leaves ? 0 : Math.Min(0.4, time < leaves + 0.1 ? 5 * pace * (time - leaves) * (time - leaves)
                : pace * (time - leaves - 0.05)));
            hands.Disturb = (double time, ref CueInput input) => input.IsPlantHeld &= time < leaves + 0.05 + 0.4 / pace;
            hands.Until(touch + 3);
            met += hands.Touches.FindAll(one => one.Speed == 0).Count; // With double hits he may have pushed it before that.
            hands.Rolling.At(hands.Now, out _);
            drawn += hands.Rolling.Place < -0.05 ? 1 : 0;
        }
        Check("stroke: whoever draws the ball and takes the cue away soon doesn't touch it either", met == 0 && drawn > 250, $"{met} touches, {drawn} of 300 came back");
    }

    /// <summary>Another ball stands right in front: the cue ball stops, and the cue goes on. Only with "Second touch" it hits again.</summary>
    private static void Double()
    {
        int[] touches = new int[3];
        for (int kind = 0; kind < 3; kind++)
        {
            for (int i = 0; i < 60; i++)
            {
                MadeUpHands hands = Hands(i + 1);
                hands.Rate = Rates[i % 3];
                hands.Rolling = new MadeUpBall { Other = 0.030 + 0.0005 * i };
                hands.Scene.HasSecondTouch = kind == 1;
                hands.Scene.IsStrict = kind != 1; // That only says whether it is a foul.
                if (kind == 2)
                {
                    // He even gets faster after it. The ball stands at the other one before that.
                    hands.Rolling.Other = 0.002 + 0.0001 * i;
                    hands.Until(Faster(hands, 6) + 0.3);
                }
                hands.Until(hands.Swing(1.5, Kinds[i % 3]) + 0.4);
                touches[kind] += hands.Touches.Count > 0 ? 1 : 0;
            }
        }
        Check("stroke: there is a second touch with the setting, and only with it", touches[0] == 0 && touches[1] >= 55 && touches[2] == 0,
            $"{touches[0]}, {touches[1]} and {touches[2]} of 60");
    }

    // ---------- What must never strike ----------

    /// <summary>The tip stands beside the ball, a little further than its front, and is swept into it. That moves no ball.</summary>
    private static void Sideways()
    {
        int struck = 0, met = 0;
        for (int i = 0; i < 400; i++)
        {
            MadeUpHands hands = Hands(i + 1);
            double deep = 0.03 + 0.00002 * i, sweep = hands.Between(0.8, 3), aside = i % 2 == 0 ? 0.16 : -0.16;
            hands.Beside = time => new V3(0, aside * (time < 0.5 ? 0 : time < 0.8 ? (time - 0.5) / 0.3 : Math.Max(-1, 1 - Math.Max(0, time - 1.2) * sweep / 0.16)), 0);
            hands.Forward = time => time < 0.8 ? 0 : deep * Math.Min(1, (time - 0.8) / 0.2);
            hands.Seen = (_, view, _) => met += view.Behind < 0 ? 1 : 0;
            hands.Until(2);
            struck += hands.Strikes.Count;
        }
        Check("stroke: a tip that is swept into the ball from the side strikes nothing", struck == 0 && met > 200, $"{struck}, in the ball in {met} pictures");
    }

    /// <summary>
    /// 10000 hands that never strike, but tremble, jump, vanish, lose pictures, open menus, plant at the wrong moment, come
    /// from the front or from the side: not one strike. After it each of them has to be able to strike as if nothing had been.
    /// </summary>
    private static void Disturbed()
    {
        string[] names = { "jump", "jump and back", "lost", "gap", "menu", "planting", "from the front", "sideways", "the ball moves", "grip", "bridge hand", "turned", "gap unsaid", "new turn" };
        int[] struck = new int[names.Length], after = new int[names.Length], hands = new int[names.Length];
        for (int i = 0; i < 10000; i++)
        {
            int kind = i % names.Length;
            MadeUpHands hand = Hands(i + 1, i % 3 == 0 ? MadeUpHands.Rough : MadeUpHands.Calm);
            hand.Rate = Rates[i / names.Length % 3];
            hand.Lead = i / names.Length % 2 == 0 ? 0 : 0.022; // As SteamVR guesses ahead.
            if (names[kind] == "grip" && MadeUpHands.Magnet != HandMagnet.Strong)
            {
                continue; // Then it means nothing, and he strikes.
            }
            Disturb(hand, kind);
            hands[kind]++;
            struck[kind] += hand.Strikes.Count > 0 ? 1 : 0;
            if (hand.Strikes.Count > 0 || i % 7 != 0)
            {
                continue;
            }
            // And now a plain stroke.
            double from = hand.Now + 0.8;
            hand.Disturb = null;
            hand.Beside = null;
            hand.BridgeBeside = null;
            hand.Scene.MayStrike = true;
            hand.Forward = _ => 0;
            hand.PlantAt = double.MaxValue;
            hand.Until(hand.Now + 0.2);
            hand.PlantAt = 0;
            hand.Until(hand.Swing(1.5, Kinds[i % 3], from) + 0.2);
            after[kind] += hand.Strikes.Count == 1 ? 0 : 1;
        }
        var said = new StringBuilder();
        int all = 0, stuck = 0;
        for (int i = 0; i < names.Length; i++)
        {
            all += struck[i];
            stuck += after[i];
            said.Append(struck[i] + after[i] > 0 ? $" {names[i]}: {struck[i]} struck, {after[i]} stuck;" : "");
        }
        Check("stroke: 10000 disturbed hands, and not one strike", all == 0, $"{all}{said}");
        Check("stroke: and afterwards each of them can strike", stuck <= 14, $"{stuck} of 1429{said}");
    }

    private static void Disturb(MadeUpHands hands, int kind)
    {
        // Trial strokes that end 1 to 3 cm before the ball, of 0.1 to 2 m/s.
        double size = hands.Between(0.02, 0.10), pace = hands.Between(2, 20), front = hands.Between(0, 0.02), when = hands.Between(0.8, 2.0), end = when + 1.0;
        double settles = when + (hands.Between(0, 1) < 0.5 ? 0 : hands.Between(0, 0.06)); // After that he holds still.
        double Trial(double time) => time < 0.6 ? 0 : time > settles ? Trial(settles)
            : (front - size) * Math.Min(1, (time - 0.6) / 0.1) + size * Math.Cos(pace * (time - 0.6)) * Math.Min(1, (time - 0.6) / 0.1);
        hands.Forward = Trial;
        double jump = hands.Between(0.025, 0.6), lasts = hands.Between(0.005, 0.5);
        V3 line = hands.Line(out _);
        switch (kind)
        {
            case 0: // For good.
                hands.Disturb = (double time, ref CueInput input) => Shift(ref input, time > when ? line * jump : default);
                break;
            case 1:
                hands.Disturb = (double time, ref CueInput input) => Shift(ref input, time > when && time < when + lasts ? line * jump : default);
                break;
            case 2: // The hand is seen again somewhere in front, further than it could have gone in that time.
                jump += 0.08;
                hands.Disturb = (double time, ref CueInput input) =>
                {
                    input.IsCueSeen = time < when || time > when + lasts;
                    Shift(ref input, time > when + lasts ? line * jump : default);
                };
                break;
            case 3: // Pictures are missing, and it is said. The hand has gone through in that time.
            case 12: // And it isn't said. Further than the hand could have gone in that time: otherwise it was a stroke.
                jump += kind == 12 ? 0.08 : 0;
                hands.Disturb = (double time, ref CueInput input) =>
                {
                    Shift(ref input, time > when ? line * jump : default);
                    if (time > when && end > 0)
                    {
                        hands.Now += Math.Max(0.04, lasts);
                        input.Shown = hands.Now;
                        input.IsNewPath = kind == 3;
                        end = 0;
                    }
                };
                end = when + 1.0;
                break;
            case 4: // He goes through the ball while the menu is open, and closes it anywhere.
                double stroke = hands.Between(0.3, 3), opens = when - hands.Between(0, 0.05);
                lasts = Math.Max(0.06, lasts); // Shorter than two lost pictures nobody would see it.
                hands.Forward = time => time < when - 0.1 ? 0 : time < when ? -0.05 * Math.Sin(5 * Math.PI * (time - when + 0.1)) : Math.Min(0.4, stroke * (time - when));
                hands.Disturb = (double time, ref CueInput input) => input.IsReady = time < opens || time > opens + lasts;
                break;
            case 5: // The trigger is pulled while the fist goes forward.
                double fast = hands.Between(0.2, 3), begins = hands.Between(-0.3, 0.03);
                hands.PlantAt = when;
                hands.Forward = time => Math.Min(0.35, -0.3 + Math.Max(0, time - when - begins) * fast);
                break;
            case 6: // It isn't his turn, the cue is through the place of the ball, the turn begins, and he draws back.
                hands.Scene.MayStrike = false;
                double wait = hands.Between(0.1, 0.5), backwards = hands.Between(0.2, 3);
                hands.Forward = time => time < 0.6 ? 0 : time < 0.8 ? 1.5 * (time - 0.6) : time < when + wait ? 0.3 : Math.Max(-0.2, 0.3 - backwards * (time - when - wait));
                hands.Disturb = (double time, ref CueInput _) => hands.Scene.MayStrike = time > when;
                break;
            case 7: // Beside the ball, past it, and then into it from the side.
                double aside = hands.Between(0, 1) < 0.5 ? -0.16 : 0.16, sweep = hands.Between(0.2, 2);
                double deep = hands.Between(0.031, 0.055);
                hands.Forward = time => time < 0.8 ? 0 : deep * Math.Min(1, (time - 0.8) / 0.2);
                hands.Beside = time => new V3(0, aside * (time < 0.4 ? 0 : time < 0.8 ? (time - 0.4) / 0.4 : time < when + 0.2 ? 1 : Math.Max(-1, 1 - sweep * (time - when - 0.2) / 0.16)), 0);
                break;
            case 8: // The friend's PC says that the ball lies elsewhere, right at the tip or in it.
                double x = hands.Ball.x - hands.Between(0.0, 0.12);
                hands.Disturb = (double time, ref CueInput _) => hands.Scene.Layout.Put(PoolBalls.Cue, time > when ? x : hands.Ball.x, 0);
                break;
            case 9: // The hand slides along the cue, and lets go of the grip anywhere.
                hands.Forward = time => time < when ? Trial(time) : Trial(when) + Math.Min(0.3, time - when) * Math.Min(1.0, jump * 4);
                hands.Disturb = (double time, ref CueInput input) => input.IsGripHeld = time > when - 0.02 && time < when + 0.4;
                break;
            case 10: // The bridge hand jumps about and vanishes.
                hands.Disturb = (double time, ref CueInput input) =>
                {
                    input.Bridge = V3.Add(input.Bridge, new V3(Math.Sin(50 * time), Math.Cos(43 * time), Math.Sin(31 * time)), time > when ? jump : 0);
                    input.IsBridgeSeen = time % 0.3 < 0.2;
                };
                break;
            case 11: // He is turned or walks a step, and everything is somewhere else.
                double dx = hands.Between(-0.5, 0.5), dy = hands.Between(-0.5, 0.5);
                hands.Disturb = (double time, ref CueInput input) =>
                {
                    if (time > when)
                    {
                        V3 step = new(dx, dy, 0);
                        input.Grip += step;
                        input.GripNow += step;
                        input.Bridge += step;
                        input.IsNewPath = end > 0;
                        end = 0;
                    }
                };
                break;
            default: // The turn begins while he goes forward through the ball.
                hands.Scene.MayStrike = false;
                double speed = hands.Between(0.3, 3), late = hands.Between(-0.05, 0.1);
                hands.Forward = time => time < 0.6 ? 0 : time < when ? -0.05 : Math.Min(0.3, -0.05 + speed * (time - when));
                hands.Disturb = (double time, ref CueInput _) => hands.Scene.MayStrike = time > when + 0.07 / speed + Math.Abs(late);
                break;
        }
        hands.Until(when + 1.2);
    }

    private static void Shift(ref CueInput input, V3 by)
    {
        input.Grip += by;
        input.GripNow += by;
    }

    private static void Garbage()
    {
        MadeUpHands hands = Hands(31, MadeUpHands.Rough);
        hands.Lead = 0.02;
        hands.Until(1);
        // The same pictures again and again, only the time goes on.
        var inputs = new List<CueInput>();
        hands.Forward = time => 0.05 * Math.Sin(9 * time);
        hands.Seen = (input, _, _) => inputs.Add(input);
        hands.Until(5);
        CueInput[] all = inputs.ToArray();
        var stroke = new PoolStroke();
        CueScene scene = hands.Scene;
        double time = 0;
        GC.Collect(); // Or one that was due anyway is counted here.
        int before = GC.CollectionCount(0), strikes = 0;
        for (int i = 0; i < 300000; i++)
        {
            CueInput input = all[i % all.Length];
            input.Shown = time += 1 / 90.0;
            input.IsPlantHeld = i % 500 > 5;
            stroke.Step(input, scene, out _);
            strikes += stroke.TryStrike(out _) ? 1 : 0;
            stroke.WillStrike(0.064, out _, out _, out _);
        }
        int collected = GC.CollectionCount(0) - before;
        Check("stroke: nothing is left behind by a picture", collected == 0 && strikes > 100, $"{collected} collections in 300000 pictures, {strikes} strikes");
    }
}
