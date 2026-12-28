using System;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The hand magnet "Calm", which everybody has who never chose one: nothing is pulled anywhere before the trigger asks for
/// it, and what is asked for comes. The hands shake by 5 mm and a degree here, 72 pictures a second.
/// </summary>
internal static class PoolCalmTests
{
    private const double Shakes = 0.005, Turns = Math.PI / 180;

    public static void Run()
    {
        Passing();
        TakesHold();
        Planting();
        FromAbove();
        Refusing();
        RestingFinger();
        GripOfTheCueHand();
        GripOfTheBridgeHand();
        GoingAway();
        OutOfSight();
        PastTheBridge();
        NoRest();
        Early();
        SwingsIn();
        Off();
        Drawn();
        Carried();
        Words();
    }

    /// <summary>The strokes of 0.9.0, done with calm hands. A part of its own, because it takes long.</summary>
    public static void Strokes() => PoolStrokeTests.Strokes();

    /// <summary>And what the real players do on television, still with the strong one, too.</summary>
    public static void Strong() => MadeUpHands.With(HandMagnet.Strong, PoolAcceptanceTests.Run);

    private static void Check(string name, bool ok, string detail = "") => Program.Check("calm hand: " + name, ok, detail);

    /// <summary>Two hands that shake: each place is up to a centimetre off, and the cue in the fist turns by a degree.</summary>
    private static MadeUpHands Shaking(int seed, MadeUpHands.Change more = null)
    {
        var hands = new MadeUpHands(seed) { Tremble = MadeUpHands.Calm, Rate = 72, Now = seed % 97 * 0.0013 };
        hands.Disturb = (double time, ref CueInput input) =>
        {
            input.Bridge += Shake(hands, Shakes);
            V3 fist = Shake(hands, Shakes);
            input.Grip += fist;
            input.GripNow += fist;
            V3 alone = input.Alone + Shake(hands, Turns);
            input.Alone = alone * (1 / alone.Len);
            more?.Invoke(time, ref input);
        };
        return hands;
    }

    private static V3 Shake(MadeUpHands hands, double size) => new(size * hands.Gauss(), size * hands.Gauss(), size * hands.Gauss());

    // ---------- Before the trigger ----------

    /// <summary>
    /// The free hand goes by the cue at 20 cm, waves, points and hangs beside it. In 0.9.0 the cue swung onto it from half a
    /// metre away.
    /// </summary>
    private static void Passing()
    {
        int pulled = 0, pictures = 0;
        double worst = 0, turned = 0;
        for (int i = 0; i < 200; i++)
        {
            double angle = i * 2.4, near = 0.20 + 0.0015 * i, pace = 0.3 + 0.01 * i;
            V3 fist = default, alone = default;
            MadeUpHands hands = Shaking(i + 1, (double time, ref CueInput input) =>
            {
                // From behind to the front, beside the cue or over it, never nearer than so.
                double along = 0.2 + 0.45 * (1 - Math.Cos(pace * time));
                var aside = new V3(0, Math.Cos(angle), Math.Sin(angle));
                input.Bridge = V3.Add(V3.Add(input.Grip, input.Alone, along), aside, near);
                (fist, alone) = (input.Grip, input.Alone);
            });
            hands.PlantAt = 100;
            hands.Seen = (_, view, _) =>
            {
                pictures++;
                pulled += view.State != CueState.InOneHand ? 1 : 0;
                worst = Math.Max(worst, (view.Grip - fist).Len);
                turned = hands.Now > 0.3 ? Math.Max(turned, Math.Acos(Math.Min(1, V3.Dot(view.Way, alone)))) : turned;
            };
            hands.Until(4);
        }
        Check("a hand that passes the cue at 20 cm leaves it alone", pulled == 0 && worst < 0.03 && turned < 5 * Turns,
            $"{pulled} of {pictures} pictures, the fist {1000 * worst:0.0} mm off, the cue {turned / Turns:0.0} degrees from where it points");
    }

