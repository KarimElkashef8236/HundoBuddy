using System;
using System.Collections.Generic;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Shape = HundoBuddy.HelmWheelShape;

namespace HundoBuddyTests;

/// <summary>
/// The Cyclops's wheel: which way it turns, what pulls and what doesn't, whose the grips are, and the horn. The places
/// used here were read from the ship as the game loads it, in the ship's axes: the bow is -z, the pilot's left is +x.
/// </summary>
internal static class HelmWheelTests
{
    // Properties, not fields: a field of Unity's would be looked up before the test program can say where Unity is.

    // The game's own hands on its wheel, straight ahead, at full right and at full left.
    private static Vector3 LeftRest => new(0.212f, 0.736f, -24.226f);
    private static Vector3 RightRest => new(-0.306f, 0.735f, -24.225f);
    private static Vector3 LeftAtRight => new(0.048f, 0.888f, -24.338f);
    private static Vector3 RightAtRight => new(-0.248f, 0.539f, -24.094f);
    private static Vector3 LeftAtLeft => new(0.154f, 0.526f, -24.105f);
    private static Vector3 RightAtLeft => new(-0.148f, 0.871f, -24.346f);

    // The same hands, in the axes of the wheel bone.
    private static Vector3 LeftPlug => new(0.0663f, -0.244f, -0.2615f);
    private static Vector3 RightPlug => new(0.0611f, -0.2418f, 0.2548f);
    private static Quaternion LeftPlugWay => new(0.3031f, -0.3565f, 0.7941f, -0.388f);
    private static Vector3 LeftPalm => new(-0.0657f, -0.0037f, -0.0044f);
    private static Vector3 Hub => new(-0.051f, 0.545f, -24.388f);

    public static void Run()
    {
        Frame();
        WhichWay();
        OneHand();
        TwoHands();
        PullAndPush();
        Feelings();
        TakingHold();
        OnTheRim();
        Grips();
        Told();
        Horn();
        Outside();
    }

    /// <summary>A palm that reaches for a place on the wheel.</summary>
    private static Vector3 At(float angle, float fromMiddle = 0.265f, float reach = 0.05f)
    {
        double a = angle * Math.PI / 180;
        return Shape.Centre + new Vector3((float)Math.Cos(a) * fromMiddle, 0f, 0f) + Shape.TopWay * ((float)Math.Sin(a) * fromMiddle) + Shape.PullWay * reach;
    }

    /// <summary>From the axes of the wheel bone, with the wheel straight, to the ship's.</summary>
    private static Vector3 ToShip(Vector3 inBone) => Hub + Shape.TopWay * inBone.x - Shape.Axis * inBone.y - new Vector3(inBone.z, 0f, 0f);

    private static bool Near(float a, float b, float by = 0.01f) => Math.Abs(a - b) <= by;

    private static bool Near(Vector3 a, Vector3 b, float by = 0.005f) => (a - b).magnitude <= by;

    /// <summary>Moves a hand from one place to another in small steps, as it would over a few frames.</summary>
    private static void Slide(WheelTurn turn, int hand, Vector3 from, Vector3 to, bool pull = true, int steps = 40, float dt = 1f / 90)
    {
        for (int i = 1; i <= steps; i++)
        {
            turn.Move(hand, Shape.Place(Vector3.Lerp(from, to, i / (float)steps)));
            turn.Step(pull, dt);
        }
    }

