using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Counts how often a fist is shaken, the way you do before rock, paper, scissors: down, back up, three times in a
/// steady rhythm.
///
/// A high five and a knock go forward and happen once, waving goes sideways and has an open hand, and whoever pulls or
/// carries something doesn't bob evenly. None of that gets to three. The heights have to be measured from your eyes,
/// so that a moving ship or a step doesn't count. Pure sums.
/// </summary>
internal sealed class ShakeCounter
{
    internal const int Enough = 3;
    private const float Depth = 0.07f;                       // Metres that a stroke goes down at least.
    private const float Turned = 0.015f;                     // It has ended once the hand is this far up again,
    private const float Rest = 0.07f;                        // or hasn't gone further down for so many seconds.
    private const float Longest = 0.6f;                      // Seconds a stroke may take.
    private const float Soonest = 0.18f, Latest = 1.1f;      // Seconds between two of them.
    private const float Straight = 0.7f;                     // How far it may go sideways, as a share of the way down.
    private const float Jump = 0.25f;                        // Metres in one frame. The view was recentred.
    private const float Forget = 0.15f;                      // Seconds without a reading.

    private bool _known, _falls;
    private float _at, _topAt, _lowAt, _endedAt;
    private Vector3 _place, _top, _low;

    /// <summary>Strokes in a row so far.</summary>
    public int Count { get; private set; }

    /// <summary>Once per frame.</summary>
    /// <param name="place">Where the hand is, measured from your eyes.</param>
    /// <param name="fist">Whether it is closed. The last stroke may open it, because that is how you show paper.</param>
    /// <returns>True in the frame in which a stroke ends.</returns>
    public bool Step(float now, Vector3 place, bool fist)
    {
        bool follows = _known && now > _at && now - _at < Forget && (place - _place).sqrMagnitude < Jump * Jump;
        _at = now;
        _place = place;
        if (!follows || (!fist && !(Count == Enough - 1 && _falls)))
        {
            Clear();
            _known = fist;
            _top = _low = place;
            _topAt = _lowAt = now;
            return false;
        }
        if (Count > 0 && now - _endedAt > Latest)
        {
            Count = 0;
        }
        if (!_falls)
        {
            if (_top.y - place.y > Turned)
            {
                _falls = true;
                _low = place;
                _lowAt = now;
                return false;
            }
            // A stroke begins when the hand leaves the top, however long it waited there for the friend's.
            _top = new Vector3(place.x, Mathf.Max(_top.y, place.y), place.z);
            _topAt = now;
            return false;
        }
        if (place.y < _low.y)
        {
            _low = place;
            _lowAt = now;
        }
        if (place.y - _low.y < Turned && now - _lowAt < Rest)
        {
            return false;
        }
        _falls = false;
        Vector3 way = _low - _top;
        float down = -way.y, aside = Mathf.Sqrt(way.x * way.x + way.z * way.z);
        bool good = down >= Depth && aside <= down * Straight && _lowAt - _topAt <= Longest
                    && (Count == 0 || now - _endedAt >= Soonest);
        _top = place;
        _topAt = now;
        if (!good)
        {
            Count = down >= Depth ? 0 : Count; // Trembling at the bottom isn't a stroke, but no mistake either.
            return false;
        }
        Count = Math.Min(Count + 1, Enough);
        _endedAt = now;
        return true;
    }

    public void Clear()
    {
        _known = _falls = false;
        Count = 0;
    }
}

/// <summary>
/// Reads which sign a hand shows after the last stroke.
///
/// Touch controllers don't see single fingers: the grip moves the middle, ring and little finger together, and only
/// the index finger is on its own. So scissors is the index finger out of a fist, with or without the middle one,
/// paper is an open hand, and a hand that stays closed is a rock. It waits until the hand has made up its mind.
/// </summary>
internal sealed class SignReader
{
    private static float _open = 0.4f, _out = 0.2f, _outOfFist = 0.35f, _opened = 0.2f;
    private static float _paperFor = 0.1f, _scissorsFor = 0.3f, _notBefore = 0.12f, _until = 0.75f;

    private float _began, _since, _index;
    private HandSign _sign;

    /// <param name="index">How closed the index finger was in the fist. It rests on the trigger there.</param>
    public void Begin(float now, float index)
    {
        _began = _since = now;
        _index = index;
        _sign = HandSign.Rock;
    }

    /// <summary>What the fingers show in this moment.</summary>
    internal static HandSign Look(float[] curls, float indexInFist)
    {
        if (curls[3] < _open) // The ring finger, because with single fingers the middle one belongs to scissors as well.
        {
            return HandSign.Paper;
        }
        return curls[1] < _out || (curls[1] < _outOfFist && curls[1] < indexInFist - _opened) ? HandSign.Scissors : HandSign.Rock;
    }

