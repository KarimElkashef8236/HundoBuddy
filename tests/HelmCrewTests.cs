using System;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>The speed lever, handing over the wheel, and the sonar's wave.</summary>
internal static class HelmCrewTests
{
    private static readonly SpeedOrder[] Places = (SpeedOrder[])Enum.GetValues(typeof(SpeedOrder));

    public static void Run()
    {
        LeverPlaces();
        LeverStands();
        LeverSays();
        LeverSteering();
        Astern();
        WheelWords();
        WheelHands();
        WheelLettingGo();
        Sonar();
        try
        {
            Check("wheel: whether this game has the ship as a pilot was found in Nitrox", NitroxBridge.ResolveFirmLock());
        }
        catch (Exception e)
        {
            Check("wheel: whether this game has the ship as a pilot was found in Nitrox", false, e.Message);
        }
        Check("sonar: what a blip looks like was found", SonarWave.Resolve());
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check(name, ok, detail);

    private static Vector3 Knob(float angle) => LeverRules.Pivot + LeverRules.Way(angle) * LeverRules.Arm;

    // ---------- The lever ----------

    private static void LeverPlaces()
    {
        bool found = true, rests = true;
        foreach (SpeedOrder place in Places)
        {
            float angle = LeverRules.AngleOf(place);
            found &= LeverRules.Place(angle, SpeedOrder.Stop) == place && LeverRules.Place(angle, SpeedOrder.Flank) == place;
            rests &= Mathf.Abs(LeverRules.Drawn(angle, place) - angle) < 0.01f
                     && Mathf.Abs(LeverRules.AngleAt(Knob(angle)) - angle) < 0.01f && LeverRules.Miss(Knob(angle), angle) < 0.001f;
        }
        Check("lever: every place is found from wherever it was", found);
        Check("lever: a hand on the knob is where the lever is", rests);
        Check("lever: forward is towards the bow", Knob(LeverRules.AngleOf(SpeedOrder.Flank)).z < Knob(LeverRules.AngleOf(SpeedOrder.Astern)).z - 0.3f);

        // Pushed slowly from one end to the other: each place once, in order.
        SpeedOrder now = SpeedOrder.Astern;
        int clicks = 0;
        bool inOrder = true;
        for (float angle = LeverRules.AngleOf(SpeedOrder.Astern); angle <= LeverRules.AngleOf(SpeedOrder.Flank); angle += 0.1f)
        {
            SpeedOrder next = LeverRules.Place(angle, now);
            if (next != now)
            {
                clicks++;
                inOrder &= (int)next == (int)now + 1;
                now = next;
            }
        }
        Check("lever: pushed all the way it clicks four times", clicks == 4 && inOrder && now == SpeedOrder.Flank, $"{clicks}");

        // A hand that trembles right between two places.
        float between = (LeverRules.AngleOf(SpeedOrder.Slow) + LeverRules.AngleOf(SpeedOrder.Standard)) / 2f;
        now = SpeedOrder.Slow;
        clicks = 0;
        for (int i = 0; i < 100; i++)
        {
            SpeedOrder next = LeverRules.Place(between + (i % 2 == 0 ? 2f : -2f), now);
            clicks += next == now ? 0 : 1;
            now = next;
        }
        Check("lever: a trembling hand between two places doesn't rattle it", clicks <= 1, $"{clicks}");
        Check("lever: a hard push ends at the last place", LeverRules.Place(LeverRules.Within(170f), SpeedOrder.Stop) == SpeedOrder.Flank
            && LeverRules.Place(LeverRules.Within(-170f), SpeedOrder.Stop) == SpeedOrder.Astern);
        // A closed hand at flank that sinks past the pivot and comes back underneath it.
        bool jumps = false;
        now = SpeedOrder.Flank;
        for (float back = 0.17f; back >= -0.02f; back -= 0.005f)
        {
            SpeedOrder next = LeverRules.Place(LeverRules.Within(LeverRules.AngleAt(LeverRules.Pivot + new Vector3(0f, -0.05f, -back))), now);
            jumps |= Math.Abs((int)next - (int)now) > 1;
            now = next;
        }
        Check("lever: a hand that sinks below it never turns flank into astern", !jumps && now != SpeedOrder.Astern && now != SpeedOrder.Flank, $"{now}");
        Check("lever: it clicks forward into a place", LeverRules.Drawn(between + 4f, SpeedOrder.Standard) - LeverRules.Drawn(between + 4f, SpeedOrder.Slow) > 5f);
    }

    /// <summary>Where it is, against the measured helm.</summary>
    private static void LeverStands()
    {
        float nearest = 1f, highest = -1f, farthest = 0f;
        bool onTheRim = false;
        var shoulder = new Vector3(0.13f, 0.85f, -23.85f); // The pilot's left one.
        foreach (SpeedOrder place in Places)
        {
            Vector3 knob = Knob(LeverRules.AngleOf(place));
            for (float spot = -35f; spot <= 215f; spot += 5f)
            {
                double at = spot * Math.PI / 180.0;
                float radius = HelmWheelShape.Radius(spot);
                Vector3 rim = HelmWheelShape.Centre + new Vector3(radius * (float)Math.Cos(at), 0f, 0f) + HelmWheelShape.TopWay * (radius * (float)Math.Sin(at));
                nearest = Mathf.Min(nearest, Vector3.Distance(rim, knob));
            }
            onTheRim |= HelmWheelShape.Near(HelmWheelShape.Place(knob), 0f);
            highest = Mathf.Max(highest, knob.y);
            farthest = Mathf.Max(farthest, Vector3.Distance(shoulder, knob));
        }
        Check("lever: closing a hand on it never takes the wheel", !onTheRim);
        Check("lever: there is room for two hands between it and the rim", nearest > 0.2f, $"{nearest:F2} m");
        Check("lever: it stays below the finger buttons", highest < 0.62f, $"{highest:F2}");
        Check("lever: the pilot reaches every place without getting up", farthest < 0.62f, $"{farthest:F2} m");
        Check("lever: it stands on the walkway, clear of the console and the railing",
            LeverRules.Pivot.x > 0.32f + 0.07f && LeverRules.Pivot.x < 0.6f - 0.07f);
    }

    private static void LeverSays()
    {
        Check("lever: it stands at Stop unless something keeps the speed", LeverRules.Shown(false, false, 2) == SpeedOrder.Stop && LeverRules.Shown(false, true, 0) == SpeedOrder.Stop);
        Check("lever: it follows the game's own three speeds", LeverRules.Shown(true, false, 0) == SpeedOrder.Slow
            && LeverRules.Shown(true, false, 1) == SpeedOrder.Standard && LeverRules.Shown(true, false, 2) == SpeedOrder.Flank);
        Check("lever: astern is astern in any of them", LeverRules.Shown(true, true, 0) == SpeedOrder.Astern && LeverRules.Shown(true, true, 2) == SpeedOrder.Astern);
        bool same = true;
        foreach (SpeedOrder order in new[] { SpeedOrder.Slow, SpeedOrder.Standard, SpeedOrder.Flank })
        {
            for (int was = 0; was < 3; was++)
            {
                same &= LeverRules.Shown(true, false, LeverRules.ModeFor(order, was)) == order;
            }
        }
        Check("lever: what it sets is what it shows", same);
        Check("lever: going astern leaves the speed alone, but not flank", LeverRules.ModeFor(SpeedOrder.Astern, 0) == -1
            && LeverRules.ModeFor(SpeedOrder.Astern, 1) == -1 && LeverRules.ModeFor(SpeedOrder.Astern, 2) == 1 && LeverRules.ModeFor(SpeedOrder.Stop, 2) == -1);

        bool arrives = true;
        foreach (SpeedOrder order in Places)
        {
            byte data = LeverRules.PackAsk(order);
            arrives &= LeverRules.IsAsk(data, out SpeedOrder read) && read == order && !LeverRules.IsNo(data, out _);
        }
        foreach (CruiseRefusal why in (CruiseRefusal[])Enum.GetValues(typeof(CruiseRefusal)))
        {
            byte data = LeverRules.PackNo(why);
            arrives &= LeverRules.IsNo(data, out CruiseRefusal read) && read == why && !LeverRules.IsAsk(data, out _);
            string text = CruiseRules.Text(why, lever: true);
            arrives &= why == CruiseRefusal.Quiet ? text == null : text is { Length: > 10 and < 80 };
        }
        Check("lever: a question and every answer arrive as they were, with a short text", arrives);
        Check("lever: a place from a newer version is left alone", !LeverRules.IsAsk(17, out _));

        bool astern = CruiseRules.IsAstern(CruiseRules.PackOn(false, true)) && CruiseRules.IsAstern(CruiseRules.PackOn(true, true))
                      && !CruiseRules.IsAstern(CruiseRules.PackOn(true)) && !CruiseRules.IsAstern(CruiseRules.PackOff(CruiseEnd.Steered))
                      && CruiseRules.IsSlowing(CruiseRules.PackOn(true, true)) && !CruiseRules.IsSlowing(CruiseRules.PackOn(false, true));
        Check("lever: going astern is told along with the cruise control", astern);
        Check("lever: an older version still reads that as cruise control", (CruiseRules.PackOn(false, true) & 0x80) != 0 && (CruiseRules.PackOn(false, true) & 0x01) == 0);
    }

    private static void LeverSteering()
    {
        var stick = new LeverStick();
        Check("lever: a stick still pulled back when it is set to go ahead doesn't end it", !stick.TakesOver(-1f, false) && !stick.TakesOver(-1f, false));
        Check("lever: once let go, pulling back does", !stick.TakesOver(0f, false) && !stick.TakesOver(-0.3f, false) && stick.TakesOver(-0.9f, false));
        stick.Restart();
        bool ends = false;
        for (float push = 0f; push <= 1f; push += 0.1f)
        {
            ends |= stick.TakesOver(push, false);
        }
        Check("lever: pushing the way it goes doesn't end it", !ends);
        stick.Restart();
        Check("lever: astern it is the other way round", !stick.TakesOver(0f, true) && !stick.TakesOver(-1f, true) && stick.TakesOver(1f, true));

        // A turn by hand: the ship swings on after letting go, and that is where its new heading has to be.
        float turning = 0.3f, since = 0f;
        while (LeverRules.Swings(since, turning, 0.03f) && since < 10f)
        {
            since += 0.02f;
            turning -= turning * 0.8f * 0.02f;
        }
        Check("lever: after a turn the heading waits until the ship has swung out", turning <= 0.0301f && since > 1f, $"{since:F1} s");
        Check("lever: but not for ever", !LeverRules.Swings(4.1f, 1f, 0.03f) && LeverRules.Swings(0.1f, 0f, 0.03f));
    }

    /// <summary>The ship runs backwards towards a wall, as in ShipCruise.Steer.</summary>
    private static void Astern()
    {
        const float Frame = 0.02f;
        float worst = float.MaxValue;
        foreach (float mode in new[] { 4.68f, 6.27f })
        {
            float push = mode * 0.75f, speed = 0f, gone = 0f;
            const float Wall = 38f;
            for (float time = 0f; time < 120f; time += Frame)
            {
                float clear = Mathf.Max(0f, Wall - gone);
                if (clear <= CruiseRules.AsternArrived && speed < CruiseRules.SlowEnough)
                {
                    break;
                }
                speed += (CruiseRules.Forward(CruiseRules.AsternPush, speed, CruiseRules.AllowedSpeed(clear, CruiseRules.AsternStopAt), push) * push
                          - CruiseRules.Drag * speed) * Frame;
                gone += speed * Frame;
            }
            worst = Mathf.Min(worst, Wall - gone - speed / CruiseRules.Drag);
        }
        Check("lever: going astern it stops before it hits something", worst > 3f && worst < CruiseRules.AsternArrived, $"{worst:F1} m left");
        Check("lever: it sees far enough behind to stop in time", (CruiseRules.AsternPush * 6.27f * 0.75f / CruiseRules.Drag) / CruiseRules.Drag + CruiseRules.AsternStopAt < OutsideView.Reach);
    }

    // ---------- The wheel ----------

    private static void WheelWords()
    {
        var course = new Course { Push = -0.6f, Depth = -312.75f, Heading = new Vector3(0.6f, 0f, -0.8f) };
        WheelRules.Pack(41234, 77, course, out Vector3 position, out Quaternion rotation);
        WheelRules.Unpack(position, rotation, out int who, out int number, out Course read);
        Check("wheel: who, which question and the course arrive as they were",
            who == 41234 && number == 77 && read.Push == course.Push && read.Depth == course.Depth && (read.Heading - course.Heading).sqrMagnitude == 0f);
        WheelRules.Pack(3, 1, default, out position, out rotation);
        WheelRules.Unpack(position, rotation, out _, out _, out read);
        Check("wheel: a ship that lies still stays still", read.Push == 0f);
        Check("wheel: whoever asks waits longer than the pilot has to decide", WheelRules.AskerWaits > WheelRules.PilotDecides + 1f);
    }

    private static void WheelHands()
    {
        Vector3 rim = HelmWheelShape.Centre + new Vector3(HelmWheelShape.Radius(0f), 0f, 0f), top = HelmWheelShape.Centre + HelmWheelShape.TopWay * HelmWheelShape.Radius(90f);
        Check("wheel: a hand on a friend's wheel asks for it", WheelRules.FromRim(rim) < 0.02f && WheelRules.FromRim(top) < 0.02f);
        Check("wheel: one beside it, on their lap or on the lever doesn't",
            WheelRules.FromRim(rim + new Vector3(0.25f, 0f, 0f)) == float.MaxValue && WheelRules.FromRim(new Vector3(0f, 0.35f, -23.9f)) == float.MaxValue
            && WheelRules.FromRim(LeverRules.Pivot + LeverRules.Way(0f) * LeverRules.Arm) == float.MaxValue);
        Check("wheel: hands on the pilot's lap are away from it", WheelRules.IsAway(new Vector3(0.15f, 0.2f, -23.8f)) && WheelRules.IsAway(new Vector3(-0.25f, 0.2f, -23.8f)));
        Check("wheel: hands on it or at the buttons aren't", !WheelRules.IsAway(rim) && !WheelRules.IsAway(new Vector3(0.45f, 0.8f, -24.1f)) && !WheelRules.IsAway(new Vector3(-0.5f, 0.85f, -24.1f)));
    }

    /// <summary>Seconds until the pilot counts as having let go, or -1. The steps are "seconds, holds, away".</summary>
    private static float LetsGo(bool held, params (float Seconds, bool Holds, bool Away)[] steps)
    {
        const float Frame = 0.01f;
        var giving = new WheelGiving();
        giving.Ask(held);
        float time = 0f;
        foreach ((float seconds, bool holds, bool away) in steps)
        {
            for (float at = 0f; at < seconds; at += Frame)
            {
                time += Frame;
                if (giving.Step(Frame, holds, away))
                {
                    return time;
                }
            }
        }
        return -1f;
    }

    private static void WheelLettingGo()
    {
        float after = LetsGo(true, (2f, true, false), (3f, false, true));
        Check("wheel: a pilot who lets go hands it over within a second", after > 2.5f && after < 3f, $"{after:F2} s");
        Check("wheel: one who holds on keeps it", LetsGo(true, (8f, true, false)) < 0f);
        Check("wheel: one who steers with the stick has to get up", LetsGo(false, (8f, false, true)) < 0f && LetsGo(false, (2f, false, true), (1f, true, false), (4f, false, true)) < 0f);
        Check("wheel: reaching for a button is no answer", LetsGo(true, (1f, true, false), (5f, false, false), (2f, true, false)) < 0f);
        Check("wheel: nor is letting go for a moment", LetsGo(true, (1f, true, false), (0.6f, false, true), (1f, true, false), (0.6f, false, true), (1f, true, false)) < 0f);
        after = LetsGo(true, (0.05f, true, false), (3f, false, true));
        Check("wheel: letting go just as the question comes takes a little longer", after >= WheelGiving.Understood - 0.02f, $"{after:F2} s");
    }

    // ---------- The sonar ----------

    private static void Sonar()
    {
        const float Reach = 0.8f;
        Check("sonar: the wave starts at the ship and ends at the edge", SonarRules.Radius(0f, Reach) == 0f && SonarRules.Radius(SonarRules.Takes, Reach) == Reach && SonarRules.Radius(9f, Reach) == Reach);
        bool together = true;
        for (float distance = 0.05f; distance < Reach; distance += 0.05f)
        {
            float at = SonarRules.PassesAt(distance, Reach);
            together &= Mathf.Abs(SonarRules.Radius(at, Reach) - distance) < 0.001f && SonarRules.Glow(at - 0.01f - at) == 0f && SonarRules.Glow(0f) == 1f;
        }
        Check("sonar: a blip lights up in the moment the wave is there", together);
        Check("sonar: one beyond the edge stays as it is", SonarRules.Glow(100f - SonarRules.PassesAt(1.2f, Reach)) == 0f);
        Check("sonar: every blip is itself again before the next ping", SonarRules.Glow(SonarRules.GlowsFor) == 0f && SonarRules.Takes + SonarRules.GlowsFor < 5f);
        Check("sonar: the wave is seen on its way and gone at the edge", SonarRules.Strength(0.3f, Reach, 1.4f) > 0.9f && SonarRules.Strength(Reach, Reach, 1.4f) == 0f && SonarRules.Strength(0f, Reach, 1.4f) == 0f);
        Check("sonar: it never washes over your eyes", SonarRules.Strength(0.4f, Reach, 0.4f) == 0f && SonarRules.Strength(0.35f, Reach, 0.4f) < 0.3f);
        Check("sonar: a late message is no reason to change the beat", !SonarRules.IsOffBeat(0.2f, 5f) && !SonarRules.IsOffBeat(4.9f, 5f) && !SonarRules.IsOffBeat(5.1f, 5f));
        Check("sonar: a game that joined later follows", SonarRules.IsOffBeat(2.5f, 5f) && SonarRules.IsOffBeat(1f, 5f) && SonarRules.IsOffBeat(4f, 5f));
        SonarSwitches();
        Check("sonar: the grid only shows when it is asked for", !SonarRules.ShowsGrid(SonarGrid.Never, true, false) && SonarRules.ShowsGrid(SonarGrid.AtTheHelm, true, false)
            && !SonarRules.ShowsGrid(SonarGrid.AtTheHelm, false, false) && SonarRules.ShowsGrid(SonarGrid.Always, false, false));
        Check("sonar: and always through the outside cameras", SonarRules.ShowsGrid(SonarGrid.Never, true, true));
    }

    /// <summary>How often the others are told. The steps are "seconds, moves the ship, sonar on".</summary>
    private static int Told(SonarSwitch sonar, ref float now, params (float Seconds, bool Moves, bool On)[] steps)
    {
        int told = 0;
        foreach ((float seconds, bool moves, bool on) in steps)
        {
            for (float end = now + seconds; now < end; now += 0.25f)
            {
                told += sonar.Step(now, moves, on) ? 1 : 0;
            }
        }
        return told;
    }

    private static void SonarSwitches()
    {
        var sonar = new SonarSwitch();
        float now = 100f;
        Check("sonar: how it is when you come aboard is no news", Told(sonar, ref now, (10f, true, false)) == 0);
        int first = Told(sonar, ref now, (10f, true, true));
        Check("sonar: the others are told once, not again and again", first == 1, $"{first}");
        Check("sonar: they hear that it went off when the pilot got up", Told(sonar, ref now, (10f, true, false)) == 1);
        Told(sonar, ref now, (10f, true, true));
        Check("sonar: the old pilot says nothing when the wheel changes hands", Told(sonar, ref now, (0.5f, true, false), (10f, false, false)) == 0);
        Check("sonar: the new one says how it is", Told(sonar, ref now, (10f, false, true), (10f, true, true)) == 1);
        sonar.Restart();
        Check("sonar: whoever only rides along never says anything", Told(sonar, ref now, (5f, false, true), (5f, false, false), (5f, false, true)) == 0);
    }
}