    private static void Frame()
    {
        Check("wheel: its axes are square to each other",
            Near(Shape.Axis.magnitude, 1f, 1e-4f) && Near(Shape.TopWay.magnitude, 1f, 1e-4f) && Near(Shape.PullWay.magnitude, 1f, 1e-4f)
            && Near(Vector3.Dot(Shape.Axis, Shape.TopWay), 0f, 1e-4f));
        Check("wheel: the bone's axes and the ship's agree with the measured hands",
            Near(ToShip(LeftPlug), LeftRest) && Near(ToShip(RightPlug), RightRest));

        bool exact = true;
        foreach (float reach in new[] { -0.1f, 0f, 0.25f })
        {
            for (int angle = -80; angle <= 260; angle += 20)
            {
                RimPlace p = Shape.Place(At(angle, 0.2f, reach));
                exact &= Near(p.Reach, reach, 1e-3f) && Near(Mathf.DeltaAngle(Shape.Angle(p.Across, p.Up), angle), 0f, 0.1f) && Near(Shape.FromMiddle(p), 0.2f, 1e-3f);
            }
        }
        Check("wheel: a hand counts for the place it reaches towards, from however far", exact);

        Check("wheel: turning the bone gives the game's own full right and full left",
            Near(ToShip(Shape.Turn(55f) * LeftPlug), LeftAtRight, 0.01f) && Near(ToShip(Shape.Turn(55f) * RightPlug), RightAtRight, 0.01f)
            // At full left the game also tilts it a little.
            && Near(ToShip(Shape.Turn(-54.5f) * LeftPlug), LeftAtLeft, 0.03f) && Near(ToShip(Shape.Turn(-54.5f) * RightPlug), RightAtLeft, 0.03f));

        bool shown = true;
        for (int turned = -55; turned <= 55; turned += 11)
        {
            // Seen from a wheel that is turned right, the ship's left has turned left.
            shown &= Near(Shape.Shown(Shape.Turn(-turned) * new Vector3(0f, 0f, -1f)), turned, 0.01f);
        }
        Check("wheel: how far it is drawn turned is read back right", shown);
    }

    private static void WhichWay()
    {
        float Steered(Vector3 leftTo, Vector3 rightTo)
        {
            var turn = new WheelTurn();
            turn.Take(0, Shape.Place(LeftRest), 0f);
            turn.Take(1, Shape.Place(RightRest), 0f);
            for (int i = 1; i <= 60; i++)
            {
                turn.Move(0, Shape.Place(Vector3.Lerp(LeftRest, leftTo, i / 60f)));
                turn.Move(1, Shape.Place(Vector3.Lerp(RightRest, rightTo, i / 60f)));
                turn.Step(true, 1f / 90);
            }
            return turn.Turned;
        }
        float right = Steered(LeftAtRight, RightAtRight), left = Steered(LeftAtLeft, RightAtLeft);
        Check("wheel: hands that go where the game's go at full right steer right", right > 48f && Shape.Steer(right) > 0.85f, $"{right:F1} degrees");
        Check("wheel: and at full left, left", left < -48f && Shape.Steer(left) < -0.85f, $"{left:F1} degrees");
        Check("wheel: the left hand going up is a turn to the right", Shape.Angle(0.2f, 0.1f) > Shape.Angle(0.2f, 0f));
        Check("wheel: straight ahead has some room, and full turn is full rudder",
            Shape.Steer(3.9f) == 0f && Shape.Steer(-3.9f) == 0f && Shape.Steer(55f) == 1f && Shape.Steer(-55f) == -1f && Shape.Steer(20f) is > 0.2f and < 0.5f);
    }

    private static void OneHand()
    {
        bool same = true;
        foreach (int hand in new[] { 0, 1 })
        {
            foreach (float start in new[] { -30f, 20f, 90f, 160f, 200f })
            {
                var turn = new WheelTurn();
                turn.Take(hand, Shape.Place(At(start)), 0f);
                float before = turn.Turned;
                for (int i = 1; i <= 40; i++)
                {
                    turn.Move(hand, Shape.Place(At(start + i)));
                    turn.Step(true, 1f / 90);
                }
                same &= before == 0f && Near(turn.Turned, 40f, 0.1f) && turn.Lift == 0f;
            }
        }
        Check("wheel: one hand turns it by as much as it goes round, wherever it holds", same);

        var far = new WheelTurn();
        far.Take(0, Shape.Place(At(20f)), 0f);
        for (int i = 1; i <= 90; i++) { far.Move(0, Shape.Place(At(20f + i))); far.Step(true, 1f / 90); }
        bool stopped = far.Turned == Shape.FullTurn;
        for (int i = 89; i >= 40; i--) { far.Move(0, Shape.Place(At(20f + i))); far.Step(true, 1f / 90); }
        Check("wheel: it stops at the end, and comes along again where the hand comes back", stopped && Near(far.Turned, 40f, 0.1f), $"{far.Turned:F1}");

        var across = new WheelTurn();
        across.Take(0, Shape.Place(At(0f)), 0f);
        Vector3 rim = At(0f), other = At(180f);
        Slide(across, 0, rim, other);
        Check("wheel: a hand that goes straight through the middle doesn't spin it", Math.Abs(across.Turned) < 1f, $"{across.Turned:F1}");

        var held = new WheelTurn();
        held.Take(1, Shape.Place(At(160f)), 30f);
        held.Step(true, 1f / 90);
        Check("wheel: taking hold of a turned wheel leaves it where it is", Near(held.Turned, 30f, 0.01f));
    }