    /// <summary>A hand that stays right under the cue gets it, once, softly, and keeps it although both shake. One that only crosses doesn't.</summary>
    private static void TakesHold()
    {
        int changes = 0, got = 0, crossed = 0;
        double worst = 0, fastest = 0, comes = 0;
        for (int i = 0; i < 100; i++)
        {
            double beside = 0.05 * (i % 5) / 4, side = i % 2 == 0 ? 1 : -1;
            var last = CueState.InOneHand;
            V3 tip = default, fist = default;
            MadeUpHands hands = Shaking(i + 1, (double time, ref CueInput input) =>
            {
                double away = time < 1 ? 0.5 : time < 1.5 ? 0.5 - (0.5 - beside) * (time - 1) / 0.5 : beside;
                input.Bridge += new V3(0, side * away, 0);
                fist = input.Grip;
            });
            hands.PlantAt = 100;
            hands.Seen = (input, view, _) =>
            {
                changes += view.State != last ? 1 : 0;
                comes = view.State != last ? Math.Max(comes, input.Shown) : comes;
                last = view.State;
                worst = Math.Max(worst, (view.Grip - fist).Len);
                fastest = hands.Now > 0.3 ? Math.Max(fastest, (view.Tip - tip).Len - 0.05) : 0; // The degree at the tip, and the 5 mm.
                tip = view.Tip;
            };
            hands.Until(6);
            got += last == CueState.InBothHands ? 1 : 0;

            MadeUpHands quick = Shaking(i + 1, (double time, ref CueInput input) => input.Bridge += new V3(0, side * (1.2 - 1.6 * time), 0));
            quick.PlantAt = 100;
            quick.Seen = (_, view, _) => crossed += view.State == CueState.InBothHands ? 1 : 0;
            quick.Until(1.5);
        }
        Check("a hand that stays under the cue gets it, once", got == 100 && changes == 100 && comes < 2.2, $"{got} of 100, {changes} changes, the last after {comes - 1.5:0.00} s");
        Check("one that only crosses it doesn't", crossed == 0, $"{crossed} pictures");
        Check("the fist stays the real one, and the tip doesn't jump", worst < 0.03 && fastest < 0.05, $"{1000 * worst:0.0} mm, {1000 * fastest:0} mm in a picture");
    }

    // ---------- The bridge ----------

    /// <summary>At 10, 20, 35 and more centimetres behind the ball the bridge stands where the hand is, and the cue is behind the ball.</summary>
    private static void Planting()
    {
        string wrong = "";
        double worst = 0, tip = 0, late = 0, down = 0;
        foreach (double behind in new[] { 0.06, 0.10, 0.20, 0.35, 0.50, 0.65 })
        {
            for (int i = 0; i < 40; i++)
            {
                V3 put = default;
                double at = 0, high = 0.12 * (i % 5) / 4;
                MadeUpHands hands = Shaking(i + 1, (double _, ref CueInput input) => input.Bridge.z += high);
                hands.BridgeBehind = behind;
                hands.FistBehind = 0.5;
                hands.PlantAt = 0.6;
                hands.Seen = (input, view, feel) =>
                {
                    if ((feel & CueFeel.Planted) != 0)
                    {
                        (put, at) = (input.Bridge, input.Shown);
                    }
                    down = view.IsDown && down == 0 ? input.Shown - at : down;
                };
                hands.Until(1.3);
                double moved = new V3(hands.View.Bridge.x - put.x, hands.View.Bridge.y - put.y, 0).Len, away = Math.Max(0, 0.08 - new V3(put.x - hands.Ball.x, put.y - hands.Ball.y, 0).Len);
                (worst, late) = (Math.Max(worst, moved - away), Math.Max(late, at - 0.6));
                tip = Math.Max(tip, Math.Abs(Tip(hands) - 0.03));
                wrong += hands.View.State == CueState.Planted ? "" : $" {100 * behind:0} cm #{i}: {hands.View.State} {hands.Stroke.Refused}";
            }
        }
        Check("the bridge stands where the hand is, whatever the ball does", wrong == "" && worst < 0.012, $"{1000 * worst:0} mm beside it at the most{wrong}");
        Check("soon after the pull, and it comes down softly", late < 0.12 && down is > 0.25 and < 0.35, $"{late:0.00} s, {down:0.00} s");
        Check("and the tip is 3 cm behind the ball", tip < 0.016, $"{1000 * tip:0} mm off at the most, of a hand that shakes by 5");
    }

    /// <summary>Metres from the tip to the ball.</summary>
    private static double Tip(MadeUpHands hands) => (hands.View.Tip - new V3(hands.Ball.x, hands.Ball.y, hands.Radius)).Len - hands.Radius;

