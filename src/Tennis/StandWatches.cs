using System;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>What has happened to the place of your head from one picture to the next.</summary>
internal enum HeadJump : byte
{
    None,

    /// <summary>Your room measures from somewhere else now, and where you are and look is its new middle and ahead.</summary>
    Recentred,

    /// <summary>The headset had lost you for a moment. Your room is where it was.</summary>
    Thrown,
}

/// <summary>
/// Notices that your room was centred anew, so that you are put right again, however often that happens in an evening.
///
/// SteamVR's zero alone doesn't say it. After holding the button of a Quest it is always straight over the middle, and as
/// high as your head was: twice from the same place gives the same zero, but your head is thrown to its middle all the
/// same. So a jump of the head that no neck can do counts as well.
/// </summary>
internal sealed class RecentreWatch
{
    private const int SteadyFrames = 3;    // The new zero is known before the head is measured from it.
    private const float Longest = 0.5f;    // Seconds. A zero that never holds still isn't waited for any longer.
    private const int Often = 10;          // So many within a minute: then it isn't you, and your view shall not be dark all the time.
    private const float Soonest = 0.3f, SoonestThen = 2f, Minute = 60f;

    // What a head may do from one picture to the next: metres and degrees, or that much a second in a long picture.
    private static float _far = 0.10f, _turned = 15f, _fastest = 6f, _fastestTurn = 1200f;

    // So near to the middle of the room, and looking so nearly ahead, somebody is right after centring it.
    private static float _middle = 0.15f, _ahead = 12f;

    // A picture that took so long hides a jump. Then so much of one is enough, if it ends in the middle.
    private static float _hitch = 0.15f, _farInHitch = 0.3f, _turnedInHitch = 40f;

    private readonly float[] _before = new float[Often]; // When you were put right, the oldest at _next.
    private int _next, _steady;
    private bool _isKnown, _isOpen, _isRecentred;
    private TennisSteam.Zero _zero;
    private Vector3 _head;
    private float _heading, _at, _took, _openedAt;

    /// <summary>Somebody comes to the table.</summary>
    public void Restart()
    {
        _isKnown = _isOpen = false;
        for (int i = 0; i < Often; i++)
        {
            _before[i] = float.NegativeInfinity;
        }
    }

    /// <summary>He was measured for another reason, so nothing is left to be put right.</summary>
    public void Settle(in TennisSteam.Zero zero)
    {
        _zero = zero;
        _isKnown = _isOpen = false;
    }

    /// <summary>It was seen, and you will be put right in a moment.</summary>
    public bool IsOpen => _isOpen;

    /// <param name="now">Seconds. Once for each new place of the head.</param>
    /// <param name="head">In SteamVR's axes, as its zero.</param>
    /// <param name="heading">Which way it looks there, in degrees.</param>
    /// <param name="isSeen">True in the picture in which it was noticed: the view has jumped already.</param>
    /// <returns>Not None in the one picture in which you have to be put right.</returns>
    public HeadJump Step(float now, in TennisSteam.Zero zero, Vector3 head, float heading, out bool isSeen)
    {
        // After a long picture it is the next one that brings the new place of the head, so the longer of the two counts.
        float seconds = _isKnown ? now - _at : 0f;
        HeadJump jump = _isKnown ? Jump(Math.Max(seconds, _took), _head, _heading, head, heading) : HeadJump.None;
        _took = seconds;
        if (!zero.IsSame(_zero))
        {
            _zero = zero;
            jump = HeadJump.Recentred;
        }
        _isKnown = true;
        _at = now;
        _head = head;
        _heading = heading;
        isSeen = jump != HeadJump.None && !_isOpen;
        if (isSeen)
        {
            _isOpen = true;
            _isRecentred = false;
            _openedAt = now;
        }
        if (!_isOpen)
        {
            return HeadJump.None;
        }
        _isRecentred |= jump == HeadJump.Recentred;
        _steady = jump == HeadJump.None ? _steady + 1 : 0;
        if ((_steady < SteadyFrames && now - _openedAt < Longest) || now < SoonestAt())
        {
            return HeadJump.None;
        }
        _isOpen = false;
        _before[_next] = now;
        _next = (_next + 1) % Often;
        return _isRecentred ? HeadJump.Recentred : HeadJump.Thrown;
    }

    private float SoonestAt()
    {
        float last = _before[(_next + Often - 1) % Often], oldest = _before[_next];
        return last + (last - oldest < Minute ? SoonestThen : Soonest);
    }