    private static void TwoHands()
    {
        var turn = new WheelTurn();
        float worst = 0f, last = 0f;
        void Seen()
        {
            turn.Step(true, 1f / 90);
            worst = Math.Max(worst, Math.Abs(turn.Turned - last));
            last = turn.Turned;
        }
        turn.Take(0, Shape.Place(At(15f)), 0f);
        for (int i = 1; i <= 25; i++) { turn.Move(0, Shape.Place(At(15f + i))); Seen(); }
        turn.Take(1, Shape.Place(At(120f)), 0f);
        Seen();
        for (int i = 1; i <= 20; i++) { turn.Move(0, Shape.Place(At(40f + i))); turn.Move(1, Shape.Place(At(120f + i))); Seen(); }
        float both = turn.Turned;
        turn.LetGo(0);
        Seen();
        for (int i = 1; i <= 30; i++) { turn.Move(1, Shape.Place(At(140f - i))); Seen(); }
        Check("wheel: a second hand joins and the first lets go without a jump", worst < 1.01f && Near(both, 45f, 0.2f) && Near(turn.Turned, 15f, 0.2f),
            $"{worst:F2} at most per step, {both:F1}, {turn.Turned:F1}");
        turn.LetGo(1);
        Check("wheel: nobody holds it any more", turn.Hands == 0 && turn.Step(true, 1f / 90) == WheelTurn.Feel.Nothing);
    }

    private static void PullAndPush()
    {
        float Lifted(float by, int hands, bool pull = true)
        {
            var turn = new WheelTurn();
            for (int hand = 0; hand < hands; hand++) turn.Take(hand, Shape.Place(At(hand == 0 ? 15f : 165f)), 0f);
            for (int i = 1; i <= 60; i++)
            {
                for (int hand = 0; hand < hands; hand++)
                {
                    turn.Move(hand, Shape.Place(At(hand == 0 ? 15f : 165f, reach: 0.05f + by * Math.Min(1f, i / 30f))));
                }
                turn.Step(pull, 1f / 90);
            }
            return Math.Abs(turn.Turned) < 0.5f ? turn.Lift : float.NaN;
        }
        Check("wheel: pulling it rises, pushing it dives, and neither turns it",
            Lifted(0.12f, 2) == 1f && Lifted(-0.12f, 2) == -1f && Lifted(0.12f, 1) == 1f && Lifted(-0.12f, 1) == -1f);
        Check("wheel: a little pull is a little lift", Lifted(0.06f, 2) is > 0.2f and < 0.7f, $"{Lifted(0.06f, 2):F2}");
        Check("wheel: hands that aren't quite still do nothing", Lifted(0.02f, 2) == 0f && Lifted(-0.025f, 1) == 0f);
        Check("wheel: without the setting, pulling does nothing", Lifted(0.2f, 2, pull: false) == 0f);

        // A real hand goes round at the end of an arm, so it comes a little closer or goes a little further on the way.
        var one = new WheelTurn();
        one.Take(0, Shape.Place(At(15f)), 0f);
        float most = 0f;
        for (int i = 1; i <= 55; i++)
        {
            one.Move(0, Shape.Place(At(15f + i, reach: 0.05f - 0.08f * i / 55f)));
            one.Step(true, 1f / 90);
            most = Math.Max(most, Math.Abs(one.Lift));
        }
        Check("wheel: turning with one hand doesn't dive", most == 0f && one.Turned > 54f, $"{most:F2}");

        // The seat goes up 20 cm and forward 10 while both hands hold a turned wheel.
        var moved = new WheelTurn();
        moved.Take(0, Shape.Place(At(35f)), 20f);
        moved.Take(1, Shape.Place(At(185f)), 20f);
        Vector3 shift = new Vector3(0f, 0.2f, 0.1f);
        most = 0f;
        for (int i = 1; i <= 90; i++)
        {
            moved.CarryOn(0, Shape.Place(At(35f) + shift * (i / 90f)));
            moved.CarryOn(1, Shape.Place(At(185f) + shift * (i / 90f)));
            moved.Step(true, 1f / 90);
            most = Math.Max(most, Math.Abs(moved.Lift));
        }
        Check("wheel: moving the seat neither turns, lifts nor dives", most == 0f && Math.Abs(moved.Turned - 20f) < 0.01f, $"{moved.Turned:F1} degrees, {most:F2}");
        for (int i = 1; i <= 60; i++)
        {
            Vector3 pull = Shape.PullWay * (0.14f * i / 60f);
            moved.Move(0, Shape.Place(At(35f) + shift + pull));
            moved.Move(1, Shape.Place(At(185f) + shift + pull));
            moved.Step(true, 1f / 90);
        }
        Check("wheel: and afterwards it still pulls from where the hands are", moved.Lift > 0.9f, $"{moved.Lift:F2}");
        Check("wheel: a view that jumps isn't an arm that moves",
            Shape.Jumped(Vector3.zero, new Vector3(0f, 0.15f, 0f), 6f, 1f / 90) && !Shape.Jumped(Vector3.zero, new Vector3(0f, 0.04f, 0f), 6f, 1f / 90)
            && !Shape.Jumped(Vector3.zero, new Vector3(0f, 0.15f, 0f), 6f, 0.1f) && !Shape.Jumped(Vector3.zero, Vector3.one, 6f, 0f));

        var sinking = new WheelTurn();
        sinking.Take(0, Shape.Place(At(15f)), 0f);
        most = 0f;
        for (int i = 1; i <= 90 * 30; i++)
        {
            sinking.Move(0, Shape.Place(At(15f, reach: 0.05f - 0.10f * i / (90f * 30))));
            sinking.Step(true, 1f / 90);
            most = Math.Max(most, Math.Abs(sinking.Lift));
        }
        Check("wheel: an arm that slowly gets tired doesn't dive", most == 0f, $"{most:F2}");

        var joins = new WheelTurn();
        joins.Take(0, Shape.Place(At(15f, reach: 0.05f)), 0f);
        Slide(joins, 0, At(15f, reach: 0.05f), At(15f, reach: 0.14f));
        float before = joins.Lift;
        joins.Take(1, Shape.Place(At(165f, reach: 0.02f)), 0f);
        joins.Step(true, 1f / 90);
        Check("wheel: a hand that joins while you pull doesn't jerk the ship", before > 0.5f && Math.Abs(joins.Lift - before) < 0.06f, $"{before:F2} {joins.Lift:F2}");
    }

