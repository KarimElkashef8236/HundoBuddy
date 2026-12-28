using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Whether the gloves really hold the cue: measured on the models themselves, for cues as the stroke lays them over the
/// hand, on all tables, on the cloth, on the frame, over balls, high and steep, for both hands.
/// </summary>
internal static class PoolGloveTests
{
    private const float Mm = 0.001f;

    private static readonly TablePlan[] Tables = ((TableSize[])Enum.GetValues(typeof(TableSize))).Select(TablePlan.Of).ToArray();

    public static void Run() => MadeUpHands.With(HandMagnet.Strong, All); // It puts hands everywhere, also high in the air.

    private static void All()
    {
        var gloves = new Parts(HallGlove.Model);
        var skins = new GloveSkins(gloves.File);
        Thickness();
        Fists(skins);
        Stances(skins, gloves);
        Steeply(skins, gloves);
        OnRests(skins);
        Gliding(skins);
        Shared(skins, gloves);
    }

    /// <summary>Two hands at each visit, and two more for a friend: which corners can touch a cue is worked out once for all.</summary>
    private static void Shared(GloveSkins skins, Parts gloves)
    {
        object Of(PoolBridge bridge, string field) => typeof(PoolBridge).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(bridge);
        PoolBridge one = new(skins), two = new(skins), other = new(new GloveSkins(gloves.File));
        Check("pool gloves: all hands share the places that can touch a cue", new[] { "_corners", "_first", "_second", "_third" }.All(field =>
            ReferenceEquals(Of(one, field), Of(two, field)) && !ReferenceEquals(Of(one, field), Of(other, field))
            && ((int[])Of(one, field)).SequenceEqual((int[])Of(other, field))));
        Check("pool gloves: and each has its own numbers", new[] { "_near", "_x", "_y", "_grows" }.All(field => !ReferenceEquals(Of(one, field), Of(two, field))));
    }

    /// <summary>All places on a hand that are looked at: its corners, and the middles of its triangles and edges.</summary>
    private static IEnumerable<Vector3> Places(GloveSkins skins, Vector3[] at)
    {
        for (int i = 0; i < skins.Triangles.Length; i += 3)
        {
            Vector3 a = at[skins.Triangles[i]], b = at[skins.Triangles[i + 1]], c = at[skins.Triangles[i + 2]];
            yield return a;
            yield return b;
            yield return c;
            yield return (a + b) * 0.5f;
            yield return (b + c) * 0.5f;
            yield return (c + a) * 0.5f;
            yield return (a + b + c) * (1f / 3f);
        }
    }

    private static float ToLine(Vector3 at, Vector3 on, Vector3 way) => Vector3.Cross(at - on, way).magnitude;

    // ---------- The cue's own shape ----------

    private static void Thickness()
    {
        var cues = new Parts(PoolArt.Cues);
        foreach (TablePlan table in Tables)
        {
            foreach (CueKind cue in PoolArt.Held)
            {
                float stretch = PoolArt.CueStretch(table.Kind, cue), worst = 0f;
                foreach (bool isFriends in new[] { false, true })
                {
                    // Rings of corners: the widest one at each place is the skin of the cue.
                    foreach (IGrouping<int, Vector3> ring in cues.Corners(PoolArt.CueOf(table.Kind, cue, isFriends)).GroupBy(at => (int)Math.Round(at.z * 200f)))
                    {
                        float half = ring.Max(at => new Vector2(at.x, at.y).magnitude), along = ring.First().z * stretch;
                        if (ring.Count() >= 8 && along > 0.03f && along < table.LengthOf(cue) - 0.03)
                        {
                            worst = Math.Max(worst, Math.Abs(half - PoolLookSums.CueHalf(table, cue, along)));
                        }
                    }
                }
                Check($"pool gloves: the {cue} cue for {table.Name} is as thick as the hands think, the friend's too", worst > 0f && worst < 0.5f * Mm,
                    $"{worst * 1000:0.00} mm");
            }
        }
    }

    // ---------- The fist ----------