    /// <summary>
    /// The trigger is held while the hand comes down from 60 cm. In 0.9.0 the bridge fell onto the cloth at once. Now it
    /// stands when the hand is there, where it stops, and nothing was said if that took no longer than a moment.
    /// </summary>
    private static void FromAbove()
    {
        int stands = 0, early = 0, said = 0;
        double worst = 0;
        for (int i = 0; i < 100; i++)
        {
            double takes = 0.3 + 0.007 * i, goes = 0.25;
            bool isSlow = takes > 0.55;
            int refused = 0;
            V3 real = default;
            MadeUpHands hands = Shaking(i + 1, (double time, ref CueInput input) =>
            {
                double left = Math.Max(0, 1 - Math.Max(0, time - 0.6) / takes);
                input.Bridge += new V3(-goes * left, 0, 0.6 * left);
                real = input.Bridge;
            });
            hands.PlantAt = 0.6;
            hands.Seen = (input, view, feel) =>
            {
                early += view.State == CueState.Planted && input.Bridge.z > 0.17 ? 1 : 0;
                refused += (feel & CueFeel.Refused) != 0 ? 1 : 0;
            };
            hands.Until(2.2);
            stands += hands.View.State == CueState.Planted ? 1 : 0;
            worst = Math.Max(worst, new V3(hands.View.Bridge.x - real.x, hands.View.Bridge.y - real.y, 0).Len);
            said += refused == 0 || (isSlow && refused == 1 && hands.Stroke.Refused == BridgeRefusal.TooHigh) ? 0 : 1;
        }
        Check("with the trigger held the hand goes down, and there the bridge stands", stands == 100 && early == 0 && worst < 0.06,
            $"{stands} of 100, {early} too early, {1000 * worst:0} mm from where the hand stops");
        Check("that is no mistake, unless it takes long", said == 0, $"{said}");
    }

    /// <summary>Every pull that brings no bridge says why, once, and what to do.</summary>
    private static void Refusing()
    {
        string wrong = "";
        void Say(string name, BridgeRefusal why, V3 aside, double fist = 0.72, double pull = 1, bool isHand = true)
        {
            for (int i = 0; i < 20; i++)
            {
                int said = 0, stood = 0;
                MadeUpHands hands = Shaking(i + 1, (double time, ref CueInput input) =>
                {
                    input.Bridge += aside;
                    input.IsPlantHeld = time > 0.5 && time < 0.5 + pull;
                });
                hands.FistBehind = fist;
                hands.Seen = (_, view, feel) =>
                {
                    said += (feel & CueFeel.Refused) != 0 ? 1 : 0;
                    stood += view.State is CueState.Planted or CueState.OnRest ? 1 : 0;
                };
                hands.Until(2.5);
                wrong += said == 1 && stood == 0 && hands.Stroke.Refused == why || wrong.Length > 300 ? "" : $" {name}: said {said} times, {hands.Stroke.Refused}, {stood} pictures;";
            }
        }
        Say("high", BridgeRefusal.TooHigh, new V3(0, 0, 0.35));
        Say("high, only a short pull", BridgeRefusal.TooHigh, new V3(0, 0, 0.35), pull: 0.15);
        Say("in the lap", BridgeRefusal.TooLow, new V3(0, 0, -0.35));
        Say("beside the table", BridgeRefusal.NotOver, new V3(0, 1.0, 0));
        Say("at the ball", BridgeRefusal.AtBall, new V3(0.25, 0, 0));
        Say("in front of the ball", BridgeRefusal.BeforeBall, new V3(0.45, 0, 0), 1.0);
        Say("the fist at the hand", BridgeRefusal.FistNear, default, 0.08);
        Check("a bridge that can't stand says why, once for each pull", wrong == "", wrong);
    }

    /// <summary>A finger that rests on the trigger touches it for a picture or two, and one that pulls it slips as short.</summary>
    private static void RestingFinger()
    {
        int planted = 0, dropped = 0, stood = 0;
        for (int i = 0; i < 100; i++)
        {
            var chance = new System.Random(i);
            double next = 0.5, until = 0;
            bool Flickers(double time)
            {
                if (time > next)
                {
                    (until, next) = (time + 0.03, time + 0.1 + 0.3 * chance.NextDouble());
                }
                return time < until;
            }
            MadeUpHands rests = Shaking(i + 1, (double time, ref CueInput input) => input.IsPlantHeld = Flickers(time));
            rests.Seen = (_, view, _) => planted += view.State == CueState.Planted ? 1 : 0;
            rests.Until(4);
            next = 1;
            MadeUpHands holds = Shaking(i + 1, (double time, ref CueInput input) => input.IsPlantHeld = time > 0.5 && !Flickers(time));
            holds.Seen = (_, view, feel) =>
            {
                dropped += (feel & CueFeel.LetGo) != 0 ? 1 : 0;
                stood += view.State == CueState.Planted ? 1 : 0;
            };
            holds.Until(4);
        }
        Check("a finger that rests on the trigger puts nothing down", planted == 0, $"{planted} pictures");
        Check("and one that slips for a moment keeps the bridge", dropped <= 2 && stood > 19000, $"{dropped} times gone, {stood} pictures");
    }

