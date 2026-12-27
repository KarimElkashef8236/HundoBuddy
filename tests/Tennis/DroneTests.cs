using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have one, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// The drone that holds the computer's bat: how it flies while two computers play real matches, what its eyes do, and whether
/// the model fits to all that. It must never be in the way of the game.
/// </summary>
internal static class DroneTests
{
    private const double Ahead = 2.0 / 90.0;

    private static void Check(string name, bool ok, string detail = "") => Program.Check("drone: " + name, ok, detail);

    public static void Run()
    {
        foreach (RobotLevel level in new[] { RobotLevel.Friendly, RobotLevel.Club, RobotLevel.Strong })
        {
            Match(level, level == RobotLevel.Club ? Side.B : Side.A);
        }
        AnyRate();
        NewPlace();
        Lift();
        Eyes();
        Feelings();
        Cue();
        Model();
    }

    // ---------- In a match ----------

    /// <summary>All that is worth knowing of one match.</summary>
    private sealed class Seen
    {
        public readonly List<float> Speeds = new(), Pulls = new(), Gaps = new();
        public int Pictures, Balls, HidesBall, HidesBat, InTable, Loose, BehindBat, Low, Lifted, Hits;
        public float Longest, Turns, Elbow, Deepest, Aside;
    }

    private static Vector3 Out(Side side) => new(0f, 0f, (float)Sides.Sign(side));

    private static void Match(RobotLevel level, Side me)
    {
        double now = 50;
        const float frame = 1f / 90f;
        TennisGame.AutoPlay = RobotLevel.Club;
        var game = new TennisGame(() => now);
        game.PlayRobot(GameKind.Computer, level, me, 1, new MatchRules { Mode = PlayMode.Match, Serve = ServeRules.Normal, BestOf = 1, ChangeEnds = true, First = me },
            HelpLevel.Off, BatKind.AllRound, 5, 0);
        game.IsReady = true;
        var flight = new DroneFlight();
        var seen = new Seen();
        Vector3 back = Out(Sides.Other(me)), last = default, lastSpeed = default, lastElbow = default;
        Vector3[] eyes = { new(0f, 0.9f, -2.0f * back.z), new(0.7f, 0.8f, -1.7f * back.z), new(-0.7f, 0.95f, -2.4f * back.z) };
        Quaternion lastWay = default;
        while (now < 50 + 110 && game.Phase != Phase.Over)
        {
            now += frame;
            game.Poll(now);
            var input = new FrameInput { Now = now, Shown = now + Ahead, Rate = 90, IsReady = true };
            game.Play(ref input, out Picture picture);
            while (game.TryNews(out _))
            {
                // Nobody listens.
            }
            if (!picture.HasFriendBat || !game.TryRobot(game.Shown + DroneFlight.Ahead, out V3 soon, out Rot soonWay))
            {
                flight.Restart();
                seen.Pictures = 0;
                continue;
            }
            // As TennisLook draws it.
            Vector3 bat = TennisAxes.ToTable(picture.FriendBat.Place), ball = TennisAxes.ToTable(picture.Ball), soonAt = TennisAxes.ToTable(soon);
            Quaternion way = TennisAxes.ToTable(picture.FriendBat.Way), then = TennisAxes.ToTable(soonWay);
            Lifted(seen, ref bat, ref way, picture.HasBall ? ball : eyes[0]);
            OverTable.Lift(ref soonAt, ref then, TennisShapes.HandleEnd, TennisLook.TableSize);
            DroneTask task = DroneTask.Bat(bat, way, soonAt, then, TennisShapes.HandleEnd, back, picture.HasBall ? ball : eyes[0], TennisLook.TableSize);
            flight.Step(frame, task);
            Vector3 speed = (flight.Place - last) / frame;
            if (++seen.Pictures > 3)
            {
                seen.Speeds.Add(speed.magnitude);
                seen.Pulls.Add((speed - lastSpeed).magnitude / frame);
                seen.Turns = Math.Max(seen.Turns, BatGrip.Degrees(flight.Way * BatGrip.Back(lastWay)) / frame);
                seen.Elbow = Math.Max(seen.Elbow, (flight.ElbowAt - lastElbow).magnitude / frame);
            }
            last = flight.Place;
            lastSpeed = speed;
            lastWay = flight.Way;
            lastElbow = flight.ElbowAt;
            Look(seen, flight, task, bat, ball, picture.HasBall, eyes);
            seen.Deepest = Math.Max(seen.Deepest, Sinks(flight, task));
        }
        TennisGame.AutoPlay = null;
        Tell(level, seen);
    }

