using System;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>What of ShipCrew can be tried without the game.</summary>
internal static class ShipCrewTests
{
    private const float Frame = 1f / 72f;
    private static readonly float[] Pushes = { 4.68f * 0.75f, 6.27f * 0.75f, 7.3f * 0.75f }; // Slow, standard, flank.

    public static void Run()
    {
        Stopping();
        Heading();
        Depth();
        Setting();
        TakingOver();
        Stuck();
        Telling();
        HelmNote();
        Pointing();
    }

    /// <summary>Sails towards a wall that comes into view, with what is known of it a quarter of a second old.</summary>
    private static float Sail(float push, float held, float wall, float speed, out float fastestNear, out float seconds)
    {
        const int late = 18;
        var seen = new float[late];
        for (int i = 0; i < late; i++) seen[i] = wall;
        float gone = 0f;
        fastestNear = 0f;
        for (int i = 0; i < 72 * 120; i++)
        {
            float clear = seen[i % late] - gone; // What was seen a quarter of a second ago, less what was sailed since.
            seen[i % late] = gone + (wall - gone > 60f ? float.PositiveInfinity : wall - gone);
            clear = Mathf.Max(0f, clear);
            if (wall - gone < 14f) fastestNear = Mathf.Max(fastestNear, speed);
            if (clear <= CruiseRules.Arrived && speed < CruiseRules.SlowEnough)
            {
                seconds = i * Frame;
                return wall - gone - speed / CruiseRules.Drag; // Off now, and it rolls out.
            }
            speed += (CruiseRules.Forward(held, speed, CruiseRules.AllowedSpeed(clear), push) * push - CruiseRules.Drag * speed) * Frame;
            gone += speed * Frame;
        }
        seconds = float.PositiveInfinity;
        return wall - gone;
    }

    private static void Stopping()
    {
        float nearest = float.MaxValue, fastest = 0f, longest = 0f;
        foreach (float push in Pushes)
        {
            foreach (float held in new[] { 0.3f, 0.6f, 1f })
            {
                foreach (float wall in new[] { 15f, 25f, 40f, 59f, 61f, 200f })
                {
                    // Already going as fast as that leaves room for, up to the ship's top speed.
                    float start = Mathf.Min(push * held / CruiseRules.Drag, CruiseRules.AllowedSpeed(Mathf.Min(wall, 60f)));
                    nearest = Mathf.Min(nearest, Sail(push, held, wall, start, out float near, out float seconds));
                    fastest = Mathf.Max(fastest, near);
                    longest = Mathf.Max(longest, seconds);
                }
            }
        }
        Check("cruise: the ship always stops well before a wall", nearest > 8f, $"{nearest:F1} m left");
        Check("cruise: near the wall it is too slow to do damage", fastest < 1.5f, $"{fastest:F2} m/s");
        Check("cruise: it does get there, and says so", longest < 120f, $"{longest:F0} s");

        float late = Sail(Pushes[2], 1f, 30f, 10.95f, out _, out _);
        Check("cruise: something that turns up 30 metres ahead at top speed is not hit", late > 5f, $"{late:F1} m left");
        Check("cruise: in open water it keeps the push that was set", CruiseRules.Forward(0.6f, 9f, CruiseRules.AllowedSpeed(float.PositiveInfinity), 5f) == 0.6f);
        Check("cruise: it never pushes towards something it is near", CruiseRules.Forward(1f, 0f, CruiseRules.AllowedSpeed(5f), 5f) == 0f);
        Check("cruise: a ship without an engine gives no nonsense", CruiseRules.Forward(1f, 3f, 5f, 0f) == 0f && CruiseRules.Turn(1f, 0f) == 0f && CruiseRules.Rise(5f, 0f, 0f) == 0f);
    }

    private static void Heading()
    {
        const float push = 0.45f, drag = 2f;
        float worst = 0f, past = 0f;
        foreach (float start in new[] { -2.5f, -0.4f, 0.05f, 1f, 3f })
        {
            float off = start, turning = start > 0 ? -0.2f : 0.2f; // Still turning away from it when it was set.
            for (int i = 0; i < 72 * 40; i++)
            {
                turning += (CruiseRules.Turn(off, push) * push - drag * turning) * Frame;
                off -= turning * Frame;
                past = Mathf.Max(past, -off * Mathf.Sign(start));
            }
            worst = Mathf.Max(worst, Mathf.Abs(off));
        }
        Check("cruise: a ship that was pushed off course turns back", worst < 0.02f, $"{worst * 57.3f:F2} degrees off");
        Check("cruise: and doesn't swing past it", past < 0.02f, $"{past * 57.3f:F2} degrees past");
        Check("cruise: small wobbles don't start the side thrusters", CruiseRules.Turn(0.004f, push) == 0f);
    }