    private static void Feelings()
    {
        var felt = new List<WheelTurn.Feel>();
        var turn = new WheelTurn();
        turn.Take(0, Shape.Place(At(20f)), 0f);
        void To(float from, float to)
        {
            for (int i = 1; i <= 100; i++)
            {
                turn.Move(0, Shape.Place(At(20f + from + (to - from) * i / 100f)));
                WheelTurn.Feel feel = turn.Step(false, 1f / 90);
                if (feel != WheelTurn.Feel.Nothing) felt.Add(feel);
            }
        }
        int Count(WheelTurn.Feel feel) => felt.FindAll(f => (f & feel) != 0).Count;

        To(0f, 70f);
        Check("wheel: ticks on the way, and one firm stop at the end", Count(WheelTurn.Feel.Tick) == 10 && Count(WheelTurn.Feel.Stop) == 1,
            $"{Count(WheelTurn.Feel.Tick)} ticks, {Count(WheelTurn.Feel.Stop)} stops");
        felt.Clear();
        for (int i = 0; i < 20; i++) { To(70f, 54f); To(54f, 70f); }
        Check("wheel: trembling at the end isn't felt over and over", felt.Count == 0, felt.Count.ToString());
        To(70f, 0f);
        Check("wheel: straight ahead feels different", Count(WheelTurn.Feel.Middle) == 1);
        felt.Clear();
        To(0f, 5.2f);
        for (int i = 0; i < 20; i++) { To(5.2f, 4.8f); To(4.8f, 5.2f); }
        Check("wheel: a hand that trembles on a tick feels it once", felt.Count == 1, felt.Count.ToString());
    }

