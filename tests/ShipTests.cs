using System;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The Cyclops: the alarm everyone aboard gets, and the faults of the ship itself.</summary>
internal static class ShipTests
{
    public static void Run()
    {
        Alarm();
        Spin();
        Smoke();
    }

    private static void Alarm()
    {
        bool same = true, ordered = true;
        foreach (bool collision in new[] { false, true })
        {
            float last = 0;
            for (float damage = 0.1f; damage < 400; damage *= 1.3f)
            {
                ShipAlarm.Unpack(ShipAlarm.Pack(damage, collision), out float got, out bool kind);
                same &= kind == collision && Math.Abs(got - Math.Max(1, Math.Min(127, damage))) <= 0.51f;
                float strength = ShipAlarm.Strength(damage, collision);
                ordered &= strength >= last && strength >= 0.35f && strength <= 1f;
                last = strength;
            }
        }
        Check("ship: a hit arrives as the same kind, and about as hard", same);
        Check("ship: a harder hit feels harder, within what a controller can do", ordered);
    }

    private static void Spin()
    {
        double worst = 0;
        foreach (float hz in new[] { 60f, 72f, 90f, 120f })
        {
            double turned = 0;
            for (int i = 0; i < (int)hz; i++) turned += 15 + ShipFixes.SpinCorrection(15f, 1f / hz);
            worst = Math.Max(worst, Math.Abs(turned - 900));
        }
        Check("ship: the engine turns as fast in every headset", worst < 0.5, $"{worst:F2} degrees apart after a second");
        Check("ship: it never turns so far in a frame that it seems to stand still", 40 + ShipFixes.SpinCorrection(40f, 1f / 45) <= 25.001f);
        Check("ship: an engine that stands still stays still", ShipFixes.SpinCorrection(0f, 0.011f) == 0f);
    }

    private static void Smoke()
    {
        double worst = 0;
        foreach (float hz in new[] { 45f, 60f, 72f, 90f, 120f })
        {
            float smoke = 1f;
            for (int i = 0; i < 10; i++) smoke = ShipFixes.Thinned(smoke, smoke * (1f - Math.Min(1f, 15f / hz)), 1f / hz);
            worst = Math.Max(worst, Math.Abs(smoke - Math.Pow(0.75, 10)));
        }
        Check("ship: smoke clears equally fast at every frame rate", worst < 1e-4, $"{worst:E1}");
        Check("ship: smoke of a fire still grows", ShipFixes.Thinned(0.3f, 0.4f, 0.011f) == 0.4f);
        float cut = ShipFixes.Thinned(0.8f, 0f, 0.05f);
        Check("ship: smoke never turns negative or into nonsense", cut >= 0f && cut <= 0.8f && ShipFixes.Thinned(0f, 0f, 0f) == 0f);
    }
}
