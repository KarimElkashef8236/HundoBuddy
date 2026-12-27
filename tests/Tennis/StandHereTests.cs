using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using HundoBuddy;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;
using static HundoBuddyTests.Tennis.WiringTests;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// "Stand here" with somebody who walks and turns in his real room, the panel that comes to him when he is too far away,
/// and what else the table may take from the game while he stands there.
/// </summary>
internal static class StandHereTests
{
    private static readonly Vector3 Table = new(-0.05f, -0.05f, -1.43f);
    private static readonly Vector3 Right = new(1f, 0f, 0f), Ahead = new(0f, 0f, 1f);
    private static readonly Side[] Ends = { Side.A, Side.B };
    private static readonly bool[] Both = { false, true };

    private static System.Random _random;

    public static void Run()
    {
        _random = new System.Random(815);
        TheTrigger();
        WhichTrigger();
        InHisRoom();
        OtherEnd();
        TooFar();
        TheButton();
        TheGame();
        GivenBack();
    }

    // ---------- When it counts ----------

    private static void TheTrigger()
    {
        // One letter for each picture: . nothing, t a trigger while he looks ahead, p while he reads the panel.
        int Taken(string pictures, out bool isOpen, NewPlace place = null)
        {
            place ??= new NewPlace();
            place.Ask();
            int taken = 0;
            foreach (char one in pictures)
            {
                taken += place.Step(one != '.', one != 'p') ? 1 : 0;
            }
            isOpen = place.IsOpen;
            return taken;
        }
        Check("stand here: the button alone does nothing", Taken("......", out bool waits) == 0 && waits);
        Check("stand here: the trigger does it once, however long it is held", Taken("..tttttt", out bool isHeld) == 1 && isHeld);
        Check("stand here: and means nothing else before it was let go", Taken("..ttt.", out bool isOver) == 1 && !isOver);
        Check("stand here: a trigger that was held at the button doesn't count", Taken("ttttt", out _) == 0 && Taken("tttt..t", out _) == 1);
        Check("stand here: pulled while he still reads the panel, he has to pull again", Taken("..ppp", out waits) == 0 && waits
            && Taken("..ppttt", out _) == 0 && Taken("..pp..t", out _) == 1);
        var dropped = new NewPlace();
        dropped.Ask();
        dropped.Step(false, true);
        dropped.Drop();
        Check("stand here: nothing happens any more after Back", !dropped.Step(true, true) && !dropped.IsOpen);
        Check("stand here: and the next time it is all new", Taken("..t", out _, dropped) == 1);
    }

    /// <summary>Many hold the bat's trigger all the time, as part of the handle. That mustn't keep the other one from counting.</summary>
    private static void WhichTrigger()
    {
        FieldInfo isLeft = typeof(TennisHands).GetField("_isLeft", Any);
        object free = typeof(TennisHands).GetField("Free", Any).GetValue(null);
        TennisSteam.Controller[] hands = TennisSteam.Hands, before = { hands[0], hands[1] };
        bool isLeftPulled = false, isRightPulled = false;
        TennisSteam.Controller Hand(Func<bool> trigger) => new()
        {
            IsActive = () => true, IsValid = () => true, IsConnected = () => true, Tracking = () => 200, Trigger = trigger,
        };
        hands[0] = Hand(() => isLeftPulled);
        hands[1] = Hand(() => isRightPulled);
        bool Counts(bool isBatLeft, bool hasFree, bool left, bool right)
        {
            isLeft.SetValue(null, isBatLeft);
            Of(free.GetType(), "Restart").Invoke(free, new object[] { hasFree });
            isLeftPulled = left;
            isRightPulled = right;
            return TennisHands.IsTriggerDown;
        }
        bool isFree = Counts(false, true, true, false) && Counts(true, true, false, true);
        bool isBat = Counts(false, true, false, true) || Counts(true, true, true, false);
        bool isOnly = Counts(false, false, false, true) && Counts(true, false, true, false);
        hands[0] = before[0];
        hands[1] = before[1];
        isLeft.SetValue(null, false);
        Of(free.GetType(), "Restart").Invoke(free, new object[] { false });
        Check("stand here: the trigger of the free hand counts, and not the one that holds the bat", isFree && !isBat);
        Check("stand here: with one controller it is that one", isOnly);
    }