    /// <summary>
    /// Everybody closes his hand round a cue. In 0.9.0 that held the cue still, and nothing could be struck. Now it is the
    /// same strike, to the last digit, whether the grip is held, opened or closed on the way.
    /// </summary>
    private static void GripOfTheCueHand()
    {
        int strikes = 0, other = 0, all = 0, frozen = 0;
        for (int i = 0; i < 90; i++)
        {
            CueStrike plain = default;
            double speed = 0.5 + 0.06 * i;
            for (int grip = 0; grip < 4; grip++)
            {
                var hands = new MadeUpHands(i + 1) { Rate = 72 };
                double touch = hands.Swing(speed, (MadeUpHands.Kind)(i % 3)), closes = touch - 0.3 + 0.004 * i;
                int kind = grip;
                hands.Disturb = (double time, ref CueInput input) => input.IsGripHeld = kind == 1 || (kind == 2 && time > closes) || (kind == 3 && time < closes);
                hands.Until(touch + 0.3);
                all++;
                strikes += hands.Strikes.Count;
                CueStrike strike = hands.Strikes.Count == 1 ? hands.Strikes[0] : default;
                plain = grip == 0 ? strike : plain;
                other += strike.At == plain.At && strike.Speed == plain.Speed && strike.Side == plain.Side && strike.High == plain.High ? 0 : 1;
            }
            // The other way round: the strong hand still slides along the cue with it.
            MadeUpHands.With(HandMagnet.Strong, () =>
            {
                var hands = new MadeUpHands(i + 1) { Rate = 72, Disturb = (double _, ref CueInput input) => input.IsGripHeld = true };
                hands.Until(hands.Swing(speed, MadeUpHands.Kind.Even) + 0.3);
                frozen += hands.Strikes.Count == 0 ? 1 : 0;
            });
        }
        Check("a closed fist strikes like an open one", strikes >= all - 4 && other == 0, $"{strikes} of {all}, {other} others");
        Check("only with the strong one it holds the cue, as in 0.9.0", frozen == 90, $"{frozen} of 90");
    }

    /// <summary>
    /// Whoever pulls the trigger closes the whole hand. That makes no bridge in the air. Pressed again once the bridge
    /// stands, the grip lifts it with the hand, and it stays there.
    /// </summary>
    private static void GripOfTheBridgeHand()
    {
        double low = 0, still = 0, off = 0, jump = 0, after = 0;
        int gone = 0, strikes = 0;
        for (int i = 0; i < 40; i++)
        {
            MadeUpHands closed = Shaking(i + 1, (double _, ref CueInput input) => input.IsHighHeld = true);
            closed.BridgeBeside = _ => new V3(0, 0, 0.12);
            closed.Until(1.5);
            low = Math.Max(low, closed.View.Bridge.z);

            double lifts = 0.03 + 0.004 * i, last = double.NaN, hand = 0;
            var hands = new MadeUpHands(i + 1) { Rate = 72, Tremble = MadeUpHands.Rough / 2 };
            hands.BridgeBeside = time => new V3(0, 0, time < 1.4 ? 0 : (0.02 + lifts) * Math.Min(1, (time - 1.4) / 0.5));
            hands.Disturb = (double time, ref CueInput input) => input.IsHighHeld = time > 1 && time < 2.2;
            double touch = hands.Swing(2, MadeUpHands.Kind.Even, 3);
            hands.Seen = (input, view, _) =>
            {
                gone += input.Shown is > 0.7 and < 2.8 && view.State != CueState.Planted ? 1 : 0;
                still = input.Shown is > 1.0 and < 1.4 ? Math.Max(still, Math.Abs(view.Bridge.z - 0.045)) : still;
                jump = input.Shown is > 0.8 and < 2.8 ? Math.Max(jump, Math.Abs(view.Bridge.z - last) - Math.Abs(input.Bridge.z - hand)) : jump;
                (last, hand) = (view.Bridge.z, input.Bridge.z);
            };
            hands.Until(2.8);
            off = Math.Max(off, Math.Abs(hands.View.Bridge.z - 0.045 - lifts));
            hands.BridgeBeside = null; // He lays the hand down again. The bridge stays, if that isn't too far.
            hands.Until(2.95);
            after = lifts < 0.12 ? Math.Max(after, Math.Abs(hands.View.Bridge.z - 0.045 - lifts)) : after;
            strikes += lifts < 0.12 && hands.View.State == CueState.Planted ? 1 : 0;
        }
        Check("a closed bridge hand is as low as an open one", low < 0.05, $"{100 * low:0.0} cm");
        Check("its grip lifts the bridge with the hand, and without a jump", gone == 0 && still < 0.001 && off < 0.004 && jump < 0.010,
            $"{gone} pictures without it, {1000 * still:0.0} mm before, {1000 * off:0.0} mm beside the hand, {1000 * jump:0.0} mm more than the hand in a picture");
        Check("and it stays there", after < 0.004 && strikes == 23, $"{1000 * after:0.0} mm, {strikes} still stand");
    }

