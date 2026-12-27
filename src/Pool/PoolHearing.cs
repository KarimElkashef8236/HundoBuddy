using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>All that is heard at the table. The first seven are made by PoolBank, chalk and cue rack are recorded, the rest is ours.</summary>
internal enum PoolTone : byte
{
    None, Ball, Tip, Miscue, Cushion, Pocket, Gully, Rack, Chalk, CueOut, CueIn,
    /// <summary>The bridge is planted, a ball is put down, a ball lands on wood or on the floor, it is your turn.</summary>
    Bridge, BallDown, Rail, Floor, Turn,
}

/// <summary>One sound: what, how hard, where and when.</summary>
internal struct PoolHeard
{
    public PoolTone Tone;
    /// <summary>m/s, for the recipe, and how loud, 0 to 1.</summary>
    public float Speed, Loud;
    public V3 At;
    /// <summary>Seconds since the start of the shot.</summary>
    public double Time;
}

/// <summary>
/// Which contact makes which sound (POOL.md 13). In a break there are two hundred contacts in a tenth of a second: the
/// loudest of each moment are played and the others make them a little louder. Pure.
/// </summary>
internal sealed class PoolHearing
{
    internal const double Moment = 0.008; // Seconds. Two sounds that are closer than this are one to the ear.
    internal const int EachMoment = 4, EachSecond = 24;
    internal const double Burst = 0.1;    // As long as this after the first two balls meet, a break may be as loud as it is.

    private const double Faintest = 0.03;
    private const int QuietRoom = 16;     // Of those of a second: the rest is kept for what is loud.
    private const double Louder = 0.5, Loudest = 3.0; // dB for each one that is left out, and for all of them.

    private readonly PoolHeard[] _moment = new PoolHeard[EachMoment], _ready = new PoolHeard[128];
    private readonly double[] _ranks = new double[EachMoment], _lately = new double[EachSecond];
    private int _inMoment, _leftOut, _readyCount, _next;
    private double _began, _firstBall;

    public PoolHearing() => Restart();

    public void Restart()
    {
        _inMoment = _leftOut = _readyCount = _next = 0;
        _firstBall = double.PositiveInfinity;
        for (int i = 0; i < _lately.Length; i++)
        {
            _lately[i] = double.NegativeInfinity;
        }
    }

    /// <summary>The next sound up to this time of the shot.</summary>
    /// <param name="until">Further than any contact that has been given with <see cref="Hear"/> already.</param>
    public bool TryNext(double until, out PoolHeard heard)
    {
        if (_inMoment > 0 && until >= _began + Moment)
        {
            Close();
        }
        heard = default;
        if (_readyCount == 0 || _ready[0].Time > until || _inMoment > 0 && _ready[0].Time >= _began)
        {
            return false;
        }
        heard = _ready[0];
        Array.Copy(_ready, 1, _ready, 0, --_readyCount);
        return true;
    }

    /// <summary>A contact of the physics, in the order of time.</summary>
    /// <param name="at">Where the ball is then.</param>
    public void Hear(in ShotNote note, V3 at, TablePlan table)
    {
        PoolTone tone = ToneOf(note, at, table);
        if (note.Kind == NoteKind.Off)
        {
            Fall(note, at, table);
        }
        if (tone == PoolTone.None || !(note.Speed >= Faintest))
        {
            return;
        }
        if (_inMoment > 0 && note.Time >= _began + Moment)
        {
            Close();
        }
        if (_inMoment == 0)
        {
            _began = note.Time;
        }
        if (note.Kind == NoteKind.Ball)
        {
            _firstBall = Math.Min(_firstBall, note.Time);
        }
        Weigh(new PoolHeard { Tone = tone, Speed = (float)note.Speed, Loud = (float)PoolBank.Loud(note.Speed), At = at, Time = note.Time });
    }