    // ---------- Somebody in his room ----------

    /// <summary>The rig as TennisStand puts it: the head at the spot, and this way of the room towards the friend.</summary>
    private static void Rig(bool isLeft, float aside, Vector3 head, out Vector3 place, out Quaternion way)
    {
        way = StandSums.Turn(StandSums.Yaw(isLeft) - aside);
        place = StandSums.RigFor(StandSums.Spot(isLeft), head, way, StandSums.Height(1.6f, head.y, 0f));
    }

    private static ToTable Axes(Vector3 rig, Quaternion way, bool areChanged) => new(rig, way, Table, StandSums.Turn(areChanged ? 270f : 90f));

    private static Quaternion Look(float yaw, float down) => StandSums.Turn(yaw) * StandTests.About(Right, down);

    private static void InHisRoom()
    {
        string wrong = "", early = "", tight = "", lost = "";
        double old = 0;
        foreach (Side end in Ends)
        {
            foreach (bool isPanelLeft in Both)
            {
                foreach (float aside in new[] { 0f, 55f, 180f, -130f })
                {
                    foreach (float wanted in new[] { 0f, 90f, 180f, -45f, 137f }) // From the wall to the window, for example.
                    {
                        bool isLeft = StandSums.IsLeft(end, false);
                        Vector3 before = new(Between(-1f, 1f), Between(-0.2f, 0.1f), Between(-1f, 1f));
                        Rig(isLeft, aside, before, out Vector3 rig, out Quaternion way);
                        ToTable axes = Axes(rig, way, false);
                        TennisPanelLayout.Stand(end, isPanelLeft, out Vector3 panel, out _, out _);

                        // He presses. His head turns most of the way to the panel, and his eyes do the rest.
                        Vector3 there = panel - axes.Point(before), friend = axes.Direction(StandSums.Turn(aside) * Ahead);
                        float toPanel = Mathf.DeltaAngle(Degrees(friend), Degrees(there));
                        Quaternion head = Look(aside + toPanel * Between(0.6f, 0.9f), Between(10f, 30f));
                        old = Math.Max(old, Math.Abs(Mathf.DeltaAngle(StandSums.Heading(head), aside)));
                        var asked = new NewPlace();
                        asked.Ask();
                        bool Pulls(bool isPulled, Quaternion looks) => asked.Step(isPulled, StandSums.LooksAhead(looks));

                        // The panel comes before him. He reads it, and a trigger pulled too early does nothing.
                        float heading = StandSums.Heading(axes.Turn(head));
                        TennisPanelLayout.Bring(axes.Point(before), heading, out panel, out float lean, out _);
                        Quaternion reads = Look(StandSums.Heading(head) + Between(-20f, 20f), lean * Between(0.5f, 1f));
                        bool isEarly = Pulls(false, reads) | Pulls(true, reads) | Pulls(false, reads);
                        early += isEarly ? $" {end} {aside:0}" : "";

                        // He walks and turns, and the panel with him.
                        float from = StandSums.Heading(head), turned = Mathf.DeltaAngle(from, wanted);
                        Vector3 walked = new(Between(-0.7f, 0.7f), 0f, Between(-0.7f, 0.7f)), now = before;
                        for (int i = 1; i <= 60; i++)
                        {
                            now = before + walked * (i / 60f);
                            Vector3 eyes = axes.Point(now);
                            heading = StandSums.Heading(axes.Turn(Look(from + turned * i / 60f, 0f)));
                            if (TennisPanelLayout.IsOutOfReach(eyes, heading, panel))
                            {
                                TennisPanelLayout.Bring(eyes, heading, out panel, out _, out _);
                            }
                            lost += (panel - eyes).magnitude < 0.86f && Math.Abs(Mathf.DeltaAngle(heading, Degrees(panel - eyes))) < 90.1f ? "" : $" {end} {i}";
                        }

                        // He looks at the wall over there, perhaps a little down, and pulls.
                        Quaternion ahead = Look(wanted, Between(-10f, 15f));
                        bool isTaken = !Pulls(false, ahead) && Pulls(true, ahead);
                        Rig(isLeft, StandSums.Heading(ahead), now, out rig, out way);
                        axes = Axes(rig, way, false);
                        V3 court = TennisAxes.ToCourt(axes.Point(now)), over = TennisAxes.ToCourt(axes.Direction(StandSums.Turn(wanted) * Ahead));
                        double sign = Sides.Sign(end);
                        bool isRight = isTaken && Math.Abs(over.x + sign) < 1e-4 && Math.Abs(court.x - sign * 2.12) < 1e-4 && Math.Abs(court.y) < 1e-4;
                        wrong += isRight ? "" : $" {end} {aside:0}->{wanted:0}: taken {isTaken}, friend {over.x:0.00} {over.y:0.00}";
                        // The table's edge is 75 cm before him. So a real wall right behind him doesn't matter.
                        tight += Math.Abs(court.x * sign - 1.37 - 0.75) < 1e-3 ? "" : $" {court.x:0.00}";
                    }
                }
            }
        }
        Check("stand here: the friend is where he looks at the trigger, wherever he looked at the button", wrong == "", wrong);
        Check("stand here: at the button he looks somewhere else", old > 40, $"up to {old:0} degrees");
        Check("stand here: a trigger pulled while he still reads is no answer", early == "", early);
        Check("stand here: what it says there goes with him while he turns", lost == "", lost);
        Check("stand here: the table is before him, so a wall may be right behind him", tight == "", tight);
    }

