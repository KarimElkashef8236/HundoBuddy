using UnityEngine;

namespace HundoBuddy;

/// <summary>What a hand has of a friend.</summary>
internal enum FriendPart { None, Body, Legs, Hand }

/// <summary>Whether a friend's Seaglide pulls you, see RopeOf.</summary>
internal enum FriendRope { Off, Stays, Pulls }

/// <summary>What somebody's game says when a friend holds on to them. These numbers travel.</summary>
internal enum FriendAnswer
{
    None = 0,
    Follows = 1, // They go where the hand goes.
    Stays = 2,   // They don't: their motor runs, they lead or they hang on to something themselves.
    Freed = 3,   // They pushed their stick.
    Stuck = 4,   // Something solid is in between.
    Off = 5,     // They don't: that is off in their settings.
}

/// <summary>Where a friend's body is: a line from the chest to the hips, and one to each ankle.</summary>
internal readonly struct FriendShape
{
    public readonly Vector3 Eyes, Chest, Hips, LeftAnkle, RightAnkle;

    public FriendShape(Vector3 eyes, Vector3 chest, Vector3 hips, Vector3 leftAnkle, Vector3 rightAnkle)
    {
        Eyes = eyes;
        Chest = chest;
        Hips = hips;
        LeftAnkle = leftAnkle;
        RightAnkle = rightAnkle;
    }
}

/// <summary>Where on a friend's body a hand holds on, so the body can be put at the hand.</summary>
internal readonly struct FriendAnchor
{
    /// <summary>How far down from the chest, in metres. Below zero for a hand that has a hand.</summary>
    public readonly float Along;
    /// <summary>From there to the palm. For a hand that has a hand: from the palm to their eyes.</summary>
    public readonly Vector3 Off;

    public FriendAnchor(float along, Vector3 off)
    {
        Along = along;
        Off = off;
    }
}

/// <summary>
/// The sums behind holding on to a friend in the water. No game objects, so they can be tested on their own.
///
/// A swimmer lies flat, so from behind the feet are more than a metre nearer than the chest. A reach measured from the
/// chest alone misses everything but the shoulders. So a hand is measured against the whole body.
/// </summary>
internal static class FriendHoldRules
{
    // Not constants, so they can be tried out while the game runs. Metres and seconds.
    internal static float ReachBody = 0.45f, ReachOut = 0.6f, ReachLegs = 0.35f, ReachHand = 0.3f;
    internal static float Nearest = 0.6f;         // From your eyes to theirs. Closer, a mask fills your view.
    internal static float LongestArm = 1f;        // A hand further from its owner's eyes than this was lost by the headset.
    internal static float HighOnBody = 0.12f;     // Your hand ends up no lower than this below their chest.
    internal static float SkinNear = 0.1f, SkinFar = 0.2f; // From the line inside the body to a palm that lies on it.
    internal static float FreeAfter = 0.3f, FreeAfterSwimming = 1.2f, HalfWay = 0.5f;
    internal static float SameMoment = 0.25f;     // Two holds that began this close together began at the same moment.
    internal static float Fastest = 18f;          // Metres a second. A Seaglide does 14.6.

    // ---------- Reach ----------

