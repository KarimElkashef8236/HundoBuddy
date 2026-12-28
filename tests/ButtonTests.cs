using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>What the buttons mean: the right stick, A, and a hand that closes a little early.</summary>
internal static class ButtonTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("buttons: " + name, ok, detail);

    public static void Run()
    {
        Stick();
        A();
        Early();
        var shown = new Dictionary<string, int> { ["swim-stick"] = 2, ["the dive hatch"] = 6 };
        Dictionary<string, int> back = HandHint.Read(HandHint.Write(shown));
        Check("how often a hint was shown comes back from its file", back.Count == 2 && back.All(h => shown[h.Key] == h.Value));
        Check("a broken file of hints is only half a file", HandHint.Read(new[] { "", "x", "a b", "hatch 3", " 4", "belt -1" }).Count == 1);
    }

    private static void Stick()
    {
        Check("a thumb that lies on the stick doesn't swim", ButtonRules.Rise(new Vector2(0f, 0.3f)) == 0f && ButtonRules.Rise(new Vector2(0f, -0.25f)) == 0f);
        Check("all the way up is up, and down is down", ButtonRules.Rise(new Vector2(0.1f, 0.95f)) == 1f && ButtonRules.Rise(new Vector2(-0.1f, -1f)) == -1f);
        Check("halfway is slower", ButtonRules.Rise(new Vector2(0f, 0.6f)) is > 0.4f and < 0.6f);
        // Turning with a thumb that moves in a bow, as thumbs do.
        Check("turning never swims", !new[] { 0f, 0.2f, 0.4f, 0.6f }.Any(y => ButtonRules.Rise(new Vector2(0.9f, y)) != 0f || !ButtonRules.Turns(new Vector2(0.9f, y))));
        Check("swimming up never turns", !new[] { 0f, 0.2f, 0.4f, 0.6f }.Any(x => ButtonRules.Rise(new Vector2(x, 0.9f)) != 1f || ButtonRules.Turns(new Vector2(x, 0.9f))));
        Check("in between does both, so there is no place where the stick does nothing",
            Enumerable.Range(0, 90).Select(d => new Vector2(Mathf.Cos(d * Mathf.Deg2Rad), Mathf.Sin(d * Mathf.Deg2Rad)))
                .All(s => ButtonRules.Turns(s) || ButtonRules.Rise(s) > 0f));
    }

    private static void A()
    {
        Check("A takes what you point at, and the tool hears nothing", ButtonRules.ForA(true, true, true, false) == PressOfA.Use);
        Check("A is the tool's second function when you point at nothing", ButtonRules.ForA(true, true, false, false) == PressOfA.Tool);
        Check("A lets go of what the cannon holds, though you point at it", ButtonRules.ForA(true, true, true, true) == PressOfA.Tool);
        Check("A is left alone in a menu, and without a tool", ButtonRules.ForA(false, true, true, false) == PressOfA.Anything
            && ButtonRules.ForA(true, false, true, false) == PressOfA.Anything);
        // The screen for the storage of a docked vehicle, which the game doesn't count as a thing to use.
        Check("a screen with nothing around it gets the press", ButtonRules.OnScreen(1.4f, 0f) == PressOnScreen.Screen);
        Check("its own case belongs to it", ButtonRules.OnScreen(1.39f, 1.34f) == PressOnScreen.Both && ButtonRules.OnScreen(1.4f, 1.6f) == PressOnScreen.Both);
        Check("a locker before it gets the press alone", ButtonRules.OnScreen(1.9f, 1f) == PressOnScreen.Thing);
        Check("and one behind it nothing", ButtonRules.OnScreen(0.8f, 1.7f) == PressOnScreen.Screen);
        Check("without a screen nothing changes", ButtonRules.OnScreen(0f, 1f) == PressOnScreen.None && ButtonRules.OnScreen(0f, 0f) == PressOnScreen.None);
    }

    private static void Early()
    {
        Check("a hand that closes too early still takes what it comes to", Takes(closes: 1f, arrives: 1.3f, early: 0.35f) is > 1.29f and < 1.32f);
        Check("not when that was long ago", Takes(1f, 1.4f, 0.35f) < 0f);
        Check("at the helm not at all", Takes(1f, 1.05f, 0f) < 0f);
        Check("a hand that is there takes at once", Takes(1f, 0.5f, 0.35f) is > 0.99f and < 1.02f);

        var grip = new WheelGrip();
        grip.Step(false, true, false, 0f, 0.6f);
        bool first = grip.Step(true, true, false, 0.01f, 0.6f);
        grip.Step(true, false, false, 0.02f, 0.6f); // It is gone, and the hand is still closed.
        bool second = grip.Step(true, true, false, 0.03f, 0.6f);
        Check("one closing takes one thing", first && !second);

        var closed = new WheelGrip();
        Check("a hand that was closed all along takes nothing", !closed.Step(true, true, false, 0f, 0.6f) && !closed.Step(true, true, false, 0.01f, 0.6f));
        var rested = new WheelGrip();
        rested.Step(false, false, false, 0f, 0.6f);
        rested.Step(true, false, false, 0.01f);
        rested.Step(true, false, false, 0.02f); // Something was in the way of the hand.
        Check("a hand that closed while it was somebody else's takes nothing", !rested.Step(true, true, false, 0.03f, 0.6f));
    }

    /// <summary>When a hand that closes at one time and is there at another gets something. Below 0 when it doesn't.</summary>
    private static float Takes(float closes, float arrives, float early)
    {
        var grip = new WheelGrip();
        for (int i = 0; i < 300; i++)
        {
            float now = i * 0.01f;
            if (grip.Step(now >= closes, now >= arrives, true, now, early))
            {
                return now;
            }
        }
        return -1f;
    }
}