    // ---------- When it goes ----------

    /// <summary>At 18 cm the bridge is let go, with a word, and only once. A hand that floats by 10 cm keeps it, and nobody loses it in a stroke.</summary>
    private static void GoingAway()
    {
        int lost = 0, kept = 0, again = 0, struck = 0;
        double at = 0, least = 1;
        for (int i = 0; i < 60; i++)
        {
            int went = 0;
            double angle = 0.7 * i, far = 0;
            var way = new V3(Math.Cos(angle), 0.8 * Math.Sin(angle), 0.6 * Math.Sin(angle));
            way *= 1 / way.Len;
            MadeUpHands hands = Shaking(i + 1, (double time, ref CueInput input) => input.Bridge = V3.Add(input.Bridge, way, far = Math.Max(0, 0.4 * (time - 1))));
            hands.Seen = (_, _, feel) =>
            {
                if ((feel & CueFeel.WentAway) != 0)
                {
                    went++;
                    (at, least) = (Math.Max(at, far), Math.Min(least, far));
                }
            };
            hands.Until(3);
            lost += went == 1 ? 1 : 0;
            again += hands.View.State == CueState.Planted ? 1 : 0;

            MadeUpHands floats = Shaking(i + 1, (double time, ref CueInput input) => input.Bridge = V3.Add(input.Bridge, way, time < 1 ? 0 : 0.10 * Math.Sin(3 * time)));
            floats.Until(5);
            kept += floats.View.State == CueState.Planted ? 1 : 0;

            // His body turns with a hard stroke, and the other hand goes along.
            var strikes = new MadeUpHands(i + 1) { Rate = 72 };
            double touch = strikes.Swing(4, MadeUpHands.Kind.Faster);
            strikes.BridgeBeside = time => V3.Add(default, way, 0.30 * Math.Max(0, Math.Min(1, (time - touch + 0.06) / 0.12)));
            strikes.Until(touch + 0.3);
            struck += strikes.Strikes.Count;
        }
        Check("a hand that goes away takes the bridge with it", lost == 60 && again == 0 && at < 0.21 && least > 0.15,
            $"{lost} of 60 once, from {100 * least:0} to {100 * at:0} cm, {again} came back by themselves");
        Check("a hand that floats by 10 cm keeps it", kept == 60, $"{kept} of 60");
        Check("and in a stroke it stays", struck == 60, $"{struck} of 60 strike");
    }

    /// <summary>A Quest loses the hand that lies still for a second or so. Its trigger isn't let go by that.</summary>
    private static void OutOfSight()
    {
        int kept = 0, gone = 0, strikes = 0;
        for (int i = 0; i < 40; i++)
        {
            double lasts = 0.3 + 0.025 * i;
            var hands = new MadeUpHands(i + 1) { Rate = 72 };
            hands.Disturb = (double time, ref CueInput input) =>
            {
                if (time > 0.8 && time < 0.8 + lasts)
                {
                    (input.IsBridgeSeen, input.IsPlantHeld, input.IsHighHeld) = (false, false, false);
                }
            };
            int went = 0;
            hands.Seen = (_, _, feel) => went += (feel & CueFeel.LetGo) != 0 ? 1 : 0;
            hands.Until(hands.Swing(2, MadeUpHands.Kind.Even) + 0.3);
            strikes += hands.Strikes.Count;
            hands.Until(3);
            kept += went == 0 ? 1 : 0;

            MadeUpHands away = Shaking(i + 1, (double time, ref CueInput input) => (input.IsBridgeSeen, input.IsPlantHeld) = (time < 0.8, time > 0.2 && time < 0.8));
            away.Until(2.6);
            gone += away.View.State == CueState.InOneHand ? 1 : 0;
        }
        Check("a bridge hand out of sight for a second keeps its bridge", kept == 40 && strikes == 40, $"{kept} of 40, {strikes} strike meanwhile");
        Check("one that is gone for good doesn't", gone == 40, $"{gone} of 40");
    }

