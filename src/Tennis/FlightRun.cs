using System;

namespace HundoBuddy.Tennis;

/// <summary>
/// A ball on its way, in steps of 4 ms. <see cref="Flight"/> lets it run once and writes everything down; the help for a
/// stroke lets it run many times and only wants to know how it ends. It is a struct, so trying costs no memory.
///
/// Near the net and the rim of the table a step is cut into small ones, because a fast ball would go through them in one.
/// Both PCs work out the same flight, so the rule of <see cref="Ball"/> holds here, too: only + - * / and square roots.
/// </summary>
internal struct FlightRun
{
    private const int Small = 16, SmallWhenSlow = 4;
    private const double Slow = 0.6;      // m/s. A slower ball gets fewer small steps, or one that dies at the net costs too much.
    private const double Leaning = 0.02; // m/s. A ball that touches the net no faster than this leans on it.
    private const double Longer = Flight.Step * 1.05, Spare = 0.0005; // The way within a step, with room for how it bends.
    private const double Behind = 0.02;   // Metres past the end line at which a ball is out. Before that it can still meet the edge.
    private const double Dead = 0.3;      // m/s upwards after a bounce on the floor. A slower ball stays there.
    private const byte Open = 255;

    private readonly Flight _book; // Null: nobody writes this flight down.
    private readonly Side _to;     // The receiver.
    private readonly HitKind _kind;
    private readonly double _way;  // 1 when the receiver's end is at x > 0.

    private V3 _p, _v, _w;
    private double _time;          // Ball time at the start of the present small step.
    private double _atEdge;        // When it touched the edge last.
    private bool _rolls, _hasNet, _hasOwnCourt, _hasTheirCourt, _hasPast, _hasSide;
    private byte _card;

    public FlightRun(in Launch start, Flight book)
    {
        this = default;
        _book = book;
        _to = Sides.Other(start.By);
        _kind = start.Kind;
        _way = -Sides.Sign(start.By);
        _p = start.P;
        _v = start.V;
        _w = start.W;
        _card = Open;
        _atEdge = -1.0;
        Lands = double.NaN;
        CameDown = start.P;
    }

    public bool HasCard => _card != Open;
    public byte Card => _card;
    public double CardTime { get; private set; }
    public double Lands { get; private set; }
    public bool IsOver { get; private set; }
    public double End { get; private set; }

    /// <summary>Whether <see cref="CameDown"/> is known: on the table, or where it fell past the table's height beside it.</summary>
    public bool HasComeDown { get; private set; }
    public V3 CameDown { get; private set; }

    /// <summary>Step number k. False when the ball lies on the floor.</summary>
    public bool Next(int k)
    {
        double from = k * Flight.Step;
        int parts = Parts();
        if (parts <= 1)
        {
            _time = from;
            Move(Flight.Step, parts == 1);
        }
        else
        {
            double h = Flight.Step / parts;
            for (int i = 0; i < parts && !IsOver; i++)
            {
                _time = from + i * h;
                Move(h, true);
            }
        }
        if (IsOver)
        {
            return false;
        }
        _book?.AddStep(k + 1, _p, _v, _w);
        return true;
    }

    /// <summary>The time is up.</summary>
    public void Finish(double time)
    {
        if (!IsOver)
        {
            IsOver = true;
            End = time;
        }
        if (!HasCard)
        {
            Settle(Missed(), End);
        }
        ComeDown(_p);
    }

    // In how many parts this step is made. 0: in one, and nothing of net and rim is near.
    private int Parts()
    {
        double speed = _v.Len, reach = speed * Longer + Spare;
        double x = Math.Abs(_p.x), y = Math.Abs(_p.y);
        bool isAtNet = x < Ball.NetReach + reach && y < Ball.NetHalfWidth + reach && _p.z > 0.0 && _p.z < Ball.NetHeight + Ball.R + reach;
        if (isAtNet && _p.z > Ball.CordHeight - reach || IsNearRim(x, y, reach))
        {
            return speed < Slow ? SmallWhenSlow : Small;
        }
        // A ball that goes away from the net doesn't touch it, unless its spin turns it back at a bounce.
        if (!isAtNet || _p.x * _v.x > 0.0 && _p.z > Ball.R + reach)
        {
            return 0;
        }
        // The mesh only cares for how fast the ball comes, not for how it jumps.
        double towards = Math.Abs(_v.x);
        return towards < Leaning ? 1 : towards < Slow ? SmallWhenSlow : Small;
    }

    // Whether the ball could touch the edge or the side of the table in this step.
    private bool IsNearRim(double x, double y, double reach)
    {
        double beyondX = x - Ball.HalfLength, beyondY = y - Ball.HalfWidth, outside = beyondX > beyondY ? beyondX : beyondY;
        return outside > -reach && outside < Ball.R + reach && _p.z < Ball.R + reach && _p.z > Ball.Under - Ball.R - reach;
    }