    private static void Depth()
    {
        float worst = 0f, past = 0f;
        foreach (float push in Pushes)
        {
            foreach (float start in new[] { -8f, -1f, 2f, 10f })
            {
                float up = start, rising = 0f;
                for (int i = 0; i < 72 * 60; i++)
                {
                    rising += (CruiseRules.Rise(up, rising, push) * push - CruiseRules.Drag * rising) * Frame;
                    up -= rising * Frame;
                    past = Mathf.Max(past, -up * Mathf.Sign(start));
                }
                worst = Mathf.Max(worst, Mathf.Abs(up));
            }
        }
        Check("cruise: the ship goes back to its depth", worst < 0.3f, $"{worst:F2} m off");
        Check("cruise: without bobbing", past < 0.3f, $"{past:F2} m past");
        Check("cruise: a ship at its depth rests", CruiseRules.Rise(0.1f, 0.01f, 5f) == 0f);
        Check("cruise: not while it sinks towards crush depth",
            CruiseRules.DeepEnough(400f, 0f, 500f) && !CruiseRules.DeepEnough(496f, 0f, 500f) && !CruiseRules.DeepEnough(490f, 4f, 500f)
            && CruiseRules.DeepEnough(490f, -4f, 500f));
    }

    private static void Setting()
    {
        Check("cruise: only with the stick clearly forward", !CruiseRules.PushedForward(0f) && !CruiseRules.PushedForward(-1f) && !CruiseRules.PushedForward(0.2f) && CruiseRules.PushedForward(0.5f));
        Check("cruise: nearly full is full speed", CruiseRules.Held(0.9f) == 1f && CruiseRules.Held(1f) == 1f && CruiseRules.Held(0.6f) == 0.6f);
    }

    private static void TakingOver()
    {
        var stick = new HelmStick();
        bool held = false;
        for (int i = 0; i < 100; i++) held |= stick.TakesOver(new Vector3(0f, 0f, 1f), false);
        Check("cruise: still holding the stick forward after setting it doesn't end it", !held);
        Check("cruise: letting go doesn't either, nor a thumb that rests on it", !stick.TakesOver(Vector3.zero, false) && !stick.TakesOver(new Vector3(0.3f, 0f, 0.2f), false));
        Check("cruise: a clear pull does", stick.TakesOver(new Vector3(0f, 0f, -0.8f), false));
        Check("cruise: and so do steering and diving", stick.TakesOver(new Vector3(0.7f, 0f, 0f), false) && stick.TakesOver(new Vector3(0f, -1f, 0f), false));
        stick.Restart();
        Check("cruise: walking up to the chair and sitting down doesn't", !stick.TakesOver(new Vector3(0f, 0f, 1f), false));

        // Typed at the helm. ShipCruise starts over in every frame of it, and the last letter can still be down afterwards.
        stick.TakesOver(Vector3.zero, false);
        stick.Restart();
        bool typed = stick.TakesOver(new Vector3(0f, 0f, -1f), false) || stick.TakesOver(Vector3.zero, false);
        Check("cruise: a letter still down after typing in the chat doesn't end it, steering again does",
            !typed && stick.TakesOver(new Vector3(-1f, 0f, 0f), false));

        // With the wheel in hand, the first two numbers are the wheel's. The thumb pushes the stick until it is set.
        bool Ends(float set, params float[] then)
        {
            var wheel = new HelmStick();
            bool ends = wheel.TakesOver(new Vector3(set, 0f, 1f), true);
            foreach (float turned in then) ends |= wheel.TakesOver(new Vector3(turned, 0f, 0f), true);
            return ends;
        }
        float Turned(float degrees) => HelmWheelShape.Steer(degrees);
        Check("cruise: turning the wheel by hand ends it", Ends(0f, 0f, Turned(13f)) && Ends(0f, Turned(-13f)));
        Check("cruise: a hand that isn't quite still on the wheel doesn't", !Ends(0f, Turned(8f), Turned(-8f), 0f));
        Check("cruise: with the wheel turned when it was set, turning on or the other way does",
            Ends(Turned(20f), Turned(20f), Turned(30f)) && Ends(Turned(20f), Turned(-13f)));
        Check("cruise: bringing it back to the middle doesn't, but turning it again does",
            !Ends(Turned(20f), Turned(10f), 0f) && Ends(Turned(20f), 0f, Turned(20f)));
        stick = new HelmStick();
        bool early = stick.TakesOver(new Vector3(0.3f, 0f, 1f), true) || stick.TakesOver(new Vector3(0.3f, 0f, 0f), true);
        Check("cruise: a turned wheel doesn't block the stick", !early && stick.TakesOver(new Vector3(0.3f, 0f, -0.8f), true));
        stick = new HelmStick();
        early = stick.TakesOver(new Vector3(0.4f, 0f, 0f), true) || stick.TakesOver(Vector3.zero, false) || stick.TakesOver(new Vector3(0.3f, 0f, 0f), true);
        Check("cruise: letting go of the wheel or taking it again doesn't end it", !early);
        Check("cruise: pulling the wheel does", stick.TakesOver(new Vector3(0.3f, 0.7f, 0f), true));
    }