    /// <summary>A fist in front of the bridge holds no cue that could strike. In 0.9.0 the cue stood there, with a hand on it, while the real one was elsewhere.</summary>
    private static void PastTheBridge()
    {
        int gone = 0;
        double worst = 0;
        for (int i = 0; i < 40; i++)
        {
            V3 fist = default;
            MadeUpHands hands = Shaking(i + 1, (double _, ref CueInput input) => fist = input.Grip);
            hands.Forward = time => time < 1 ? 0 : Math.Min(0.9, 0.9 * (time - 1));
            hands.Seen = (input, view, _) => worst = input.Shown > 0.7 ? Math.Max(worst, (view.Grip - fist).Len) : worst;
            hands.Until(2.2);
            gone += hands.View.State == CueState.InOneHand ? 1 : 0;
        }
        Check("a fist that goes past the bridge has the cue again", gone == 40 && worst < 0.24, $"{gone} of 40, at most {100 * worst:0} cm from the real one");
    }

    // ---------- What doesn't come by itself ----------

    /// <summary>Wherever the hand is when the trigger is pulled: no rest, and no bridge that isn't under it.</summary>
    private static void NoRest()
    {
        int rests = 0, stands = 0, all = 0, asked = 0;
        double worst = 0;
        for (int i = 0; i < 1500; i++, all++)
        {
            var hands = new MadeUpHands(i + 1) { Rate = 72 };
            var aside = new V3(hands.Between(-0.9, 0.4), hands.Between(-0.9, 0.9), hands.Between(-0.3, 0.7));
            hands.BridgeBeside = _ => aside;
            hands.FistBehind = hands.Between(0.2, 1.0);
            V3 palm = default;
            CueFeel felt = CueFeel.None;
            hands.Seen = (input, view, feel) =>
            {
                palm = input.Bridge;
                felt |= feel;
                rests += view.State == CueState.OnRest ? 1 : 0;
            };
            hands.Until(1.2);
            bool isThere = hands.View.State == CueState.Planted;
            stands += isThere ? 1 : 0;
            worst = isThere ? Math.Max(worst, new V3(hands.View.Bridge.x - palm.x, hands.View.Bridge.y - palm.y, 0).Len) : worst;
            asked += !isThere && (felt & CueFeel.Refused) == 0 ? 1 : 0;
        }
        Check("no rest comes that nobody asked for", rests == 0 && stands > 100, $"{rests} pictures, {stands} of {all} bridges stand");
        Check("no bridge stands where the hand isn't", worst < 0.125, $"{100 * worst:0.0} cm at the most, at the edge of the table");
        Check("and no pull is left without an answer", asked == 0, $"{asked} of {all}");
    }

    /// <summary>
    /// The cue takes 0.3 s to come onto the bridge, three times as long as before. A stroke that begins meanwhile must not
    /// be lost by that, as long as it doesn't get to the ball before the cue lies there.
    /// </summary>
    private static void Early()
    {
        string found = "";
        bool isRight = true;
        foreach (double after in new[] { 0.10, 0.15, 0.20, 0.30 })
        {
            int strikes = 0;
            for (int i = 0; i < 60; i++)
            {
                var hands = new MadeUpHands(i + 1) { Rate = 72, PlantAt = 0.5 };
                hands.Until(hands.Swing(1 + 0.05 * i, (MadeUpHands.Kind)(i % 3), 0.5 + after) + 0.3);
                strikes += hands.Strikes.Count;
            }
            isRight &= strikes >= 58;
            found += $" {1000 * after:0} ms: {strikes}";
        }
        Check("a stroke that begins right after the pull still strikes", isRight, $"of 60{found}");
    }

    /// <summary>The bridge first, as most do, and only then the fist into line. The tip has to be behind the ball then, and nothing strikes.</summary>
    private static void SwingsIn()
    {
        int strikes = 0, early = 0;
        double nearest = 1, furthest = 0;
        for (int i = 0; i < 120; i++)
        {
            double angle = (10 + i * 0.35) * Turns * (i % 2 == 0 ? 1 : -1);
            var hands = new MadeUpHands(i + 1) { Rate = 72, BridgeBehind = 0.12 + 0.02 * (i % 10) };
            V3 usual = hands.Line(out V3 bridge) * -hands.FistBehind;
            hands.Beside = time =>
            {
                double left = angle * Math.Max(0, Math.Min(1, 1 - (time - 0.9) / 0.6));
                return new V3(usual.x * Math.Cos(left) - usual.y * Math.Sin(left), usual.x * Math.Sin(left) + usual.y * Math.Cos(left), usual.z) - usual;
            };
            double touch = hands.Swing(2, (MadeUpHands.Kind)(i % 3), 1.9);
            hands.Until(1.85);
            early += hands.Strikes.Count;
            (nearest, furthest) = (Math.Min(nearest, Tip(hands)), Math.Max(furthest, Tip(hands)));
            hands.Until(touch + 0.3);
            strikes += hands.Strikes.Count;
        }
        Check("a fist that swings into line afterwards has the tip right behind the ball", early == 0 && nearest > 0.024 && furthest < 0.036,
            $"{early} by mistake, {1000 * nearest:0} to {1000 * furthest:0} mm");
        Check("and strikes", strikes == 120, $"{strikes} of 120");
    }

