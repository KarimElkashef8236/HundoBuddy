using System;

namespace HundoBuddy.Tennis;

/// <summary>What a ball met on its way. Past: it went by behind the end line without having touched the court.</summary>
internal enum Mark : byte { Court, Net, Side, Floor, Wall, Past }

internal struct FlightEvent
{
    /// <summary>Ball time: seconds since the hit.</summary>
    public double Time;
    public Mark What;
    /// <summary>Whose court, or whose end line. Only with Court and Past.</summary>
    public Side On;
    /// <summary>It touched the court with its edge.</summary>
    public bool IsEdge;
    public V3 Place;
    /// <summary>Metres per second against the surface.</summary>
    public double Impact;
}

/// <summary>
/// The whole way of a ball, worked out once at the hit. Both PCs do it from the same numbers and get the same way, so
/// nobody has to send where the ball is. Take it from a pool, never "new" one in play: it keeps a lot of room.
///
/// All that counts is over after 4 seconds, and End, Event and the card know nothing of what comes later. But a ball can
/// still be in the air then, and it may not stop there. So for the picture it goes on for as long as somebody looks at it.
///
/// The card says how the ball ends for the one who struck it:
/// 0 lands, 1 net and lands, 2 own side (at a serve: twice), 3 net and own side, 4 out, 5 net and out, 6 side of the table,
/// 7 serve that touched the other side first, 8 serve that touched the net first, 9 wall or ceiling first.
/// A ball in free play may touch its own side once, like a serve, but need not. On the floor of its own side it is a 2 or 3,
/// not a 4 or 5, because then it is still for the one who struck it.
/// </summary>
internal sealed class Flight
{
    public const double Step = 0.004, Longest = 4.0;

    private const int Steps = 1000;          // Longest / Step.
    private const int MostKnots = 3000;      // One for each step, two for each bounce.
    private const int MostEvents = 128;
    private const int MostLater = 1000;      // Knots after that. When they are full, only the last ones are kept.
    private const int Kept = 400, MostOfAStep = 40;

    // The state of the ball at one moment. Two with the same time: before and after a bounce.
    private struct Knot
    {
        public double Time;
        public V3 P, V, W;
    }

    private readonly Knot[] _knots = new Knot[MostKnots + MostLater];
    private readonly int[] _atStep = new int[Steps + 1]; // The knot that belongs to each step.
    private readonly FlightEvent[] _events = new FlightEvent[MostEvents];
    private int _count, _steps;

    // What comes after the 4 seconds, behind the rest in the same lists.
    private FlightRun _later;
    private bool _goesOn, _isLate;
    private int _next, _all, _allEvents, _from, _looked; // From: the first knot that is still there.

    public Launch Start { get; private set; }
    public byte Card { get; private set; }
    /// <summary>Ball time at which the card is settled.</summary>
    public double CardTime { get; private set; }
    /// <summary>Ball time of the first touch of the receiver's court, NaN if there is none.</summary>
    public double Lands { get; private set; }
    public double End { get; private set; }
    public int EventCount { get; private set; }

    public FlightEvent Event(int index) => _events[index];

    /// <summary>How many events there are up to this moment, or a few more, with those after <see cref="End"/>. They are for the ears.</summary>
    public int EventsUntil(double time)
    {
        GoOn(time);
        return _allEvents;
    }

    public void Compute(in Launch start)
    {
        Start = start;
        _all = _steps = _allEvents = 0;
        _isLate = false;
        AddStep(0, start.P, start.V, start.W);
        var run = new FlightRun(start, this);
        int k = 0;
        while (k < Steps && run.Next(k))
        {
            k++;
        }
        _later = run; // Before it is told that the time is up.
        _goesOn = !run.IsOver;
        run.Finish(Longest);
        _isLate = true;
        _count = _all;
        _from = _looked = _count - 1;
        _next = Steps;
        EventCount = _allEvents;
        Card = run.Card;
        CardTime = run.CardTime;
        Lands = run.Lands;
        End = run.End;
    }