    internal static HeadJump Jump(float seconds, Vector3 from, float fromHeading, Vector3 to, float toHeading)
    {
        float far = (to - from).magnitude, turned = Apart(fromHeading, toHeading);
        bool isFar = far > Math.Max(_far, _fastest * seconds), isTurned = turned > Math.Max(_turned, _fastestTurn * seconds);
        bool isHidden = seconds > _hitch && (far > _farInHitch || turned > _turnedInHitch);
        // A quick neck alone never counts: only one that ends where centring the room leaves it.
        return IsInMiddle(to, toHeading) && (isFar || isTurned || isHidden) ? HeadJump.Recentred : isFar ? HeadJump.Thrown : HeadJump.None;
    }

    private static bool IsInMiddle(Vector3 head, float heading) => head.magnitude < _middle && Apart(heading, 0f) < _ahead;

    private static float Apart(float a, float b)
    {
        float turn = Math.Abs(a - b) % 360f;
        return turn > 180f ? 360f - turn : turn;
    }
}

/// <summary>
/// Bats and cues hang low, so most people are bent while they take one, and would be giants as soon as they stand up. So
/// for a few seconds after somebody was measured, his height is looked at again.
///
/// Only upwards: whoever gets smaller later bends down for a ball, and the floor may not follow him.
/// </summary>
internal sealed class RiseWatch
{
    private static float _lasts = 4f, _holds = 0.2f, _stands = 0.4f; // Seconds.
    private static float _least = 0.06f, _still = 0.03f;             // Metres.

    private float _first, _until, _since, _low, _high, _best;
    private bool _isOn, _isLevel;

    /// <param name="head">The height that he was measured with.</param>
    public void Start(float now, float head)
    {
        _first = _best = head;
        _until = now + _lasts;
        _isOn = true;
        _isLevel = false;
    }

    public void Stop() => _isOn = false;

    /// <summary>Once for each new place of the head.</summary>
    /// <param name="isLevel">He looks ahead. Looking down makes the eyes lower than they are.</param>
    /// <param name="mayMove">False while a ball is played. It waits for the end of that.</param>
    /// <returns>How many metres he has to be put lower now, or 0.</returns>
    public float Step(float now, float head, bool isLevel, bool mayMove)
    {
        if (!_isOn)
        {
            return 0f;
        }
        bool isStill = isLevel && _isLevel && Math.Max(_high, head) - Math.Min(_low, head) <= _still;
        _low = isStill ? Math.Min(_low, head) : head;
        _high = isStill ? Math.Max(_high, head) : head;
        _since = isStill ? _since : now;
        _isLevel = isLevel;
        if (isStill && now - _since >= _holds)
        {
            _best = Math.Max(_best, (_low + _high) / 2f); // The lower end may still belong to standing up.
        }
        bool isOver = now >= _until, isStanding = isStill && now - _since >= _stands;
        if (!mayMove || !(isOver || isStanding))
        {
            return 0f;
        }
        _isOn = !isOver;
        float rise = _best - _first;
        if (rise <= _least)
        {
            return 0f;
        }
        _first = _best;
        return rise;
    }
}

/// <summary>
/// The last resort: whatever has gone wrong, nobody stays a dwarf at the table. Somebody who stands still and looks ahead,
/// far from the height that he has chosen, isn't bending down for a ball, so he is measured again.
/// </summary>
internal sealed class HeightWatch
{
    internal const float Off = 0.25f;                   // Metres.
    private static float _sways = 0.08f, _gap = 0.5f;   // Metres to each side, and seconds without a picture.

    private Vector3 _from;
    private float _since, _at;
    private bool _isOn;

    public void Restart() => _isOn = false;

    /// <summary>Once for each new place of the head.</summary>
    /// <param name="off">Metres between his eyes and the height that he has chosen.</param>
    /// <param name="patience">Seconds that he has to stand still.</param>
    /// <returns>True in the picture in which he has to be measured again.</returns>
    public bool Step(float now, Vector3 head, bool isLevel, float off, float patience)
    {
        bool isWrong = isLevel && Math.Abs(off) > Off, isGoingOn = _isOn && now - _at < _gap && (head - _from).magnitude < _sways;
        _at = now;
        if (!isWrong || !isGoingOn)
        {
            _isOn = isWrong;
            _since = now;
            _from = head;
            return false;
        }
        if (now - _since < patience)
        {
            return false;
        }
        _isOn = false;
        return true;
    }
}