    private static void Fists(GloveSkins skins)
    {
        var mix = new GloveMix();
        var at = new Vector3[skins.Count];
        float inside = float.MaxValue, leastShare = 1f, loosest = 0f;
        string where = "";
        foreach ((TablePlan table, CueKind cue) in new[] { TablePlan.Of(TableSize.Pool8), TablePlan.Of(TableSize.Snooker12) }
            .SelectMany(table => PoolArt.Held.Select(cue => (table, cue))))
        {
            for (double fist = 0.25; fist <= table.LengthOf(cue) - 0.05; fist += 0.05)
            {
                float half = PoolLookSums.CueHalf(table, cue, fist);
                PoolBridge.Fist(mix, half);
                for (int i = 0; i < at.Length; i++)
                {
                    at[i] = skins.Place(mix, i);
                }
                List<Vector3> places = Places(skins, at).Where(one => Math.Abs(one.z) < 0.045f).ToList();
                float least = places.Min(one => new Vector2(one.x, one.y).magnitude) - half;
                // The part of the cue's skin inside of the fist that has something of the glove within 2 mm, in fields of 15 degrees by 5 mm.
                int touched = places.Where(one => new Vector2(one.x, one.y).magnitude - half < 2f * Mm)
                    .Select(one => ((int)Math.Floor(Math.Atan2(one.y, one.x) * 12 / Math.PI), (int)Math.Floor(one.z / 0.005f))).Distinct().Count();
                float share = touched / (24f * 18f);
                if (least < inside)
                {
                    inside = least;
                    where = $"{cue}, {table.Name} {fist:0.00} m";
                }
                loosest = Math.Max(loosest, least);
                // Nobody has his fist in the thin half of the cue, or at the very end.
                leastShare = Math.Min(leastShare, fist > 0.5 && fist < 1.2 ? share : 1f);
            }
        }
        Check("pool gloves: the fist closes on the cue wherever it holds it", inside > -2.2f * Mm && loosest < 1f * Mm, $"{inside * 1000:0.0} to {loosest * 1000:0.0} mm, {where}");
        Check("pool gloves: and a good part of it touches", leastShare > 0.18f, $"at least {leastShare:P0}");
    }

    // ---------- The bridge ----------

    private sealed class Stance
    {
        public string Name;
        public float Gap, Ground, Float, Cuff, Slope, High;
    }

    private static void Stances(GloveSkins skins, Parts gloves)
    {
        List<Vector3> cuff = gloves.Corners("OpenCuff");
        var bridge = new PoolBridge(skins);
        var random = new System.Random(5);
        var found = new List<Stance>();
        double Between(double from, double to) => from + (to - from) * random.NextDouble();
        foreach (string kind in new[] { "cloth", "rail", "corner", "over a ball", "held high", "steep" })
        {
            for (int n = 0; n < 240; n++)
            {
                TablePlan table = Tables[n % Tables.Length];
                double wide = 0.5 * table.Length - table.Radius, deep = 0.5 * table.Width - table.Radius, turn = Between(0, 2 * Math.PI);
                bool isLeft = n % 2 == 0;
                var hands = new MadeUpHands(n) { Tremble = 0, Missing = 0, BridgeBehind = Between(0.12, 0.35), Way = new V3(Math.Cos(turn), Math.Sin(turn), 0) };
                hands.Scene.Table = table;
                double x = Between(-0.6, 0.6) * wide, y = Between(-0.5, 0.5) * deep;
                if (kind is "rail" or "corner")
                {
                    // The ball is near a cushion, and he stands behind that one.
                    y = -deep + Between(0, 0.16);
                    x = kind == "corner" ? wide - Between(0, 0.16) : x;
                    turn = Between(0.15, 0.85) * Math.PI;
                    hands.Way = new V3(Math.Cos(turn), Math.Sin(turn), 0);
                }
                hands.PutBall(x, y);
                hands.FistBehind = Between(0.55, 0.85);
                if (kind is "cloth" or "steep" && n % 3 == 0)
                {
                    hands.Scene.Cue = CueKind.Jump; // It is short, so both hands are nearer.
                    hands.BridgeBehind = Between(0.12, 0.25);
                    hands.FistBehind = Between(0.4, 0.7);
                }
                if (kind == "over a ball")
                {
                    V3 there = V3.Add(hands.Ball, hands.Way, -(hands.BridgeBehind - Between(-0.03, 0.05)));
                    hands.Scene.Layout.Put(3, there.x, there.y);
                }
                double raised = kind == "held high" ? Between(0, 0.25) : Between(0, 0.06), steep = Between(0.15, 1.0);
                double high = Between(0.06, 0.25);
                // To 57 degrees: he lifts the butt about the bridge.
                V3 beside = kind == "steep" ? V3.Add(hands.Way * (1 - Math.Cos(steep)), new V3(0, 0, 1), Math.Sin(steep)) * hands.FistBehind : new V3(0, 0, raised);
                hands.Beside = _ => beside;
                hands.Disturb = (double _, ref CueInput input) =>
                {
                    if (kind == "held high")
                    {
                        input.IsHighHeld = true;
                        input.Bridge.z = high;
                    }
                };
                hands.Until(0.6);
                if (hands.View.State != CueState.Planted || V3.Dot(hands.View.Tip - hands.View.Bridge, hands.View.Way) < 0.03)
                {
                    continue;
                }
                bridge.Forget();
                found.Add(Measure(skins, bridge, table, hands.View, isLeft, cuff, $"{kind} #{n} {table.Name}"));
            }
        }
        foreach (IGrouping<string, Stance> kind in found.GroupBy(one => one.Name.Substring(0, one.Name.IndexOf('#'))))
        {
            string wrong = null;
            float[] Sorted(Func<Stance, float> what) => kind.Select(what).OrderBy(one => one).ToArray();
            void Most(string what, Func<Stance, float> of, float usual, float most)
            {
                float[] all = Sorted(of);
                if (all[all.Length * 19 / 20] > usual || all[all.Length - 1] > most)
                {
                    wrong ??= $"{what} {all[all.Length * 19 / 20] * 1000:0.0}, at most {all[all.Length - 1] * 1000:0.0} mm: {kind.OrderBy(of).Last().Name}";
                }
            }
            Most("the cue isn't in the groove by", one => Math.Abs(one.Gap), 0.4f * Mm, 0.8f * Mm);
            Most("the hand is in the table by", one => one.Ground, 1.5f * Mm, 9f * Mm);
            Most("the cuff is in the table by", one => one.Cuff, 0.5f * Mm, 2f * Mm);
            if (kind.Key != "held high ") // There it is in the air, as he wants it.
            {
                Most("the hand is over the table by", one => one.Float, 9f * Mm, kind.Key == "steep " ? 60f * Mm : 16f * Mm);
            }
            float[] gaps = Sorted(one => one.Gap), slopes = Sorted(one => one.Slope), high = Sorted(one => one.High);
            Check($"pool gloves: the cue lies in the hand and the hand on the table, {kind.Key}", kind.Count() > 150 && wrong == null, wrong
                ?? $"{kind.Count()} stances, from cue to glove {gaps[0] * 1000:0.0} to {gaps[gaps.Length - 1] * 1000:0.0} mm, slopes to {slopes[slopes.Length - 1]:0.0}, {high[0] * 1000:0} to {high[high.Length - 1] * 1000:0} mm high");
        }
    }

