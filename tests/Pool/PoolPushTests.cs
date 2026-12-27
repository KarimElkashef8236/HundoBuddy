using System;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>A slow hand that goes on, and a ball that stops right in front of the tip. With the real physics, whose film is made new with each touch.</summary>
internal static class PoolPushTests
{
    private static readonly double[] Rates = { 72, 90, 120 };

    public static void Run()
    {
        Slowly();
        Near();
        Mirrored();
    }

    /// <summary>He goes back by 6 cm, is this fast at the ball, 3 cm in front of where he stood, and ends softly so far behind that.</summary>
    /// <returns>When the tip gets there.</returns>
    internal static double Through(MadeUpHands hands, double speed, double follow, bool isEven)
    {
        const double back = 0.06, gap = 0.03, turn = 1.3;
        double takes = 0.5 * Math.PI * (back + gap) / speed, touch = turn + takes, even = isEven ? 0.7 * follow : 0, soft = follow - even;
        hands.Forward = time =>
        {
            if (time < turn)
            {
                return time < 0.6 ? 0 : -back * 0.5 * (1 - Math.Cos(Math.PI * (time - 0.6) / (turn - 0.6)));
            }
            double after = time - touch;
            return after < 0 ? -back + (back + gap) * (1 - Math.Cos(0.5 * Math.PI * (time - turn) / takes))
                : after * speed < even ? gap + after * speed
                : gap + even + soft * Math.Sin(Math.Min(0.5 * Math.PI, (after * speed - even) / soft));
        };
        return touch;
    }

    private static double Deep(MadeUpHands hands, in CueView view, V3 ball)
    {
        double tip = CueKinds.Of(hands.Scene.Table.Kind, hands.Scene.Cue).TipRadius;
        double behind = CueMoment.Behind(view.Tip, view.Way, ball, hands.Radius, tip, out double side, out double high);
        return side * side + high * high < 0.8 * hands.Radius * hands.Radius ? -behind : 0;
    }

    /// <summary>With 0.8.0 the tip went 45 to 122 mm into the ball and left it behind.</summary>
    private static void Slowly()
    {
        double deepest = 0, worst = 0, least = 10, most = 0;
        int strikes = 0, count = 0, touches = 0, alone = 0;
        string where = "";
        foreach (double speed in new[] { 0.08, 0.12, 0.2, 0.3, 0.45, 0.6 })
        {
            for (int i = 0; i < 24; i++)
            {
                var hands = new MadeUpHands(i + 1) { Rate = Rates[i % 3], Now = i * 0.0013, Tremble = i % 2 == 0 ? MadeUpHands.Calm : MadeUpHands.Rough };
                hands.Scene.HasSecondTouch = i % 4 < 2; // It doesn't need the setting.
                hands.Scene.Cue = (CueKind)(i % 3);
                PoolRun run = PoolStrokeTests.Real(hands);
                double touch = Through(hands, speed, 0.20, i % 5 < 3), end = touch + 0.12 / speed;
                hands.Seen = (input, view, _) =>
                {
                    if (hands.Strikes.Count > 0 && input.Shown < end && hands.Scene.Rolls(input.Shown, out V3 ball))
                    {
                        double deep = Deep(hands, view, ball);
                        where = deep > deepest ? $"{speed} #{i}" : where;
                        deepest = Math.Max(deepest, deep);
                        worst = Math.Max(worst, -deep);
                    }
                };
                hands.Until(touch + 0.4 / speed + 1);
                count++;
                strikes += hands.Strikes.Count;
                touches += hands.Touches.Count;
                alone += hands.Touches.Count == 0 ? 1 : 0;
                hands.Scene.Rolls(end, out V3 half);
                double gone = (half.x - hands.Ball.x) / (hands.Forward(end) - 0.03);
                (least, most) = (Math.Min(least, gone), Math.Max(most, gone));
            }
        }
        Check("push: a slow hand that goes on stays with the ball, and never goes through it", strikes == count && deepest < 0.015 && least > 0.88,
            $"{strikes} strikes, {touches} touches after them, {alone} without any, the tip is {deepest * 1000:0} mm in the ball at the most ({where}), "
            + $"the ball {worst * 1000:0} mm ahead, and it goes {least:0.00} to {most:0.00} times as far as the hand");
    }

    /// <summary>1 m/s and 12 cm behind the ball, and another ball so many millimetres in front of it.</summary>
    private static void Near()
    {
        var log = new ShotLog();
        string said = "", wrong = "";
        foreach (int gap in new[] { 5, 15, 30, 50, 80, 150, 250 })
        {
            int[] twice = new int[2], marked = new int[2], strikes = new int[2];
            for (int kind = 0; kind < 2; kind++)
            {
                for (int i = 0; i < 24; i++)
                {
                    var hands = new MadeUpHands(i + 1) { Rate = Rates[i % 3], Now = i * 0.0013 };
                    hands.Scene.HasSecondTouch = kind == 1;
                    hands.Scene.Layout.Put(1, hands.Ball.x + 2 * hands.Radius + 0.001 * gap, 0);
                    PoolRun run = PoolStrokeTests.Real(hands, log);
                    double touch = Through(hands, 0.95 + 0.05 * (i % 4), gap < 100 ? 0.12 : 0.20, i % 2 == 0);
                    hands.Until(touch + 1);
                    strikes[kind] += hands.Strikes.Count;
                    twice[kind] += run.Touches > 1 ? 1 : 0;
                    marked[kind] += log.Facts.IsDouble ? 1 : 0;
                }
            }
            bool isNear = gap <= 80;
            wrong += strikes[0] == 24 && strikes[1] == 24 && twice[0] == 0 && marked[0] == 0 && twice[1] == marked[1] && (isNear ? twice[1] == 24 : twice[1] == 0) ? "" : $" {gap} mm";
            said += $" {gap}: {twice[1]}/{twice[0]};";
        }
        Check("push: a ball that stops right in front is struck twice, with the setting and only near", wrong == "", $"of 24 with and without it, by mm:{said}{wrong}");
    }

    /// <summary>The same from the other hand gives the mirrored ball, to the last digit that is sent.</summary>
    private static void Mirrored()
    {
        double off = 0;
        int touches = 0;
        for (int i = 0; i < 20; i++)
        {
            var ends = new V3[2];
            var counts = new int[2];
            for (int side = 0; side < 2; side++)
            {
                double sign = side == 0 ? 1 : -1;
                var hands = new MadeUpHands(i + 1) { Rate = 90, Now = 0, Tremble = 0, Missing = 0, Side = sign * 0.004 };
                hands.Scene.Layout.Put(1, hands.Ball.x + 2 * hands.Radius + 0.03, sign * 0.006);
                PoolStrokeTests.Real(hands);
                hands.Until(Through(hands, 0.2 + 0.08 * i, 0.15, true) + 2);
                counts[side] = hands.Touches.Count;
                hands.Scene.Rolls(100, out ends[side]);
            }
            touches += counts[0];
            off = Math.Max(off, counts[0] == counts[1] ? Math.Max(Math.Abs(ends[0].x - ends[1].x), Math.Abs(ends[0].y + ends[1].y)) : 1);
        }
        Check("push: from left and right it is the same", touches > 20 && off < 0.002, $"{touches} touches, {off * 1000:0.000} mm");
    }
}