    /// <summary>What was where in his room, seen from the table, stays so when the ends are changed.</summary>
    private static void OtherEnd()
    {
        double worst = 0, turned = 0, measured = 0;
        for (int i = 0; i < 400; i++)
        {
            bool isLeft = i % 2 == 0;
            float aside = Between(-180f, 180f);
            Rig(isLeft, aside, new Vector3(Between(-1f, 1f), 0f, Between(-1f, 1f)), out Vector3 rig, out Quaternion way);
            Vector3 now = new(Between(-1.5f, 1.5f), 0.1f, Between(-1.5f, 1.5f)); // He has walked since.
            Vector3 before = Axes(rig, way, false).Point(now), arrow = Axes(rig, way, false).Direction(Ahead);

            Quaternion across = StandSums.Turn(StandSums.Yaw(!isLeft) - aside);
            ToTable after = Axes(StandSums.Across(rig), across, true);
            worst = Math.Max(worst, (after.Point(now) - before).magnitude);
            turned = Math.Max(turned, (after.Direction(Ahead) - arrow).magnitude);
            Rig(!isLeft, aside, now, out Vector3 anew, out Quaternion again);
            measured = Math.Max(measured, (Axes(anew, again, true).Point(now) - before).magnitude);
        }
        Check("ends: his room goes to the other end as it is", worst < 1e-5 && turned < 1e-5, $"{worst * 1000:0.000} mm, {turned:0.00000}");
        Check("ends: measured again, it would have moved", measured > 0.5, $"{measured:0.00} m");
        Check("ends: twice is back again", Same(StandSums.Across(StandSums.Across(new Vector3(1f, 2f, 3f))), new Vector3(1f, 2f, 3f))
            && Same(StandSums.Across(StandSums.Spot(true)), StandSums.Spot(false)));
    }

    // ---------- The panel for somebody who is too far away ----------