    /// <summary>The bat as one sees it. Where the ball meets it, it has to be the computer's own.</summary>
    private static void Lifted(Seen seen, ref Vector3 bat, ref Quaternion way, Vector3 ball)
    {
        Vector3 at = bat, hand = at - way * Vector3.up * (TennisShapes.HandleEnd + DroneFlight.ToWrist);
        Quaternion was = way;
        OverTable.Lift(ref bat, ref way, TennisShapes.HandleEnd, TennisLook.TableSize);
        float moved = (bat - at).magnitude * 1000f + BatGrip.Degrees(way * BatGrip.Back(was));
        seen.Low += InWood(hand, 0.016f) > 0f ? 1 : 0;
        seen.Lifted += moved > 1f ? 1 : 0;
        if ((ball - at).magnitude < 0.09f)
        {
            seen.Hits++;
            seen.Aside = Math.Max(seen.Aside, moved); // Millimetres and degrees together.
        }
    }

    /// <summary>How deep a ball of this size is in the table's top, which is 2 cm thick and has a frame under it.</summary>
    private static float InWood(Vector3 at, float size)
    {
        Vector3 table = TennisLook.TableSize;
        bool isBeside = Math.Abs(at.x) > table.x || Math.Abs(at.z) > table.z;
        return isBeside || at.y > size || at.y < -0.06f - size ? 0f : size - at.y;
    }

    /// <summary>The same for its whole hand and arm, which are as thick as the model has them.</summary>
    private static float Sinks(DroneFlight flight, in DroneTask task)
    {
        float deep = Math.Max(InWood(task.End - task.Along * 0.014f, 0.0255f), InWood(flight.WristAt, 0.0162f));
        for (int i = 0; i <= 12; i++)
        {
            float share = i / 12f;
            deep = Math.Max(deep, Math.Max(InWood(flight.ShoulderAt + (flight.ElbowAt - flight.ShoulderAt) * share, 0.0122f), InWood(flight.ElbowAt + (flight.WristAt - flight.ElbowAt) * share, 0.0122f)));
        }
        return deep;
    }

    private static void Look(Seen seen, DroneFlight flight, in DroneTask task, Vector3 bat, Vector3 ball, bool hasBall, Vector3[] eyes)
    {
        if (hasBall)
        {
            seen.Balls++;
            seen.Gaps.Add((ball - flight.Place).magnitude);
            seen.HidesBall += eyes.Any(eye => Hides(eye, ball, flight.Place)) ? 1 : 0;
        }
        seen.HidesBat += Hides(eyes[0], bat, flight.Place) ? 1 : 0;
        seen.BehindBat += Vector3.Dot(flight.Place - bat, task.Back) > 0f ? 1 : 0;
        seen.Longest = Math.Max(seen.Longest, (flight.ShoulderAt - flight.WristAt).magnitude);
        // It holds the very end of the handle, wherever the body is. And the two halves of the arm really meet.
        float upper = (flight.ElbowAt - flight.ShoulderAt).magnitude, lower = (flight.WristAt - flight.ElbowAt).magnitude;
        bool isWhole = (flight.WristAt + task.Along * DroneFlight.ToWrist - task.End).magnitude < 1e-4f && Math.Abs(upper - lower) < 1e-3f
            && upper > DroneFlight.ShortHalf - 1e-3f && upper < DroneFlight.LongHalf + 1e-3f;
        seen.Loose += isWhole ? 0 : 1;
        Vector3 at = flight.Place;
        bool isInTable = Math.Abs(at.x) < task.Table.x + 0.1f && Math.Abs(at.z) < task.Table.z + 0.1f && Math.Abs(at.y - task.Table.y) < 0.1f;
        seen.InTable += isInTable ? 1 : 0;
    }

