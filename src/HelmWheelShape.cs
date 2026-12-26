using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>Where a palm is, seen from the Cyclops's wheel. See <see cref="HelmWheelShape.Place"/>.</summary>
internal struct RimPlace
{
    public float Across; // Metres to the pilot's left of the wheel's middle.
    public float Up;     // Metres towards the top of the wheel, along its face.
    public float Reach;  // Metres short of the wheel's face, on the way back to the pilot's shoulders.
}

/// <summary>
/// The Cyclops's steering wheel in numbers, and the sums that turn a hand's place into steering.
///
/// All of it is in the ship's own axes (the bow is -z, up is +y, so the pilot's left is +x), because the ship turns and
/// tilts while you hold the wheel. The numbers were measured from the wheel as the game loads it. The rim is open at the
/// bottom and flatter at the top. It is some 80 cm from your eyes, which is further than most people reach while
/// sitting up. So a hand counts for the place on the wheel it is reaching towards: its place is carried on, along the
/// line from the shoulders, until it meets the wheel. That also keeps pulling and turning apart. Pulling a hand
/// straight back doesn't turn the wheel, and turning it in the wheel's own plane neither pulls nor pushes.
///
/// Angles are in degrees, 0 at the pilot's left (nine o'clock) and 90 at the top, so turning right makes them grow.
/// Plain sums without calls into Unity, so they can be tested without the game.
/// </summary>
internal static class HelmWheelShape
{
    /// <summary>The middle of the rim, in the ship's axes.</summary>
    public static readonly Vector3 Centre = new(-0.051f, 0.625f, -24.274f);
    /// <summary>What the wheel turns around. Points up and towards the pilot.</summary>
    public static readonly Vector3 Axis = new(0f, 0.573576f, 0.819152f);
    /// <summary>From the middle to the top of the rim.</summary>
    public static readonly Vector3 TopWay = new(0f, 0.819152f, -0.573576f);
    /// <summary>From the wheel back to the pilot's shoulders: the way an arm pulls.</summary>
    public static readonly Vector3 PullWay = new(0f, 0.25f, 0.968246f);

    /// <summary>How far the game's wheel turns to each side.</summary>
    public const float FullTurn = 55f;
    /// <summary>The rim, seen from the wheel bone: this far along the bone's own y axis.</summary>
    public const float RimHeight = -0.139f;

    private const float FirstSpot = -35f, LastSpot = 215f; // The ends of the rim. Below them it is open.
    private const float StraightAhead = 4f;                // This much turn steers nothing.
    private const float FullLift = 0.08f;                  // Metres of pulling from "nothing" to "full".
    private const float OverTheMiddle = 0.08f;             // Closer to the middle than this, a hand has no clear angle.
    private const float MostTwist = 70f;                   // From the real hand to the game's own pose on the rim.
    private const float HalfAPalm = 0.04f;                 // From the middle of the rim's tube to the middle of the palm.
    private const float KneeHigh = 0.12f;                  // This far below the middle, a hand may rest on a knee.
    private const float PlugHeight = -0.243f;              // Of the game's wrist poses, along the wheel bone's y axis.
    internal static readonly Vector3 Hub = new(-0.051f, 0.545f, -24.388f); // The wheel bone.

    /// <summary>Takes a place in the ship's axes apart into "where on the wheel" and "how far short of it".</summary>
    public static RimPlace Place(Vector3 inShip)
    {
        Vector3 from = inShip - Centre;
        float reach = Vector3.Dot(from, Axis) / Vector3.Dot(PullWay, Axis);
        return new RimPlace { Across = from.x, Up = Vector3.Dot(from - PullWay * reach, TopWay), Reach = reach };
    }

    public static float FromMiddle(RimPlace place) => Length(place.Across, place.Up);

    /// <summary>False when the hand is over the middle, where a small movement would be a big turn.</summary>
    public static bool HasAngle(RimPlace place) => FromMiddle(place) >= OverTheMiddle;

    public static float Angle(float across, float up) => (float)(Math.Atan2(up, across) * 180.0 / Math.PI);

