using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>What a line does to messages. Seconds, and shares of all packets.</summary>
internal struct LineKind
{
    public double Ping, Jitter, Loss;

    /// <summary>Everything arrives a second time, a bit later.</summary>
    public bool IsDoubled;

    /// <summary>What is on its way when the line is cut never arrives. Else what has to arrive does so afterwards.</summary>
    public bool ForgetsEvents;
}

/// <summary>
/// The way from one PC to the other through a server. Events arrive for sure and in order: a lost one is sent again, and
/// everything behind it waits. Packets of the stream may get lost, and one that was overtaken is dropped.
/// </summary>
internal sealed class BadLink : ITennisLink
{
    internal struct Parcel
    {
        public double Sent, At;
        public byte Type, Data;
        public bool IsStream, HasCopy, HasHand;
        public double Head;
        public Seven Floats, Copy, Hand;
        public string Sheet;
    }

    private const double Server = 0.015, Resend = 0.025, RoundTrips = 2.1;

    private readonly LineKind _line;
    private readonly Random _random;
    private readonly Queue<Parcel> _events = new();
    private readonly List<Parcel> _rest = new();
    private double _lastEvent, _newestStream = double.MinValue;

    public BadLink(LineKind line, int seed)
    {
        _line = line;
        _random = new Random(seed);
    }

    /// <summary>The time in the world, which no PC knows.</summary>
    public double Time;
    public double CutFrom = double.MaxValue, CutUntil = double.MinValue;

    /// <summary>With every event that goes out, right after the match has changed.</summary>
    public Action<Parcel> OnSent;

    /// <summary>Right before an event goes out. It may let the line die at this very moment.</summary>
    public Action<Parcel> OnSending;

    private bool IsCut => Time >= CutFrom && Time < CutUntil;

    private double Way() => _line.Ping / 2 + Server * _random.NextDouble() - _line.Jitter * Math.Log(1 - _random.NextDouble());

    private bool IsLost => _random.NextDouble() < _line.Loss;

    public void Event(byte type, byte data, in Seven floats, bool isUrgent)
    {
        var parcel = new Parcel { Type = type, Data = data, Floats = floats };
        OnSending?.Invoke(parcel);
        Send(ref parcel);
        OnSent?.Invoke(parcel);
    }

    private void Send(ref Parcel parcel)
    {
        parcel.Sent = Time;
        if (IsCut && _line.ForgetsEvents)
        {
            return;
        }
        double at = Time + Way() + (IsLost ? Resend + RoundTrips * _line.Ping : 0);
        at = IsCut ? CutUntil + Way() : at;
        parcel.At = _lastEvent = Math.Max(_lastEvent, at);
        _events.Enqueue(parcel);
        if (_line.IsDoubled)
        {
            parcel.At = _lastEvent += 0.01 * _random.NextDouble();
            _events.Enqueue(parcel);
        }
    }

    public void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand)
    {
        for (int i = _line.IsDoubled ? 2 : 1; i > 0; i--)
        {
            if (!IsLost && !IsCut)
            {
                _rest.Add(new Parcel
                {
                    IsStream = true, Sent = Time, At = Time + Way(), Head = head, Floats = bat, HasCopy = hasCopy, Copy = copy, HasHand = hasHand, Hand = hand,
                });
            }
        }
    }

    public void Sheet(string text)
    {
        _rest.RemoveAll(parcel => parcel.Sheet != null && parcel.At > Time + 0.3);
        if (!IsCut)
        {
            _rest.Add(new Parcel { Sheet = text, Sent = Time, At = Time + 2 * Way() + 0.05 });
        }
    }

    /// <summary>What is on its way when the line breaks.</summary>
    public void Break()
    {
        _rest.RemoveAll(parcel => parcel.At >= CutFrom);
        if (_line.ForgetsEvents)
        {
            _events.Clear();
            return;
        }
        for (int i = _events.Count; i > 0; i--)
        {
            Parcel parcel = _events.Dequeue();
            parcel.At = Math.Max(parcel.At, CutUntil);
            _events.Enqueue(parcel);
        }
        _lastEvent = Math.Max(_lastEvent, CutUntil);
    }

    /// <summary>The game was started anew. Nothing old gets there.</summary>
    public void Clear()
    {
        _events.Clear();
        _rest.Clear();
    }

    /// <summary>The next one that has arrived by now.</summary>
    public bool TryNext(out Parcel parcel)
    {
        for (int i = 0; i < _rest.Count; i++)
        {
            parcel = _rest[i];
            if (parcel.At > Time)
            {
                continue;
            }
            _rest.RemoveAt(i--);
            if (!parcel.IsStream || parcel.Sent >= _newestStream)
            {
                _newestStream = parcel.IsStream ? parcel.Sent : _newestStream;
                return true;
            }
        }
        if (_events.Count > 0 && _events.Peek().At <= Time)
        {
            parcel = _events.Dequeue();
            return true;
        }
        parcel = default;
        return false;
    }
}
