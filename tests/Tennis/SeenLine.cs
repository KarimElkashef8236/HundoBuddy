using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>The way from a player's PC to somebody who only looks on. Events arrive for sure and in order, packets may get lost.</summary>
internal sealed class SeenLine : ISeenLink
{
    private struct Parcel
    {
        public double At, Head;
        public SeenKind Kind; // None: a packet of the stream.
        public Seven Floats, Bat, Other;
        public bool HasBat, HasOther;
    }

    private const double Server = 0.015;

    private readonly double _ping, _jitter, _loss;
    private readonly Random _random;
    private readonly List<Parcel> _under = new();
    private double _lastEvent;

    public SeenLine(double ping, double jitter, double loss, int seed)
    {
        _ping = ping;
        _jitter = jitter;
        _loss = loss;
        _random = new Random(seed);
    }

    public double Time;

    /// <summary>Until then everything is lost, as for somebody who isn't there yet.</summary>
    public bool IsDeaf;
    public int Events, Packets;
    public readonly Dictionary<SeenKind, int> Kinds = new();

    private double Way() => _ping / 2 + Server * _random.NextDouble() - _jitter * Math.Log(1 - _random.NextDouble());

    public void Event(SeenKind kind, in Seven floats, bool isUrgent)
    {
        Events++;
        Kinds.TryGetValue(kind, out int count);
        Kinds[kind] = count + 1;
        if (IsDeaf)
        {
            return;
        }
        double at = Time + Way() + (_random.NextDouble() < _loss ? 0.025 + 2.1 * _ping : 0);
        _lastEvent = Math.Max(at, _lastEvent);
        _under.Add(new Parcel { At = _lastEvent, Kind = kind, Floats = floats });
    }

    public void Stream(double head, bool hasBat, in Seven bat, bool hasOther, in Seven other, in Seven ball)
    {
        Packets++;
        if (!IsDeaf && _random.NextDouble() >= _loss)
        {
            _under.Add(new Parcel { At = Time + Way(), Head = head, HasBat = hasBat, Bat = bat, HasOther = hasOther, Other = other, Floats = ball });
        }
    }

    /// <summary>What has arrived by now.</summary>
    /// <param name="shown">Of the one who looks on, by his own clock.</param>
    public void Bring(TennisOnlooker onlooker, double now, double shown)
    {
        _under.Sort((a, b) => a.At.CompareTo(b.At));
        int count = 0;
        while (count < _under.Count && _under[count].At <= Time)
        {
            Parcel parcel = _under[count++];
            if (parcel.Kind != SeenKind.None)
            {
                onlooker.OnEvent(parcel.Kind, parcel.Floats, now);
            }
            else
            {
                onlooker.OnStream(parcel.Head, parcel.HasBat, parcel.Bat, parcel.HasOther, parcel.Other, true, parcel.Floats, shown);
            }
        }
        _under.RemoveRange(0, count);
    }
}