    /// <summary>The body, with room for its thrusters, is between an eye and a thing.</summary>
    private static bool Hides(Vector3 eye, Vector3 thing, Vector3 body)
    {
        Vector3 way = thing - eye;
        float far = way.magnitude, along = Vector3.Dot(body - eye, way) / far;
        return along > 0f && along < far - 0.02f && (body - (eye + way * (along / far))).magnitude < 0.15f;
    }

    private static float Most(List<float> all, double share)
    {
        all.Sort();
        return all[(int)((all.Count - 1) * share)];
    }

    private static void Tell(RobotLevel level, Seen seen)
    {
        Check($"{level}: it plays a whole match", seen.Pictures > 5000 && seen.Balls > 2000, $"{seen.Pictures} pictures, {seen.Balls} with a ball");
        Check($"{level}: it never hides the ball from where you may stand", seen.HidesBall == 0, $"{seen.HidesBall} of {seen.Balls}");
        Check($"{level}: nor the middle of its bat", seen.HidesBat <= seen.Pictures / 200, $"{seen.HidesBat} of {seen.Pictures}");
        Check($"{level}: the ball doesn't fly through it", seen.Gaps.Min() > 0.12f, $"{seen.Gaps.Min():0.00} m");
        Check($"{level}: it is behind its bat", seen.BehindBat > seen.Pictures * 0.97, $"{seen.BehindBat} of {seen.Pictures}");
        Check($"{level}: it holds the end of the handle in every picture, with a whole arm", seen.Loose == 0 && seen.Longest < 0.57f, $"{seen.Loose} loose, {seen.Longest:0.000} m");
        Check($"{level}: it isn't in the table", seen.InTable == 0, $"{seen.InTable}");
        Check($"{level}: nor are its hand and its arm, though the computer's bat goes that low", seen.Deepest < 0.002f && seen.Low > 10, $"{seen.Deepest * 1000:0.0} mm, {seen.Low} pictures would be");
        Check($"{level}: for that its bat is seldom lifted, and not while it meets the ball", seen.Lifted < seen.Pictures / 25 && seen.Hits > 40 && seen.Aside < 3f,
            $"{seen.Lifted} of {seen.Pictures}, {seen.Aside:0.0} mm and degrees at {seen.Hits} pictures with the ball");
        Check($"{level}: it is calm", Most(seen.Speeds, 0.5) < 0.6f && Most(seen.Speeds, 0.95) < 3.6f && Most(seen.Pulls, 0.5) < 5f && Most(seen.Pulls, 0.995) < 80f && seen.Turns < 220f,
            $"{Most(seen.Speeds, 0.5):0.0} and {Most(seen.Speeds, 0.95):0.0} m/s, pulled with {Most(seen.Pulls, 0.5):0} and {Most(seen.Pulls, 0.995):0} m/s2, turns with {seen.Turns:0} degrees a second");
        Check($"{level}: its elbow doesn't snap over", seen.Elbow < 25f, $"{seen.Elbow:0.0} m/s");
    }

    // ---------- How it follows ----------

    /// <summary>A bat that swings about at one end, as a function of time.</summary>
    private static DroneTask Swinging(double time)
    {
        static Vector3 At(double t) => new((float)Math.Sin(t * 2.1) * 0.5f, 0.2f + (float)Math.Sin(t * 3.3) * 0.1f, 1.8f + (float)Math.Cos(t * 1.7) * 0.2f);
        static Quaternion Way(double t) => MachineSums.ToSide((float)Math.Sin(t * 2.4) * 0.8f) * MachineSums.Up((float)Math.Cos(t * 1.9) * 0.5f);
        return DroneTask.Bat(At(time), Way(time), At(time + DroneFlight.Ahead), Way(time + DroneFlight.Ahead), TennisShapes.HandleEnd, Vector3.forward,
            new Vector3((float)Math.Sin(time) * 0.4f, 0.2f, -1f), TennisLook.TableSize);
    }

