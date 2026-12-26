using System;
using System.Collections.Generic;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>Passing out and being pulled to air, a headset on the table, and the jaws of a Reaper.</summary>
internal static class RescueTests
{
    public static void Run()
    {
        Deciding();
        WhileOut();
        Messages();
        TwoHands();
        Pulled();
        Walked();
        Sound();
        Headset();
        Battery();
        Away();
        Reaper();
        Log();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("rescue: " + name, ok, detail);

    // ---------- Passing out ----------

    private static void Deciding()
    {
        float swim = BlackoutRules.Speed(6.64f, 20f, 2.5f), glide = BlackoutRules.Speed(25f, 36.56f, 2.5f);
        Check("a swimmer is as fast as the game says, a Seaglide as fast as the water lets it", swim == 6.64f && Near(glide, 14.6f, 0.1f), $"{swim} {glide}");
        Check("somebody within reach needs no time", BlackoutRules.Needs(1f, swim, 0f) == 0f);
        Check("a hundred metres are worth waiting for", BlackoutRules.CanMakeIt(BlackoutRules.Needs(100f, swim, 0f)));
        Check("four hundred are not, except with a Seaglide", !BlackoutRules.CanMakeIt(BlackoutRules.Needs(400f, swim, 0f))
            && BlackoutRules.CanMakeIt(BlackoutRules.Needs(400f, glide, 0f)));
        Check("getting out of the ship takes time as well", BlackoutRules.Needs(100f, swim, 10f) > BlackoutRules.Needs(100f, swim, 0f) + 9.9f);
        Check("a speed of nothing doesn't divide by nothing", !float.IsInfinity(BlackoutRules.Needs(100f, 0f, 0f)));
        Check("once every ten minutes", BlackoutRules.IsTooSoon(599f) && !BlackoutRules.IsTooSoon(600f)
            && !BlackoutRules.IsTooSoon(float.PositiveInfinity));
        string far = BlackoutRules.TooFar("Ben", 412.4f, 61.7f, BlackoutRules.Swimming);
        Check("it says in numbers why nobody could come", far == "Ben was 412 m away. That is 62 seconds swimming, too far to pull you out.", far);
        string soon = BlackoutRules.TooSoon(130f);
        Check("and when the last time was", soon.Contains("within 10 minutes") && soon.EndsWith("The last time was 2 minutes ago."), soon);
    }

    private static void WhileOut()
    {
        float bar = 0f;
        int steps = 0;
        while (bar < 1f && steps < 1000)
        {
            bar = BlackoutRules.GivingUp(bar, true, 0.01f);
            steps++;
        }
        Check("giving up takes a second and a half", steps >= 149 && steps <= 152, $"{steps}");
        float after = BlackoutRules.GivingUp(0.8f, false, 0.1f);
        Check("a short press is soon forgotten", after < 0.6f && BlackoutRules.GivingUp(0.05f, false, 1f) == 0f, $"{after}");
        Check("it begins black and gets a little lighter", BlackoutRules.Darkness(0f) == 1f && Near(BlackoutRules.Darkness(10f), Blackout.Dark, 0.001f));
        Check("whoever is held gets time to reach air, but never less than was left", BlackoutRules.LeftWhenHeld(3f) == 20f
            && BlackoutRules.LeftWhenHeld(35f) == 35f);
        Check("the heart gets slower", BlackoutRules.Pulse(40f) > BlackoutRules.Pulse(5f) && BlackoutRules.Pulse(0f) > 30f);
        string mine = BlackoutRules.ForYou(31, "Ben", 43.4f, 6.2f, false, "B");
        Check("you read who comes, how long it takes and how to end it", mine.Contains("Ben is 43 m away, about 6 seconds.")
            && mine.Contains("31 seconds left.") && mine.Contains("Hold B to give up."), mine);
        Check("no zero seconds", !BlackoutRules.ForYou(31, "Ben", 4f, 0.4f, false, "B").Contains("about"), BlackoutRules.ForYou(31, "Ben", 4f, 0.4f, false, "B"));
        Check("and when somebody has you, or nobody can come", BlackoutRules.ForYou(9, "Ben", 1f, 0f, true, "E").Contains("Ben has you.")
            && BlackoutRules.ForYou(9, null, 0f, 0f, false, "E").Contains("Nobody can come"));
        Check("your friend reads where you are and for how long", BlackoutRules.ForFriend("Ann", 12, 43.4f, false, "")
            == "Ann passed out: 43 m away, 12 seconds left.");
        Check("looking at somebody means near, in front and in the middle",
            BlackoutHelp.IsLookingAt(Vector3.zero, Vector3.forward, new Vector3(0.3f, 0f, 2f), 3f, 0.7f)
            && !BlackoutHelp.IsLookingAt(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, -2f), 3f, 0.7f)
            && !BlackoutHelp.IsLookingAt(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 4f), 3f, 0.7f)
            && !BlackoutHelp.IsLookingAt(Vector3.zero, Vector3.forward, new Vector3(1.5f, 0f, 2f), 3f, 0.7f));
    }

    private static void Messages()
    {
        BlackoutRules.PackHere(700, 14.6f, 10f, true, false, BlackoutRules.WithSeaglide, out Vector3 p, out Quaternion q);
        bool forMe = BlackoutRules.UnpackHere(700, p, q, out float speed, out float delay, out bool able, out bool gasps, out int with);
        Check("an answer comes back whole", forMe && speed == 14.6f && delay == 10f && able && !gasps && with == BlackoutRules.WithSeaglide);
        Check("and only counts for whom it is meant", !BlackoutRules.UnpackHere(701, p, q, out _, out _, out _, out _, out _));
        BlackoutRules.PackHere(700, 6.64f, 0f, false, true, BlackoutRules.Swimming, out p, out q);
        BlackoutRules.UnpackHere(700, p, q, out _, out _, out able, out gasps, out _);
        Check("a friend who has no air either can't come, but isn't gone", !able && gasps);
        BlackoutRules.UnpackHere(1, new Vector3(1f, 9999f, -5f), new Quaternion(0f, 77f, 0f, 1f), out speed, out delay, out able, out _, out with);
        Check("nonsense in it stays within reason", speed <= 30f && delay == 0f && !able && with <= BlackoutRules.Aboard);
        BlackoutRules.UnpackOut(BlackoutRules.PackOut(31.5f, true, 65535), out float left, out bool held, out ushort by);
        Check("how long and who has them comes back as well", left == 31.5f && held && by == 65535);
        BlackoutRules.UnpackOut(new Vector3(1e9f, 0f, -3f), out left, out held, out by);
        Check("nobody is out for ever", left <= 60f && !held && by == 0);
    }

    private static void TwoHands()
    {
        int left = BlackoutRules.WithHand(0, 0), both = BlackoutRules.WithHand(left, 1);
        Check("a second hand on them is noticed", BlackoutRules.HasHand(both, 0) && BlackoutRules.HasHand(both, 1) && !BlackoutRules.HasHand(left, 1));
        int right = BlackoutRules.WithoutHand(both, 0);
        Check("opening one of two hands doesn't let go of them", right != 0 && BlackoutRules.HasHand(right, 1) && !BlackoutRules.HasHand(right, 0));
        Check("opening the last one does", BlackoutRules.WithoutHand(right, 1) == 0 && BlackoutRules.WithoutHand(left, 0) == 0);
        Check("a hand that closes twice still counts once", BlackoutRules.WithoutHand(BlackoutRules.WithHand(left, 0), 0) == 0);
    }

    /// <summary>Pulled through the water: behind a friend who swims, races, turns round, stops and comes up.</summary>
    private static void Pulled()
    {
        foreach (float pace in new[] { 6f, 14.6f })
        {
            Vector3 friend = new(0f, -40f, 0f), me = new(0f, -40f, -1f), mine = Vector3.zero, ahead = Vector3.forward;
            Vector3 theirs = Vector3.zero, seen = Vector3.zero; // Their speed, and what your game makes of it.
            float push = pace > 10f ? 36.56f : 20f;             // The game's numbers for a Seaglide and for swimming.
            const float Step = 0.02f;
            float farthest = 0f, sharpest = 0f, steady = 0f;
            for (int i = 0; i < 900; i++)
            {
                float t = i * Step;
                Vector3 way = t < 6f ? Vector3.forward : t < 10f ? Vector3.back : t < 14f ? Vector3.right : Vector3.zero;
                theirs += Vector3.ClampMagnitude(way * pace - theirs, push * Step);
                friend += theirs * Step;
                seen = Vector3.Lerp(seen, theirs, 1f - Mathf.Exp(-Step / 0.1f));
                ahead = GlideRope.Swing(ahead, seen, Step);
                Vector3 next = GlideRope.Pull(mine, seen, BlackoutTow.Spot(friend, ahead, 0f) - me, ahead, Step);
                sharpest = Mathf.Max(sharpest, (next - mine).magnitude / Step);
                mine = next;
                farthest = Mathf.Max(farthest, Vector3.Distance(me, friend));
                steady = i == 290 ? Vector3.Distance(me, friend) : steady;
                me += mine * Step;
            }
            Check($"at {pace} m/s you trail a metre and a half behind", Near(steady, 1.5f, 0.25f), $"{steady:F2} m");
            Check($"at {pace} m/s your friend never loses you", farthest < BlackoutTow.TooFar - 2f, $"{farthest:F2} m");
            Check($"at {pace} m/s it never jerks", sharpest <= GlideRope.Hardest + 0.1f, $"{sharpest:F1} m/s2");
        }
        Vector3 top = BlackoutTow.Spot(new Vector3(0f, 0.3f, 0f), Vector3.up, 0f);
        Check("at the surface you come up to where there is air, but not out of the water", BlackoutTow.Spot(new Vector3(0f, 0.3f, 0f), Vector3.forward, 0f).y == -0.4f
            && top.y > -1f, $"{top.y}");
    }

    /// <summary>Indoors you follow the path your friend took, round every corner.</summary>
    private static void Walked()
    {
        var path = new List<Vector3>();
        Vector3 friend = Vector3.zero, me = new(0f, 0f, -1f);
        float worst = 0f, farthest = 0f;
        for (int i = 0; i < 800; i++)
        {
            friend += (i < 400 ? Vector3.forward : Vector3.right) * 0.03f; // 12 m on, round a corner, and 12 m to the right.
            BlackoutTow.Note(path, friend);
            me = BlackoutTow.Along(path, me, 1f, 0.05f);
            worst = Mathf.Max(worst, Mathf.Min(Mathf.Abs(me.x), Mathf.Abs(me.z - 12f)));
            farthest = Mathf.Max(farthest, Vector3.Distance(me, friend));
        }
        Check("on foot you go round the corner and not through it", worst < 0.26f, $"{worst:F2} m off the path");
        Check("and stay a step behind", farthest < 1.4f && Near(Vector3.Distance(me, friend), 1f, 0.05f), $"{farthest:F2} m");
        Check("the path is forgotten behind you", path.Count < 8, $"{path.Count} points");
        Vector3 still = BlackoutTow.Along(new List<Vector3> { new(0.5f, 0f, 0f) }, Vector3.zero, 1f, 0.05f);
        Check("whoever is near enough stays where they are", still == Vector3.zero);
        Check("no path, no step", BlackoutTow.Along(new List<Vector3>(), Vector3.one, 1f, 0.05f) == Vector3.one);
    }

    private static void Sound()
    {
        byte[] samples = HeartBeat.Samples();
        int loudest = 0, sharpest = 0, before = 0;
        for (int i = 0; i < samples.Length; i += 2)
        {
            int value = (short)(samples[i] | (samples[i + 1] << 8));
            loudest = Math.Max(loudest, Math.Abs(value));
            sharpest = Math.Max(sharpest, Math.Abs(value - before));
            before = value;
        }
        Check("the heartbeat is loud enough and doesn't distort", loudest > 6000 && loudest < 32000, $"{loudest}");
        Check("it doesn't click", sharpest < 1200 && Math.Abs(before) < 200, $"{sharpest}, ends at {before}");
    }

    // ---------- The headset ----------

    private static readonly System.Random Dice = new(7);

    /// <summary>Lets time pass for a headset. A worn one sways, one on the table only trembles a little.</summary>
    /// <returns>After how many seconds it was thought to be off, or back. Negative when nothing changed.</returns>
    private static float Pass(HeadsetWatch watch, ref float now, float seconds, int level, bool worn, bool connected = true)
    {
        float start = now;
        for (; now < start + seconds; now += 0.1f)
        {
            float sway = worn ? 0.03f : 0.0001f;
            Vector3 place = new Vector3(0.2f, 1.6f, 0.1f) + sway * new Vector3(Mathf.Sin(now), (float)Dice.NextDouble(), Mathf.Cos(0.7f * now));
            float turn = worn ? 0.05f * Mathf.Sin(1.3f * now) : 0f;
            if (watch.See(now, level, connected, place, new Quaternion(0f, Mathf.Sin(turn), 0f, Mathf.Cos(turn))))
            {
                float after = now - start;
                now += 0.1f;
                return after;
            }
        }
        return -1f;
    }

    private static HeadsetWatch Worn(ref float now, int level = HeadsetWatch.InUse)
    {
        var watch = new HeadsetWatch();
        watch.See(now, level, true, Vector3.zero, Quaternion.identity);
        Pass(watch, ref now, 20f, level, worn: true);
        return watch;
    }

    private static void Headset()
    {
        float now = 100f;
        HeadsetWatch watch = Worn(ref now);
        Check("a headset on a head is on", !watch.IsOff && Pass(watch, ref now, 600f, HeadsetWatch.InUse, worn: true) < 0f);
        float off = Pass(watch, ref now, 30f, HeadsetWatch.Standby, worn: false);
        Check("on the table, with a sensor, it takes five seconds", watch.IsOff && Near(off, 5f, 0.5f), $"{off:F1} s");
        Check("lifting it for a moment doesn't mean you are back", Pass(watch, ref now, 0.6f, HeadsetWatch.JustNotInUse, worn: true) < 0f && watch.IsOff);
        Pass(watch, ref now, 2f, HeadsetWatch.JustNotInUse, worn: false);
        float back = Pass(watch, ref now, 10f, HeadsetWatch.InUse, worn: true);
        Check("on your head again, it takes a second", !watch.IsOff && back >= 0.9f && back < 2f, $"{back:F1} s");

        watch = Worn(ref now, HeadsetWatch.Unknown);
        off = Pass(watch, ref now, 60f, HeadsetWatch.Unknown, worn: false);
        Check("without any word from SteamVR it has to lie still for ten", Near(off, 10f, 0.5f), $"{off:F1} s");
        watch = Worn(ref now);
        off = Pass(watch, ref now, 60f, HeadsetWatch.InUse, worn: false);
        Check("and for twenty when SteamVR insists that it is in use", Near(off, 20f, 0.5f), $"{off:F1} s");
        watch = Worn(ref now);
        Check("a head that moves is never off, whatever SteamVR says", Pass(watch, ref now, 120f, HeadsetWatch.JustNotInUse, worn: true) < 0f);
        off = Pass(watch, ref now, 60f, HeadsetWatch.InUse, worn: true, connected: false);
        Check("switched off counts after five seconds", Near(off, 5f, 0.5f), $"{off:F1} s");

        watch = new HeadsetWatch();
        Check("a headset nobody has worn yet isn't taken off", Pass(watch, ref now, 300f, HeadsetWatch.Standby, worn: false) < 0f && !watch.IsOff);
    }

    private static void Battery()
    {
        var watch = new BatteryWatch();
        Check("a full battery says nothing", !watch.See(0.8f, false) && !watch.See(0.2f, false));
        Check("a nearly empty one says so once, at the second look", !watch.See(0.14f, false) && watch.See(0.14f, false) && !watch.See(0.13f, false)
            && !watch.See(0.05f, false));
        Check("a new one can run empty as well", !watch.See(0.9f, false) && !watch.See(0.1f, false) && watch.See(0.1f, false));
        watch = new BatteryWatch();
        Check("a number that never changes isn't believed", !watch.See(0.01f, false) && !watch.See(0.01f, false) && !watch.See(0.01f, false));
        Check("nor is 0, or nothing at all", !watch.See(0f, false) && !watch.See(-1f, false) && !watch.See(float.NaN, false) && !watch.See(7f, false));
        watch = new BatteryWatch();
        watch.See(0.5f, false);
        Check("on the cable there is no hurry", !watch.See(0.1f, true) && !watch.See(0.1f, true) && !watch.See(0.1f, false) && watch.See(0.1f, false));
        watch = new BatteryWatch();
        watch.See(0.5f, false);
        Check("one slip isn't believed", !watch.See(0.05f, false) && !watch.See(0.5f, false) && !watch.See(0.05f, false));
        Check("it names the thing", HeadsetWords.MyBattery(1, 0.123f) == "The battery of your left controller is at 12 percent."
            && HeadsetWords.TheirBattery("Ben", 0, 0.1f) == "Ben: the battery of the headset is at 10 percent.");
        Check("and only things there are", HeadsetWords.IsThing(2) && !HeadsetWords.IsThing(3) && !HeadsetWords.IsThing(-1));
    }

    private static void Away()
    {
        string all = HeadsetWords.WhileAway(250f, false, 20f, 35, 310.4f);
        Check("one line says what you missed", all == "Welcome back. You were away for 4 minutes, and you lost 20 health, you have 35 seconds of air left and the ship went 310 m.", all);
        string none = HeadsetWords.WhileAway(45f, false, -10f, -1, 3f);
        Check("or that there was nothing", none == "Welcome back. You were away for 45 seconds, and nothing happened to you.", none);
        Check("or the worst", HeadsetWords.WhileAway(80f, true, 50f, -1, 0f) == "Welcome back. You were away for a minute, and you died.");
        Check("your friend hears what is wrong and where", HeadsetWords.Danger("Ben", AwayDanger.LittleAir, 40, 19.6f)
            == "Ben took the headset off and has only 40 seconds of air left, 20 m away."
            && HeadsetWords.Danger("Ben", AwayDanger.Hurt, 40, 19.6f) == "Ben took the headset off and is being hurt, 40 percent health left, 20 m away.");
    }

    // ---------- The Reaper ----------

    private static void Reaper()
    {
        Check("a whole Seamoth holds out longer than the Reaper", ReaperRules.BreaksIn(300f, 15f, 0f) == 20f
            && ReaperRules.Judge(20f, 0f) == ReaperRules.Outlook.Holds && ReaperRules.Countdown(20f, 0f) == 13);
        Check("one with 100 health breaks first", ReaperRules.Judge(ReaperRules.BreaksIn(100f, 15f, 0f), 0f) == ReaperRules.Outlook.Breaks
            && ReaperRules.Countdown(ReaperRules.BreaksIn(100f, 15f, 0f), 0f) == 7);
        Check("and with 150 it depends", ReaperRules.Judge(ReaperRules.BreaksIn(150f, 15f, 0f), 0f) == ReaperRules.Outlook.MayBreak);
        bool same = true;
        for (float held = 0f; held < 6.9f; held += 0.25f)
        {
            float health = 100f - 15f * Mathf.Floor(held); // One bite each full second.
            same &= Near(held + ReaperRules.BreaksIn(health, 15f, held), 7f, 0.01f);
        }
        Check("the countdown never jumps", same);
        Check("what can't be hurt doesn't break", ReaperRules.BreaksIn(100f, 0f, 3f) == ReaperRules.Holds);
        bool whole = true;
        foreach (float held in new[] { 0f, 0.25f, 7.5f, 12.75f })
        {
            foreach (bool prawn in new[] { true, false })
            {
                ReaperRules.Unpack(ReaperRules.Pack(ReaperRules.Holds, held, prawn), out float breaks, out float h, out bool p);
                whole &= breaks == ReaperRules.Holds && h == held && p == prawn;
            }
        }
        Check("all of it fits into one number", whole && ReaperRules.Pack(ReaperRules.Holds, 99f, true) < 1 << 24);
        Check("what helps depends on what you have", ReaperRules.Hint(false, true, true, ReaperRules.Outlook.Holds) == "Use the perimeter defense!"
            && ReaperRules.Hint(false, false, true, ReaperRules.Outlook.Holds) == "Shoot a torpedo!"
            && ReaperRules.Hint(true, true, true, ReaperRules.Outlook.Holds) == "Hold on."
            && ReaperRules.Hint(false, false, false, ReaperRules.Outlook.Breaks) == "Get out before it breaks!");
        Check("your friend's marker says it in a few words", ReaperRules.Label(5f, 1f) == "held by a Reaper, breaks in 5 s"
            && ReaperRules.Label(50f, 1f) == "held by a Reaper, 12 s");
        string text = ReaperRules.ForFriend("Ann", false, 81.7f, 50f, 1f);
        Check("and the lines say what helps", text.StartsWith("A Reaper has Ann's Seamoth, 82 m away!") && text.Contains("gas pod") && text.Contains("within 12 s"), text);
    }

    private static void Log()
    {
        string Said(Deed deed, int value, params string[] names) => LogWords.Text(new LogBook.Entry(1000, 5, deed, value, "", "kelpforest", names));
        string one = Said(Deed.PulledOut, LogWords.WithDepth(63, 1), "Zoe", "Ben"), two = Said(Deed.PulledOut, LogWords.WithDepth(63, 2), "Zoe", "Ben");
        Check("the log knows who pulled whom", one == "Ben pulled Zoe out 63 m down in the Kelp Forest, with no air left."
            && two == "Zoe pulled Ben out 63 m down in the Kelp Forest, with no air left.", one + " / " + two);
        string reaper = Said(Deed.Reaper, LogWords.WithDepth(120, 0), "Ann", "Ben");
        Check("and who got away from a Reaper", reaper == "A reaper leviathan had a Seamoth in its jaws 120 m down in the Kelp Forest. Ann and Ben made it let go.", reaper);
        LogBook.Entry Match(int since, string what, params string[] names) => new(since, 5, Deed.Match, 23, what, "kelpforest", names);
        string tennis = LogWords.Text(Match(1000, "2-1-2-7.11-11.9-10.12", "Zoe", "Ben"));
        Check("the winner is told by the names in their order", tennis == "Zoe beat Ben at table tennis, 2:1 (11:7, 9:11, 12:10).", tennis);
        tennis = LogWords.Text(Match(1001, "1-1-0-11.3", "Zoe", "Ben"));
        Check("a short match", tennis == "Table tennis on board: Ben won against Zoe, 1:0 (11:3).", tennis);
        Check("only a score is a score", LogWords.IsKnown(Deed.Match, "1-4-3-11.0-0.11-11.0-0.11-11.0-0.11-11.0")
            && !LogWords.IsKnown(Deed.Match, "") && !LogWords.IsKnown(Deed.Match, "3-1-0-11.3") && !LogWords.IsKnown(Deed.Match, "1-1-0")
            && !LogWords.IsKnown(Deed.Match, "1-1-0-11.3\n") && !LogWords.IsKnown(Deed.Match, "1-1-0-111.3") && !LogWords.IsKnown(Deed.LongRally, "x"));
        var book = new LogBook(Guid.NewGuid());
        book.Add(new LogBook.Entry(10, 1, Deed.Start, 5, "", "", new[] { "Ben" }));
        book.Add(Match(1000, "1-1-0-11.3", "Zoe", "Ben"));
        book.Add(Match(1002, "1-1-0-11.3", "Zoe", "Ben"));
        Check("both write it down, and it is there once", new List<LogBook.Entry>(book.Shown).FindAll(e => e.Kind == Deed.Match).Count == 1);
        string rally = LogWords.Text(new LogBook.Entry(1000, 5, Deed.LongRally, 41, "", "", new[] { "Zoe", "Ben" }));
        Check("and a long rally", rally == "Ben and Zoe kept the ball on the table for 41 strokes. That is a record.", rally);
        Check("the deepest place fits", LogWords.WithDepth(1600, 3) <= 9999);
    }

    private static bool Near(float a, float b, float within) => Math.Abs(a - b) <= within;
}
