using UnityEngine;

namespace HundoBuddy;

/// <summary>Why you no longer hang on to something.</summary>
internal enum HangEnd
{
    None,
    Opened,  // Your own hand.
    Taken,   // A menu, a cutscene, a creature, death.
    Gone,    // It docked, was destroyed, or nobody drives it any more.
    HeldUp,  // Something solid is in the way.
    Torn,    // Too far from your place.
    Swung,   // It turned too fast.
    Hurt,
    Air,
    Surface,
}

/// <summary>
/// The sums behind being carried along, without any game objects, so they can be tested.
///
/// They only ever say how fast you should swim in the next step of the physics. So walls and the ground stop you as
/// always. There is a limit to how quickly that speed changes, which is what makes setting off and stopping soft.
/// </summary>
internal static class HangRules
{
    // Not constants, so they can be tried out while the game runs. Metres and seconds.
    internal static float CloseIn = 0.12f;      // A small gap to your place closes in about this time.
    internal static float Gentle = 16f, Hardest = 45f;
    internal static float LongAt = 0.25f, LongestAt = 1.3f; // The pull grows from gentle to hardest between these gaps.
    // The same, up and down on a jumping suit.
    internal static float KneesGentle = 10f, KneesHardest = 24f, KneesDeep = 1.4f, KneesCloseIn = 0.3f;
    internal static float LandsWithin = 1.2f;   // How far you go down at most when it lands, however fast it fell.
    internal static float LiftsWith = 5f;       // Should you be further down, it lifts you up again no faster than this.
    internal static float Fastest = 20f;        // Faster, nobody can hold on.
    internal static float FastestSuit = 40f;    // On a suit you sit. It drops into the deep at 32 m/s, and nobody wants to be left behind there.
    internal static float FastestSwing = 6f;    // How fast its turning alone may carry your place around.
    internal static float FastestBow = 9f;      // The same on a ship. The bow of a Cyclops that turns goes 6 m/s sideways.
    internal static float Furthest = 1.6f;      // From your place. An arm is not longer than that.
    internal static float Coast = 8f;           // After letting go, you slow down no harder than this.
    internal static float AsideSpeed = 3.5f;    // How fast you get out of the way of a hull after letting go,
    internal static float AsideAfter = 0.4f, AsideGrows = 0.4f; // but not at once: you may want to take hold again.
    internal static float SurfaceNear = 1.5f;   // Metres below the surface. There you get out of its way to the side, not upwards.
    internal static float LastAir = 10f;        // Seconds.
    internal static float SurfaceBrake = 30f;   // Something that shoots up out of the water doesn't throw you into the air.
    internal static float HighestHop = 2.5f;    // A Seamoth hops when it comes up. Up to this height above the water,
    internal static float HopFor = 1.5f;        // and for this long, you stay in the water next to it and keep hold.

    private const float Brake = 10f; // Closes a gap no faster than this could stop again, so you don't overshoot.

    /// <summary>Your speed after this step.</summary>
    /// <param name="spot">How fast your place moves.</param>
    /// <param name="gap">From you to your place.</param>
    /// <param name="soft">Give way up and down, as knees do.</param>
    public static Vector3 Follow(Vector3 mine, Vector3 spot, Vector3 gap, bool soft, float time)
    {
        if (!soft)
        {
            return mine + Change(mine, spot, gap, CloseIn, Strength(gap.magnitude), time);
        }
        Vector3 up = Vector3.up;
        Vector3 change = Change(Flat(mine), Flat(spot), Flat(gap), CloseIn, Strength(Flat(gap).magnitude), time);
        float knees = Mathf.Max(Mathf.Lerp(KneesGentle, KneesHardest, Mathf.Abs(gap.y) / KneesDeep), Landing(spot.y - mine.y, gap.y));
        Vector3 next = mine + change + Change(up * mine.y, up * spot.y, up * gap.y, KneesCloseIn, knees, time);
        // How fast it goes is only known a moment later, where it is at once. And it is under you, so you can't go lower.
        next.y = Mathf.Max(next.y, Mathf.Min((gap.y - LandsWithin) / time, Mathf.Max(0f, spot.y) + LiftsWith));
        return next;
    }