    /// <summary>The place on the rim nearest to an angle on the wheel, whichever way that angle is written.</summary>
    public static float Spot(float angle)
    {
        float turned = Mathf.Repeat(angle + 90f, 360f) - 90f; // From straight down, all the way round.
        return Mathf.Clamp(turned, FirstSpot, LastSpot);
    }

    /// <summary>From the middle to the middle of the rim's tube: 27 cm at the sides, 20 cm at the top.</summary>
    public static float Radius(float spot)
    {
        float fromSide = (spot <= 90f ? spot : 180f - spot) - 12f;
        float share = fromSide / 78f;
        return 0.268f - 0.068f * share * share;
    }

    /// <summary>How far a hand is from a spot on the rim, not counting how far short of the wheel it is.</summary>
    /// <param name="turned">How far the wheel is turned, which takes the spot along.</param>
    public static float Miss(RimPlace place, float spot, float turned)
    {
        double at = (spot + turned) * Math.PI / 180.0;
        float radius = Radius(spot);
        return Length(place.Across - radius * (float)Math.Cos(at), place.Up - radius * (float)Math.Sin(at));
    }

    /// <summary>
    /// Whether a hand that closes here takes hold of the wheel. It may be well short of it, but less so further down: the
    /// line from the lower ends of the rim to the shoulders goes right over a seated player's knees and lap, where the
    /// hands rest and the grips are for rising and diving.
    /// </summary>
    public static bool Near(RimPlace place, float turned)
    {
        float low = Mathf.Clamp01(-place.Up / KneeHigh);
        if (place.Reach < -0.15f || place.Reach > Mathf.Lerp(0.32f, 0.12f, low) || !HasAngle(place))
        {
            return false;
        }
        return Miss(place, Spot(Angle(place.Across, place.Up) - turned), turned) <= Mathf.Lerp(0.16f, 0.08f, low);
    }

    /// <summary>Whether a hand got from one place to the other faster than an arm can move.</summary>
    public static bool Jumped(Vector3 from, Vector3 to, float fastest, float seconds) =>
        seconds > 0f && (to - from).sqrMagnitude > fastest * fastest * seconds * seconds;

    /// <summary>Whether a holding hand is so far from its spot that it can't be holding it any more.</summary>
    public static bool Lost(RimPlace place, float spot, float turned) =>
        place.Reach < -0.35f || place.Reach > 0.6f || Miss(place, spot, turned) > 0.42f;

    /// <summary>-1 (left) to 1 (right), the way the game steers.</summary>
    public static float Steer(float turned) => Ramp(turned, StraightAhead, FullTurn - StraightAhead);

    /// <summary>-1 (dive) to 1 (rise), from how far the holding hands came back towards the pilot.</summary>
    public static float Lift(float pulled, float still) => Ramp(pulled, still, FullLift);

    /// <summary>
    /// What the ship is told while a grip belongs to the wheel, in place of what the stick and the buttons said.
    ///
    /// The game makes a soft push of the stick a little stronger, but not while "up" or "down" is pressed. A grip that
    /// belongs to the wheel isn't pressed, so do it here, or the ship would slow down a bit when you take hold.
    /// </summary>
    /// <param name="stick">Sideways, up, and forward, from the game.</param>
    /// <param name="buttons">What the other up and down buttons ask for.</param>
    /// <param name="held">Whether a hand has the wheel. Shortly after letting go only the grip is taken out.</param>
    public static Vector3 Drive(Vector3 stick, bool gamepad, float buttons, bool held, float steer, float lift)
    {
        if (gamepad && Math.Abs(stick.y) >= 1f && stick.x * stick.x + stick.z * stick.z <= 0.81f)
        {
            stick /= 0.9f;
        }
        return held
            ? new Vector3(steer, Mathf.Clamp(buttons + lift, -1f, 1f), stick.z)
            : new Vector3(stick.x, buttons, stick.z);
    }

    /// <summary>
    /// How far the hands may move back or forth without the ship rising or diving. With both hands on the wheel, turning
    /// moves one closer and the other away, which cancels out. One hand alone rarely stays exactly in the wheel's
    /// plane, so it gets more room, and more still the further the wheel is turned.
    /// </summary>
    public static float Still(int hands, float turned) => hands > 1 ? 0.025f : 0.03f + 0.0015f * Math.Abs(turned);