    private static DroneFlight Flown(int rate, double seconds, Func<double, DroneTask> task)
    {
        var flight = new DroneFlight();
        for (int i = 0; i <= (int)Math.Round(seconds * rate); i++)
        {
            flight.Step(1f / rate, task((double)i / rate));
        }
        return flight;
    }

    private static void AnyRate()
    {
        float place = 0f, turn = 0f;
        foreach (double seconds in new[] { 2.0, 3.5, 6.0 })
        {
            DroneFlight smooth = Flown(240, seconds, Swinging);
            foreach (int rate in new[] { 40, 72, 90, 120 })
            {
                DroneFlight other = Flown(rate, seconds, Swinging);
                place = Math.Max(place, (other.Place - smooth.Place).magnitude);
                turn = Math.Max(turn, BatGrip.Degrees(other.Way * BatGrip.Back(smooth.Way)));
            }
        }
        Check("it flies alike with 40 and with 120 pictures a second", place < 0.04f && turn < 4f, $"{place * 100:0.0} cm, {turn:0.0} degrees");
    }

    private static void NewPlace()
    {
        var flight = new DroneFlight();
        for (int i = 0; i < 200; i++)
        {
            flight.Step(1f / 90f, Swinging(i / 90.0));
        }
        DroneTask far = Swinging(200 / 90.0);
        Vector3 before = flight.Place;
        far.End.z = far.EndSoon.z = -far.End.z;
        far.Back = Vector3.back;
        flight.Step(1f / 90f, far);
        Check("after a change of ends it is there at once, and not in the table on its way", flight.Place.z < -1.5f && before.z > 1.5f, $"{before.z:0.0} to {flight.Place.z:0.0}");
        bool isFine = true;
        foreach (float seconds in new[] { 0f, float.NaN, -1f, 9f })
        {
            flight.Step(seconds, far);
            isFine &= !float.IsNaN(flight.Place.x + flight.ElbowAt.y + flight.Way.w) && (flight.Place - far.End).magnitude < 0.6f;
        }
        Check("a picture that takes no time, or far too long, does no harm", isFine);
        // Straight up, straight down, and an arm with no length at all.
        foreach (Vector3 along in new[] { Vector3.up, Vector3.down, Vector3.back, Vector3.right })
        {
            var one = new DroneFlight();
            DroneTask task = far;
            task.Along = task.AlongSoon = along;
            one.Step(0.01f, task);
            one.Step(0.01f, task);
            isFine &= !float.IsNaN(one.ElbowAt.x + one.Place.y + one.Way.x) && Math.Abs(one.Way.x * one.Way.x + one.Way.y * one.Way.y + one.Way.z * one.Way.z + one.Way.w * one.Way.w - 1f) < 1e-3f;
        }
        Check("nor does a bat that stands or hangs", isFine);
    }

