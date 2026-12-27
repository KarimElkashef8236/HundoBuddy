using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// The way from one PC to the other, worse than Nitrox ever is: everything can get lost, come twice, or be overtaken. What
/// is sent goes through the real codec, so only what fits into a message arrives.
/// </summary>
internal sealed class PoolBadLine : IPoolLine, IPoolCrowd
{
    internal struct Parcel
    {
        public double At, Head;
        public byte Type, Data; // Type 0: a sheet, 1: the stream, 2: a sheet for somebody who looks on.
        public Seven Floats, Other;
        public bool HasOther;
        public string Sheet;
    }

    // What is sent for an onlooker has its own luck. So the same evening can be played with him and without him.
    private readonly Random _random, _crowds;
    private readonly List<Parcel> _way = new();

    public PoolBadLine(int seed)
    {
        _random = new Random(seed);
        _crowds = new Random(~seed);
    }

    /// <summary>Everybody else hears all of it as well, each over a line of his own.</summary>
    public readonly List<PoolBadLine> Also = new();

    /// <summary>The time in the world, which no PC knows.</summary>
    public double Time;
    public double Loss, Doubled, Fastest = 0.03, Slowest = 0.05;
    public double CutFrom = double.MaxValue, CutUntil = double.MinValue;

    /// <summary>Changes a strike on its way, for a friend whose PC computes something else.</summary>
    public Func<StrikeMessage, StrikeMessage> Bend;

    /// <summary>Says true for what shall not arrive.</summary>
    public Predicate<Parcel> Eats;

    public int Events, Sheets, LongestSheet, ForCrowd;

    private bool IsCut => Time >= CutFrom && Time < CutUntil;

    public void Strike(in StrikeMessage message) => Send(PeerEvents.PoolStrike, 0, PoolCodec.Pack(Bend != null ? Bend(message) : message));

    public void Touches(in TouchMessage message)
    {
        Seven floats = PoolCodec.Pack(message, out byte data);
        Send(PeerEvents.PoolTouches, data, floats);
    }

    public void Act(in ActMessage message) => Send(PeerEvents.PoolAct, 0, PoolCodec.Pack(message));

    public void Beat(in PoolBeat message) => Send(PeerEvents.PoolBeat, 0, PoolCodec.Pack(message));

    public void Table(in PoolTableMessage message) => Send(PeerEvents.PoolTable, 0, PoolCodec.Pack(message));

    public void Stream(double head, in CueMessage cue, bool hasOther = false, in CueMessage other = default) => Send(new Parcel
    {
        Type = 1, Head = head, Floats = PoolCodec.Pack(cue), HasOther = hasOther, Other = PoolCodec.Pack(other, PoolCodec.OtherCueEntry),
    }, 0);

    void IPoolCrowd.Struck(in StrikeMessage message, double at)
    {
        StrikeMessage seen = message;
        seen.At = PoolWire.Stamp(at);
        Send(PeerEvents.PoolSeen, 0, PoolCodec.Pack(seen, PeerEvents.PoolSeen));
    }

    void IPoolCrowd.Touched(in TouchMessage message)
    {
        Seven floats = PoolCodec.Pack(message, out byte data, PeerEvents.PoolSeen);
        Send(PeerEvents.PoolSeen, data, floats);
    }

    void IPoolCrowd.Lies(string text) => Send(new Parcel { Type = 2, Sheet = text }, 0.05);

    public void Sheet(string text)
    {
        Sheets++;
        LongestSheet = Math.Max(LongestSheet, text.Length);
        Send(new Parcel { Sheet = text }, 0.05);
    }

    private void Send(byte type, byte data, in Seven floats)
    {
        Events++;
        Send(new Parcel { Type = type, Data = data, Floats = floats }, 0);
    }

    private void Send(Parcel parcel, double later)
    {
        foreach (PoolBadLine line in Also)
        {
            line.Send(parcel, later);
        }
        bool isForCrowd = parcel.Type is PeerEvents.PoolSeen or 2;
        ForCrowd += isForCrowd ? 1 : 0;
        Random random = isForCrowd ? _crowds : _random;
        if (Eats != null && Eats(parcel))
        {
            return;
        }
        for (int i = random.NextDouble() < Doubled ? 2 : 1; i > 0; i--)
        {
            if (!IsCut && random.NextDouble() >= Loss)
            {
                parcel.At = Time + later + Fastest + (Slowest - Fastest) * random.NextDouble();
                _way.Add(parcel);
            }
        }
    }

    /// <summary>The next one that has arrived by now. What was on its way when the line was cut never does.</summary>
    public bool TryNext(out Parcel parcel)
    {
        int first = -1;
        for (int i = _way.Count - 1; i >= 0; i--)
        {
            if (IsCut && _way[i].At > CutFrom)
            {
                _way.RemoveAt(i);
                first--;
            }
        }
        first = -1;
        for (int i = 0; i < _way.Count; i++)
        {
            if (_way[i].At <= Time && (first < 0 || _way[i].At < _way[first].At))
            {
                first = i;
            }
        }
        parcel = first >= 0 ? _way[first] : default;
        if (first >= 0)
        {
            _way.RemoveAt(first);
        }
        return first >= 0;
    }

    public void Clear() => _way.Clear();
}
