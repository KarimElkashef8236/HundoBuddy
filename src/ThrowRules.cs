using UnityEngine;

namespace HundoBuddy;

/// <summary>How a thing leaves the hand, and what becomes of it when nobody catches it.</summary>
internal enum ThrowKind
{
    /// <summary>It stays in the hand: a knife, a beacon, a cuddlefish.</summary>
    Never,
    /// <summary>Food, titanium, a battery, an egg. In the water it is really there where it ends up.</summary>
    Thing,
    /// <summary>A tool or a tank. It always comes back to the bag, because nobody wants to look for it on the sea floor.</summary>
    Tool,
    /// <summary>A live fish. In the water it swims off where it ends up.</summary>
    Fish,
    /// <summary>A flare, a floater, a gravity trap, a gas pod. In the water the game itself throws it, see ToolThrow.</summary>
    Own,
}

/// <summary>Why a hand that swung and opened didn't throw what was in it.</summary>
internal enum ThrowNo
{
    None,
    /// <summary>It isn't for throwing, or something else throws it. Nothing to say.</summary>
    NotOurs,
    Slow,
    /// <summary>A tool that was drawn or caught with a closed hand.</summary>
    CameClosed,
    /// <summary>The trigger is still down.</summary>
    Trigger,
    /// <summary>It is at work, or already on its way out of the bag.</summary>
    InUse,
    /// <summary>A tool, in the water, with no friend who could catch it.</summary>
    Alone,
}

/// <summary>
/// The numbers and sums behind throwing: what counts as a throw, how fast it goes, and how it bends to a friend.
///
/// An arm in a chair is neither strong nor precise. So a throw gets some help, and one that goes roughly to a friend goes
/// right to them, slowly enough to be seen coming. Pure code with no Unity calls, so it can be tested on its own.
/// </summary>
internal static class ThrowRules
{
    /// <summary>Seconds before the release in which the fastest moment counts. A finger opens late.</summary>
    internal const float Before = 0.12f;

    /// <summary>
    /// The same for the pictures this game manages just now. That a finger has opened is known up to two of them late, and
    /// with 45 a second the swing would be over by then.
    /// </summary>
    internal static float Counts(float picture) => Before + Mathf.Clamp(2f * picture, 0f, 0.06f);

    /// <summary>Metres per second and second. Less than on land, so there is time to see it coming.</summary>
    internal const float Fall = 6f;

    /// <summary>What the water takes away in every second, as the game does it with everything that floats.</summary>
    internal const float Drag = 1f;

    // Metres per second of the hand. A tool is held with a closed hand while you work, so it needs a real swing.
    private static float _slowest = 1f, _slowestTool = 1.8f;
    private static float _meant = 0.6f; // The part of that from which on a swing looks like a throw.

    private static float _helpWet = 2.2f, _fastestWet = 14f, _helpDry = 1.4f, _fastestDry = 8f;

    // Degrees to the sides, and up or down. The height of a throw is the hardest part: it hangs on when the finger opens.
    private static float _aside = 33f, _upOrDown = 38f;

    // Metres to a friend, and seconds that a bent throw is on its way.
    private static float _farDry = 8f, _farWet = 12f;
    private static float _shortest = 0.6f, _longestDry = 1.05f, _longestWet = 2f;

    /// <summary>Whether a hand this fast throws.</summary>
    internal static bool IsThrow(float speed, bool isTool) => speed >= (isTool ? _slowestTool : _slowest);

    /// <summary>Whether a hand that was too slow was meant to throw, so that it helps to say why nothing flew.</summary>
    internal static bool WasMeant(float speed, bool isTool) => speed >= _meant * (isTool ? _slowestTool : _slowest);

    /// <summary>What to tell somebody whose throw didn't happen. Null when there is nothing they could do better.</summary>
    internal static string Words(ThrowNo why) => why switch
    {
        ThrowNo.Slow => "Swing faster to throw it.",
        ThrowNo.Trigger => "Let go of the trigger as well to throw it.",
        ThrowNo.Alone => "In the water, a tool only flies to a friend nearby.",
        _ => null,
    };

    /// <summary>The speed a thing leaves with, for the speed of the hand.</summary>
    internal static Vector3 Leaves(Vector3 hand, bool wet) =>
        Vector3.ClampMagnitude(hand * (wet ? _helpWet : _helpDry), wet ? _fastestWet : _fastestDry);

    /// <summary>
    /// The speed with which a throw gets to a friend, when it was meant for them. False when it goes somewhere else.
    /// </summary>
    /// <param name="way">From where it leaves to where it should arrive.</param>
    /// <param name="time">How long that takes.</param>
    internal static bool Bend(Vector3 speed, Vector3 way, bool wet, out Vector3 bent, out float time)
    {
        bent = speed;
        time = 0f;
        float far = way.magnitude, fast = speed.magnitude;
        if (far < 0.3f || fast < 0.01f || far > (wet ? _farWet : _farDry))
        {
            return false;
        }
        bent = Reach(way, fast, wet, out time);
        // It may point at the friend, or over them just as far as it has to because it falls on the way.
        if (!IsMeantFor(speed, way) && !IsMeantFor(speed, bent))
        {
            bent = speed;
            return false;
        }
        return true;
    }