    /// <summary>
    /// He lifts the butt slowly, draws the cue back twice and jumps the ball. The cue stays in the hand under it all the time,
    /// the hand goes along with it and never jumps, and until the first stroke it stands on the cloth.
    /// </summary>
    private static void Steeply(GloveSkins skins, Parts gloves)
    {
        List<Vector3> cuff = gloves.Corners("OpenCuff");
        float gap = 0f, floats = 0f, later = 0f, moved = 0f, sunk = 0f;
        int count = 0;
        string where = "";
        for (int n = 0; n < 24; n++)
        {
            TablePlan table = Tables[n % Tables.Length];
            bool isLeft = n % 2 == 0;
            double steep = 0.5 + 0.3 * (n % 5) / 4, back = 0.06 + 0.02 * (n % 4);
            var bridge = new PoolBridge(skins);
            double behind = n % 3 == 0 ? 0.55 : 0.7;
            var hands = new MadeUpHands(n) { BridgeBehind = 0.12 + 0.02 * (n % 6), FistBehind = behind };
            hands.Scene.Table = table;
            hands.Scene.Cue = n % 3 == 0 ? CueKind.Jump : CueKind.Usual;
            double Share(double time, double from, double takes) => Math.Max(0, Math.Min(1, (time - from) / takes));
            double Soft(double share) => share * share * (3 - 2 * share);
            V3 Fist(double time)
            {
                double angle = steep * Soft(Share(time, 0.6, 0.8));
                V3 line = V3.Add(hands.Way * Math.Cos(angle), new V3(0, 0, 1), -Math.Sin(angle));
                double swing = 0.5 - 0.5 * Math.Cos(2 * Math.PI * 2 * Share(time, 1.8, 2.0)), strikes = Share(time, 4.4, 0.4);
                return line * (-behind - back * swing - back * Soft(Share(time, 4.0, 0.4)) + (back + 0.1) * strikes * strikes);
            }
            V3 rest = hands.Line(out _) * -behind;
            hands.Beside = time => Fist(time) - rest;
            Vector3 last = default;
            hands.Seen = (input, view, _) =>
            {
                if (view.State != CueState.Planted || input.Shown < 0.5)
                {
                    bridge.Forget();
                    return;
                }
                Vector3 before = bridge.At;
                Stance now = Measure(skins, bridge, table, view, isLeft, cuff, "", (float)input.Seconds);
                count++;
                // Drawn back further than the bridge is long the tip has left it, with any cue.
                if (Math.Abs(now.Gap) > gap && V3.Dot(view.Tip - view.Bridge, view.Way) > 0.035)
                {
                    gap = Math.Abs(now.Gap);
                    where = $"#{n} after {input.Shown:0.00} s";
                }
                moved = last == default ? 0f : Math.Max(moved, (bridge.At - before).magnitude);
                last = bridge.At;
                sunk = Math.Max(sunk, now.Ground);
                floats = input.Shown is > 1.6 and < 1.8 ? Math.Max(floats, now.Float) : floats;
                later = input.Shown > 1.8 ? Math.Max(later, now.Float) : later;
            };
            hands.Until(5.0);
        }
        Check("pool gloves: a cue that is lifted and drawn back stays in the hand under it", count > 5000 && gap < 0.8f * Mm && sunk < 9f * Mm,
            $"{count} pictures, {gap * 1000:0.0} mm beside the groove, {where}, {sunk * 1000:0.0} mm in the table");
        Check("pool gloves: and that hand stands on the cloth, and never jumps", floats < 16f * Mm && moved < 12f * Mm,
            $"{floats * 1000:0} mm over it before the strokes, {later * 1000:0} mm in them, {moved * 1000:0.0} mm between two pictures");
    }

