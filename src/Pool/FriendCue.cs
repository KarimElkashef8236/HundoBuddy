using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The friend's cue, hands and head for the picture: a tenth of a second late and evenly, whatever the line does. Knows
/// how his clock and mine go together, so his balls begin to run when his drawn cue meets them.
///
/// No clock is shared. His packets usually arrive the same time after the moment that they show, so the middle of the last
/// ones tells where his time lies in mine. That is followed slowly: a cue that is aimed must not twitch because the line
/// does.
/// </summary>
internal sealed class FriendCue
{
    /// <summary>Seconds between his picture and mine, on top of the way here.</summary>
    internal static double Late = 0.1;

    /// <summary>Seconds without a word after which his cue is taken away.</summary>
    private static double _goneAfter = 0.5;
    /// <summary>Seconds that my idea of his clock may move in a second. Further off than the other one: it is another clock.</summary>
    private static double _follows = 0.05, _otherClock = 1.0;

    private const int Room = 16;
    /// <summary>No game runs for more seconds than this. Beyond it a time has no milliseconds left.</summary>
    private const double Longest = 1e9;

    /// <summary>The last things that were heard of one kind, in the order of his time.</summary>
    private sealed class Trail<T> where T : struct
    {
        public readonly double[] Times = new double[Room];
        public readonly T[] Things = new T[Room];
        public int Count;
        public double HeardAt;

        public void Add(double time, in T thing, double now)
        {
            int at = Count;
            while (at > 0 && Times[at - 1] > time)
            {
                at--;
            }
            if (at > 0 && Times[at - 1] == time)
            {
                return; // It came twice.
            }
            if (Count == Room)
            {
                if (at == 0)
                {
                    return; // Older than all of them.
                }
                Array.Copy(Times, 1, Times, 0, --at);
                Array.Copy(Things, 1, Things, 0, at);
            }
            else
            {
                Array.Copy(Times, at, Times, at + 1, Count - at);
                Array.Copy(Things, at, Things, at + 1, Count - at);
                Count++;
            }
            Times[at] = time;
            Things[at] = thing;
            HeardAt = Math.Max(HeardAt, now);
        }

        /// <summary>The two around this moment, and how far it is from the first to the second.</summary>
        public double Around(double time, out T before, out T after)
        {
            int at = Count - 1;
            while (at > 0 && Times[at] > time)
            {
                at--;
            }
            int next = Math.Min(at + 1, Count - 1);
            before = Things[at];
            after = Things[next];
            double length = Times[next] - Times[at];
            return length > 0 ? Math.Max(0, Math.Min(1, (time - Times[at]) / length)) : 0;
        }
    }

    private readonly Trail<CueMessage> _cues = new();
    private readonly Trail<HandsMessage> _hands = new();
    private readonly Middle _offsets = new(32);
    private double _newest = double.NegativeInfinity, _offset, _followedAt;

    /// <param name="head">The time that his packet says, in his seconds.</param>
    public void Hear(double head, in CueMessage cue, double now)
    {
        if (Follow(head, now))
        {
            _cues.Add(head, cue, now);
        }
    }

    public void Hear(double head, in HandsMessage hands, double now)
    {
        if (Follow(head, now))
        {
            _hands.Add(head, hands, now);
        }
    }

    private bool Follow(double head, double now)
    {
        if (!(Math.Abs(head) < Longest))
        {
            return false; // Also when it is no number at all.
        }
        double offset = now - head;
        if (_offsets.Count > 0 && Math.Abs(offset - _offset) > _otherClock)
        {
            if (head < _newest && offset > _offset && offset - _offset < 10 * _otherClock)
            {
                return false; // An old one that was stuck somewhere.
            }
            Clear(); // His game has started anew, or mine stood still for a while.
        }
        if (head > _newest) // The cue and the hands of one packet have the same time, and count once.
        {
            _newest = head;
            _offsets.Add(offset);
            double usual = _offsets.MiddleHalf, most = _follows * Math.Max(0, now - _followedAt);
            _offset = _offsets.Count < 8 ? usual : _offset + Math.Max(-most, Math.Min(most, usual - _offset));
            _followedAt = now;
        }
        return true;
    }

    /// <summary>When a moment of his is seen here. The stamp is what <see cref="StrikeMessage.At"/> has.</summary>
    public double SeenAt(int stamp, double now)
    {
        if (_offsets.Count == 0)
        {
            return now;
        }
        long newest = (long)Math.Floor(_newest * 1000);
        double his = (newest + (short)(stamp - newest)) / 1000.0;
        double seen = his + _offset + Late;
        // Nobody waits longer than this, whatever a stamp says.
        return seen > now && seen < now + 1 ? seen : now;
    }

    /// <summary>His cue at this moment. False when nothing came for half a second: then it is taken away.</summary>
    public bool TryCue(double shown, out CueMessage cue)
    {
        cue = default;
        if (!IsThere(_cues.Count, _cues.HeardAt, shown))
        {
            return false;
        }
        double part = _cues.Around(shown - _offset - Late, out cue, out CueMessage after);
        if (after.Cue != cue.Cue)
        {
            return true; // He has just taken another one. Between a long and a short cue there is nothing.
        }
        cue.Tip = Mix(cue.Tip, after.Tip, part);
        V3 way = Mix(cue.Way, after.Way, part);
        cue.Way = way.Len > 1e-3 ? way * (1 / way.Len) : cue.Way;
        cue.Fist += (after.Fist - cue.Fist) * part;
        return true;
    }

    public bool TryHands(double shown, out HandsMessage hands)
    {
        hands = default;
        if (!IsThere(_hands.Count, _hands.HeardAt, shown))
        {
            return false;
        }
        double part = _hands.Around(shown - _offset - Late, out hands, out HandsMessage after);
        hands.Bridge = Mix(hands.Bridge, after.Bridge, part);
        hands.Eyes = Mix(hands.Eyes, after.Eyes, part);
        return true;
    }

    public void Clear()
    {
        _cues.Count = _hands.Count = 0;
        _cues.HeardAt = _hands.HeardAt = _newest = double.NegativeInfinity;
        _offsets.Clear();
        _offset = _followedAt = 0;
    }

    private static bool IsThere(int count, double heardAt, double shown) => count > 0 && shown - heardAt < _goneAfter + Late;

    private static V3 Mix(V3 from, V3 to, double part) => V3.Add(from, to - from, part);
}