    private static Vector3 Reach(Vector3 way, float fast, bool wet, out float time)
    {
        float far = way.magnitude;
        if (wet)
        {
            // In the water it only gets as far as its speed: what is left of that melts away, one part of it each second.
            float share = 1f - far * Drag / Mathf.Max(fast, 0.01f);
            time = Mathf.Clamp(share > 0.01f ? -Mathf.Log(share) / Drag : _longestWet, _shortest, _longestWet);
            return Vector3.ClampMagnitude(way * (Drag / (1f - Mathf.Exp(-Drag * time))), _fastestWet);
        }
        time = Mathf.Clamp(far / Mathf.Max(fast, 0.01f), _shortest, _longestDry);
        Vector3 speed = way / time;
        speed.y += Fall * time * 0.5f;
        return speed;
    }

    /// <summary>Whether a throw goes roughly this way. What goes nearly straight up or down is meant for nobody beside you.</summary>
    internal static bool IsMeantFor(Vector3 speed, Vector3 way)
    {
        float level = Flat(speed), levelWay = Flat(way);
        if (level < speed.magnitude * 0.3f || levelWay < way.magnitude * 0.3f)
        {
            return Vector3.Dot(speed.normalized, way.normalized) >= Mathf.Cos(_aside * Mathf.Deg2Rad);
        }
        float side = (speed.x * way.x + speed.z * way.z) / (level * levelWay);
        float height = Mathf.Atan2(speed.y, level) - Mathf.Atan2(way.y, levelWay);
        return side >= Mathf.Cos(_aside * Mathf.Deg2Rad) && Mathf.Abs(height) <= _upOrDown * Mathf.Deg2Rad;
    }

    private static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    /// <summary>How near a place is to the way from one point to another.</summary>
    internal static float FromWay(Vector3 place, Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float length = way.sqrMagnitude;
        float along = length < 1e-8f ? 0f : Mathf.Clamp01(Vector3.Dot(place - from, way) / length);
        return Vector3.Distance(place, from + way * along);
    }

    /// <summary>
    /// How far a palm is from a thing on the floor, in a chair. Your own floor is higher than the one in the game, so a hand
    /// that reaches down and is over the thing has it. All in axes in which up is up.
    /// </summary>
    internal static float OverIt(Vector3 palm, Vector3 thing, float eyesOver)
    {
        const float Lowered = 0.4f, Below = 1.4f, Aside = 0.3f;
        float under = palm.y - thing.y, x = palm.x - thing.x, z = palm.z - thing.z, aside = Mathf.Sqrt(x * x + z * z);
        return eyesOver >= Lowered && under >= 0f && under <= Below && aside <= Aside ? aside : float.MaxValue;
    }

    // ---------- The one number that travels with a throw ----------

    private const int TypeBits = 14;

    /// <summary>Which thing it is and which throw. A float holds 24 bits exactly, and the game's numbers for things need 14.</summary>
    internal static float Pack(TechType type, int ticket) => (int)type | (ticket % HandOver.MostTickets) << TypeBits;

    internal static bool Unpack(float number, out TechType type, out int ticket)
    {
        bool isOne = number >= 1f && number < HandOver.MostTickets << TypeBits && number == (int)number;
        type = isOne ? (TechType)((int)number & ((1 << TypeBits) - 1)) : TechType.None;
        ticket = isOne ? (int)number >> TypeBits : 0;
        return type != TechType.None;
    }
}

/// <summary>
/// Whether a hand holds on to the thing in it, and when it lets go. Things stay in a hand without a button, so only a grip
/// that was closed on purpose can throw one by opening.
///
/// What you just caught came into a closed hand, and that hand opens again while it still moves. That is no throw. Pure code
/// with no Unity calls.
/// </summary>
internal sealed class ThrowGrip
{
    private const float Firm = 0.12f, FirmAfterCatch = 0.6f; // Seconds that it has to be closed.

    private object _thing;
    private bool _wasClosed, _cameClosed;
    private float _closedAt;

    /// <summary>The hand is closed around the thing in it.</summary>
    public bool Holds { get; private set; }

    /// <summary>
    /// The thing has come into a hand that was closed already: caught, or drawn from the belt. A tool from the belt goes up
    /// with a swing, and whoever opens their hand on the way doesn't want to throw it.
    /// </summary>
    public bool CameClosed => _cameClosed;

    /// <summary>Once per frame. True when a hand that held on to the thing opens.</summary>
    /// <param name="thing">What is in the hand, or null.</param>
    public bool Step(object thing, bool closed, float now)
    {
        if (!ReferenceEquals(thing, _thing))
        {
            _thing = thing;
            _cameClosed = closed;
            _closedAt = now;
            _wasClosed = closed;
        }
        if (thing == null)
        {
            Holds = false;
            return false;
        }
        if (closed && !_wasClosed)
        {
            _closedAt = now;
            _cameClosed = false;
        }
        bool opens = _wasClosed && !closed && now - _closedAt >= (_cameClosed ? FirmAfterCatch : Firm);
        _wasClosed = closed;
        Holds = closed;
        return opens;
    }

    public void Clear()
    {
        _thing = null;
        Holds = false;
    }
}