    private static void Stuck()
    {
        var watch = new StuckWatch();
        bool early = false;
        float speed = 0f, now = 0f;
        for (; now < 20f; now += Frame)
        {
            speed += (0.3f * Pushes[0] - 0.5f * speed) * Frame;
            early |= watch.Update(now, 0.3f, speed);
        }
        Check("cruise: a ship that slowly gets going isn't stuck", !early);
        bool waiting = false;
        for (float until = now + 20f; now < until; now += Frame) waiting |= watch.Update(now, 0f, 0f);
        Check("cruise: one that waits isn't either", !waiting);
        float since = now;
        while (!watch.Update(now, 1f, 0.1f) && now < since + 30f) now += Frame;
        Check("cruise: one that pushes without moving is, after a few seconds", now - since > 3f && now - since < 7f, $"{now - since:F1} s");
    }

    private static void Telling()
    {
        bool right = CruiseRules.IsOn(CruiseRules.PackOn(false)) && !CruiseRules.IsSlowing(CruiseRules.PackOn(false))
                     && CruiseRules.IsOn(CruiseRules.PackOn(true)) && CruiseRules.IsSlowing(CruiseRules.PackOn(true));
        string wrong = "";
        foreach (CruiseEnd why in Enum.GetValues(typeof(CruiseEnd)))
        {
            byte data = CruiseRules.PackOff(why);
            right &= !CruiseRules.IsOn(data) && !CruiseRules.IsSlowing(data) && CruiseRules.EndOf(data) == why;
            foreach (bool mine in new[] { false, true })
            {
                string text = CruiseRules.Text(why, mine);
                bool fine = why == CruiseEnd.Quiet ? text == null : text != null && text.Length <= 65 && text.EndsWith(".");
                if (!fine) wrong += why + " ";
            }
        }
        Check("cruise: what the other players are told arrives as it was", right);
        Check("cruise: every reason has a short text", wrong == "", wrong);
        Check("cruise: a reason from a newer version still says that it is off", CruiseRules.Text((CruiseEnd)99, false) == "Cruise control off.");
        Check("cruise: it is forgotten only after a few missed messages", CruiseRules.ForgetAfter > 3f * CruiseRules.RepeatEvery);
    }

    private static void HelmNote()
    {
        var watch = new HelmWatch();
        Check("helm: someone who already sat there when you came aboard is no news", !watch.SatDown(1, true, false, 0f));
        watch.SatDown(1, false, false, 1f);
        Check("helm: sitting down is", watch.SatDown(1, true, false, 2f) && !watch.SatDown(1, true, false, 3f));
        watch.SatDown(1, false, false, 10f);
        Check("helm: not twice in a minute", !watch.SatDown(1, true, false, 11f));
        Check("helm: but for each player apart", !watch.SatDown(2, false, false, 11f) && watch.SatDown(2, true, false, 12f));
        watch.SatDown(1, false, false, 70f);
        Check("helm: later again", watch.SatDown(1, true, false, 71f));
        watch.SatDown(3, false, true, 71f);
        Check("helm: not when you stand next to it, also when you walk away then", !watch.SatDown(3, true, true, 72f) && !watch.SatDown(3, true, false, 73f));
    }

    private static void Pointing()
    {
        bool outside = false;
        Check("look here: a wall of the ship is in the way", !MarkerRules.SeesPast("right_wall", ref outside) && !outside);
        Check("look here: a window isn't", MarkerRules.SeesPast("glass_front", ref outside) && outside);
        Check("look here: nor the hull in front of it", MarkerRules.SeesPast("bottom_deck", ref outside) && MarkerRules.SeesPast("keel", ref outside));
        outside = false;
        Check("look here: things that are only named after glass are", !MarkerRules.SeesPast("GlassContainer", ref outside) && !MarkerRules.SeesPast("glass", ref outside));
    }
}