    /// <summary>One hand on the cue, and the rest in place of the other: its shaft goes by the fist.</summary>
    private static void OnRests(GloveSkins skins)
    {
        var random = new System.Random(6);
        double Between(double from, double to) => from + (to - from) * random.NextDouble();
        int count = 0;
        float nearest = float.MaxValue;
        string where = "";
        for (int n = 0; n < 480; n++)
        {
            TablePlan table = Tables[n % Tables.Length];
            bool isLeft = n % 2 == 0;
            double turn = Between(0, 2 * Math.PI), raised = Between(0, 0.35);
            var hands = new MadeUpHands(n) { Tremble = 0, Missing = 0, FistBehind = Between(0.5, 1.0), Way = new V3(Math.Cos(turn), Math.Sin(turn), 0) };
            hands.Scene.Table = table;
            hands.PutBall(Between(-0.45, 0.45) * table.Length, Between(-0.45, 0.45) * table.Width);
            hands.Beside = _ => new V3(0, 0, raised);
            hands.Scene.IsOneHanded = true;
            hands.Disturb = (double time, ref CueInput input) =>
            {
                input.IsBridgeSeen = input.IsPlantHeld = false;
                input.IsTriggerHeld = time > hands.PlantAt;
            };
            hands.Until(0.6);
            CueView view = hands.View;
            if (view.State != CueState.OnRest)
            {
                continue;
            }
            count++;
            var fist = new PoolHandPlan(skins);
            fist.Fist(table, view.Tip, view.Grip, view.Way, PoolHandPlan.HangingPalm(view.Way, default, isLeft), isLeft, 0.01f);
            PoolLookSums.Rest(view.Bridge, view.Way, table, PoolLookSums.NeedsSpider(view.Bridge.z), isLeft, out V3 head, out V3 shaft);
            Vector3 from = PoolAxes.ToUnity(head), along = PoolAxes.ToUnity(shaft);
            for (int i = 0; i < skins.Count; i++)
            {
                Vector3 at = fist.At + fist.Way * HallGlove.Mirrored(skins.Place(fist.Mix, i), isLeft);
                float far = Vector3.Dot(at - from, along);
                float air = far > 0f && far < 1.524f ? ToLine(at, from, along) - 0.010f : float.MaxValue;
                if (air < nearest)
                {
                    nearest = air;
                    where = $"#{n} {table.Name} {(isLeft ? "left" : "right")}, fist {(view.Bridge - view.Grip).Len:0.00} m behind the rest, slope {-view.Way.z:0.00}";
                }
            }
        }
        Check("pool gloves: on the rest, the fist goes by its shaft", count > 300 && nearest > 0.03f, $"{count} stances, {nearest * 1000:0} mm, {where}");
    }