    private static void TooFar()
    {
        float usual = float.MaxValue, reach = 0f, stays = 0f;
        bool isSeen = true, faces = true, comesAgain = true;
        int count = 0;
        foreach (Side end in Ends)
        {
            for (int i = 0; i < 4000; i++)
            {
                var eyes = new Vector3(Between(-4f, 4f), Between(0.5f, 1.1f), Between(-5f, 5f)); // Over the table's top.
                if (!StandArea.IsFar(TennisAxes.ToCourt(eyes), end, false))
                {
                    continue;
                }
                count++;
                foreach (bool isLeft in Both)
                {
                    TennisPanelLayout.Stand(end, isLeft, out Vector3 beside, out _, out _);
                    usual = Math.Min(usual, (beside - eyes).magnitude);
                    comesAgain &= TennisPanelLayout.IsOutOfReach(eyes, Between(-180f, 180f), beside);
                }
                float heading = Between(-180f, 180f);
                TennisPanelLayout.Bring(eyes, heading, out Vector3 panel, out float lean, out float turn);
                Vector3 there = panel - eyes, away = StandSums.Turn(turn) * StandTests.About(Right, lean) * Ahead;
                reach = Math.Max(reach, there.magnitude);
                isSeen &= Vector3.Dot(there.normalized, StandSums.Turn(heading) * StandTests.About(Right, 30f) * Ahead) > 0.93f;
                faces &= Vector3.Dot(there.normalized, away) > 0.99f;
                // He leans over to the button, looks around, and turns away.
                Vector3 leant = eyes + StandSums.Turn(heading) * new Vector3(Between(-0.15f, 0.15f), -0.05f, Between(-0.1f, 0.25f));
                stays += TennisPanelLayout.IsOutOfReach(leant, heading + Between(-35f, 35f), panel) ? 1 : 0;
                comesAgain &= TennisPanelLayout.IsOutOfReach(eyes, heading + 100f, panel) && TennisPanelLayout.IsOutOfReach(eyes, heading + 180f, panel)
                    && TennisPanelLayout.IsOutOfReach(eyes + StandSums.Turn(heading) * new Vector3(0f, 0f, -0.6f), heading, panel);
            }
        }
        Check("too far: beside the table nobody could press the button", usual > 1.4f && count > 500, $"{usual:0.00} m at least, {count} places");
        Check("too far: before him he can, without looking for it", reach < 0.65f && isSeen, $"{reach:0.00} m");
        Check("too far: it faces him", faces);
        Check("too far: it stays while he reaches for it, and comes again when he has gone or turned away", stays == 0 && comesAgain, $"{stays}");
    }

    // ---------- The button and its page ----------

    private static void TheButton()
    {
        PropertyInfo held = typeof(TennisStand).GetProperty("IsHeld", Any);
        FieldInfo isVr = typeof(TennisStand).GetField("_isVr", Any);
        TennisStand.FaceHead();
        bool isNothing = !TennisStand.IsTurning;
        held.SetValue(null, true);
        isVr.SetValue(null, true);
        int jumps = TennisStand.Jumps;
        TennisStand.FaceHead();
        bool isWaiting = TennisStand.IsTurning && TennisStand.Jumps == jumps;
        TennisStand.StopTurning();
        bool isStopped = !TennisStand.IsTurning && TennisStand.Jumps == jumps;
        TennisStand.FaceHead();
        TennisStand.Give();
        bool isGone = !TennisStand.IsTurning && !TennisStand.IsHeld;
        isVr.SetValue(null, false);
        Check("stand here: only for somebody who stands at the table", isNothing);
        Check("stand here: the button moves nobody, and Back ends it", isWaiting && isStopped);
        Check("stand here: leaving ends it, too", isGone);

        // Both can be reached in a match: after a time-out, and after the headset was off.
        bool hasButton = true;
        foreach (bool canFix in Both)
        {
            foreach (bool hasSaid in Both)
            {
                var f = new PageFacts { Game = GameKind.Points, Phase = HundoBuddy.Tennis.Phase.Paused, HasSeenCard = true, CanFix = canFix, HaveSaidReady = hasSaid };
                hasButton &= TennisPages.Has(TennisPages.Buttons(TennisPages.Choose(f), f), PanelButton.StandHere);
            }
        }
        Check("stand here: there is a button for it in a match, too", hasButton);
    }

    // ---------- What it takes from the game ----------