    /// <summary>Only the card and where the ball came down, for the help and for aiming.</summary>
    /// <param name="cameDown">
    /// Where it touched the court, or where it fell past the table's height beside it, or the wall it met before that.
    /// </param>
    public static byte CardOf(in Launch start, out V3 cameDown) => CardOf(start, true, out cameDown);

    /// <param name="wantsPlace">False: stop as soon as the card is settled.</param>
    internal static byte CardOf(in Launch start, bool wantsPlace, out V3 cameDown)
    {
        var run = new FlightRun(start, null);
        for (int k = 0; k < Steps && !(run.HasCard && (run.HasComeDown || !wantsPlace)) && run.Next(k); k++)
        {
        }
        if (!run.HasCard)
        {
            run.Finish(Longest);
        }
        cameDown = run.CameDown;
        return run.Card;
    }

    /// <summary>The ball at a moment. Before the hit it is where it was struck, after the end it lies where it stopped.</summary>
    public void At(double time, out V3 p, out V3 v, out V3 w)
    {
        if (!(time > 0.0))
        {
            Show(0, out p, out v, out w);
            return;
        }
        if (time >= End)
        {
            AtLater(time, out p, out v, out w);
            return;
        }
        int k = (int)(time / Step), i = _atStep[k < _steps ? k : _steps];
        while (i > 0 && _knots[i].Time > time)
        {
            i--;
        }
        while (i < _count - 2 && _knots[i + 1].Time <= time)
        {
            i++;
        }
        Between(i, time, out p, out v, out w);
    }

    private void AtLater(double time, out V3 p, out V3 v, out V3 w)
    {
        GoOn(time);
        if (time >= _knots[_all - 1].Time)
        {
            RollOn(time, out p, out v, out w);
            return;
        }
        // Nearly always the next moment is asked for, so it is near the last one.
        int i = _looked;
        while (i > _from && _knots[i].Time > time)
        {
            i--;
        }
        while (i < _all - 2 && _knots[i + 1].Time <= time)
        {
            i++;
        }
        _looked = i;
        Between(i, Math.Max(time, _knots[i].Time), out p, out v, out w);
    }

    /// <summary>
    /// On the floor it doesn't stop at once, but rolls until friction has used up its speed. That is only for the eyes: the
    /// point was over when it touched the floor, and a friend with 0.7.0 sees it lie where it fell.
    /// </summary>
    private void RollOn(double time, out V3 p, out V3 v, out V3 w)
    {
        const double Slows = 0.6 * 0.02 * Ball.G; // Friction 0.02. A hollow ball has 3/5 of it left for its way.
        Show(_all - 1, out p, out v, out w);
        // Until it rolls, the floor takes speed from its way and gives it to its turning, or the other way round.
        v = new V3(0.6 * v.x + 0.4 * Ball.R * w.y, 0.6 * v.y - 0.4 * Ball.R * w.x, 0.0);
        double left = time - _knots[_all - 1].Time;
        for (double speed = v.Len; speed > 1e-6 && left > 0.0; speed = v.Len)
        {
            V3 along = v * (1.0 / speed), wall = default;
            double lasts = Math.Min(left, speed / Slows), way = lasts * (speed - 0.5 * Slows * lasts), free = way;
            for (int i = 0; i < Ball.Planes; i++)
            {
                double gap = Math.Max(0.0, Ball.Gap(i, p, out V3 n)), towards = -V3.Dot(along, n);
                if (towards > 1e-9 && gap < free * towards)
                {
                    free = gap / towards;
                    wall = n;
                }
            }
            double then = free < way ? Math.Sqrt(Math.Max(0.0, speed * speed - 2.0 * Slows * free)) : speed - Slows * lasts;
            left -= free < way ? (speed - then) / Slows : left;
            p = V3.Add(p, along, free);
            // It turns towards a wall that it comes to, and that takes what the wall gives back. Only the way along it is left.
            v = V3.Add(along, wall, -V3.Dot(along, wall)) * then;
        }
        v = v.Len > 1e-6 ? v : default;
        w = new V3(-v.y / Ball.R, v.x / Ball.R, 0.0);
    }