    /// <summary>None until it is decided.</summary>
    public HandSign Step(float now, float[] curls)
    {
        HandSign sign = Look(curls, _index);
        if (sign != _sign)
        {
            _sign = sign;
            _since = now;
        }
        // Scissors has to stay longer than paper: the index finger is often out before the others follow. And a hand
        // that stays closed may still open.
        bool steady = sign != HandSign.Rock && now - _since >= (sign == HandSign.Paper ? _paperFor : _scissorsFor)
                      && now - _began >= _notBefore;
        return steady || now - _began >= _until ? sign : HandSign.None;
    }
}

/// <summary>
/// One round between two players, as one of the two games sees it.
///
/// It begins once both have shaken their fist three times at about the same moment, and nobody's sign is shown before
/// the other one's has arrived. Each game decides that by itself, from the same messages. Only the moments aren't the
/// same: whoever was first gets the other one's message later than it was sent. So the second one says whether it was
/// in time, or near the limit one game would count a round that the other never saw.
/// </summary>
internal sealed class DuelRound
{
    public enum News { None, Begins, Reveals, Fails }

    internal const float Together = 1.2f; // Seconds between the two third strokes.
    private const float OnItsWay = 1f;     // Seconds more for an answer to arrive.
    private const float WaitFor = 4f;      // For the other sign. It is on its way for less than a second.

    private float _mineAt = float.NegativeInfinity, _theirsAt = float.NegativeInfinity;

    public HandSign Mine { get; private set; }
    public HandSign Theirs { get; private set; }
    public bool On { get; private set; }

    /// <summary>You have shaken three times. What you showed the last time doesn't count any more.</summary>
    /// <returns>True when they had shaken before you, not too long ago. Their game has to know that.</returns>
    public bool Ready(float now)
    {
        if (On)
        {
            return false;
        }
        _mineAt = now;
        Mine = HandSign.None;
        return now - _theirsAt <= Together;
    }

    /// <param name="answers">Whether their game says that they were in time after you.</param>
    public void TheirReady(float now, bool answers)
    {
        if (!On)
        {
            _theirsAt = answers && now - _mineAt <= Together + OnItsWay ? _mineAt : now;
            Theirs = HandSign.None;
        }
    }

    public void Show(HandSign sign) => Mine = sign;

    /// <summary>Their sign. It can't overtake the message that they are ready.</summary>
    public void TheyShow(HandSign sign) => Theirs = sign;

    public News Step(float now)
    {
        if (!On)
        {
            if (Math.Abs(_mineAt - _theirsAt) <= Together)
            {
                On = true;
                return News.Begins;
            }
            return News.None;
        }
        if (Mine != HandSign.None && Theirs != HandSign.None)
        {
            return News.Reveals;
        }
        return now - Math.Max(_mineAt, _theirsAt) > WaitFor ? News.Fails : News.None;
    }

    public void Clear()
    {
        _mineAt = _theirsAt = float.NegativeInfinity;
        Mine = Theirs = HandSign.None;
        On = false;
    }
}

/// <summary>Rounds won by the two of you, until one has three. Both games count the same rounds.</summary>
internal sealed class DuelMatch
{
    private const float Forget = 120f; // Seconds after which a new match begins.

    private float _at = float.NegativeInfinity;

    public int Mine { get; private set; }
    public int Theirs { get; private set; }

    /// <summary>Above 0 when you have won the match, below 0 when they have.</summary>
    public int Winner => Mine >= Signs.Wins ? 1 : Theirs >= Signs.Wins ? -1 : 0;

    /// <summary>Before a round: an old match, or one that is over, doesn't go on.</summary>
    public void Prepare(float now)
    {
        if (Winner != 0 || now - _at > Forget)
        {
            Mine = Theirs = 0;
        }
    }

    /// <summary>What the friend's game says before a round. A lost round doesn't stay lost for one of you only.</summary>
    public void Agree(int mine, int theirs)
    {
        if (mine < Signs.Wins && theirs < Signs.Wins)
        {
            Mine = Math.Max(Mine, mine);
            Theirs = Math.Max(Theirs, theirs);
        }
    }

    public void Round(float now, int better)
    {
        _at = now;
        Mine += better > 0 ? 1 : 0;
        Theirs += better < 0 ? 1 : 0;
    }

    public void Clear()
    {
        _at = float.NegativeInfinity;
        Mine = Theirs = 0;
    }
}