    private static void TheGame()
    {
        PropertyInfo locked = typeof(TennisStand).GetProperty("IsLocked", Any);
        FieldInfo isVr = typeof(TennisStand).GetField("_isVr", Any), isLeft = typeof(TennisHands).GetField("_isLeft", Any);
        var locker = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        bool IsNamed(bool isLocked, bool inVr)
        {
            locked.SetValue(null, isLocked);
            isVr.SetValue(null, inVr);
            GameObject target = locker;
            float distance = 1.2f;
            TennisStand.Target_Postfix(ref target, ref distance);
            return !ReferenceEquals(target, null) && distance == 1.2f;
        }
        Check("game: nothing at the end of the controller has a name while you play", !IsNamed(true, true));
        Check("game: but it has one in the menu, after the game, and on a monitor", IsNamed(false, true) && IsNamed(false, false) && IsNamed(true, false));

        object owner = new(), torch = new();
        bool Taken(int hand, bool isPlaying, bool isBatLeft)
        {
            locked.SetValue(null, isPlaying);
            isLeft.SetValue(null, isBatLeft);
            return VoiceButton.IsTaken(hand);
        }
        HandDesk.TakeBoth(owner);
        bool canTalk = !Taken(0, true, false) && !Taken(1, true, true), isBatQuiet = Taken(1, true, false) && Taken(0, true, true);
        bool isOthers = Taken(0, false, false) && Taken(1, false, false);
        HandDesk.Occupy(0, torch);
        bool isTorchQuiet = Taken(0, true, false);
        HandDesk.Vacate(0, torch);
        HandDesk.GiveBack(owner);
        locked.SetValue(null, false);
        isLeft.SetValue(null, false);
        isVr.SetValue(null, false);
        Check("voice: the hand without the bat still goes to the ear", canTalk);
        Check("voice: the one with the bat doesn't, nor one that holds something", isBatQuiet && isTorchQuiet);
        Check("voice: somebody who has passed out can't talk with either", isOthers);
    }

    /// <summary>Unity's own calls throw here. That is just right for what happens when something can't be hidden or shown again.</summary>
    private static void GivenBack()
    {
        T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
        object Field(Type type, string name, object of = null) => type.GetField(name, Any).GetValue(of);
        bool Throws(Action call)
        {
            try
            {
                call();
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
        var room = new TennisRoom();
        bool isBroken = Throws(() => Of(typeof(TennisRoom), "Add").Invoke(room, new object[] { New<GameObject>(), new List<Transform>() }));
        Check("given back: a thing that was hidden only halfway, too", isBroken && room.Count == 1);

        // A fabricator gets a new model for whatever a friend makes there, and that floated in the middle of the hall.
        GameObject built = New<GameObject>(), other = New<GameObject>();
        room = new TennisRoom();
        MethodInfo add = Of(typeof(TennisRoom), "Add");
        bool isNew = !room.Has(built), isLookedAt = true;
        for (int i = 0; i < 3; i++)
        {
            isLookedAt &= Throws(() => add.Invoke(room, new object[] { built, new List<Transform>() }));
        }
        Check("hidden: a known thing is looked through each time, for what is new on it", isLookedAt && room.Count == 1);
        Check("hidden: others can ask whether a thing is, as the name plate of a bed does", isNew && room.Has(built) && !room.Has(other));

        FieldInfo on = typeof(TennisQuiet).GetField("_on", Any);
        on.SetValue(null, QuietStep.HideShip | QuietStep.CullFar);
        TennisQuiet.Use(QuietStep.None, null, null); // The ship can't be shown here, but there is no camera to be missed.
        bool isKept = TennisQuiet.On == QuietStep.HideShip;
        on.SetValue(null, QuietStep.None);
        Check("given back: what couldn't be is noted for the next time, and the rest is", isKept);

        var things = (System.Collections.IList)Field(typeof(TennisRoom), "_things", Field(typeof(TennisHall), "Room"));
        FieldInfo hall = typeof(TennisHall).GetField("_hall", Any);
        hall.SetValue(null, New<TennisPiece>());
        ((HallFade)Field(typeof(TennisHall), "Blend")).Go(true, 0f);
        bool wasFull = TennisHall.IsFull;
        things.Add(null);
        isBroken = Throws(TennisHall.Clear);
        things.Clear();
        Check("given back: the hall is gone even then", wasFull && isBroken && !TennisHall.IsFull && hall.GetValue(null) == null);
    }

    // ---------- Sums ----------

    private static float Between(float low, float high) => low + (float)_random.NextDouble() * (high - low);

    /// <summary>The way over the ground, as a heading.</summary>
    private static float Degrees(Vector3 arrow) => (float)(Math.Atan2(arrow.x, arrow.z) * 180 / Math.PI);

    private static bool Same(Vector3 a, Vector3 b) => (a - b).magnitude < 1e-5f;
}
