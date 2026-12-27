using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The plain sums behind TennisStand, without the game. Places are metres in the ship's axes: x to starboard, y up, z to
/// the bow. The table stands across the ship, so a player on the port side ("left") looks along +x.
/// </summary>
internal static class StandSums
{
    /// <summary>The room's floor, and where your walking copy's origin is while it stands on it.</summary>
    internal const float Floor = -0.81f, StandInHeight = 0.75f;

    /// <summary>The height of your eyes when SteamVR doesn't know the real floor.</summary>
    internal const float UsualEyes = 1.50f;

    /// <summary>Eyes lower or higher than this over the floor are a mistake in SteamVR's room, not a person.</summary>
    internal const float LowestEyes = 0.7f, HighestEyes = 2.3f;

    // The middle of the table, and how far one can go along its ends: the same for both.
    private const float MiddleX = -0.05f, MiddleZ = -1.43f, LowZ = -3.2f, HighZ = 0.3f;

    // The walking copy's floor between the table and the wall, on either side.
    private const float LeftOut = -2.56f, LeftIn = -1.45f, RightIn = 1.35f, RightOut = 2.34f;

    // As far as the stick takes your head towards your own wall. The walls that you see are at -3.12 and 3.02.
    private const float LeftWall = -3.02f, RightWall = 2.92f;

    internal const float StickSpeed = 1.2f, StickEase = 0.1f, StickDead = 0.2f;

    private const float LevelHead = 0.34f; // The sine of 20 degrees.

    /// <summary>Whether somebody at this end stands on the port side.</summary>
    internal static bool IsLeft(Side end, bool areEndsChanged) => (end == Side.A) != areEndsChanged;

    /// <summary>The way from this side to the friend, in degrees.</summary>
    internal static float Yaw(bool isLeft) => isLeft ? 90f : 270f;

    /// <summary>Where the head is put, over the ground.</summary>
    internal static Vector3 Spot(bool isLeft) => new Vector3(isLeft ? -2.17f : 2.07f, 0f, MiddleZ);

    /// <summary>A turning about the vertical. Unity's own can't run in the tests.</summary>
    internal static Quaternion Turn(float yaw)
    {
        double half = yaw * Math.PI / 360;
        return new Quaternion(0f, (float)Math.Sin(half), 0f, (float)Math.Cos(half));
    }

    /// <summary>
    /// Which way a head looks over the ground, in degrees. Looking straight down has no such way, so then the top of the
    /// head counts: that is what points ahead.
    /// </summary>
    internal static float Heading(Quaternion head)
    {
        Vector3 ahead = head * new Vector3(0f, 0f, 1f);
        if (ahead.x * ahead.x + ahead.z * ahead.z < 0.1f)
        {
            ahead = head * new Vector3(0f, ahead.y > 0f ? -1f : 1f, 0f);
        }
        return (float)(Math.Atan2(ahead.x, ahead.z) * 180 / Math.PI);
    }

    /// <summary>
    /// How high the VR rig has to be so that the room's floor is your real floor.
    ///
    /// SteamVR measures the head from its zero, which SubmersedVR sets a second after the start, wherever the headset is
    /// then, even on a desk. So a low zero is fine as long as the head comes out at a person's height.
    /// </summary>
    /// <param name="zero">SteamVR's zero over the real floor. NaN when nobody knows.</param>
    /// <param name="head">The head over that zero.</param>
    /// <param name="table">The setting: how much higher you want the table.</param>
    internal static float Height(float zero, float head, float table)
    {
        float eyes = zero + head;
        bool isPerson = eyes >= LowestEyes && eyes <= HighestEyes;
        return Floor + (isPerson ? zero : UsualEyes - head) - table;
    }

    /// <summary>Where the rig has to be over the ground so that the head is at the spot. Its height is left alone.</summary>
    internal static Vector3 RigFor(Vector3 spot, Vector3 head, Quaternion rig, float height)
    {
        Vector3 from = rig * head;
        return new Vector3(spot.x - from.x, height, spot.z - from.z);
    }

    /// <summary>
    /// The same place at the other end: once around the middle of the table. So what is where in your real room, seen from
    /// the table, stays as it is when the ends are changed.
    /// </summary>
    internal static Vector3 Across(Vector3 place) => new Vector3(2f * MiddleX - place.x, place.y, 2f * MiddleZ - place.z);

    /// <summary>Whether a head looks straight ahead, whichever way that is, and not down at the panel to read it.</summary>
    internal static bool LooksAhead(Quaternion head) => Math.Abs((head * new Vector3(0f, 0f, 1f)).y) < LevelHead;

    /// <summary>The nearest place for your walking copy, on the floor.</summary>
    internal static Vector3 OnFloor(float x, float z, bool isLeft) => new Vector3(
        Clamp(x, isLeft ? LeftOut : RightIn, isLeft ? LeftIn : RightOut), StandInHeight, Clamp(z, LowZ, HighZ));

    /// <summary>The place to send, so that the avatar's eyes, which aren't above its origin, are where yours are.</summary>
    internal static Vector3 ToSend(Vector3 head, bool isLeft)
    {
        LeanSync.Offset(head.x, head.z, Yaw(isLeft), out float x, out float z);
        return OnFloor(x, z, isLeft);
    }

