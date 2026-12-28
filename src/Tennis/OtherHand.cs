using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>Which hand has the bat or the cue when you come to a table.</summary>
internal enum PlayHand { TheOneThatTakesIt, Left, Right }

/// <summary>Remembers which hand you play with, once you have changed it at one of the tables. The same for both games.</summary>
internal static class PlayingHand
{
    private const double RefusedAgainAfter = 6; // Seconds. Two hands on one handle aren't always a wish.

    private static ConfigEntry<PlayHand> _hand;
    private static double _refusedAt = double.NegativeInfinity;

    public static void Bind(ConfigFile config) => _hand = config.Bind("Games", "BatAndCueHand", PlayHand.TheOneThatTakesIt,
        "Which hand has the bat or the cue. Changing hands at a table sets this for the next time.");

    /// <param name="hand">The one that has just taken it. 0 is the left one.</param>
    /// <param name="isOtherThere">There is a controller in the other one.</param>
    public static int For(int hand, bool isOtherThere) => For(hand, isOtherThere, _hand?.Value ?? PlayHand.TheOneThatTakesIt);

    internal static int For(int hand, bool isOtherThere, PlayHand wanted) =>
        !isOtherThere || wanted == PlayHand.TheOneThatTakesIt ? hand : wanted == PlayHand.Left ? 0 : 1;

    public static void Keep(bool isLeft)
    {
        if (_hand != null)
        {
            _hand.Value = isLeft ? PlayHand.Left : PlayHand.Right;
        }
    }

    /// <summary>This hand has it now, and the other one feels it go.</summary>
    public static void Taken(int hand)
    {
        Haptics.Buzz((Haptics.Hand)hand, 0.08f, 160f, 0.9f);
        Haptics.InReach(1 - hand);
    }

    public static void Refused(int hand) => Haptics.Buzz((Haptics.Hand)hand, 0.05f, 60f, 0.4f);

    /// <summary>Whether a refusal may be said once more.</summary>
    public static bool MayRefuse(double now)
    {
        if (now - _refusedAt < RefusedAgainAfter && now >= _refusedAt)
        {
            return false;
        }
        _refusedAt = now;
        return true;
    }
}

/// <summary>What the free hand means at the handle of the bat, or at the cue in the other fist.</summary>
internal enum HandWish : byte
{
    None,

    /// <summary>It has just come near, and is open.</summary>
    InReach,

    /// <summary>It takes the thing out of the other hand.</summary>
    Takes,
}

/// <summary>
/// The free hand takes the bat or the cue out of the other one, as anybody would do it: go there, close, hold on.
///
/// Many play with both hands together, and a two-handed stroke goes by with a closed fist. So only a grip counts that has
/// closed there, or a moment before it arrived, and that holds on for a moment while both hands are calm.
/// </summary>
internal sealed class OtherHandTake
{
    // Metres from the palm to the handle, and metres a second of the faster hand.
    private static float _near = 0.12f, _away = 0.16f, _calm = 1.0f;

    // Seconds: a hand closes so much too early, holds on so long, and isn't told again so soon that it is in reach.
    private static double _early = 0.25, _holds = 0.15, _quiet = 2.0;

    private bool _isNear, _isClosed, _isLost, _mustLeave;
    private double _nearAt, _closedAt = double.NegativeInfinity, _since, _toldAt = double.NegativeInfinity;

    /// <summary>
    /// The hands have changed. The one that has just given the thing away is still there and often still closed, so it has to
    /// open and to go away first, or it would take it back at once.
    /// </summary>
    public void Restart()
    {
        _isNear = false;
        _isClosed = _mustLeave = true;
        _closedAt = double.NegativeInfinity;
    }

    /// <summary>Once for each picture.</summary>
    /// <param name="distance">Metres. NaN when nobody knows.</param>
    /// <param name="mayTake">False while that hand does something else, such as moving the bat or pressing the panel.</param>
    public HandWish Step(double now, float distance, float speed, bool isClosed, bool mayTake)
    {
        // Hands that are near each other often hide each other. One that is lost says "open" and hasn't opened, and nobody
        // knows when one has closed that comes back closed.
        if (isClosed && !_isClosed && !_isLost)
        {
            _closedAt = now;
        }
        _isLost = float.IsNaN(distance);
        _isClosed = isClosed || (_isClosed && _isLost);
        _mustLeave &= !(distance > _away);
        bool wasNear = _isNear;
        _isNear = mayTake && !_mustLeave && distance < (_isNear ? _away : _near);
        if (!_isNear)
        {
            return HandWish.None;
        }
        if (!wasNear)
        {
            _nearAt = _since = now;
        }
        if (!isClosed || speed > _calm || _closedAt < _nearAt - _early)
        {
            _since = now;
            if (isClosed || speed > _calm || wasNear || now - _toldAt < _quiet)
            {
                return HandWish.None;
            }
            _toldAt = now;
            return HandWish.InReach;
        }
        if (now - _since < _holds)
        {
            return HandWish.None;
        }
        _closedAt = double.NegativeInfinity; // Once. It has to open before it can take anything again.
        return HandWish.Takes;
    }

    /// <summary>From a palm to the nearest place on a handle.</summary>
    internal static float Distance(Vector3 palm, Vector3 from, Vector3 to)
    {
        Vector3 along = to - from, there = palm - from;
        float length = along.sqrMagnitude, part = length > 1e-9f ? Vector3.Dot(there, along) / length : 0f;
        part = part < 0f ? 0f : part > 1f ? 1f : part;
        return (there - along * part).magnitude;
    }
}
