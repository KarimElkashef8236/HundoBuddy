using System;

namespace HundoBuddy;

/// <summary>
/// The shutters of an alcove. They stay open for a while after nobody needs them, so that they don't clap open and shut
/// while you look through the list.
/// </summary>
internal sealed class AlcoveDoor
{
    // Seconds.
    internal static float Takes = 0.35f, StaysFor = 4f;

    private float _idle = float.MaxValue;
    private int _way;

    /// <summary>From 0, closed, to 1.</summary>
    public float Open { get; private set; }

    /// <summary>Every frame.</summary>
    /// <param name="isWanted">Something is in there or about to be.</param>
    /// <returns>Whether the shutters set off just now.</returns>
    public bool Step(bool isWanted, float seconds)
    {
        _idle = isWanted ? 0f : _idle >= StaysFor ? _idle : _idle + seconds;
        float to = _idle < StaysFor ? 1f : 0f;
        int way = Math.Sign(to - Open);
        bool setsOff = way != 0 && way != _way;
        _way = way;
        Open = way > 0 ? Math.Min(1f, Open + seconds / Takes) : way < 0 ? Math.Max(0f, Open - seconds / Takes) : Open;
        return setsOff;
    }
}

/// <summary>
/// Decides when a thing in your hand is put into the alcove: when you let go of it in there, or when it rests in there for
/// a moment. For something from your bag no button has to be pressed all the time, so there is not always a grip that
/// could open. (A grip that closes around it in there puts it away as well. That is up to HandDesk.)
///
/// What you have just taken out isn't put back by itself, only when you let go of it on purpose. Many players only tap the
/// grip to take something. That isn't letting go.
/// </summary>
internal sealed class AlcoveHand
{
    internal enum Says
    {
        Nothing,

        /// <summary>It is about to go. To be felt.</summary>
        Soon,
        Put,
    }

    // Seconds.
    internal static float Rests = 0.6f, Tap = 0.3f;

    private const int Warnings = 2;

    private object _inside, _outside, _held;
    private bool _wasClosed = true, _isDone, _isResting;
    private float _closedAt = float.PositiveInfinity, _heldSince, _restsSince;
    private int _warned;

    /// <summary>Every frame.</summary>
    /// <param name="thing">What the hand holds, or null.</param>
    /// <param name="rests">Whether the hand is so far in that it can only mean the alcove, and holds something that is put
    /// away without a grip.</param>
    /// <param name="isClosed">The grip.</param>
    public Says Step(object thing, bool isInside, bool rests, bool isClosed, float now)
    {
        bool opened = _wasClosed && !isClosed;
        if (isClosed && (!_wasClosed || _closedAt > now)) // Or it was closed already when it came into sight.
        {
            _closedAt = now;
        }
        _wasClosed = isClosed;
        if (!ReferenceEquals(thing, _held))
        {
            _held = thing;
            _heldSince = now;
        }
        if (thing == null || !isInside)
        {
            _outside = thing;
            _inside = null;
            _isResting = false;
            return Says.Nothing;
        }
        if (!ReferenceEquals(thing, _inside))
        {
            _inside = thing;
            _isDone = false;
            _isResting = false;
        }
        if (_isDone)
        {
            return Says.Nothing;
        }
        if (opened && now - Math.Max(_closedAt, _heldSince) >= Tap) // It may have come into the hand only just now.
        {
            _isDone = true;
            return Says.Put;
        }
        if (!rests || !ReferenceEquals(thing, _outside)) // It was taken out of here and hasn't left yet.
        {
            _isResting = false;
            return Says.Nothing;
        }
        if (!_isResting)
        {
            _isResting = true;
            _restsSince = now;
            _warned = 0;
        }
        if (now - _restsSince >= Rests)
        {
            _isDone = true;
            return Says.Put;
        }
        if (_warned < Warnings && now - _restsSince >= Rests * (_warned + 1) / (Warnings + 1))
        {
            _warned++;
            return Says.Soon;
        }
        return Says.Nothing;
    }

    /// <summary>It was put away in another way, or can't be. It has to leave before anything else happens with it.</summary>
    public void Done() => _isDone = true;

    /// <summary>The hand can't be seen, or is needed elsewhere.</summary>
    public void Lost()
    {
        _inside = _outside = _held = null;
        _isResting = false;
        _wasClosed = true;
        _closedAt = float.PositiveInfinity;
    }
}