    private void Move(double h, bool isNear)
    {
        Free();
        V3 p0 = _p;
        double z0 = _p.z;
        if (_rolls)
        {
            Ball.Roll(ref _p, ref _v, ref _w, h);
            _rolls = Ball.IsOverTop(_p);
        }
        else if (Ball.Advance(ref _p, ref _v, ref _w, h, false, out Ball.Bounce bounce))
        {
            Landed(bounce, h);
        }
        else if (z0 >= Ball.R && _p.z < Ball.R)
        {
            ComeDown(V3.Add(p0, _p - p0, (z0 - Ball.R) / (z0 - _p.z)));
        }
        if (isNear)
        {
            TouchNet(h);
            TouchRim(h);
        }
        FromBelow(p0, h);
        if (!Ball.IsWellInside(_p))
        {
            TouchHall(p0, h);
        }
        if (!IsOver)
        {
            GoPast(p0, h);
        }
    }

    // A ball may come over the rim a hair too low, or start there, because its place is sent in steps of 0.25 mm. It would
    // fall through the table.
    private void Free()
    {
        if (_rolls || !(_p.z < Ball.R) || !(_p.z > Ball.Under - Ball.R) || !Ball.IsOverTop(_p))
        {
            return;
        }
        if (_p.z < 0.5 * Ball.Under)
        {
            _p.z = Ball.Under - Ball.R;
            if (_v.z > 0.0)
            {
                V3 speed = _v, spin = _w;
                Ball.BounceBelow(ref _v, ref _w);
                Turned(_time, _p, speed, spin);
            }
            return;
        }
        _p.z = Ball.R;
        if (_v.z < 0.0)
        {
            var bounce = new Ball.Bounce { Place = _p, SpeedBefore = _v, SpinBefore = _w };
            Ball.TableBounce(ref _v, ref _w);
            bounce.SpeedAfter = _v;
            bounce.SpinAfter = _w;
            Landed(bounce, 0.0);
        }
    }

    // ---------- What it meets ----------

    // h: the whole small step, of which the part after the bounce is still to be rolled.
    private void Landed(in Ball.Bounce bounce, double h)
    {
        double time = _time + bounce.Part * h;
        Turned(time, bounce.Place, bounce.SpeedBefore, bounce.SpinBefore, bounce.SpeedAfter, bounce.SpinAfter);
        Court(time, bounce.Place, -bounce.SpeedBefore.z, false);
        if (bounce.SpeedAfter.z < Ball.CalmBounce)
        {
            _p = bounce.Place;
            _v = new V3(bounce.SpeedAfter.x, bounce.SpeedAfter.y, 0.0);
            _w = bounce.SpinAfter;
            Ball.Roll(ref _p, ref _v, ref _w, (1.0 - bounce.Part) * h);
            _rolls = Ball.IsOverTop(_p);
        }
    }

    private void TouchNet(double h)
    {
        V3 speed = _v, spin = _w;
        if (!Ball.NetStep(_p, ref _v, ref _w, h))
        {
            return;
        }
        double time = _time + h;
        Turned(time, _p, speed, spin);
        if (!_hasNet)
        {
            _hasNet = true;
            Tell(time, Mark.Net, Side.None, _p, Ball.NetImpact(_p, speed), false);
            if (_kind == HitKind.Serve && !_hasOwnCourt)
            {
                Settle(8, time);
            }
        }
    }

    private void TouchRim(double h)
    {
        V3 speed = _v, spin = _w;
        if (_rolls || Ball.IsOverTop(_p) || !Ball.EdgeBounce(_p, ref _v, ref _w, out bool isTop, out double impact))
        {
            return;
        }
        double time = _time + h;
        Turned(time, _p, speed, spin);
        if (isTop)
        {
            // A ball that rolls off the table touches the edge in every small step. That is one touch, not a hundred.
            if (time > _atEdge + Flight.Step)
            {
                Court(time, _p, impact, true);
            }
            _atEdge = time;
            return;
        }
        ComeDown(_p);
        if (!_hasSide)
        {
            _hasSide = true;
            Tell(time, Mark.Side, Side.None, _p, impact, false);
            Settle(6, time);
        }
    }

    private void FromBelow(V3 p0, double h)
    {
        const double Low = Ball.Under - Ball.R;
        if (!(p0.z < Low && _p.z >= Low) || !(_v.z > 0.0) || !Ball.IsOverTop(_p))
        {
            return;
        }
        double part = (Low - p0.z) / (_p.z - p0.z), time = _time + part * h;
        V3 speed = _v, spin = _w;
        _p = V3.Add(p0, _p - p0, part);
        Ball.BounceBelow(ref _v, ref _w);
        Turned(time, _p, speed, spin);
        Ball.Step(ref _p, ref _v, ref _w, (1.0 - part) * h);
    }