    /// <summary>A turn around the wheel's axis, in the axes of the wheel bone, whose y points away from the pilot.</summary>
    public static Quaternion Turn(float degrees)
    {
        double half = degrees * Math.PI / 360.0;
        return new Quaternion(0f, -(float)Math.Sin(half), 0f, (float)Math.Cos(half));
    }

    /// <summary>From the wheel's middle towards a spot, in the axes of the wheel bone.</summary>
    public static Vector3 SpotWay(float spot)
    {
        double at = spot * Math.PI / 180.0;
        return new Vector3((float)Math.Sin(at), 0f, -(float)Math.Cos(at));
    }

    /// <summary>The angle on the wheel of a place in the axes of the wheel bone.</summary>
    public static float SpotOf(Vector3 inBone) => Angle(-inBone.z, inBone.x);

    /// <summary>
    /// How far the wheel is turned as it is drawn. Rising and diving tilt it around the ship's left-right line, which
    /// leaves that line alone, so the tilt doesn't get into the answer.
    /// </summary>
    /// <param name="leftInBone">The way to the pilot's left, in the axes of the wheel bone.</param>
    public static float Shown(Vector3 leftInBone) => -SpotOf(leftInBone);

    /// <summary>
    /// Where the wrist goes for a hand that holds a spot on the rim, in the axes of the wheel bone.
    ///
    /// The game has one such pose for each hand, for driving without VR. It is carried around the wheel to the spot.
    /// If that would twist the hand far from how it is really held, the hand keeps its own direction, and only its
    /// palm goes to the rim.
    /// </summary>
    /// <param name="plug">The game's pose for this hand: its place.</param>
    /// <param name="plugWay">And its direction.</param>
    /// <param name="own">How the hand is really held.</param>
    /// <param name="palm">From the wrist to the middle of the palm, in the hand's own directions.</param>
    public static void Hold(float spot, Vector3 plug, Quaternion plugWay, Quaternion own, Vector3 palm, out Vector3 position, out Quaternion rotation)
    {
        float plugSpot = SpotOf(plug);
        Quaternion turn = Turn(spot - plugSpot);
        rotation = turn * plugWay;
        if (Between(rotation, own) <= MostTwist)
        {
            position = turn * plug + SpotWay(spot) * (Radius(spot) - Radius(plugSpot));
            return;
        }
        rotation = own;
        position = SpotWay(spot) * Radius(spot) + new Vector3(0f, RimHeight - HalfAPalm, 0f) - own * palm;
    }

    /// <summary>Degrees from one direction to another, the short way.</summary>
    public static float Between(Quaternion a, Quaternion b)
    {
        double same = Math.Min(1.0, Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w));
        return (float)(Math.Acos(same) * 360.0 / Math.PI);
    }

    /// <summary>
    /// Whether this is the wheel the numbers above were measured on. Another mod could have changed the ship.
    /// </summary>
    /// <param name="hub">Where the wheel bone is, in the ship's axes.</param>
    /// <param name="leftPlug">The game's place for the left hand, in the axes of the wheel bone.</param>
    /// <param name="rightPlug">And for the right hand.</param>
    public static bool Fits(Vector3 hub, Vector3 leftPlug, Vector3 rightPlug) =>
        (hub - Hub).magnitude < 0.1f
        && Math.Abs(SpotOf(leftPlug) - 14f) < 10f && Math.Abs(SpotOf(rightPlug) - 166f) < 10f
        && Math.Abs(Length(leftPlug.x, leftPlug.z) - 0.27f) < 0.05f && Math.Abs(Length(rightPlug.x, rightPlug.z) - 0.27f) < 0.05f
        && Math.Abs(leftPlug.y - PlugHeight) < 0.05f && Math.Abs(rightPlug.y - PlugHeight) < 0.05f;

    private static float Ramp(float value, float dead, float range) =>
        Math.Sign(value) * Mathf.Clamp01((Math.Abs(value) - dead) / range);

    private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
}