    /// <summary>A bat over the table, however it is turned.</summary>
    private static void Lift()
    {
        const float end = TennisShapes.HandleEnd;
        Vector3 table = TennisLook.TableSize;
        var chance = new System.Random(4);
        float Any(float from, float to) => from + (float)chance.NextDouble() * (to - from);
        float deepest = 0f, most = 0f, jump = 0f, raised = 0f;
        bool isWhole = true, isLeftAlone = true;
        for (int i = 0; i < 20000; i++)
        {
            Quaternion way = MachineSums.ToSide(Any(-3.1f, 3.1f)) * MachineSums.Up(Any(-3.1f, 3.1f)) * MachineSums.ToSide(Any(-3.1f, 3.1f)), was = way;
            Vector3 at = new(Any(-0.65f, 0.65f), Any(0.0f, 0.25f), Any(-1.25f, 1.25f)), before = at;
            OverTable.Lift(ref at, ref way, end, table);
            Vector3 along = way * Vector3.up;
            deepest = Math.Max(deepest, Math.Max(InWood(at - along * (end + 0.014f), 0.0255f), InWood(at - along * (end + DroneFlight.ToWrist), 0.0162f)));
            for (int k = 0; k < 12; k++)
            {
                deepest = Math.Max(deepest, InWood(at + way * new Vector3(Mathf.Cos(k * 0.5236f), Mathf.Sin(k * 0.5236f), 0f) * 0.082f, 0f));
            }
            isWhole &= Math.Abs(way.x * way.x + way.y * way.y + way.z * way.z + way.w * way.w - 1f) < 1e-3f && at.x == before.x && at.z == before.z && at.y >= before.y;
            raised = Math.Max(raised, at.y - before.y);
            most = Math.Max(most, BatGrip.Degrees(way * BatGrip.Back(was)));
            // A hair's breadth farther on it is nearly the same, or it would jump while it swings.
            Vector3 next = before + new Vector3(0.0005f, -0.0005f, 0.0005f);
            Quaternion turned = was;
            OverTable.Lift(ref next, ref turned, end, table);
            jump = Mathf.Abs((was * Vector3.up).y) < 0.98f ? Math.Max(jump, (next - at).magnitude * 100f + BatGrip.Degrees(turned * BatGrip.Back(way))) : jump;
            // Higher up, or beside the table, nobody touches it.
            foreach (Vector3 far in new[] { new Vector3(before.x, before.y + 0.30f, before.z), new Vector3(before.x, before.y - 0.15f, before.z + (before.z > 0f ? 1f : -1f) * 1.8f) })
            {
                Vector3 same = far;
                Quaternion still = was;
                OverTable.Lift(ref same, ref still, end, table);
                isLeftAlone &= same == far && still.Equals(was);
            }
        }
        Check("a bat over the table is lifted out of it with blade, handle and hand", deepest < 0.002f && isWhole, $"{deepest * 1000:0.0} mm");
        Check("no farther than it has to, and never with a jump", raised < 0.095f && most < 90f && jump < 2f, $"{raised * 100:0.0} cm, {most:0} degrees, {jump:0.00} for a millimetre");
        Check("and a bat that is high enough or beside the table stays as it is", isLeftAlone);
    }

    // ---------- Its face ----------

    private static void Eyes()
    {
        var flight = new DroneFlight();
        int closed = 0, blinks = 0, wide = 0;
        bool wasOpen = true;
        for (int i = 0; i < 90 * 60; i++)
        {
            flight.Step(1f / 90f, Swinging(i / 90.0));
            bool isOpen = flight.Open > 0.5f;
            blinks += wasOpen && !isOpen ? 1 : 0;
            closed += isOpen ? 0 : 1;
            wasOpen = isOpen;
            wide += Math.Abs(flight.Eyes.x) > DroneFlight.EyesAside + 0.01f || Math.Abs(flight.Eyes.y) > DroneFlight.EyesUp + 0.01f ? 1 : 0;
        }
        Check("it blinks now and then, and briefly", blinks is >= 9 and <= 24 && closed / 90f / blinks is > 0.03f and < 0.12f, $"{blinks} times a minute, {closed * 1000 / 90 / Math.Max(1, blinks)} ms");
        Check("its eyes stay in their glass", wide == 0);
        // It looks at what it is told to: with body and eyes together.
        DroneTask still = Swinging(0);
        float worst = 0f;
        foreach (Vector3 at in new[] { new Vector3(0f, 0.9f, -2f), new Vector3(0.7f, 0.1f, -1.3f), new Vector3(-0.7f, 0.3f, 0f) })
        {
            still.LooksAt = at;
            still.AlongSoon = still.Along;
            still.EndSoon = still.End;
            var one = new DroneFlight();
            for (int i = 0; i < 400; i++)
            {
                one.Step(1f / 90f, still);
            }
            Vector3 looks = one.Way * MachineSums.ToSide(one.Eyes.x * Mathf.Deg2Rad) * MachineSums.Up(one.Eyes.y * Mathf.Deg2Rad) * Vector3.forward;
            worst = Math.Max(worst, (float)(Math.Acos(Math.Min(1f, Vector3.Dot(looks, (at - one.Place).normalized))) * 180 / Math.PI));
        }
        Check("it looks at the ball, or at you", worst < 4f, $"{worst:0.0} degrees beside it");
        Vector3 right = new(-1f, -1f, -1f);
        Check("a closed eye is a line, and stays on its side of the face", HallDrone.Lidded(right, 0f) == new Vector3(-1f, -0.08f, -1f) && HallDrone.Lidded(right, 1f) == right);
    }