    private static PoolTone ToneOf(in ShotNote note, V3 at, TablePlan table) => note.Kind switch
    {
        NoteKind.Ball => PoolTone.Ball,
        NoteKind.Cushion => PoolTone.Cushion,
        NoteKind.Pocket => HasGully(table) ? PoolTone.Gully : PoolTone.Pocket,
        // The first touch of the tip is ordered ahead by whoever sees it come. A second one is a foul, and one should hear why.
        NoteKind.Cue when note.B > 1 && note.Time > PoolStrike.TouchAt + 2 * Moment => PoolTone.Tip,
        NoteKind.Bed => Math.Abs(at.x) > table.Length / 2 || Math.Abs(at.y) > table.Width / 2 ? PoolTone.Rail : PoolTone.BallDown,
        _ => PoolTone.None,
    };

    internal static bool HasGully(TablePlan table) => table.Kind is TableSize.Pool8 or TableSize.Pool9 or TableSize.English7;

    // It has left the table, so nobody works out its way any more. The floor is as far below as the table is high.
    private void Fall(in ShotNote note, V3 at, TablePlan table)
    {
        double high = Math.Max(0.1, table.BedHeight + at.z - table.Radius), down = Math.Sqrt(2.0 * PoolSim.G * high);
        double time = note.Time + Math.Sqrt(2.0 * high / PoolSim.G);
        for (int i = 0; i < 3; i++)
        {
            Put(new PoolHeard { Tone = PoolTone.Floor, Speed = (float)down, Loud = (float)PoolBank.Loud(down),
                At = new V3(at.x, at.y, table.Radius - table.BedHeight), Time = time });
            down *= 0.45;
            time += 2.0 * down / PoolSim.G;
        }
    }

    // ---------- The loudest of a moment ----------

    private static double Rank(in PoolHeard heard) => heard.Tone switch
    {
        PoolTone.Gully or PoolTone.Pocket => 10.0, // A ball that falls is always heard.
        PoolTone.Cushion => 0.56 * heard.Loud,
        PoolTone.BallDown => 0.5 * heard.Loud,
        _ => heard.Loud,
    };

    private void Weigh(in PoolHeard heard)
    {
        double rank = Rank(heard);
        int place = _inMoment;
        while (place > 0 && _ranks[place - 1] < rank)
        {
            place--;
        }
        if (_inMoment == EachMoment)
        {
            _leftOut++;
            if (place == EachMoment)
            {
                return;
            }
        }
        else
        {
            _inMoment++;
        }
        for (int i = _inMoment - 1; i > place; i--)
        {
            _moment[i] = _moment[i - 1];
            _ranks[i] = _ranks[i - 1];
        }
        _moment[place] = heard;
        _ranks[place] = rank;
    }

    private void Close()
    {
        double louder = Math.Min(Loudest, Louder * _leftOut);
        _moment[0].Loud = (float)(_moment[0].Loud * Math.Pow(10.0, louder / 20.0));
        for (int i = 0; i < _inMoment; i++)
        {
            if (_ranks[i] >= 10.0 || HasRoom(_moment[i].Time, _moment[i].Loud))
            {
                Put(_moment[i]);
            }
        }
        _inMoment = _leftOut = 0;
    }

    private bool HasRoom(double time, float loud)
    {
        if (time >= _firstBall && time < _firstBall + Burst)
        {
            return true;
        }
        int lately = 0;
        foreach (double one in _lately)
        {
            lately += one > time - 1.0 ? 1 : 0;
        }
        if (lately >= (loud < 0.12f ? QuietRoom : EachSecond))
        {
            return false;
        }
        _lately[_next] = time;
        _next = (_next + 1) % _lately.Length;
        return true;
    }

    private void Put(in PoolHeard heard)
    {
        if (_readyCount == _ready.Length)
        {
            return; // Nobody has taken any for seconds.
        }
        int place = _readyCount++;
        while (place > 0 && _ready[place - 1].Time > heard.Time)
        {
            _ready[place] = _ready[place - 1];
            place--;
        }
        _ready[place] = heard;
    }
}