    private static void TakingHold()
    {
        bool all = true, none = true;
        for (int angle = -35; angle <= 215; angle += 5)
        {
            for (int turned = -55; turned <= 55; turned += 11)
            {
                float radius = Shape.Radius(angle);
                bool upper = Math.Sin((angle + turned) * Math.PI / 180) >= -1e-3;
                foreach (float reach in upper ? new[] { -0.05f, 0.05f, 0.2f, 0.3f } : new[] { -0.05f, 0.05f, 0.1f })
                {
                    all &= Shape.Near(Shape.Place(At(angle + turned, radius, reach)), turned);
                }
                none &= !Shape.Near(Shape.Place(At(angle + turned, radius, 0.45f)), turned) && !Shape.Near(Shape.Place(At(angle + turned, radius + 0.2f)), turned);
            }
        }
        Check("wheel: a hand anywhere at the rim gets it, up to 30 cm short of it, or 10 below the middle", all);
        Check("wheel: a hand well away from it doesn't", none);
        Check("wheel: the middle belongs to the horn", !Shape.Near(Shape.Place(At(30f, 0.05f)), 0f));
        Check("wheel: hands in the lap don't get it", !Shape.Near(Shape.Place(new Vector3(0.15f, 0.55f, -23.75f)), 0f) && !Shape.Near(Shape.Place(new Vector3(-0.25f, 0.6f, -23.7f)), 0f));

        // A seated player's eyes are above and behind the wheel, and the knees half an arm's length below them.
        bool resting = false;
        foreach (float aside in new[] { -0.28f, -0.2f, -0.12f, 0.12f, 0.2f, 0.28f })
        {
            for (float down = 0.5f; down < 0.72f; down += 0.02f)
            {
                for (float ahead = 0.1f; ahead < 0.36f; ahead += 0.02f)
                {
                    var palm = new Vector3(Shape.Centre.x + aside, 1.09f - down, -23.66f - ahead);
                    resting |= Shape.Near(Shape.Place(palm), 0f);
                }
            }
        }
        Check("wheel: hands that rest on the knees don't either", !resting);

        bool gap = true;
        for (int angle = -720; angle <= 720; angle += 5) gap &= Shape.Spot(angle) is >= -35f and <= 215f;
        Check("wheel: no hand is put where the rim is open", gap && Shape.Spot(265f) == 215f && Shape.Spot(275f) == -35f && Shape.Spot(-160f) == 200f);

        RimPlace held = Shape.Place(At(20f));
        Check("wheel: a hand may stray, but not for ever",
            !Shape.Lost(held, 20f, 0f) && !Shape.Lost(Shape.Place(At(95f)), 20f, 0f) && !Shape.Lost(Shape.Place(At(20f, 0.45f, 0.4f)), 20f, 0f)
            && Shape.Lost(Shape.Place(At(20f, 0.8f)), 20f, 0f) && Shape.Lost(Shape.Place(At(20f, reach: 0.7f)), 20f, 0f) && Shape.Lost(Shape.Place(At(200f)), 20f, 0f));
    }

    private static void OnTheRim()
    {
        float plugSpot = Shape.SpotOf(LeftPlug);
        Shape.Hold(plugSpot, LeftPlug, LeftPlugWay, LeftPlugWay, LeftPalm, out Vector3 position, out Quaternion rotation);
        Check("wheel: a hand at the game's own place holds it the game's own way", Near(position, LeftPlug, 1e-3f) && Shape.Between(rotation, LeftPlugWay) < 0.5f);

        double worst = 0;
        bool twisted = true;
        for (float spot = -35f; spot <= 215f; spot += 5f)
        {
            Vector3 rim = Shape.SpotWay(spot) * Shape.Radius(spot) + new Vector3(0f, Shape.RimHeight, 0f);
            Quaternion natural = Shape.Turn(spot - plugSpot) * LeftPlugWay;
            Shape.Hold(spot, LeftPlug, LeftPlugWay, natural, LeftPalm, out position, out rotation);
            worst = Math.Max(worst, (position + rotation * LeftPalm - rim).magnitude);
            twisted &= Shape.Between(rotation, natural) < 0.5f;

            var own = new Quaternion(natural.w, natural.z, -natural.y, -natural.x); // Turned over by half a turn.
            Shape.Hold(spot, LeftPlug, LeftPlugWay, own, LeftPalm, out position, out rotation);
            worst = Math.Max(worst, (position + rotation * LeftPalm - rim).magnitude);
            twisted &= Shape.Between(own, natural) > 100f && Shape.Between(rotation, own) < 0.5f;
        }
        Check("wheel: the palm is at the rim all the way round", worst < 0.07, $"{worst * 100:F1} cm at most");
        Check("wheel: a hand held some other way isn't twisted round", twisted);

        Check("wheel: this is the wheel that was measured", Shape.Fits(Hub, LeftPlug, RightPlug));
        Check("wheel: another one is noticed", !Shape.Fits(Hub + new Vector3(0f, 0.2f, 0f), LeftPlug, RightPlug) && !Shape.Fits(Hub, RightPlug, LeftPlug)
            && !Shape.Fits(Hub, LeftPlug * 1.4f, RightPlug * 1.4f) && !Shape.Fits(Hub, Vector3.zero, Vector3.zero));
    }