    /// <summary>"Off": the cue never leaves the hand that has it before the trigger is pulled, and then it is the same.</summary>
    private static void Off() => MadeUpHands.With(HandMagnet.Off, () =>
    {
        int both = 0, strikes = 0;
        for (int i = 0; i < 60; i++)
        {
            var hands = new MadeUpHands(i + 1) { Rate = 72, PlantAt = 1.0 };
            hands.Seen = (_, view, _) => both += view.State == CueState.InBothHands ? 1 : 0;
            hands.Until(hands.Swing(2, (MadeUpHands.Kind)(i % 3), 1.6) + 0.3);
            strikes += hands.Strikes.Count;
        }
        Check("switched off, the cue stays in its hand until the trigger is pulled", both == 0 && strikes == 60, $"{both} pictures in both, {strikes} of 60 strike");
    });

    // ---------- What is drawn ----------

    /// <summary>
    /// Both gloves as they are drawn, against where the real wrists are, in every state. The free hand turns by 35 degrees to
    /// both sides, is up to 12 cm over the cloth when the trigger is pulled, and floats by 5 cm afterwards.
    /// </summary>
    private static void Drawn()
    {
        var skins = new GloveSkins(new Parts(HallGlove.Model).File);
        var far = new double[5];
        var fists = new double[5];
        double plain = 0;
        for (int i = 0; i < 120; i++)
        {
            bool isCueLeft = i % 2 == 0;
            int side = isCueLeft ? 1 : -1;
            double yaw = 35 * Turns * Math.Sin(i), high = 0.12 * (i % 7) / 6;
            var plan = new PoolHandPlan(skins);
            V3 wrist = default, fist = default;
            var hands = new MadeUpHands(i + 1) { Rate = 72, PlantAt = 1.5, BridgeBehind = 0.10 + 0.025 * (i % 11), FistBehind = 0.45 + 0.03 * (i % 9) };
            hands.Disturb = (double time, ref CueInput input) =>
            {
                input.Bridge.z += time < 1.6 ? high : 0;
                input.Bridge += time < 2 ? default : new V3(0.05 * Math.Sin(4 * time), 0.05 * Math.Sin(3 * time), 0);
                var fingers = new V3(Math.Cos(yaw), Math.Sin(yaw), 0);
                input.Wrist = wrist = V3.Add(V3.Add(input.Bridge, fingers, -0.055), new V3(0, 0, 1), 0.016);
                input.Side = side;
                fist = input.Grip;
            };
            hands.Seen = (input, view, feel) =>
            {
                if (input.Shown < 0.6)
                {
                    return;
                }
                int state = (int)view.State;
                fists[state] = Math.Max(fists[state], (view.Grip - fist).Len);
                if (!view.HasArrived)
                {
                    return; // Then the free glove is drawn at the controller: see the last check.
                }
                bool isLeft = !isCueLeft;
                plan.Bridge(hands.Scene.Table, view.Tip, view.Bridge, view.Way, isLeft, view.IsDown, (float)input.Seconds);
                skins.Cuff(plan.Mix, out Vector3 cuff, out _);
                V3 drawn = PoolAxes.ToTable(plan.At + plan.Way * HallGlove.Mirrored(cuff, isLeft));
                // Down to the cloth is what he asked for with the trigger. How far it is to the side is the magnet.
                V3 off = drawn - wrist;
                far[state] = Math.Max(far[state], state == (int)CueState.Planted ? new V3(off.x, off.y, 0).Len : off.Len);
            };
            hands.Until(4);
        }
        skins.Cuff(new GloveMix().Only(GlovePose.Open), out Vector3 open, out _);
        foreach (bool isLeft in new[] { false, true })
        {
            HallHands.Fist(isLeft ? 0 : 1, out _, out _, out Vector3 palm, out Vector3 tip);
            Vector3 up = BatGrip.Palm(isLeft), fingers = TennisLook.Fingers(up, tip - palm, !isLeft, default);
            plain = Math.Max(plain, (palm + BatGrip.Facing(up, fingers) * open - PoolHands.WristOf(palm, tip, isLeft)).magnitude);
        }
        string found = string.Join(", ", new[] { CueState.InOneHand, CueState.InBothHands, CueState.Planted }.Select(state =>
            $"{state} {100 * fists[(int)state]:0.0} and {100 * far[(int)state]:0.0} cm"));
        Check("before the trigger both hands are drawn where they are", fists[(int)CueState.InOneHand] < 0.005 && fists[(int)CueState.InBothHands] < 0.005
            && far[(int)CueState.InBothHands] < 0.035, $"fist and wrist: {found}");
        Check("and at the bridge no further than they really went", fists[(int)CueState.Planted] < 0.02 && far[(int)CueState.Planted] < 0.12, $"fist and wrist: {found}");
        Check("the wrist of the free glove is known", plain < 0.002, $"{1000 * plain:0.0} mm");
    }