    private static Stance Measure(GloveSkins skins, PoolBridge bridge, TablePlan table, in CueView view, bool isLeft, List<Vector3> cuff, string name,
        float seconds = 0.011f)
    {
        bridge.Step(table, view.Cue, view.Bridge, view.Way, (float)(view.Tip - view.Bridge).Len, isLeft, true, seconds);
        var at = new Vector3[skins.Count];
        for (int i = 0; i < at.Length; i++)
        {
            at[i] = bridge.At + bridge.Way * HallGlove.Mirrored(skins.Place(bridge.Mix, i), isLeft);
        }
        Vector3 tip = PoolAxes.ToUnity(view.Tip), way = PoolAxes.ToUnity(view.Way);
        float gap = float.MaxValue, ground = 0f, over = float.MaxValue;
        foreach (Vector3 one in Places(skins, at))
        {
            float along = Vector3.Dot(tip - one, way);
            if (along > 0f)
            {
                gap = Math.Min(gap, ToLine(one, tip, way) - PoolLookSums.CueHalf(table, view.Cue, along));
            }
            ground = Math.Max(ground, Inside(table, one, out float above));
            over = Math.Min(over, above);
        }
        skins.Cuff(bridge.Mix, out Vector3 wrist, out Quaternion turned);
        float sunk = 0f;
        foreach (Vector3 one in cuff)
        {
            Vector3 there = bridge.At + bridge.Way * HallGlove.Mirrored(wrist + turned * one, isLeft);
            sunk = Math.Max(sunk, Inside(table, there, out _));
            float along = Vector3.Dot(tip - there, way);
            gap = Math.Min(gap, ToLine(there, tip, way) - PoolLookSums.CueHalf(table, view.Cue, along));
        }
        return new Stance
        {
            Name = name, Gap = gap, Ground = ground, Float = over, Cuff = sunk, Slope = -(float)(view.Way.z / Math.Sqrt(view.Way.x * view.Way.x + view.Way.y * view.Way.y)),
            High = (float)(view.Bridge.z - PoolMarks.Ground(table, view.Bridge.x, view.Bridge.y)),
        };
    }

    /// <summary>How deep a place is inside of the table, and how high over it.</summary>
    private static float Inside(TablePlan table, Vector3 at, out float above)
    {
        float inside = Math.Min(0.5f * (float)table.Length - Math.Abs(at.x), 0.5f * (float)table.Width - Math.Abs(at.z));
        float toEdge = Math.Min(0.5f * (float)table.OuterLength - Math.Abs(at.x), 0.5f * (float)table.OuterWidth - Math.Abs(at.z));
        above = 1f;
        if (toEdge < 0f)
        {
            return 0f;
        }
        // The cushion rises from its nose to the frame.
        float top = inside >= 0f ? 0f : Mathf.Lerp(0.037f, (float)table.RailTop, -inside / 0.045f);
        above = at.y - top;
        return above >= 0f ? 0f : inside >= 0f ? -above : Math.Min(-above, Math.Min(-inside, toEdge));
    }

    // ---------- From one thing to the next ----------

    // Metres that a corner of the hand moves at most between two pictures.
    private static float Step(GloveMotion hand, Vector3[] before, bool isLeft)
    {
        float most = 0f;
        for (int i = 0; i < before.Length; i++)
        {
            Vector3 at = hand.Wrist + hand.WristWay * HallGlove.Mirrored(hand.Places[i], isLeft);
            most = Math.Max(most, (at - before[i]).magnitude);
            before[i] = at;
        }
        return most;
    }

    /// <summary>The bridge is carried slowly over the table and its frame. Nowhere may the fingers jump.</summary>
    private static void Carried(GloveSkins skins)
    {
        float worst = 0f;
        string where = "";
        var random = new System.Random(8);
        for (int n = 0; n < 60; n++)
        {
            TablePlan table = Tables[n % Tables.Length];
            var scene = new CueScene { Table = table };
            bool isLeft = random.Next(2) == 0;
            double turn = random.NextDouble() * 2 * Math.PI, aim = random.NextDouble() * 2 * Math.PI, slope = random.NextDouble() < 0.7 ? 0.05 + 0.4 * random.NextDouble() : 1.4 * random.NextDouble();
            V3 way = new V3(Math.Cos(aim), Math.Sin(aim), -slope);
            way *= 1 / way.Len;
            double startX = (random.NextDouble() - 0.5) * 0.8 * table.Length, startY = (random.NextDouble() - 0.5) * 0.8 * table.Width;
            var plan = new PoolHandPlan(skins);
            var hand = new GloveMotion(skins);
            var before = new Vector3[skins.Count];
            for (double gone = 0; gone < 1.2; gone += 0.002)
            {
                double x = startX + gone * Math.Cos(turn), y = startY + gone * Math.Sin(turn);
                double ballX = x + 0.13 * Math.Cos(aim), ballY = y + 0.13 * Math.Sin(aim);
                if (Math.Abs(ballX) > 0.5 * table.Length - table.Radius || Math.Abs(ballY) > 0.5 * table.Width - table.Radius)
                {
                    break;
                }
                var bridge = new V3(x, y, CueClearance.BridgeHeight(scene, x, y));
                plan.Bridge(table, V3.Add(bridge, way, 0.2), bridge, way, isLeft, n % 3 > 0, 0.011f);
                hand.Put(plan.Mix, (int)plan.Does, isLeft, plan.At, plan.Way, 0.011f);
                float step = Step(hand, before, isLeft);
                if (gone > 0 && step > worst)
                {
                    worst = step;
                    where = $"{table.Name} at {x:0.000} {y:0.000}, way {way.x:0.00} {way.y:0.00} {way.z:0.00}, left {isLeft}";
                }
            }
        }
        Check("pool gloves: carried slowly over cloth and frame, the hand under the cue never jumps", worst > 0f && worst < 0.012f, $"{worst * 1000:0.0} mm for 2 mm, {where}");
    }