    private static void Feelings()
    {
        Check("it is glad of its own point, sorry for yours, and calm again soon", TennisLook.MoodOf(Side.B, Side.A, 0.5) == DroneMood.Happy && TennisLook.MoodOf(Side.A, Side.A, 0.5) == DroneMood.Sad
            && TennisLook.MoodOf(Side.A, Side.A, 3.0) == DroneMood.Calm && TennisLook.MoodOf(Side.B, Side.A, -0.1) == DroneMood.Calm
            && TennisLook.MoodOf(Side.A, Side.A, double.PositiveInfinity) == DroneMood.Calm && TennisLook.MoodOf(Side.A, Side.A, double.NaN) == DroneMood.Calm);
        // The game has to say who won the point, and when.
        double now = 50;
        TennisGame.AutoPlay = RobotLevel.Club;
        var game = new TennisGame(() => now);
        game.PlayRobot(GameKind.Computer, RobotLevel.Club, Side.A, 1, new MatchRules { Mode = PlayMode.Match, Serve = ServeRules.Normal, BestOf = 1, First = Side.A }, HelpLevel.Off, BatKind.AllRound, 9, 0);
        game.IsReady = true;
        bool isBefore = double.IsNegativeInfinity(game.LastPointAt), isRight = true;
        int points = 0, a = 0, b = 0;
        double at = game.LastPointAt;
        while (now < 50 + 90 && points < 6)
        {
            now += 1 / 90.0;
            game.Poll(now);
            var input = new FrameInput { Now = now, Shown = now + Ahead, Rate = 90, IsReady = true };
            game.Play(ref input, out _);
            while (game.TryNews(out _))
            {
                // Only the score counts here.
            }
            ScoreNow score = game.Match.Truth.Score;
            if (game.LastPointAt != at)
            {
                at = game.LastPointAt;
                points++;
                isRight &= score.A + score.B == a + b + 1 && (game.LastPointTo == Side.A ? score.A > a : score.B > b) && Math.Abs(at - game.Shown) < 0.3;
                (a, b) = (score.A, score.B);
            }
        }
        TennisGame.AutoPlay = null;
        game.Stop();
        Check("the game says who won the last point", isBefore && points == 6 && isRight && double.IsNegativeInfinity(game.LastPointAt), $"{points} points, {a} : {b}");
        Check("and nobody is a computer when nothing is played", !game.TryRobot(now, out _, out _) && game.Feeder == null);
    }

    // ---------- With a cue ----------

    private static void Cue()
    {
        // It aims over the cushion, draws the cue back slowly and strikes.
        Vector3 along = new Vector3(0.2f, -0.06f, -1f).normalized, rest = new(0.1f, 0.12f, 2.3f), white = new(-0.2f, 0.03f, 0.9f);
        var table = new Vector3(0.56f, 0f, 1.12f);
        static float Stroke(double t) => t < 1 ? 0f : t < 2 ? -0.25f * (float)(t - 1) : t < 2.12 ? -0.25f + 0.50f * (float)((t - 2) / 0.12) : 0.25f;
        var flight = new DroneFlight();
        float nearest = 9f, longest = 0f, moved = 0f;
        Vector3 start = default;
        for (int i = 0; i < 400; i++)
        {
            Vector3 end = rest + along * Stroke(i / 90.0);
            flight.Step(1f / 90f, DroneTask.Cue(end, along, rest, white, table));
            start = i == 0 ? flight.Place : start;
            moved = Math.Max(moved, (flight.Place - start).magnitude);
            longest = Math.Max(longest, (flight.ShoulderAt - flight.WristAt).magnitude);
            // The cue behind its end is nothing, so only what lies ahead of the end counts.
            float ahead = Mathf.Max(0f, Vector3.Dot(flight.Place - end, along));
            nearest = Math.Min(nearest, (flight.Place - end - along * ahead).magnitude);
        }
        Check("with a cue it hovers over its end, and the stroke goes through under it", nearest > DroneFlight.Size && moved < 0.05f, $"{nearest:0.00} m, moved by {moved * 100:0} cm");
        Check("and its arm is long enough for the whole stroke", longest < 0.54f, $"{longest:0.00} m");
        Check("it holds a cue by the thickness of its end", DroneTask.Cue(rest, along, rest, white, table).Handle is { x: > 0.014f and < 0.015f } thick && thick.x == thick.y);
        Check("and it looks over the cue", Vector3.Dot(flight.Way * Vector3.forward, along) > 0.8f, $"{Vector3.Dot(flight.Way * Vector3.forward, along):0.00}");
    }

