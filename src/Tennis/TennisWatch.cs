using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>What the ship needs you for. The most urgent one last.</summary>
internal enum ShipNeed : byte { None, Leak, NoAir, Fire, Attack, Sinking }

/// <summary>
/// When the ship needs you more than the match does. An alarm goes on and off while it lasts, so it is only over when
/// nothing has been wrong for a few seconds. No game objects.
/// </summary>
internal sealed class AlarmWatch
{
    private static double _overAfter = 3; // Seconds.

    private double _quietSince;

    public ShipNeed Need { get; private set; }

    /// <returns>Whether that has changed something.</returns>
    public bool See(double now, ShipNeed seen)
    {
        if (seen != ShipNeed.None)
        {
            _quietSince = double.PositiveInfinity;
            bool isNew = seen > Need; // A leak after an attack is still the same trouble.
            Need = isNew ? seen : Need;
            return isNew;
        }
        if (Need == ShipNeed.None)
        {
            return false;
        }
        if (double.IsPositiveInfinity(_quietSince))
        {
            _quietSince = now;
        }
        if (now - _quietSince < _overAfter)
        {
            return false;
        }
        Need = ShipNeed.None;
        return true;
    }

    public void Clear() => Need = ShipNeed.None;
}

/// <summary>
/// Whether the headset is off your head during a match. Faster than HeadsetWatch, which has to be sure before it tells
/// your friend: here a second is a point. A head is never still to a fifth of a millimetre for a second, a headset on the
/// table is. No game objects.
/// </summary>
internal sealed class HeadRest
{
    // Not constants, so they can be tried out while the game runs. In a simulated headset the head doesn't move at all.
    internal static float StillFor = 1f, BackAfter = 1f;      // Seconds.
    private static float _wobble = 0.0002f, _turn = 0.000175f; // Metres, and half the angle: 0.02 degrees.
    private static float _pause = 0.35f;                       // Seconds without movement, and it isn't moving any more.

    private Vector3 _place;
    private Quaternion _way;
    private float _movedAt, _movesSince;
    private bool _isKnown;

    public bool IsOff { get; private set; }

    /// <param name="level">What SteamVR says, see HeadsetWatch.</param>
    /// <returns>Whether that has changed something.</returns>
    public bool See(float now, int level, Vector3 place, Quaternion way)
    {
        if (!_isKnown)
        {
            _isKnown = true;
            _movedAt = _movesSince = now;
            _place = place;
            _way = way;
        }
        if (Moved(place, way))
        {
            _movesSince = now - _movedAt > _pause ? now : _movesSince;
            _movedAt = now;
            _place = place;
            _way = way;
        }
        bool isResting = level is HeadsetWatch.Idle or HeadsetWatch.Standby;
        bool isOff = IsOff ? isResting || now - _movedAt > _pause || now - _movesSince < BackAfter : isResting || now - _movedAt >= StillFor;
        bool hasChanged = isOff != IsOff;
        IsOff = isOff;
        return hasChanged;
    }

    public void Clear() => IsOff = _isKnown = false;

    private bool Moved(Vector3 place, Quaternion way)
    {
        if ((place - _place).sqrMagnitude > _wobble * _wobble)
        {
            return true;
        }
        float same = way.x * _way.x + way.y * _way.y + way.z * _way.z + way.w * _way.w < 0f ? -1f : 1f; // Both signs mean the same turn.
        float x = way.x - same * _way.x, y = way.y - same * _way.y, z = way.z - same * _way.z, w = way.w - same * _way.w;
        return x * x + y * y + z * z + w * w > _turn * _turn;
    }
}

/// <summary>Where a player can stand to play, in the axes of the court. No game objects.</summary>
internal static class StandArea
{
    // From the middle of the table towards your own wall, and to either side. Leaning over the table is still playing.
    private const double Nearest = 1.30, Furthest = 3.0, Beside = 1.75;

    // Metres outside of it, and "Stand here" helps. The panel then stands right before you, so leaning over to its button
    // mustn't already send it back to its usual place.
    private static double _far = 1.0, _nearAgain = 0.6;

    public static double Away(V3 head, Side me)
    {
        double back = head.x * Sides.Sign(me);
        double x = back < Nearest ? Nearest - back : back > Furthest ? back - Furthest : 0;
        double y = head.y < -Beside ? -Beside - head.y : head.y > Beside ? head.y - Beside : 0;
        return System.Math.Sqrt(x * x + y * y);
    }

    public static bool IsFar(V3 head, Side me, bool wasFar) => Away(head, me) > (wasFar ? _nearAgain : _far);
}