    /// <summary>
    /// How hard your knees have to brake, so that you stop above the suit and don't fall on through it. For what a jump
    /// does, they are strong enough anyway.
    /// </summary>
    /// <param name="sinking">How fast you go down, seen from your place.</param>
    /// <param name="below">How far below your place you are already.</param>
    internal static float Landing(float sinking, float below) =>
        sinking > 0f ? sinking * sinking / (2f * Mathf.Max(LandsWithin - Mathf.Max(0f, below), 0.1f)) : 0f;

    private static Vector3 Change(Vector3 mine, Vector3 spot, Vector3 gap, float closeIn, float most, float time)
    {
        float size = gap.magnitude;
        Vector3 closing = size > 0.0001f ? gap / size * Mathf.Min(size / closeIn, Mathf.Sqrt(2f * Brake * size)) : Vector3.zero;
        return Vector3.ClampMagnitude(spot + closing - mine, most * time);
    }

    /// <summary>How quickly your speed may change: more, the further you are from your place.</summary>
    internal static float Strength(float gap) => Mathf.Lerp(Gentle, Hardest, (gap - LongAt) / (LongestAt - LongAt));

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    /// <summary>
    /// Where your body goes from the point your hand holds. You hang there as your arm does, so moving your arm moves you.
    /// When the hull turns towards you, it pushes you ahead of itself instead of going through you.
    /// </summary>
    /// <param name="arm">From your hand to you, as you really hold it.</param>
    /// <param name="outward">Away from the hull, where your hand is.</param>
    /// <param name="room">How much space you need between you and the hull.</param>
    public static Vector3 FromHand(Vector3 arm, Vector3 outward, float room)
    {
        float near = Vector3.Dot(arm, outward);
        return near < room ? arm + outward * (room - near) : arm;
    }

    /// <summary>How fast you may go up, so that you stop at the surface.</summary>
    /// <param name="room">From you up to where your eyes may be at most.</param>
    public static float Rise(float speed, float room) => Mathf.Min(speed, Mathf.Sqrt(2f * SurfaceBrake * Mathf.Max(0f, room)));

    /// <summary>
    /// How strongly the water may slow you down after you let go. The game would stop you within half a second from the
    /// speed of a ship, and in a headset that feels like running into something.
    /// </summary>
    public static float CoastDrag(float drag, float speed) => speed * drag > Coast ? Coast / speed : drag;

    /// <summary>Whether that is over, because the water alone is as gentle.</summary>
    public static bool HasCoasted(float drag, float speed) => speed * drag <= Coast;

    /// <summary>
    /// Your speed after this step while a hull comes at you from behind, because you let go in front of its widest part.
    /// You keep up with it and drift away to the side, until it can pass you.
    /// </summary>
    /// <param name="its">How fast it goes where you are.</param>
    /// <param name="off">From its middle to you.</param>
    /// <param name="since">Seconds since you let go.</param>
    /// <param name="room">From you up to the surface.</param>
    public static Vector3 StepAside(Vector3 mine, Vector3 its, Vector3 off, float since, float room, float time)
    {
        float aside = AsideSpeed * Mathf.Clamp01((since - AsideAfter) / AsideGrows);
        return mine + Vector3.ClampMagnitude(its + Aside(off, its, room) * aside - mine, Gentle * time);
    }