    private void GoOn(double time)
    {
        while (_goesOn && _next * Step <= time)
        {
            if (_all > _count + MostLater - MostOfAStep)
            {
                // It rolls over the table for many seconds, and may still fall off it. What was long ago makes room.
                Array.Copy(_knots, _all - Kept, _knots, _count, Kept);
                _all = _count + Kept;
                _from = _looked = _count;
            }
            _goesOn = _later.Next(_next++);
        }
    }

    /// <summary>Ball time when it is this far behind the receiver's end line after it has landed, or NaN.</summary>
    public double PassesAt(double behindEndLine)
    {
        if (double.IsNaN(Lands))
        {
            return double.NaN;
        }
        double way = -Sides.Sign(Start.By), line = Ball.HalfLength + behindEndLine;
        for (int i = _atStep[Math.Min((int)(Lands / Step), _steps)]; i < _count; i++)
        {
            double x = _knots[i].P.x * way;
            if (_knots[i].Time < Lands || x < line)
            {
                continue;
            }
            if (i == 0 || _knots[i - 1].Time < Lands)
            {
                return _knots[i].Time;
            }
            double before = _knots[i - 1].P.x * way;
            double part = before < line ? (line - before) / (x - before) : 0.0;
            return _knots[i - 1].Time + part * (_knots[i].Time - _knots[i - 1].Time);
        }
        return double.NaN;
    }

    // ---------- Written by FlightRun ----------

    internal void AddStep(int step, V3 p, V3 v, V3 w)
    {
        if (!_isLate)
        {
            _steps = step;
            _atStep[step] = _all;
        }
        _knots[_all++] = new Knot { Time = step * Step, P = p, V = v, W = w };
    }

    internal void AddKnot(double time, V3 p, V3 v, V3 w)
    {
        // Room is always left for the steps that are still to come.
        if (_all < (_isLate ? _count + MostLater : MostKnots - (Steps - _steps)) - 2)
        {
            _knots[_all++] = new Knot { Time = time, P = p, V = v, W = w };
        }
    }

    internal void AddEvent(in FlightEvent what)
    {
        if (_allEvents < MostEvents)
        {
            _events[_allEvents++] = what;
        }
    }

    // ---------- Reading ----------

    private void Show(int i, out V3 p, out V3 v, out V3 w)
    {
        p = _knots[i].P;
        v = _knots[i].V;
        w = _knots[i].W;
    }

    // Between two knots the place follows the cubic that has their places and speeds. Speed and spin go straight across.
    private void Between(int i, double time, out V3 p, out V3 v, out V3 w)
    {
        ref Knot a = ref _knots[i], b = ref _knots[i + 1];
        double h = b.Time - a.Time;
        if (!(h > 1e-12))
        {
            Show(i + 1, out p, out v, out w);
            return;
        }
        double u = (time - a.Time) / h, uu = u * u, uuu = uu * u;
        double onA = 2.0 * uuu - 3.0 * uu + 1.0, onB = 3.0 * uu - 2.0 * uuu, onVa = (uuu - 2.0 * uu + u) * h, onVb = (uuu - uu) * h;
        p = new V3(
            onA * a.P.x + onVa * a.V.x + onB * b.P.x + onVb * b.V.x,
            onA * a.P.y + onVa * a.V.y + onB * b.P.y + onVb * b.V.y,
            onA * a.P.z + onVa * a.V.z + onB * b.P.z + onVb * b.V.z);
        v = V3.Add(a.V, b.V - a.V, u);
        w = V3.Add(a.W, b.W - a.W, u);
    }
}
