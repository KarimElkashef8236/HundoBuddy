using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Halls;

/// <summary>
/// What a guest may ask of the place that you stand at. All of it is TennisStand's: it holds you in the ship, takes the
/// game's buttons and gives them back on every way out. Only what the tennis doesn't need is new.
/// </summary>
internal static class HallStand
{
    /// <summary>You are held at the table, and still are while a menu is open.</summary>
    public static bool IsHeld => TennisStand.IsHeld && TennisStand.HasGuest;

    /// <summary>The controllers belong to the hall right now.</summary>
    public static bool IsLocked => IsHeld && TennisStand.IsLocked;

    /// <summary>Goes up whenever you are put somewhere else.</summary>
    public static int Jumps => TennisStand.Jumps;

    /// <summary>Setting it frees the game's buttons without leaving.</summary>
    public static bool IsPaused
    {
        get => IsHeld && TennisStand.IsPaused;
        set
        {
            if (IsHeld)
            {
                TennisStand.IsPaused = value;
            }
        }
    }

    /// <summary>
    /// Puts you there in a blink. False, and nothing has changed, when that isn't possible now: a window is open, a
    /// controller is missing, somebody plays table tennis here, or the guest has failed too often. Whoever is at a table may
    /// lose it at any time, so look at <see cref="IsHeld"/> every frame.
    /// </summary>
    public static bool Take(SubRoot ship, IStandPlan plan, IHallGuest guest) =>
        TennisHub.MayVisit && HallHands.Resolve() && TennisStand.Take(ship, plan, guest);

    /// <summary>Everything back as it was. Safe at any time.</summary>
    public static void Give()
    {
        if (TennisStand.HasGuest)
        {
            TennisStand.Give();
        }
    }

    /// <summary>The setting for the height of the table, in metres, within the limits of the plan.</summary>
    public static void SetHeight(float metres) => TennisStand.SetGuestHeight(metres);

    /// <summary>
    /// Your head to a place, looking that way, in one blink. Standing, that is the way you look now; seated, it is your
    /// room's ahead, because a chair doesn't turn.
    /// </summary>
    /// <param name="spot">x and z in the ship. Never outside the room that stands around you, whatever is asked for.</param>
    /// <param name="yaw">Degrees round the upright, in the ship.</param>
    /// <param name="byHead">The way that your head looks counts, not your room's ahead.</param>
    public static void MoveTo(Vector2 spot, float yaw, bool byHead) => TennisStand.MoveTo(HallRoom.Inside(spot), yaw, byHead);

    /// <summary>Round your head, in a blink.</summary>
    public static void TurnBy(float degrees) => TennisStand.TurnBy(degrees);

    /// <summary>
    /// Your eyes so high over the cloth, in a blink, however tall you are. Null: your real height over the real floor. It
    /// is measured once, so bending and standing up still work.
    /// </summary>
    /// <param name="cloth">The height of the cloth in the ship.</param>
    public static void SetEyes(float? overCloth, float cloth) => TennisStand.SetEyes(overCloth is float over ? cloth + over : float.NaN);

    /// <summary>A little higher or lower than now, in a blink. Kept until <see cref="SetEyes"/>.</summary>
    public static void Lean(float metres) => TennisStand.Lean(metres);

    /// <summary>To the nearest place that is inside the ship's own room, in a blink. Before the ship is shown again.</summary>
    public static void ComeHome() => TennisStand.ComeHome();

    /// <summary>One step of the stick of this picture. x to your right, y the way you look. Before the hands are read.</summary>
    public static void Walk(Vector2 stick, float seconds) => TennisStand.WalkRound(stick, seconds);

    /// <summary>"Stand here": turn, look ahead and pull the trigger, and that way is ahead from then on. See TennisStand.TakePlace.</summary>
    public static void FaceHead() => TennisStand.FaceHead();

    /// <summary>It waits for that trigger, which means nothing else until then.</summary>
    public static bool IsTurning => IsHeld && TennisStand.IsTurning;

    /// <summary>He has thought better of it.</summary>
    public static void StopTurning() => TennisStand.StopTurning();

    /// <summary>The game's own menu, without leaving the table.</summary>
    public static void OpenMenu() => TennisStand.OpenMenu();

    /// <summary>Your eyes in the axes of the plan's root. False without VR or while something else has the view.</summary>
    public static bool TryEyes(out Vector3 place, out Quaternion way) => TennisStand.TryEyes(out place, out way);

    /// <summary>From a controller's place in your room to the axes of the plan's root.</summary>
    public static bool TryToTable(out ToTable way) => TennisStand.TryToTable(out way);

    /// <summary>How high your eyes are over the real floor. Below 1.35 m you sit. NaN when nobody knows.</summary>
    public static float EyesOverFloor => TennisStand.EyesOverFloor;
}