    /// <summary>Everything that a hand does, one after another and in the middle of each other, with a cue and a hand that go on moving.</summary>
    private static void Gliding(GloveSkins skins)
    {
        Carried(skins);
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        var random = new System.Random(3);
        foreach (bool isLeft in new[] { false, true })
        {
            var plan = new PoolHandPlan(skins);
            var hand = new GloveMotion(skins);
            var before = new Vector3[skins.Count];
            var tasks = new List<string>();
            float worst = 0f;
            int changes = 0, still = 0;
            var last = PoolHandPlan.Task.Fist;
            for (int i = 0; i < 3000; i++)
            {
                double time = i / 90.0;
                // The real hand goes round over the table, 20 cm to a side, and the cue swings a little.
                V3 palm = new(-0.5 + 0.1 * Math.Sin(time), 0.1 * Math.Cos(1.3 * time), 0.07 + 0.05 * Math.Sin(0.7 * time));
                V3 way = new(Math.Cos(0.2 * Math.Sin(time)), Math.Sin(0.2 * Math.Sin(time)), -0.12);
                way *= 1 / way.Len;
                V3 stands = new(-0.5, 0, 0.045);
                Vector3 up = BatGrip.Facing(new Vector3(0.1f, -0.9f, (float)(0.4 * Math.Sin(time))), new Vector3(1f, 0f, (float)(0.5 * Math.Sin(0.5 * time)))) * Vector3.up;
                Quaternion turn = BatGrip.Facing(up, Vector3.right);
                if (i % 90 == 0 || random.NextDouble() < 0.01)
                {
                    changes++;
                    tasks.Add($"{changes = random.Next(6)}");
                }
                switch (changes)
                {
                    case 0: plan.Bridge(table, V3.Add(palm, way, 0.3), palm, way, isLeft, false, 0.011f); break;
                    case 1: plan.Bridge(table, V3.Add(stands, way, 0.3), stands, way, isLeft, true, 0.011f); break;
                    case 2: plan.Ball(table, new V3(palm.x, palm.y, table.Radius), Vector3.right, isLeft); break;
                    case 3: plan.Free(GlovePose.Open, PoolAxes.ToUnity(palm), turn); break;
                    case 4: plan.Free(GlovePose.Closed, PoolAxes.ToUnity(palm), turn); break;
                    default: plan.Free(GlovePose.Points, PoolAxes.ToUnity(palm), turn); break;
                }
                hand.Put(plan.Mix, (int)plan.Does, isLeft, plan.At, plan.Way, 0.011f);
                float step = Step(hand, before, isLeft);
                worst = i > 0 ? Math.Max(worst, step) : 0f;
                still = plan.Does == last ? still + 1 : 0;
                last = plan.Does;
                if (still == 30)
                {
                    // Long after the last change it is exactly where it has to be.
                    skins.Cuff(plan.Mix, out Vector3 cuff, out _);
                    Vector3 wrist = plan.At + plan.Way * HallGlove.Mirrored(cuff, isLeft);
                    worst = (wrist - hand.Wrist).magnitude > 1e-4f ? 1f : worst;
                }
            }
            Check($"pool gloves: from one thing to the next the {(isLeft ? "left" : "right")} hand glides and never jumps", tasks.Distinct().Count() == 6 && worst > 0.005f && worst < 0.04f,
                $"{tasks.Count} changes, at most {worst * 1000:0.0} mm in a picture");
        }
        Turned(skins);
        Followed(skins);
        Carrying(skins);
        Quickly(skins);
    }