    /// <summary>The stick's speed: up to its top speed within a moment, and back as fast.</summary>
    /// <param name="stick">x to your right, y to the friend.</param>
    internal static Vector2 Ease(Vector2 speed, Vector2 stick, float seconds)
    {
        float push = (float)Math.Sqrt(stick.x * stick.x + stick.y * stick.y);
        float wanted = push < StickDead ? 0f : StickSpeed * Math.Min(1f, (push - StickDead) / (1f - StickDead)) / push;
        Vector2 change = stick * wanted - speed;
        float far = (float)Math.Sqrt(change.x * change.x + change.y * change.y);
        float most = StickSpeed / StickEase * seconds;
        return far <= most ? speed + change : speed + change * (most / far);
    }

    /// <summary>
    /// How far a stick step really goes. Never out of the area, but somebody who has walked out of it himself isn't
    /// pushed back: he only can't get any further with the stick.
    /// </summary>
    internal static Vector3 Step(Vector3 head, Vector3 step, bool isLeft) => new Vector3(
        Within(head.x, step.x, isLeft ? LeftWall : RightIn, isLeft ? LeftIn : RightWall), 0f, Within(head.z, step.z, LowZ, HighZ));

    private static float Within(float at, float step, float low, float high) => step < 0f
        ? Math.Min(0f, Math.Max(step, low - at))
        : Math.Max(0f, Math.Min(step, high - at));

    private static float Clamp(float value, float low, float high) => Math.Max(low, Math.Min(high, value));

    /// <summary>Whether the game may be left without its buttons in this frame. All of it has to be true.</summary>
    /// <param name="isDrawing">The table is drawn, so somebody still watches the button that opens the menu.</param>
    internal static bool MayLock(bool isHeld, bool isPaused, bool isWindowOpen, bool isDrawing) =>
        isHeld && !isPaused && !isWindowOpen && isDrawing;
}

/// <summary>
/// "Stand here", in two steps: the button on the panel, and then the trigger.
///
/// Whoever presses the button looks at the panel, far to his side, and has a finger on it. So neither the head nor the
/// hands say at that moment which way he wants to play. He turns there in his own time and says it with the trigger.
/// </summary>
internal sealed class NewPlace
{
    private bool _isArmed, _isDone;

    /// <summary>From the button until the trigger has done it and was let go again. Until then it means nothing else.</summary>
    public bool IsOpen { get; private set; }

    public void Ask()
    {
        IsOpen = true;
        _isArmed = _isDone = false; // A trigger that is held already means something else.
    }

    public void Drop() => IsOpen = false;

    /// <summary>Once a picture while it is open.</summary>
    /// <param name="mayCount">False while he reads the panel, or the game has its buttons. Then he has to pull again.</param>
    /// <returns>True in the one picture in which the place has to be measured.</returns>
    public bool Step(bool isPulled, bool mayCount)
    {
        if (!isPulled)
        {
            _isArmed = true;
            IsOpen &= !_isDone;
            return false;
        }
        bool isNow = IsOpen && _isArmed && !_isDone && mayCount;
        _isArmed = false;
        _isDone |= isNow;
        return isNow;
    }
}

/// <summary>
/// Y or B held for the game's menu.
///
/// B also closes that menu. So a button only counts when all of them were let go after the game's buttons were locked:
/// otherwise the B that closes the menu would open it again.
/// </summary>
internal sealed class MenuHold
{
    private const double LongestFrame = 0.1; // Seconds. A longer frame is a hitch, and isn't holding a button.

    private bool _isArmed, _isStale;
    private double _held;

    /// <summary>From 0 to 1, for the ring on the panel. Never 1: whoever has held it long enough hears of it from Step.</summary>
    public float Share { get; private set; }

    /// <summary>The last time it was SteamVR's own menu button, and not Y or B.</summary>
    public bool WasPressed { get; private set; }

    /// <summary>Once a frame.</summary>
    /// <param name="isHeld">Y or B.</param>
    /// <param name="isPressed">SteamVR's own menu button, which needs no holding.</param>
    /// <param name="mayOpen">False while the game has its buttons: then it opens its menu itself.</param>
    /// <param name="isTight">A hand holds something tight, and presses Y or B without meaning it. It has to let go of them first.</param>
    /// <returns>True in the one frame in which the menu has to open.</returns>
    public bool Step(bool isHeld, bool isPressed, bool mayOpen, double seconds, bool isTight = false)
    {
        bool opens = false;
        _isStale = isHeld && (isTight || _isStale);
        isHeld &= !_isStale;
        if (!mayOpen)
        {
            _isArmed = false;
            _held = 0;
        }
        else if (!isHeld && !isPressed)
        {
            _isArmed = true;
            _held = 0;
        }
        else if (_isArmed)
        {
            _held += Math.Min(seconds, LongestFrame);
            opens = isPressed || _held >= TennisNumbers.MenuHold;
            if (opens)
            {
                _isArmed = false;
                _held = 0;
                WasPressed = isPressed;
            }
        }
        Share = (float)Math.Min(1.0, _held / TennisNumbers.MenuHold);
        return opens;
    }
}

/// <summary>The way from the axes of the VR rig, in which SteamVR says where everything is, to those of the table.</summary>
internal readonly struct ToTable
{
    private readonly Vector3 _place;
    private readonly Quaternion _way;

    /// <summary>All four in the ship's axes. The ship's own place in the world isn't needed, so its movement can't get in.</summary>
    public ToTable(Vector3 rig, Quaternion rigWay, Vector3 table, Quaternion tableWay)
    {
        Quaternion back = BatGrip.Back(tableWay);
        _place = back * (rig - table);
        _way = back * rigWay;
    }

    public Vector3 Point(Vector3 place) => _place + _way * place;

    public Vector3 Direction(Vector3 arrow) => _way * arrow;

    public Quaternion Turn(Quaternion way) => _way * way;
}