    private static void Grips()
    {
        var grip = new WheelGrip();
        Check("grip: one that was closed before you sat down takes nothing", !grip.Step(true, true, true, 0f) && !grip.Holding && !grip.Claimed);
        grip.Step(false, true, true, 0.1f);
        Check("grip: closing near the wheel takes it", grip.Step(true, true, true, 0.2f) && grip.Holding && grip.Claimed);
        Check("grip: it is taken once", !grip.Step(true, false, true, 0.3f) && grip.Holding);
        grip.Step(false, true, true, 1f);
        Check("grip: opening lets go, but isn't the button yet", !grip.Holding && grip.Claimed);
        grip.Step(false, true, true, 1.1f);
        bool still = grip.Claimed;
        grip.Step(false, true, true, 1.25f);
        Check("grip: a moment later it is the button again", still && !grip.Claimed);

        grip.Step(true, false, true, 2f);
        Check("grip: closing away from the wheel is the button at once", !grip.Holding && !grip.Claimed);
        grip.Step(true, true, true, 2.1f);
        Check("grip: moving a closed hand to the wheel doesn't take it", !grip.Holding && !grip.Claimed);

        grip.Step(false, true, true, 3f);
        grip.Step(true, true, true, 3.1f);
        grip.Step(true, true, false, 3.2f);
        bool slipped = !grip.Holding && grip.Claimed;
        grip.Step(true, true, true, 9f);
        Check("grip: when the wheel slips away, the closed hand is no button until it opens", slipped && !grip.Holding && grip.Claimed);
        grip.Step(false, false, false, 9.1f);
        grip.Step(true, false, true, 9.15f);
        Check("grip: closing again away from the wheel ends that", !grip.Claimed);

        var fist = new WheelGrip();
        fist.Step(false, false, false, 0f);
        bool away = fist.Trigger(0f) == TriggerUse.Press;
        fist.Step(false, true, true, 1f);
        Check("trigger: it waits for the grip only at the wheel", away && fist.Trigger(1f) == TriggerUse.Wait);
        fist.Step(true, true, true, 1.1f);
        Check("trigger: one that closes with the hand around the wheel is no press", fist.Trigger(1.1f) == TriggerUse.Grab && fist.Trigger(1.4f) == TriggerUse.Grab);
        fist.Step(true, true, true, 2f);
        Check("trigger: pulling it later, with the wheel in hand, is", fist.Trigger(2f) == TriggerUse.Press);
        var diving = new WheelGrip();
        diving.Step(false, false, false, 0f);
        diving.Step(true, false, false, 0.1f);
        diving.Step(true, true, true, 0.2f);
        Check("trigger: a grip that is closed already isn't waited for", diving.Trigger(0.2f) == TriggerUse.Press);

        Check("grip: only the hand on the wheel stops being a button",
            WheelGrip.Buttons(false, true, true, true, false, false) == 1f && WheelGrip.Buttons(false, true, false, true, false, true) == -1f
            && WheelGrip.Buttons(false, true, true, true, false, true) == 0f && WheelGrip.Buttons(false, true, false, true, false, false) == 0f);
    }