    /// <summary>How far a point is from a line between two others.</summary>
    internal static float ToLine(Vector3 point, Vector3 from, Vector3 to)
    {
        Vector3 line = to - from;
        float size = line.sqrMagnitude;
        float share = size > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - from, line) / size) : 0f;
        return Vector3.Distance(point, from + line * share);
    }

    /// <summary>How far a palm is from the part of a body it is at.</summary>
    /// <param name="toHand">To the nearest of their hands and forearms, float.MaxValue when none is drawn.</param>
    /// <param name="part">None when it is out of reach. The distance is right all the same.</param>
    internal static float Touch(Vector3 palm, in FriendShape body, float toHand, bool isOut, out FriendPart part)
    {
        float toBody = ToLine(palm, body.Chest, body.Hips);
        float toLegs = Mathf.Min(ToLine(palm, body.Hips, body.LeftAnkle), ToLine(palm, body.Hips, body.RightAnkle));
        float reach = isOut ? ReachOut : ReachBody, legs = isOut ? ReachBody : ReachLegs;
        // Their body comes first: somebody's hands are often in front of it.
        part = toBody < reach ? FriendPart.Body : toLegs < legs ? FriendPart.Legs : toHand < ReachHand ? FriendPart.Hand : FriendPart.None;
        return part switch
        {
            FriendPart.Body => toBody,
            FriendPart.Legs => toLegs,
            FriendPart.Hand => toHand,
            _ => Mathf.Min(toBody, Mathf.Min(toLegs, toHand)),
        };
    }

    // ---------- Where the held one belongs ----------

    /// <summary>
    /// What a palm has hold of. A hand at the legs or the hips slides up to the back: held by the feet, somebody who only
    /// turns their head would be swung around by a metre.
    /// </summary>
    internal static FriendAnchor Anchor(Vector3 palm, in FriendShape body, bool byHand)
    {
        if (byHand)
        {
            Vector3 toEyes = body.Eyes - palm;
            float far = toEyes.magnitude;
            return new FriendAnchor(-1f, far > 0.01f ? toEyes * (Mathf.Clamp(far, 0.45f, 0.75f) / far) : Vector3.up * 0.45f);
        }
        Vector3 down = body.Hips - body.Chest;
        float length = down.magnitude;
        down = length > 0.01f ? down / length : Vector3.down;
        Vector3 fromChest = palm - body.Chest;
        float along = Vector3.Dot(fromChest, down);
        Vector3 off = fromChest - down * along;
        float size = off.magnitude;
        off = size > 0.01f ? off * (Mathf.Clamp(size, SkinNear, SkinFar) / size) : Vector3.zero;
        return new FriendAnchor(Mathf.Clamp(along, 0f, Mathf.Min(length, HighOnBody)), off);
    }

    /// <summary>From the palm that holds them to their eyes, however their body lies now.</summary>
    internal static Vector3 ToEyes(in FriendAnchor anchor, in FriendShape body)
    {
        if (anchor.Along < 0f)
        {
            return anchor.Off;
        }
        Vector3 down = body.Hips - body.Chest;
        float length = down.magnitude;
        Vector3 spot = body.Chest + (length > 0.01f ? down * (Mathf.Min(anchor.Along, length) / length) : Vector3.zero);
        return body.Eyes - spot - anchor.Off;
    }

    /// <summary>
    /// Where the eyes of the one who is held belong. The same in both games: one of them moves there, the other is shown
    /// there on the holder's screen.
    /// </summary>
    /// <param name="eyes">Of the one who holds.</param>
    /// <param name="arm">From those eyes to the palm.</param>
    /// <param name="toEyes">From the palm to the other one's eyes.</param>
    /// <param name="highest">How high they may come out of the water.</param>
    internal static Vector3 Place(Vector3 eyes, Vector3 arm, Vector3 toEyes, float highest)
    {
        Vector3 way = Vector3.ClampMagnitude(arm, LongestArm) + toEyes;
        float far = way.magnitude;
        if (far < Nearest)
        {
            way = far > 0.05f ? way * (Nearest / far) : Vector3.forward * Nearest;
        }
        Vector3 place = eyes + way;
        place.y = Mathf.Min(place.y, highest);
        return place;
    }

    /// <summary>The speed of the one who is held after this step of the physics. Walls still stop it.</summary>
    /// <param name="place">Where they belong, see Place.</param>
    /// <param name="speed">How fast the holder goes.</param>
    internal static Vector3 Follow(Vector3 me, Vector3 mine, Vector3 place, Vector3 speed, float highest, float time)
    {
        speed = Vector3.ClampMagnitude(speed, Fastest);
        if (place.y >= highest)
        {
            speed.y = Mathf.Min(speed.y, 0f); // Whoever holds them jumps out of the water. They don't.
        }
        Vector3 next = HangRules.Follow(mine, speed, place - me, false, time);
        next.y = HangRules.Rise(next.y, highest - me.y);
        return next;
    }

    // ---------- Who leads ----------

    /// <summary>
    /// Two who hold each other: whether you are the one who leads. If both games decided, they would now and then decide
    /// differently, because each hears of the other's hold a little late. So the one with the lower number decides for both.
    /// </summary>
    /// <param name="mine">Seconds since your hold began, and theirs.</param>
    /// <param name="theyLead">What their last message said.</param>
    internal static bool Leads(ushort me, ushort them, float mine, float theirs, bool theyLead)
    {
        if (me > them)
        {
            return !theyLead;
        }
        return Mathf.Abs(mine - theirs) < SameMoment || mine > theirs;
    }

    /// <summary>
    /// What becomes of the rope to a friend's Seaglide. While their motor runs, it pulls. Then it keeps you until they say
    /// that they come along with your hand. They never say that when you hold each other and it is you who leads, nor when
    /// they don't want to be pulled: then it goes as soon as you want to drive yourself. Otherwise both motors would wait.
    /// </summary>
    /// <param name="may">You swim, and it isn't your motor that pulls you both.</param>
    /// <param name="follows">They have just said that they go where your hand goes.</param>
    /// <param name="drives">You pull the trigger of your own Seaglide, or push your stick.</param>
    internal static FriendRope RopeOf(bool may, bool theyPull, FriendAnswer answer, bool follows, bool mutual, bool leads, bool drives) =>
        may && theyPull ? FriendRope.Pulls
            : !may || follows || (mutual && leads) || (drives && (mutual || answer == FriendAnswer.Off)) ? FriendRope.Off
            : FriendRope.Stays;

    // ---------- Messages ----------

    internal const int Hold = 1, LetGo = 2, Answer = 3;
    private const int LeftBit = 8, LeadsBit = 16;

    internal static byte PackHold(bool left, bool leads) => (byte)(Hold | (left ? LeftBit : 0) | (leads ? LeadsBit : 0));

    internal static byte PackAnswer(FriendAnswer answer) => (byte)(Answer | (int)answer << 3);

    internal static int KindOf(byte data) => data & 7;

    internal static bool IsLeft(byte data) => (data & LeftBit) != 0;

    internal static bool SaysLeads(byte data) => (data & LeadsBit) != 0;

    internal static FriendAnswer AnswerOf(byte data) => (FriendAnswer)(data >> 3 & 7);

    /// <summary>Whom it is for and how long the hold has lasted, in one number: a float keeps 24 bits exactly.</summary>
    internal static float PackWho(ushort to, float age) => to + 65536 * Mathf.Clamp(Mathf.FloorToInt(age * 10f), 0, 255);

    /// <summary>False when the number can't have come from PackWho.</summary>
    internal static bool UnpackWho(float number, out ushort to, out float age)
    {
        bool fine = number >= 0f && number < 1 << 24 && number == (int)number;
        int all = fine ? (int)number : 0;
        to = (ushort)all;
        age = (all >> 16) / 10f;
        return fine;
    }

    /// <summary>What came from another game must never throw you anywhere.</summary>
    internal static Vector3 Sane(Vector3 way, float longest) =>
        float.IsNaN(way.x + way.y + way.z) || float.IsInfinity(way.x + way.y + way.z) ? Vector3.zero : Vector3.ClampMagnitude(way, longest);
}

/// <summary>
/// Pushing the stick to get free of a friend's hand. Somebody who is taken hold of while they swim is pushing it already,
/// so then it takes longer. Otherwise nobody could ever be held on the way.
/// </summary>
internal sealed class FriendStruggle
{
    private bool _rested;
    private float _for;

    public void Begin()
    {
        _rested = false;
        _for = 0f;
    }

    /// <param name="push">How far the stick is pushed, 0 to 1.</param>
    /// <returns>Whether that is enough.</returns>
    public bool Step(float push, float time)
    {
        if (push < FriendHoldRules.HalfWay)
        {
            _rested = true;
            _for = Mathf.Max(0f, _for - 2f * time);
            return false;
        }
        _for += time;
        return _for >= (_rested ? FriendHoldRules.FreeAfter : FriendHoldRules.FreeAfterSwimming);
    }
}