    // The way of a step is short and nearly straight, so the place where it crosses a wall is taken from the straight line.
    private void TouchHall(V3 p0, double h)
    {
        double time = _time, left = h;
        V3 v0 = _v;
        for (int turn = 0; turn < 4; turn++)
        {
            int plane = -1;
            double part = 2.0;
            V3 out0 = default;
            for (int i = 0; i < Ball.Planes; i++)
            {
                double after = Ball.Gap(i, _p, out V3 n);
                if (after >= 0.0 || V3.Dot(_v, n) >= 0.0)
                {
                    continue;
                }
                double before = Ball.Gap(i, p0, out _), at = before > 0.0 ? before / (before - after) : 0.0;
                if (at < part)
                {
                    part = at;
                    plane = i;
                    out0 = n;
                }
            }
            if (plane < 0)
            {
                return;
            }
            time += part * left;
            left *= 1.0 - part;
            _p = V3.Add(p0, _p - p0, part);
            V3 speed = _v, spin = _w;
            Ball.HallBounce(plane, out0, ref _v, ref _w);
            Turned(time, _p, speed, spin);
            bool isFloor = plane == Ball.FloorPlane;
            ComeDown(_p);
            Tell(time, isFloor ? Mark.Floor : Mark.Wall, Side.None, _p, -V3.Dot(speed, out0), false);
            Settle(!isFloor && !_hasNet && !_hasOwnCourt ? (byte)9 : Missed(), time);
            if (isFloor && _v.z < Dead)
            {
                IsOver = true;
                End = time;
                return;
            }
            p0 = _p;
            Ball.Step(ref _p, ref _v, ref _w, left);
        }
    }

    private void GoPast(V3 p0, double h)
    {
        const double Line = Ball.HalfLength + Behind;
        double x0 = p0.x * _way, x1 = _p.x * _way;
        if (_hasPast || _hasTheirCourt || !(x1 > Line) || x0 > Line && _time > 0.0)
        {
            return;
        }
        _hasPast = true;
        double part = x0 < Line ? (Line - x0) / (x1 - x0) : 0.0, time = _time + part * h;
        Tell(time, Mark.Past, _to, V3.Add(p0, _p - p0, part), 0.0, false);
        Settle(_hasNet ? (byte)5 : (byte)4, time);
    }

    // ---------- What that means ----------

    private void Court(double time, V3 place, double impact, bool isEdge)
    {
        Side on = place.x < 0.0 ? Side.A : Side.B;
        Tell(time, Mark.Court, on, place, impact, isEdge);
        bool isTheirs = on == _to, mayTouchOwn = (_kind == HitKind.Serve || _kind == HitKind.Free) && !_hasOwnCourt;
        if (isTheirs && !_hasTheirCourt)
        {
            _hasTheirCourt = true;
            Lands = time;
        }
        if (HasCard)
        {
            ComeDown(place);
            return;
        }
        if (!isTheirs && mayTouchOwn)
        {
            _hasOwnCourt = true;
            return;
        }
        HasComeDown = true;
        CameDown = place;
        if (isTheirs)
        {
            Settle(_kind == HitKind.Serve && !_hasOwnCourt ? (byte)7 : _hasNet ? (byte)1 : (byte)0, time);
        }
        else
        {
            Settle(_hasNet ? (byte)3 : (byte)2, time);
        }
    }

    // Without a score a ball that comes down on the striker's own side stays his, on the table and beside it. He stands behind
    // the table, and bounces it on his bat there.
    private byte Missed() => _kind == HitKind.Free && _p.x * _way < 0.0 ? _hasNet ? (byte)3 : (byte)2 : _hasNet ? (byte)5 : (byte)4;

    private void Settle(byte card, double time)
    {
        if (!HasCard)
        {
            _card = card;
            CardTime = time;
        }
    }

    private void ComeDown(V3 place)
    {
        if (!HasComeDown)
        {
            HasComeDown = true;
            CameDown = place;
        }
    }

    private void Tell(double time, Mark what, Side on, V3 place, double impact, bool isEdge) =>
        _book?.AddEvent(new FlightEvent { Time = time, What = what, On = on, Place = place, Impact = impact, IsEdge = isEdge });

    // The ball changes its way at once: the curves before and after it have to end and begin here.
    private void Turned(double time, V3 place, V3 speed, V3 spin) => Turned(time, place, speed, spin, _v, _w);

    private void Turned(double time, V3 place, V3 speed, V3 spin, V3 speedAfter, V3 spinAfter)
    {
        if (_book != null)
        {
            _book.AddKnot(time, place, speed, spin);
            _book.AddKnot(time, place, speedAfter, spinAfter);
        }
    }
}
