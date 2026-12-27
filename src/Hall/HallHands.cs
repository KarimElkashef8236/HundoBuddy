using System;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>What the pool reads from a controller besides what the tennis does. 0 is the left hand.</summary>
internal static class HallHands
{
    /// <summary>One controller for the moment in which the picture is seen, in the axes of your room.</summary>
    internal struct Reading
    {
        public Vector3 Place, Speed;
        /// <summary>Where it was measured, not carried ahead to the picture.</summary>
        public Vector3 Measured;
        public Quaternion Way;
        public bool IsSeen, Trigger, Grip;
        public Vector2 Stick;
        /// <summary>X on the left controller, A on the right one, and Y or B.</summary>
        public bool Lower, Upper;
    }

    /// <summary>How each hand holds its controller, as SteamVR says it, or as most do.</summary>
    private static readonly BatGrip[] Fists = { BatGrip.Start(true), BatGrip.Start(false) };
    private static bool _areFistsKnown;

    /// <summary>
    /// All buttons are found. The lower ones may be missing: then the panel has buttons for what they do. Asked again each
    /// time somebody takes a cue, because SteamVR may still be loading the first time.
    /// </summary>
    public static bool Resolve()
    {
        if (Instead != null)
        {
            return true;
        }
        if (!TennisSteam.Ready())
        {
            return false;
        }
        if (!_areFistsKnown)
        {
            _areFistsKnown = true;
            FindFist(0);
            FindFist(1);
        }
        return true;
    }

    private static void FindFist(int hand)
    {
        try
        {
            if (TennisSteam.TryFist(hand == 0, out Vector3 fist, out Vector3 thumb))
            {
                BatGrip.TryFrom(fist, thumb, hand == 0, out Fists[hand]);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hall-fist", $"SteamVR couldn't be asked how a hand holds this controller. {e}");
        }
    }

    public static bool HasLowerButtons => TennisSteam.X != null && TennisSteam.A != null;

    /// <summary>Which hand has the cue. The other one may still go to the ear for the radio.</summary>
    public static bool IsCueLeft
    {
        get => TennisHands.IsLeft;
        set => TennisHands.Hold(value);
    }

    public static void Read(int hand, out Reading reading)
    {
        if (Instead != null)
        {
            reading = Instead(hand);
            return;
        }
        TennisSteam.Controller one = TennisSteam.Hands[hand];
        reading = default;
        reading.Way.w = 1f;
        if (one.Place == null)
        {
            return;
        }
        TennisHands.Look(one, out reading.Place, out reading.Way, out reading.Speed, out _);
        if (one.Ahead == null || !one.Ahead(0f, out reading.Measured, out _, out _, out _))
        {
            reading.Measured = reading.Place;
        }
        reading.IsSeen = one.IsTracked;
        // A controller that isn't seen keeps its last buttons, and one that lies on the table mustn't do anything.
        reading.Trigger = reading.IsSeen && Is(one.Trigger);
        reading.Grip = reading.IsSeen && HelmWheelInput.Ready() && HelmWheelInput.Closed(hand);
        reading.Stick = reading.IsSeen && one.Stick != null ? one.Stick() : Vector2.zero;
        reading.Lower = reading.IsSeen && Is(hand == 0 ? TennisSteam.X : TennisSteam.A);
        reading.Upper = reading.IsSeen && Is(hand == 0 ? TennisSteam.Y : TennisSteam.B);
    }

    private static bool Is(Func<bool> button) => button != null && button();

    /// <summary>
    /// Where the fist is on a controller, which way a stick in it points, and where the palm and a stretched finger are. All
    /// in the axes of the controller, so they don't change while you play.
    /// </summary>
    /// <param name="along">From the little finger to the thumb, one metre long.</param>
    public static void Fist(int hand, out Vector3 fist, out Vector3 along, out Vector3 palm, out Vector3 fingerTip)
    {
        bool isLeft = hand == 0;
        fist = Fists[hand].Handle;
        along = Fists[hand].Way * new Vector3(0f, 1f, 0f);
        // The open hand is where the tennis draws its free one: see TennisHands.ReadPalm.
        BatGrip open = BatGrip.Start(isLeft);
        Vector3 up = BatGrip.Palm(isLeft), thumb = open.Way * new Vector3(0f, 1f, 0f), tip = TennisNumbers.FingerTip;
        palm = open.Handle - up * TennisNumbers.PalmBehind;
        fingerTip = palm + TennisHands.OpenHand(up, thumb, isLeft) * new Vector3(isLeft ? -tip.x : tip.x, tip.y, tip.z);
    }

    /// <summary>
    /// Y or B was held long enough. True for one frame, and then it is the guest who brings his panel or opens the game's
    /// menu. SteamVR's own menu button isn't meant: that one has opened the menu already.
    /// </summary>
    public static bool IsCalled => TennisStand.IsLocked && TennisHands.MenuDown && !TennisHands.IsMenuButton;

    /// <summary>For the tests: other readings instead of SteamVR's. With them the pool can be played on a monitor, too.</summary>
    internal static Func<int, Reading> Instead;
}