    /// <summary>A friend walks with his cue and swings it. His arm is posed first, from the glove of the last picture.</summary>
    private static void Followed(GloveSkins skins)
    {
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        foreach (bool isLeft in new[] { false, true })
        {
            var plan = new PoolHandPlan(skins);
            var hand = new GloveMotion(skins);
            CueMessage before = default;
            float late = 0f, off = 0f, turned = 0f;
            for (int i = 0; i < 400; i++)
            {
                double time = i / 72.0;
                var way = new V3(Math.Cos(2 * time), Math.Sin(2 * time), -0.3 + 0.5 * Math.Sin(3 * time));
                var cue = new CueMessage { Tip = new V3(1.5 * Math.Sin(2 * time), 1.5 * Math.Cos(2 * time), 0.4), Way = way * (1 / way.Len), Fist = 1.05, IsLeft = isLeft };
                Vector3 wrist = hand.Wrist, last = hand.Wrist;
                Quaternion turn = hand.WristWay;
                PoolFriendSums.Follow(before, cue, ref wrist, ref turn);
                V3 grip = V3.Add(cue.Tip, cue.Way, -cue.Fist);
                plan.Fist(table, cue.Tip, grip, cue.Way, PoolHandPlan.HangingPalm(cue.Way, Vector3.zero, isLeft), isLeft, 1f / 72f);
                hand.Put(plan.Mix, (int)plan.Does, isLeft, plan.At, plan.Way, 1f / 72f);
                if (i > 0)
                {
                    late = Math.Max(late, (hand.Wrist - last).magnitude);
                    off = Math.Max(off, (hand.Wrist - wrist).magnitude);
                    turned = Math.Max(turned, (hand.WristWay * Vector3.forward - turn * Vector3.forward).magnitude);
                }
                before = cue;
            }
            Check($"pool gloves: the friend's {(isLeft ? "left" : "right")} arm ends in his glove, however quickly he goes", late > 0.03f && off < 0.004f && turned < 0.05f,
                $"the glove goes {late * 1000:0} mm in a picture, and the arm ends {off * 1000:0.0} mm beside it");
        }
    }

    /// <summary>The fist when the cue goes up until it stands, over the top and down again.</summary>
    private static void Turned(GloveSkins skins)
    {
        TablePlan table = TablePlan.Of(TableSize.Pool9);
        foreach (bool isLeft in new[] { false, true })
        {
            var plan = new PoolHandPlan(skins);
            var hand = new GloveMotion(skins);
            var before = new Vector3[skins.Count];
            float worst = 0f, off = 0f;
            for (int i = 0; i < 720; i++)
            {
                double up = -0.3 + 2.2 * Math.Sin(i * Math.PI / 720), aside = 0.02 * Math.Sin(i * 0.05); // To 109 degrees.
                V3 way = new(Math.Cos(up), aside, Math.Sin(up));
                way *= 1 / way.Len;
                V3 grip = new(-1.2, 0, 0.3);
                plan.Fist(table, V3.Add(grip, way, 1.1), grip, way, PoolHandPlan.HangingPalm(way, new Vector3(-0.4f, 0.4f, 0f), isLeft), isLeft, 0.011f);
                hand.Put(plan.Mix, (int)plan.Does, isLeft, plan.At, plan.Way, 0.011f);
                float step = Step(hand, before, isLeft);
                worst = i > 0 ? Math.Max(worst, step) : 0f;
                off = Math.Max(off, Vector3.Cross(plan.Way * Vector3.forward, PoolAxes.ToUnity(way)).magnitude);
            }
            Check($"pool gloves: the {(isLeft ? "left" : "right")} fist turns with a cue that is put upright, and doesn't flip over", worst > 0f && worst < 0.03f && off < 1e-3f,
                $"at most {worst * 1000:0.0} mm in a picture, {off:0.0000} beside the cue");
            // On an ordinary cue the arm comes from above, and from the side on which it is.
            plan.Forget();
            V3 level = new(1, 0, -0.1);
            level *= 1 / level.Len;
            plan.Fist(table, new V3(0, 0, 0.1), V3.Add(new V3(0, 0, 0.1), level, -1.1), level, PoolHandPlan.HangingPalm(level, default, isLeft), isLeft, 0.011f);
            skins.Cuff(plan.Mix, out Vector3 cuff, out Quaternion cuffWay);
            Vector3 wrist = plan.Way * HallGlove.Mirrored(cuff, isLeft), palm = plan.Way * HallGlove.Mirrored(cuffWay, isLeft) * Vector3.up;
            // The cue points along x, so a right hand is at -z, and its palm looks to +z.
            Check($"pool gloves: the {(isLeft ? "left" : "right")} arm comes from above, on its own side", wrist.y > 0.05f && palm.z * (isLeft ? -1f : 1f) > 0.6f, $"{wrist} {palm}");
            plan.Forget();
            Vector3 real = palm;
            plan.Fist(table, new V3(0, 0, 0.1), V3.Add(new V3(0, 0, 0.1), level, -1.1), level, PoolHandPlan.RealPalm(level, real, isLeft), isLeft, 0.011f);
            Vector3 seen = plan.Way * HallGlove.Mirrored(cuffWay, isLeft) * Vector3.up;
            Check("pool gloves: and my own is turned as my hand is", Vector3.Dot(seen, real) > 0.98f, $"{seen} {real}");
        }
    }