    /// <summary>The way from the middle of something to you, across the way it goes. Not upwards close to the surface.</summary>
    internal static Vector3 Aside(Vector3 off, Vector3 its, float room)
    {
        float size = its.sqrMagnitude;
        Vector3 across = size > 0.0001f ? off - its * (Vector3.Dot(off, its) / size) : off;
        bool canRise = room > SurfaceNear; // Otherwise you would be stuck up there, and the tower would still run into you.
        if (!canRise && across.y > 0f)
        {
            across.y = 0f;
        }
        if (across.sqrMagnitude > 0.01f)
        {
            return across.normalized;
        }
        var side = new Vector3(its.z, 0f, -its.x);
        return canRise || side.sqrMagnitude < 0.0001f ? Vector3.up : side.normalized;
    }

    /// <summary>What ends it, from what can be told in numbers. None while all is well.</summary>
    /// <param name="swing">How fast your place goes only because the thing turns.</param>
    /// <param name="over">How far your place is above the water.</param>
    /// <param name="air">Seconds of air left. Infinite when you don't need any.</param>
    public static HangEnd Why(float gap, float speed, float swing, float over, float air, HangKind kind)
    {
        if (air <= LastAir)
        {
            return HangEnd.Air;
        }
        if (over > 1f)
        {
            return HangEnd.Surface;
        }
        if (swing > (kind == HangKind.Hull ? FastestBow : FastestSwing))
        {
            return HangEnd.Swung;
        }
        return gap > Furthest || speed > (kind == HangKind.Prawn ? FastestSuit : Fastest) ? HangEnd.Torn : HangEnd.None;
    }

    /// <summary>
    /// Whether a reason has to last a moment first. Things jolt now and then, and nobody loses their grip over that. But
    /// when something has put you or it somewhere else, nothing may pull you there.
    /// </summary>
    public static bool MayPass(HangEnd why, float gap, float over) =>
        why == HangEnd.Swung || (why == HangEnd.Surface && over < HighestHop) || (why == HangEnd.Torn && gap < 2f * Furthest);

    /// <summary>How long it has to last.</summary>
    public static float Patience(HangEnd why) => why == HangEnd.Surface ? HopFor : 0.25f;
}

/// <summary>
/// How something moves that you hold on to, from where it was drawn frame by frame.
///
/// The game places a friend's ship or vehicle once per frame, but moves you in the steps of its physics. There are none,
/// one or two of those in a frame, and each is shown a step later. Swimming after the place where the ship is now would
/// be wrong by a different amount each time: up to 25 cm at full speed, back and forth, and the hull would tremble under
/// your hand. So this says where a point of it will be drawn at any moment close to now.
/// </summary>
internal sealed class HangMotion
{
    private const float Settle = 0.05f; // Seconds.
    private const float Fastest = 45f;  // Metres a second. Beyond that, it was put somewhere else.

    private Vector3 _position;
    private float _at;
    private bool _known;

    /// <summary>In metres and radians a second.</summary>
    public Vector3 Speed { get; private set; }
    public Vector3 Spin { get; private set; }
    public Quaternion Rotation { get; private set; } = Quaternion.identity;

    /// <summary>It has been watched for long enough to say how fast it goes.</summary>
    public bool Sure { get; private set; }

    /// <summary>How far it was moved at once since the last time, when something put it somewhere else. Zero normally.</summary>
    public Vector3 Jump { get; private set; }

    /// <summary>Called once per frame, when it is where it will be drawn.</summary>
    public void See(Vector3 position, Quaternion rotation, float now)
    {
        float time = now - _at;
        if (_known && time < 0.0001f)
        {
            return; // Paused.
        }
        Jump = Vector3.zero;
        if (_known && time < 0.5f)
        {
            Vector3 speed = (position - _position) / time;
            if (speed.sqrMagnitude > Fastest * Fastest)
            {
                Jump = position - _position - Speed * time;
            }
            else
            {
                float share = Sure ? 1f - Mathf.Exp(-time / Settle) : 1f;
                Speed = Vector3.Lerp(Speed, speed, share);
                Spin = Vector3.Lerp(Spin, Turn(Rotation, rotation) / time, share);
                Sure = true;
            }
        }
        _known = true;
        _position = position;
        Rotation = rotation;
        _at = now;
    }