    private static void Told()
    {
        Vector3 told = Shape.Drive(new Vector3(0.3f, -1f, 0.5f), false, 0f, true, 0.7f, 0f);
        Check("helm: with the wheel in hand, it steers, the stick drives, and the grip isn't 'down'", told.x == 0.7f && told.y == 0f && told.z == 0.5f);
        told = Shape.Drive(new Vector3(0.3f, -1f, 0.5f), false, 0f, false, 0f, 0f);
        Check("helm: just after letting go the stick steers and the grip still isn't 'down'", told.x == 0.3f && told.y == 0f && told.z == 0.5f);
        Check("helm: the other grip still works, and never more than fully", Shape.Drive(Vector3.up, false, 1f, true, 0f, 0.8f).y == 1f && Shape.Drive(Vector3.up, false, 1f, true, 0f, -1f).y == 0f);

        // What the game makes of a soft push, with and without a grip.
        Vector3 open = new Vector3(0f, 0f, 0.6f) / 0.9f, closed = new(0f, -1f, 0.6f);
        Check("helm: taking hold doesn't change the speed", Near(Shape.Drive(closed, true, 0f, true, 0f, 0f).z, open.z, 1e-4f)
            && Near(Shape.Drive(open, true, 0f, true, 0f, 0f).z, open.z, 1e-4f) && Shape.Drive(new Vector3(0f, -1f, 1f), true, 0f, true, 0f, 0f).z == 1f);
    }

    private static void Horn()
    {
        int Honks(Func<float, Vector3> path, float seconds, int fps = 90, Func<float, bool> free = null)
        {
            var slap = new HornSlap();
            int honks = 0;
            for (int i = 0; i <= seconds * fps; i++)
            {
                float t = i / (float)fps;
                if (slap.Step(Shape.Place(path(t)), free == null || free(t), 1f / fps)) honks++;
            }
            return honks;
        }
        Func<float, Vector3> Slap(float speed, float aside = 0f, float deep = 0.08f) =>
            t => At(0f, aside, Math.Min(0.45f, deep + Math.Abs(t - 0.6f) * speed));

        bool once = true;
        foreach (int fps in new[] { 45, 72, 90, 120, 144 })
        {
            foreach (float speed in new[] { 0.7f, 1.5f, 3f, 5f }) once &= Honks(Slap(speed), 1.5f, fps) == 1;
        }
        Check("horn: every slap sounds it once, at any speed and frame rate", once);
        Check("horn: a hand resting on it stays quiet", Honks(t => At(0f, 0f, t < 0.5f ? 0.45f - 0.7f * t : 0.1f + 0.03f * (float)Math.Sin(t * 20f)), 6f) <= 1);
        Check("horn: reaching slowly past it doesn't sound it", Honks(t => At(0f, 0f, Math.Max(0.05f, 0.45f - 0.2f * t)), 4f) == 0);
        Check("horn: grabbing the rim doesn't sound it", Honks(Slap(2f, aside: 0.22f), 1.5f) == 0);
        Check("horn: sliding over from the rim doesn't either", Honks(t => At(0f, Math.Max(0f, 0.3f - t), 0.05f), 1f) == 0);
        Check("horn: three slaps, three times", Honks(t => Slap(2f)(t % 1.2f), 3.59f) == 3);
        Check("horn: a hand that holds the wheel can't slap", Honks(Slap(2f), 1.5f, free: _ => false) == 0);
        Check("horn: nor one that only just let go, close by", Honks(Slap(2f), 1.5f, free: t => t > 0.55f) == 0);
        Check("horn: a controller that jumps there doesn't count", Honks(t => At(0f, 0f, t < 0.5f ? 1.2f : 0.05f), 1f) == 0);
    }

    private static void Outside()
    {
        WireTests.LoadNitrox();
        Check("SteamVR: which hand's grip is closed was found", HelmWheelInput.Resolve());
        Type remote = Hooks.FindType(Hooks.Client, "NitroxClient.GameLogic.RemotePlayer"), chair = Hooks.FindType(Hooks.Game, "PilotingChair");
        Check("Nitrox: the chair a friend sits in is the game's own", chair != null && remote?.GetProperty("PilotingChair")?.PropertyType == chair);
        System.Reflection.FieldInfo stick = HarmonyLib.AccessTools.Field(Hooks.FindType(Hooks.Game, "GameInput"), "moveDirection");
        Check("game: the stick is kept where it is expected", stick != null && stick.IsStatic && stick.FieldType == typeof(Vector3));
        stick.SetValue(null, new Vector3(1f, 2f, 3f));
        HelmWheel.Update_Finalizer(null);
        bool left = (Vector3)stick.GetValue(null) == new Vector3(1f, 2f, 3f);
        HelmWheel.Update_Finalizer(new Vector3(4f, 5f, 6f));
        Check("game: the stick gets its own numbers back, and only when they were replaced", left && (Vector3)stick.GetValue(null) == new Vector3(4f, 5f, 6f));
        stick.SetValue(null, Vector3.zero);
    }
}
