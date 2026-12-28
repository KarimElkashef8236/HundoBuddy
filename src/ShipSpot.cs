using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What everything aboard that a hand can take hold of has in common (see HandSpot): a name for the log, a few words for
/// a hand that is there, and more words for one that closed just beside it.
///
/// Who recentres sitting and then stands up is taller than the game thinks, by up to half a metre. The ship's floor
/// doesn't come along, so a hatch or a ladder near the floor was out of reach for them. A zone over something low goes
/// by your eyes instead of the floor: it ends a little below them, wherever they are.
/// </summary>
internal abstract class ShipSpot : HandSpot
{
    private const float Smooth = 0.1f, Fastest = 6f; // Seconds, and metres per second. Nobody runs faster than that.

    /// <summary>The second way to do most things, as the last line of the words at your hand.</summary>
    protected const string OrPoint = "\nor point and pull the trigger.";

    private static float _still = 0.3f; // Metres per second. Below that you stand.
    private static Vector3 _was;

    private readonly Component _thing;

    protected ShipSpot(Component thing) : base(thing) => _thing = thing;

    /// <summary>Your eyes, in the ship's axes, as ShipHands last saw them.</summary>
    protected static Vector3 Eyes { get; private set; }

    /// <summary>How fast you walk through the ship, in metres per second.</summary>
    protected static float Pace { get; private set; }

    /// <summary>Whether you stand still, so a hand that is at something is there on purpose.</summary>
    public static bool Stands => IsStill(Pace);

    internal static bool IsStill(float pace) => pace < _still;

    /// <summary>What the log calls it.</summary>
    public abstract string Name { get; }

    /// <summary>How far a hand may be outside its zone and still be told, in metres. 0 for never.</summary>
    public virtual float TellsWithin => 0.2f;

    /// <summary>How far a palm is outside its zone, in metres: 0 inside, and float.MaxValue or a lot when it is nowhere near.</summary>
    public abstract float Outside(Vector3 palm);

    /// <summary>A few words next to a hand that has hold of it, about what to do now. Null for none.</summary>
    public virtual string Doing(int hand, out string key)
    {
        key = null;
        return null;
    }

    /// <summary>Whether this is what a click with the laser went to.</summary>
    public bool IsOn(GameObject target) => _thing && _thing.gameObject == target;

    /// <summary>Once per frame, before anything asks a spot.</summary>
    public static void Look(Transform ship, float seconds)
    {
        Vector3 here = Here(ship);
        Pace = NextPace(Pace, HandReach.AlongFloor(here, _was), seconds);
        _was = here;
        Camera camera = MainCamera.camera;
        if (camera)
        {
            Eyes = ship.InverseTransformPoint(camera.transform.position);
        }
    }

    /// <summary>The body only moves in some of the frames, so this is an average over about a tenth of a second.</summary>
    internal static float NextPace(float pace, float moved, float seconds) =>
        seconds <= 0f ? pace : pace + (Math.Min(moved / seconds, Fastest) - pace) * Math.Min(1f, seconds / Smooth);

    /// <summary>One line in the log for what this hand did here or didn't get, with the places that say why.</summary>
    internal void Note(int hand, string what) => HandLog.Say($"{Name}, {what}",
        $"{(hand == 0 ? "left" : "right")} hand at {ShipHands.Palm(hand).ToString("F2")}, eyes at {Eyes.ToString("F2")}.");

    /// <summary>The same for a click. Aboard, but also at the helm or on a chair, so everything is looked up now.</summary>
    /// <param name="at">Where the thing is, in the world.</param>
    internal static void NoteLaser(string name, string button, Vector3 at)
    {
        SubRoot ship = ShipLife.Aboard();
        if (ship && ShipLife.EyesIn(ship, out Vector3 eyes))
        {
            Vector3 place = ship.transform.InverseTransformPoint(at);
            HandLog.Say($"{name}, clicked", $"by laser, {button}, thing at {place.ToString("F2")}, eyes at {eyes.ToString("F2")}.");
        }
    }

    /// <summary>What you feel when it doesn't work here or now. The reason comes in words (see ShipHands.Tell).</summary>
    internal static void Weak(int hand) => Haptics.Buzz((Haptics.Hand)hand, 0.08f, 60f, 0.35f);
}

/// <summary>The sums behind zones that go by your eyes. Plain numbers, all heights in the ship's axes.</summary>
internal static class SpotZone
{
    /// <summary>
    /// How far below your eyes a zone ends, in metres. An arm that hangs with a bent elbow holds the palm 0.45 to 0.6
    /// below them, and a hand that only passes by at the height of your chest means something else.
    /// </summary>
    internal static float Under = 0.35f, UnderLadder = 0.45f, UnderHandle = 0.6f;

    /// <summary>How high the zone over something low goes.</summary>
    /// <param name="own">Its height for somebody with the usual eyes. It never gets lower than that.</param>
    /// <param name="highest">Never higher than this, whatever the eyes are: there is another deck above.</param>
    public static float Top(float own, float eyes, float under, float highest) => Math.Min(highest, Math.Max(own, eyes - under));

    /// <summary>A palm in the air over a box counts as being at its top, as long as it isn't higher than this.</summary>
    public static float Sunk(float palm, float top, float highest) => palm > top && palm <= highest ? top : palm;

    /// <summary>
    /// Where a palm counts as being for a thing at the height of your hips. Somebody taller than the game thinks would have
    /// to stoop for it, so the air above it counts up to where their hands hang. For everybody else this changes nothing.
    /// </summary>
    /// <param name="middle">How high the thing is.</param>
    public static Vector3 Lowered(Vector3 palm, float middle, float eyes)
    {
        palm.y = Sunk(palm.y, middle, eyes - UnderHandle);
        return palm;
    }

    /// <summary>How far a palm is beside a wheel that lies flat. float.MaxValue when it is too far off, too high or too low.</summary>
    /// <param name="off">From the middle of the wheel to the palm.</param>
    public static float OverWheel(Vector3 off, float height, float beside, float bottom, float top) =>
        height < bottom || height > top ? float.MaxValue : HandReach.Within(BesideRim(off), beside);

    /// <summary>How far a palm is outside that zone, in metres.</summary>
    public static float OutsideWheel(Vector3 off, float height, float beside, float bottom, float top)
    {
        float along = Math.Max(0f, BesideRim(off) - beside), up = Math.Max(0f, Math.Max(height - top, bottom - height));
        return (float)Math.Sqrt(along * along + up * up);
    }

    /// <summary>
    /// How far from a thing beside the helm's wheel a hand may be to take it. Where it would take the wheel, it has to touch
    /// the other thing, because that one is asked first.
    /// </summary>
    /// <param name="palm">In the ship's axes.</param>
    public static float AtHelm(Vector3 palm, float touches, float reach) =>
        HelmWheelShape.Near(HelmWheelShape.Place(palm), 0f) ? touches : reach;

    private static float BesideRim(Vector3 off)
    {
        off.y = 0f;
        return Math.Max(0f, off.magnitude - HatchTurn.Rim);
    }
}