    /// <summary>Where a point in its axes will be drawn at this moment.</summary>
    public Vector3 At(Vector3 place, float when)
    {
        Vector3 arm = Rotation * place;
        return _position + arm + (Speed + Vector3.Cross(Spin, arm)) * (when - _at);
    }

    /// <summary>How fast a point in its axes goes.</summary>
    public Vector3 SpeedAt(Vector3 place) => Speed + SwingAt(place);

    /// <summary>The part of that which only comes from turning.</summary>
    public Vector3 SwingAt(Vector3 place) => Vector3.Cross(Spin, Rotation * place);

    /// <summary>The turn from one rotation to the other, as an axis times an angle in radians.</summary>
    internal static Vector3 Turn(Quaternion from, Quaternion to)
    {
        Quaternion turn = to * new Quaternion(-from.x, -from.y, -from.z, from.w);
        var axis = new Vector3(turn.x, turn.y, turn.z);
        float size = axis.magnitude;
        if (size < 1e-7f)
        {
            return Vector3.zero;
        }
        float angle = 2f * Mathf.Atan2(size, Mathf.Abs(turn.w));
        return axis * ((turn.w < 0f ? -angle : angle) / size);
    }
}

/// <summary>The places on a Prawn Suit where a rider fits, in the suit's axes. It looks towards +z.</summary>
internal static class PrawnSeats
{
    internal readonly struct Seat
    {
        /// <summary>Where the hand holds on, and where the rider's eyes are: an arm behind it.</summary>
        public readonly Vector3 Handle, Eyes;

        /// <summary>0 for the right shoulder, 1 for the left one, 2 for the back.</summary>
        public readonly int Number;

        public Seat(int number, Vector3 handle, Vector3 eyes)
        {
            Number = number;
            Handle = handle;
            Eyes = eyes;
        }
    }

    // On the bare shell. Not constants, so they can be tried out while the game runs.
    internal static Vector3 ShoulderHandle = new(0.72f, 1.8f, -0.6f), ShoulderEyes = new(0.95f, 2.4f, -1.05f);
    internal static Vector3 BackHandle = new(0f, 1.62f, -1.3f), BackEyes = new(0f, 2.25f, -1.9f);

    // The handles on the shoulders are that much further ahead, and the rider with them. Without them, the hand would be
    // right beside the face there.
    internal static Vector3 HandleAhead = new(0f, 0f, 0.22f);

    private const float Middle = 0.4f; // Half the width of the back.

    /// <summary>The number of the seat for a hand that took hold here.</summary>
    internal static int NumberFor(Vector3 hand) => Mathf.Abs(hand.x) < Middle && hand.z < 0f ? 2 : hand.x < 0f ? 1 : 0;

    /// <param name="hasHandle">Whether the yellow handle of this seat is there, see GrabHandles. Then the hand is on it.</param>
    internal static Seat Of(int number, bool hasHandle)
    {
        Vector3 hold = number == 2 ? BackHandle : Mirrored(ShoulderHandle, number == 0 ? 1f : -1f);
        Vector3 eyes = number == 2 ? BackEyes : Mirrored(hasHandle ? ShoulderEyes + HandleAhead : ShoulderEyes, number == 0 ? 1f : -1f);
        return new Seat(number, hasHandle ? HandleRules.Suit[number].Middle : hold, eyes);
    }

    private static Vector3 Mirrored(Vector3 place, float side) => new(place.x * side, place.y, place.z);

    /// <summary>
    /// The way the suit faces, level. A suit leans when it lands or walks uphill, and your place would swing with it.
    /// </summary>
    internal static Quaternion Level(Quaternion suit)
    {
        Vector3 ahead = suit * Vector3.forward;
        float half = 0.5f * Mathf.Atan2(ahead.x, ahead.z);
        return new Quaternion(0f, Mathf.Sin(half), 0f, Mathf.Cos(half));
    }
}