    /// <summary>The hand that carries a ball: round it, over the cloth, and with its cuff over the frame.</summary>
    private static void Carrying(GloveSkins skins)
    {
        float into = 0f, loose = 0f, cloth = 0f, cuffs = 0f;
        int fewest = int.MaxValue;
        var random = new System.Random(4);
        for (int n = 0; n < 200; n++)
        {
            TablePlan table = Tables[n % Tables.Length];
            bool isLeft = random.Next(2) == 0;
            double turn = random.NextDouble() * 2 * Math.PI, wide = 0.5 * table.Length - table.Radius, deep = 0.5 * table.Width - table.Radius;
            Vector3 fingers = new((float)Math.Cos(turn), 0f, (float)Math.Sin(turn));
            V3 ball = new((random.NextDouble() * 2 - 1) * wide, (random.NextDouble() * 2 - 1) * deep, table.Radius);
            // Somebody who puts a ball near a cushion comes from behind it or along it, and not from the other side of the table.
            if (fingers.x * ball.x > 0 && Math.Abs(ball.x) > wide - 0.1 || fingers.z * ball.y > 0 && Math.Abs(ball.y) > deep - 0.1)
            {
                continue;
            }
            var plan = new PoolHandPlan(skins);
            plan.Ball(table, ball, fingers, isLeft);
            var at = new Vector3[skins.Count];
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = plan.At + plan.Way * HallGlove.Mirrored(skins.Place(plan.Mix, i), isLeft);
            }
            List<float> away = Places(skins, at).Select(one => (one - PoolAxes.ToUnity(ball)).magnitude - (float)table.Radius).ToList();
            into = Math.Max(into, -away.Min());
            loose = Math.Max(loose, away.Min());
            fewest = Math.Min(fewest, away.Count(one => one < 3f * Mm));
            cloth = Math.Max(cloth, -at.Min(one => one.y));
            skins.Cuff(plan.Mix, out Vector3 cuff, out _);
            Vector3 wrist = plan.At + plan.Way * HallGlove.Mirrored(cuff, isLeft);
            Inside(table, wrist, out float above);
            cuffs = Math.Max(cuffs, 0.028f - above); // Half as thick as the cuff.
        }
        Check("pool gloves: the hand that carries a ball has it in its fingers", into < 4f * Mm && loose < 2f * Mm && fewest > 60,
            $"{into * 1000:0.0} mm into it, {loose * 1000:0.0} off, {fewest} places touch");
        Check("pool gloves: and is neither in the cloth nor in the frame", cloth < 4f * Mm && cuffs < 6f * Mm, $"{cloth * 1000:0.0} and {cuffs * 1000:0.0} mm");
    }

    private static void Quickly(GloveSkins skins)
    {
        TablePlan table = TablePlan.Of(TableSize.Pool8);
        var plan = new PoolHandPlan(skins);
        var hand = new GloveMotion(skins);
        var watch = new System.Diagnostics.Stopwatch();
        double each = 99; // The best of six runs: whatever else this PC does isn't meant.
        for (int i = 0; i < 700; i++)
        {
            if (i % 100 == 0)
            {
                each = i > 100 ? Math.Min(each, watch.Elapsed.TotalMilliseconds / 100) : each;
                watch.Restart();
            }
            V3 way = new(1, 0, -0.15 - 0.03 * Math.Sin(i * 0.1)), stands = new(-0.5, 0, 0.045);
            way *= 1 / way.Len;
            plan.Bridge(table, V3.Add(stands, way, 0.2 + 0.05 * Math.Sin(i * 0.1)), stands, way, false, true, 0.011f);
            hand.Put(plan.Mix, (int)plan.Does, false, plan.At, plan.Way, 0.011f);
        }
        Check("pool gloves: a hand under the cue costs next to nothing", each < 0.9, $"{each:0.000} ms a picture");
    }
}