/// <summary>
/// Whether the end of the bat's handle is moved slowly enough to press a button. In a stroke it goes through the panel
/// much faster, and nobody means "Leave" with a backswing. No game objects.
/// </summary>
internal sealed class SlowHandle
{
    private static float _fastest = 1f, _calmFor = 0.2f; // Metres a second, and seconds since it was faster.

    private Vector3 _place;
    private float _at, _fastAt = float.NegativeInfinity;

    /// <summary>Every frame.</summary>
    public bool IsSlow(float now, Vector3 place)
    {
        float seconds = now - _at;
        if (seconds > 0f && (place - _place).sqrMagnitude > _fastest * _fastest * seconds * seconds)
        {
            _fastAt = now;
        }
        _at = now;
        _place = place;
        return now - _fastAt >= _calmFor;
    }
}

/// <summary>What is worth saying on the board to somebody who stands there and nothing happens.</summary>
internal enum TennisHint : byte { None, FriendIsBusy, ThrowBall, GetBall }

/// <summary>
/// Which hint fits, and when it has fitted long enough to be shown. Most waits are over before anybody wonders. No game
/// objects.
/// </summary>
internal sealed class HintWatch
{
    internal struct Facts
    {
        public GameKind Game;
        public Phase Phase;
        public bool IsMyBall;                // I serve next.
        public bool IsReady, IsFriendReady;  // A serve may come. While the friend isn't, my hand stays empty.
        public bool IsBallHeld, HasFreeHand;
        public bool HasThrown;               // In this game, so I know how it works.
    }

    private static double _busyAfter = 1, _getAfter = 5; // Seconds.

    private TennisHint _fits;
    private double _since;

    /// <summary>Every frame.</summary>
    public TennisHint See(double now, in Facts f)
    {
        TennisHint fits = Fit(f);
        if (fits != _fits)
        {
            _fits = fits;
            _since = now;
        }
        double after = fits == TennisHint.FriendIsBusy ? _busyAfter : fits == TennisHint.GetBall ? _getAfter : 0;
        return now - _since >= after ? fits : TennisHint.None;
    }

    private static TennisHint Fit(in Facts f)
    {
        if (!f.IsReady || f.Phase is not (Phase.Hold or Phase.Called))
        {
            return TennisHint.None;
        }
        if (!f.IsMyBall)
        {
            return f.HasFreeHand && f.Game is GameKind.WarmUp or GameKind.KnockUp ? TennisHint.GetBall : TennisHint.None;
        }
        if (f.Phase == Phase.Called)
        {
            return TennisHint.None;
        }
        if (!f.IsFriendReady && f.Game is GameKind.WarmUp or GameKind.Points)
        {
            return TennisHint.FriendIsBusy;
        }
        // Without a free hand the ball floats in front of the bat, and striking at it does nothing.
        return f.IsBallHeld && !f.HasFreeHand && !f.HasThrown ? TennisHint.ThrowBall : TennisHint.None;
    }
}

/// <summary>
/// Counts serves that somebody loses in a row, to tell them once that there is more help. No game objects.
/// </summary>
internal sealed class ServeWatch
{
    private const byte First = 10, Last = 14; // The referee's reasons for a serve that went wrong. A bad toss isn't one of them.
    private static int _enough = 5;

    private int _lost;
    private bool _hasSaid;

    /// <summary>After each call. True once, when it has been too many.</summary>
    /// <param name="strokes">In this rally, of which the last one was by that side.</param>
    /// <param name="serves">Whose serve is next. After a bad one that is played again, it was theirs.</param>
    public bool See(in Call call, Side me, int strokes, Side lastHitter, Side serves)
    {
        bool isPoint = call.Verdict == Verdict.Point, isFault = call.Why is >= First and <= Last;
        Side server = isFault ? isPoint ? Sides.Other(call.For) : serves : (strokes & 1) == 1 ? lastHitter : Sides.Other(lastHitter);
        if (server != me || (!isFault && (!isPoint || strokes == 0)))
        {
            return false;
        }
        _lost = isFault ? _lost + 1 : 0;
        bool isTime = _lost >= _enough && !_hasSaid;
        _hasSaid |= isTime;
        return isTime;
    }
}

/// <summary>Counts how long play has been slow, so that one stutter isn't taken for a slow PC. No game objects.</summary>
internal sealed class RateWatch
{
    private static double _fewest = 70, _after = 10; // Pictures a second, and seconds of play.

    private double _slow;

    /// <summary>Every frame. True when it has been slow for a while.</summary>
    /// <param name="rate">Pictures a second, evened out.</param>
    public bool See(double seconds, double rate, bool isRally)
    {
        if (!isRally)
        {
            return false; // Between the rallies nobody minds, and it says nothing about the next one.
        }
        _slow = rate < _fewest ? _slow + seconds : 0;
        return _slow >= _after;
    }

    public void Clear() => _slow = 0;
}