    /// <summary>
    /// The same while the cue only lies in both hands, at every height and slope. Only a cue as steep as for a jump, with
    /// the hand right at the cloth, is left out: there the glove goes up, or its fingers would be in the table.
    /// </summary>
    private static void Carried()
    {
        var skins = new GloveSkins(new Parts(HallGlove.Model).File);
        double worst = 0;
        int count = 0;
        string where = "";
        for (int i = 0; i < 240; i++)
        {
            bool isCueLeft = i % 2 == 0;
            double high = new[] { 0, 0.03, 0.06, 0.10, 0.20, 0.40 }[i % 6], steep = (i / 6 % 6) * 10 * Turns;
            if (high < 0.05 && steep > 35 * Turns)
            {
                continue;
            }
            var plan = new PoolHandPlan(skins);
            V3 wrist = default, way = new(Math.Cos(steep), 0, -Math.Sin(steep));
            var hands = new MadeUpHands(i + 1) { Rate = 72, Tremble = 0, PlantAt = 100, FistBehind = 0.45 + 0.01 * (i % 40) };
            hands.Disturb = (double _, ref CueInput input) =>
            {
                input.Bridge.z = 0.016 + high;
                input.Grip = input.GripNow = V3.Add(input.Bridge, way, -hands.FistBehind);
                input.Alone = way;
                input.Wrist = wrist = input.Bridge + new V3(-0.055, 0, 0.016);
                input.Side = isCueLeft ? 1 : -1;
            };
            hands.Seen = (input, view, feel) =>
            {
                if (input.Shown < 1.2 || view.State != CueState.InBothHands)
                {
                    return;
                }
                plan.Bridge(hands.Scene.Table, view.Tip, view.Bridge, view.Way, !isCueLeft, view.IsDown, (float)input.Seconds);
                skins.Cuff(plan.Mix, out Vector3 cuff, out _);
                double off = (PoolAxes.ToTable(plan.At + plan.Way * HallGlove.Mirrored(cuff, !isCueLeft)) - wrist).Len;
                count++;
                if (off > worst)
                {
                    (worst, where) = (off, $"{100 * high:0} cm over the cloth, {steep / Turns:0} degrees");
                }
            };
            hands.Until(1.6);
        }
        Check("a hand that only carries the cue is drawn where it is, however the cue points", worst < 0.016 && count > 5000,
            $"{100 * worst:0.0} cm at the most, {where}, {count} pictures");
    }

    private static void Words()
    {
        string wrong = "";
        var keys = new System.Collections.Generic.HashSet<string>();
        foreach (BridgeRefusal why in Enum.GetValues(typeof(BridgeRefusal)))
        {
            string words = BridgeWords.Of(why);
            bool isRight = why == BridgeRefusal.None ? words == null : words != null && words.Split(' ').Length < 12 && words.All(letter => letter < 128) && keys.Add(BridgeWords.Key(why));
            wrong += isRight ? "" : $" {why}: {words}";
        }
        foreach (HandMagnet magnet in Enum.GetValues(typeof(HandMagnet)))
        {
            wrong += BridgeWords.Of(magnet).Split(' ').Length < 12 ? "" : $" {magnet}";
        }
        Check("each refusal has a few words of its own", wrong == "", wrong);
        PoolHands.Pulses(CueFeel.Refused, 0, false, out HandPulse cue, out HandPulse bridge);
        PoolHands.Pulses(CueFeel.Refused | CueFeel.RestCame, 0, false, out HandPulse one, out HandPulse none);
        PoolHands.Pulses(CueFeel.LetGo | CueFeel.WentAway, 0, false, out _, out HandPulse gone);
        Check("and a weak buzz in the hand that asked", cue.Strength == 0 && bridge.Strength is > 0 and < 0.3f && one.Strength > 0 && none.Strength == 0 && gone.Strength > bridge.Strength);
    }
}