    // ---------- The model ----------

    private static void Model()
    {
        var parts = new Parts(HallDrone.Model);
        string[] moods = HallDrone.Moods.Concat(HallDrone.Moods.Select(mood => mood + "Right")).ToArray();
        Check("the model has every part", parts.Has(HallDrone.Part, HallDrone.Tube, HallDrone.Rod, HallDrone.Hand, HallDrone.Finger, "DroneShoulder") && parts.Has(HallDrone.Pods)
            && parts.Has(HallDrone.Glows) && parts.Has(HallDrone.Eyes) && parts.Has(moods) && HallDrone.Moods.Length == Enum.GetValues(typeof(DroneMood)).Length);
        bool isBare = new[] { HallDrone.Part, HallDrone.Tube, HallDrone.Rod, HallDrone.Hand, HallDrone.Finger }.All(name => parts.Of(name) is { Parent: -1 } node && node.Place == Vector3.zero
            && Quaternion.Dot(node.Turn, Quaternion.identity) > 0.99999f);
        Check("what is moved by itself stands at zero in the file", isBare);
        Check("the arm begins where the model has its shoulder", (parts.Of("DroneShoulder").Place - DroneFlight.Shoulder).magnitude < 1e-3f);
        List<Vector3> tube = parts.Corners(HallDrone.Tube), rod = parts.Corners(HallDrone.Rod), hand = parts.Corners(HallDrone.Hand), finger = parts.Corners(HallDrone.Finger);
        Check("the halves of the arm slide into each other at every length", tube.Max(at => at.z) < DroneFlight.ShortHalf && -rod.Min(at => at.z) < DroneFlight.ShortHalf
            && tube.Max(at => at.z) - rod.Min(at => at.z) > DroneFlight.LongHalf + 0.012f, $"{tube.Max(at => at.z):0.000} and {-rod.Min(at => at.z):0.000} m");
        Check("the hand is behind the end of the handle, and its fingers are around it", hand.Max(at => at.y) < 0.001f && hand.Min(at => at.y) < -DroneFlight.ToWrist
            && finger.Max(at => at.y) > 0.025f && finger.Min(at => at.x) > -0.002f, $"{hand.Max(at => at.y) * 1000:0.0} {finger.Min(at => at.x) * 1000:0.0} mm");
        List<Vector3> body = parts.Corners(HallDrone.Part, name => Array.IndexOf(HallDrone.Glows, name) < 0);
        Check("it is as small as it says", body.Max(at => at.magnitude) < DroneFlight.Size + 0.02f, $"{body.Max(at => at.magnitude):0.000} m");
        // The right eye is the left one in a mirror, and the two look to the front.
        Vector3 Middle(string eye) => parts.Corners(HallDrone.Part, name => name == eye).Aggregate(Vector3.zero, (sum, at) => sum + at) / parts.Corners(HallDrone.Part, name => name == eye).Count;
        Vector3 left = Middle("EyeOpen"), right = Middle("EyeOpenRight");
        Check("its eyes are beside each other in front", left.z > 0.09f && left.x < -0.02f && (right - new Vector3(-left.x, left.y, left.z)).magnitude < 2e-3f, $"{left} {right}");
        Check("the drone is light enough for every picture", new[] { HallDrone.Part, HallDrone.Tube, HallDrone.Tube, HallDrone.Rod, HallDrone.Rod, HallDrone.Hand }.Sum(name => parts.Triangles(name).Count / 3) < 6000);
    }
}
