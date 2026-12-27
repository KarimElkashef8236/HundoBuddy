using System;

namespace HundoBuddy.Pool;

/// <summary>
/// Watches a shot while it is worked out and writes down what the referee has to know (rules.md 4.2): what was hit first,
/// which balls came to a cushion and which fell. No rule is in here. The same log is used for every shot.
///
/// The contacts of one step don't always come in the order of their times, and some come a little late. So they are only
/// put into a list, each where it belongs, and what they mean is worked out once the shot is over.
/// </summary>
internal sealed class ShotLog
{
    private const int Most = 8192;
    /// <summary>The rails are 0 to 3: foot, left, head and right. The sides of all pockets together are the fifth.</summary>
    private const int Jaws = 4;

    // Seconds.
    private static double _same = 0.0001;       // Two contacts within this are one moment.
    private static double _again = 0.01;        // The same two balls within this: still the same contact.
    private static double _strike = 0.01;       // So long after the tip a touching ball is moved by the strike itself.

    private static double _leave = 0.0005;      // Metres: a ball this near to a cushion lies at it, and has to leave it first.
    private static double _over = 0.002;        // Metres: so far inside of a ball's edge the cue ball flies over it, seen from above.
    private static double _moving = 0.015;      // Metres a second: slower than this a touching ball has only trembled.
    private static double _brush = 0.17;        // Speed into the cushion against that along it: under about ten degrees it is no bank.
    private static double _jawWidths = 1.5;     // Ball widths beside a pocket in which the cushion belongs to it.

    private enum What : byte { Hit, Others, Rail, Brush, Jaw, Away, Cue, Jump, Pocket, Off }

    private struct Entry
    {
        public double Time;
        public What What;
        public byte A, B;
    }

    /// <summary>A nose of a cushion: on which rail, and from where to where along it. -1: the side of a pocket.</summary>
    private struct Nose
    {
        public int Rail;
        public double From, To;
    }

    /// <summary>
    /// Set before the shot by whoever strikes: the call, the aim and the sight. What lay touching is found here. It begins
    /// as <see cref="Nothing"/> for every shot, not as zeros.
    /// </summary>
    public PoolFacts Before = Nothing;

    private readonly Entry[] _entries = new Entry[Most];
    private readonly PoolLayout _from = new();
    private readonly int[] _lies = new int[PoolBalls.Most], _near = new int[PoolBalls.Most];
    private readonly double[] _hitAt = new double[PoolBalls.Most];
    /// <summary>For each ball that the cue ball is over: since when, and which way it went.</summary>
    private readonly double[] _overSince = new double[PoolBalls.Most], _overX = new double[PoolBalls.Most], _overY = new double[PoolBalls.Most];
    private PoolFacts _facts;
    private PoolRun _run;
    private TablePlan _table;
    private TableBody _body;
    private Nose[] _noses;
    private int _count;
    private uint _touching, _crossed, _began, _below;
    private double _breakLine, _struck, _cueCrossed, _time;

    /// <summary>Nothing was said, and nothing is in the way.</summary>
    public static PoolFacts Nothing => new() { CalledPocket = 7, SightBefore = 3, SightAfter = 3 };

    /// <summary>After <see cref="Finish"/>: everything that can be known without putting balls back. See <see cref="AfterLook"/>.</summary>
    public PoolFacts Facts => _facts;

    /// <summary>
    /// A new shot, or the same one once more from its start because the tip has touched the ball again. The balls lie as in
    /// the layout and nothing moves yet.
    /// </summary>
    public void Start(TableSize table, PoolLayout from, PoolRun run)
    {
        _run = run;
        if (_table == null || _table.Kind != table)
        {
            _table = TablePlan.Of(table);
            _body = TableBodies.Of(table, ClothSpeed.Normal); // The noses are the same with every cloth.
            _noses = Noses(_body);
        }
        _from.CopyFrom(from);
        _facts = Before;
        _count = 0;
        _time = 0;
        _struck = double.MaxValue;
        _cueCrossed = from.XOf(PoolBalls.Cue) >= _table.LineX ? 0 : double.MaxValue;
        _touching = Before.TouchingBefore | PoolSight.TouchingCueBall(from, _table.Radius);
        // Blackball counts balls that come over the middle of the table at the break, the others over the head string.
        _breakLine = _table.Balls == BallSet.Blackball ? 0 : _table.LineX;
        _began = ~from.On | 1;
        _below = 0;
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            _hitAt[ball] = double.MinValue;
            _lies[ball] = 0;
            if (PoolBalls.Has(from.On, ball))
            {
                double x = from.XOf(ball), y = from.YOf(ball);
                for (int rail = 0; rail <= Jaws; rail++)
                {
                    _lies[ball] |= Gap(rail, x, y) <= _leave ? 1 << rail : 0;
                }
                _began |= x < _breakLine ? PoolBalls.Bit(ball) : 0;
            }
            _near[ball] = _lies[ball];
        }
        _crossed = _began;
    }

    private static Nose[] Noses(TableBody body)
    {
        var noses = new Nose[body.Segs.Length + body.Arcs.Length];
        double x = 0.5 * body.L, y = 0.5 * body.W;
        for (int i = 0; i < noses.Length; i++)
        {
            noses[i].Rail = -1;
            if (i >= body.Segs.Length)
            {
                continue;
            }
            double[] s = body.Segs[i];
            if (Math.Abs(s[0] - s[2]) < 1e-6 && Math.Abs(Math.Abs(s[0]) - x) < 1e-6)
            {
                noses[i] = new Nose { Rail = s[0] > 0 ? 0 : 2, From = Math.Min(s[1], s[3]), To = Math.Max(s[1], s[3]) };
            }
            else if (Math.Abs(s[1] - s[3]) < 1e-6 && Math.Abs(Math.Abs(s[1]) - y) < 1e-6)
            {
                noses[i] = new Nose { Rail = s[1] > 0 ? 1 : 3, From = Math.Min(s[0], s[2]), To = Math.Max(s[0], s[2]) };
            }
        }
        return noses;
    }

    // ---------- While it runs ----------

    /// <summary>The next contact. They needn't come in the order of their times.</summary>
    public void Hear(in ShotNote note)
    {
        switch (note.Kind)
        {
            case NoteKind.Ball when note.A == PoolBalls.Cue || note.B == PoolBalls.Cue:
                int ball = note.A == PoolBalls.Cue ? note.B : note.A;
                if (!PoolBalls.Has(_touching, ball) || note.Time > _struck + _strike)
                {
                    Add(note.Time, What.Hit, ball, 0);
                }
                else if (_run.Ball(ball).Speed >= _moving)
                {
                    Add(note.Time, What.Hit, ball, 1); // Played into a touching ball. If it only trembles, he has played away from it.
                }
                break;
            case NoteKind.Ball when note.Speed >= _moving: // Two that lay together and part have not hit each other.
                Add(note.Time, What.Others, note.A, note.B);
                break;
            case NoteKind.Cushion:
                HearCushion(in note);
                break;
            case NoteKind.Cue:
                _struck = Math.Min(_struck, note.Time);
                Add(note.Time, What.Cue, 0, 0);
                break;
            case NoteKind.Pocket:
                Add(note.Time, What.Pocket, note.A, 0);
                break;
            case NoteKind.Off:
                Add(note.Time, What.Off, note.A, 0);
                break;
        }
    }

    private void HearCushion(in ShotNote note)
    {
        Nose nose = _noses[note.B];
        int rail = nose.Rail < 0 ? Jaws : nose.Rail;
        What what = What.Jaw;
        if (nose.Rail >= 0)
        {
            PoolBall ball = _run.Ball(note.A);
            bool isAcross = rail is 0 or 2;
            double speed = isAcross ? ball.vy : ball.vx, beside = _jawWidths * 2 * _table.Radius;
            // Where along the rail it was then: when the note comes late, it has rolled on since.
            double along = (isAcross ? ball.y : ball.x) - speed * Math.Max(0, _time - note.Time);
            if (!_table.HasPockets || (along > nose.From + beside && along < nose.To - beside))
            {
                what = note.Speed < _brush * Math.Abs(speed) ? What.Brush : What.Rail;
            }
        }
        // Rubber and ball in the same moment: the ball was first, or a cue ball that lies at a cushion could never hit one beside it.
        Add(note.A == PoolBalls.Cue ? note.Time + _same : note.Time, what, note.A, rail);
        _near[note.A] |= 1 << rail;
    }

    /// <summary>After each step of the physics: who has left a cushion, crossed a line or flies over a ball.</summary>
    /// <param name="time">Seconds since the start of the shot.</param>
    public void Look(double time)
    {
        _time = time;
        PoolBall cue = _run.Ball(PoolBalls.Cue);
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            if (_near[i] == 0 && PoolBalls.Has(_crossed, i))
            {
                continue;
            }
            PoolBall ball = _run.Ball(i);
            if (ball.Mode is BallMode.Rest or >= BallMode.Down)
            {
                continue;
            }
            _crossed |= ball.x < _breakLine ? PoolBalls.Bit(i) : 0;
            for (int rail = 0; _near[i] >> rail != 0; rail++)
            {
                if ((_near[i] >> rail & 1) != 0 && Gap(rail, ball.x, ball.y) > _leave)
                {
                    _near[i] &= ~(1 << rail);
                    Add(time, What.Away, i, rail);
                }
            }
        }
        if (_cueCrossed == double.MaxValue && cue.x >= _table.LineX)
        {
            _cueCrossed = time;
        }
        if (cue.Mode == BallMode.Air || _below != 0)
        {
            LookBelow(cue, time);
        }
    }

    /// <summary>
    /// The cue ball flies. Seen from above it comes over a ball on one side: when it leaves it on the other one, it has
    /// jumped over it. When it comes down on it and is thrown back, it hasn't.
    /// </summary>
    private void LookBelow(PoolBall cue, double time)
    {
        double inside = 2 * _table.Radius - _over;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (!PoolBalls.Has(_from.On, i))
            {
                continue;
            }
            PoolBall ball = _run.Ball(i);
            uint bit = PoolBalls.Bit(i);
            double x = cue.x - ball.x, y = cue.y - ball.y;
            bool wasOver = (_below & bit) != 0;
            bool isOver = cue.Mode < BallMode.Down && ball.Mode < BallMode.Down && cue.z > ball.z && x * x + y * y < inside * inside;
            if (isOver && !wasOver)
            {
                _below |= bit;
                _overSince[i] = time;
                _overX[i] = cue.vx - ball.vx;
                _overY[i] = cue.vy - ball.vy;
            }
            else if (wasOver && !isOver)
            {
                _below &= ~bit;
                if (x * _overX[i] + y * _overY[i] > 0)
                {
                    Add(_overSince[i], What.Jump, i, 0);
                }
            }
        }
    }

    /// <summary>Metres of air between a ball and a rail, or the nearest side of a pocket.</summary>
    private double Gap(int rail, double x, double y)
    {
        double least = double.MaxValue;
        switch (rail)
        {
            case 0: return 0.5 * _body.L - x - _body.cR;
            case 1: return 0.5 * _body.W - y - _body.cR;
            case 2: return 0.5 * _body.L + x - _body.cR;
            case 3: return 0.5 * _body.W + y - _body.cR;
        }
        for (int i = 0; i < _noses.Length; i++)
        {
            if (_noses[i].Rail >= 0)
            {
                continue;
            }
            double dx, dy;
            if (i < _body.Segs.Length)
            {
                double[] s = _body.Segs[i];
                double ex = s[2] - s[0], ey = s[3] - s[1], share = Math.Max(0, Math.Min(1, ((x - s[0]) * ex + (y - s[1]) * ey) / (ex * ex + ey * ey)));
                dx = x - s[0] - share * ex;
                dy = y - s[1] - share * ey;
                least = Math.Min(least, Math.Sqrt(dx * dx + dy * dy));
                continue;
            }
            double[] a = _body.Arcs[i - _body.Segs.Length];
            dx = x - a[0];
            dy = y - a[1];
            if (a[3] * dy - a[4] * dx >= 0 && dx * a[6] - dy * a[5] >= 0)
            {
                least = Math.Min(least, Math.Abs(Math.Sqrt(dx * dx + dy * dy) - a[2]));
            }
        }
        return least - _body.cR;
    }

    private void Add(double time, What what, int a, int b)
    {
        if (_count == Most)
        {
            return; // No shot has ever come near. Which balls are gone in the end is known all the same.
        }
        int at = _count++;
        for (; at > 0 && _entries[at - 1].Time > time; at--)
        {
            _entries[at] = _entries[at - 1];
        }
        _entries[at] = new Entry { Time = time, What = what, A = (byte)a, B = (byte)b };
    }

    // ---------- What it means ----------

    /// <summary>All balls lie still. Where they are now is the truth, whatever was heard on the way.</summary>
    public void Finish()
    {
        uint off = _run.Off & _from.On, potted = _from.On & ~off & ~_run.End.On, lost = 0, clean = 0;
        int cueRails = 0, touches = 0, since = 0;
        double first = 0;
        _facts.TouchingBefore = _touching;
        _facts.Over = _crossed & ~_began;
        Array.Copy(_lies, _near, _near.Length);
        for (int i = 0; i < _count; i++)
        {
            Entry e = _entries[i];
            uint bit = PoolBalls.Bit(e.A);
            bool isCue = e.A == PoolBalls.Cue;
            switch (e.What)
            {
                case What.Hit:
                    bool isSame = e.Time - _hitAt[e.A] < _again;
                    _hitAt[e.A] = e.Time;
                    _facts.Moved |= e.B != 0 ? bit : 0;
                    if (_facts.First == 0)
                    {
                        first = e.Time;
                        _facts.First = bit;
                        _facts.IsBehindLine = _cueCrossed > e.Time && _from.XOf(e.A) < _table.LineX;
                        clean = cueRails == 0 ? bit : 0;
                    }
                    else if (e.Time - first <= _same && (_facts.First & bit) == 0)
                    {
                        _facts.First |= bit;
                        clean = 0;
                    }
                    else if (!isSame)
                    {
                        since++;
                        clean &= ~bit;
                    }
                    break;
                case What.Others:
                    clean &= ~(bit | PoolBalls.Bit(e.B));
                    break;
                case What.Rail:
                case What.Brush:
                case What.Jaw:
                    if ((_near[e.A] >> e.B & 1) != 0)
                    {
                        break; // It lies at it and hasn't left it.
                    }
                    _near[e.A] |= 1 << e.B;
                    ToRail(bit);
                    clean &= e.What == What.Rail ? ~bit : ~0u;
                    cueRails += isCue ? 1 : 0;
                    since += isCue && _facts.First != 0 ? 1 : 0;
                    break;
                case What.Away:
                    _near[e.A] &= ~(1 << e.B);
                    break;
                case What.Cue:
                    touches++;
                    _facts.IsDouble |= touches > 1 && (_facts.First != 0 || cueRails > 0);
                    _facts.IsPush |= touches > 1 && _facts.First == 0 && cueRails == 0;
                    break;
                case What.Jump:
                    _facts.Jumped |= bit;
                    _facts.JumpedEarly |= _facts.First == 0 || (_facts.First == bit && since == 0) ? bit : 0;
                    break;
                case What.Pocket when (potted & ~lost & bit) != 0:
                case What.Off when (off & ~lost & bit) != 0:
                    lost |= bit;
                    Lose(e.A, e.What == What.Pocket, clean);
                    break;
            }
        }
        for (int ball = 0; ball < PoolBalls.Most; ball++) // Nobody has heard them fall: they hung in a pocket or lie on a rail.
        {
            if (PoolBalls.Has((potted | off) & ~lost, ball))
            {
                Lose(ball, PoolBalls.Has(potted, ball), clean);
            }
        }
    }

    private void ToRail(uint bit)
    {
        _facts.HasAnyRail = true;
        _facts.HasRailAfter |= _facts.First != 0;
        _facts.Driven |= bit & ~1u;
        _facts.CueRailsAfter += (byte)(bit == 1 && _facts.First != 0 && _facts.CueRailsAfter < byte.MaxValue ? 1 : 0);
    }

    /// <summary>A ball that has fallen or left the table counts as driven to a cushion as well, the cue ball too (WPA 2.7).</summary>
    private void Lose(int ball, bool isPotted, uint clean)
    {
        uint bit = PoolBalls.Bit(ball);
        ToRail(bit);
        if (isPotted)
        {
            _facts.SetPocket(ball, Math.Max(0, _run.PocketOf(ball)));
        }
        if (ball == PoolBalls.Cue)
        {
            _facts.IsCueBallPotted = isPotted;
            _facts.IsCueBallOff = !isPotted;
            return;
        }
        _facts.Potted |= isPotted ? bit : 0;
        _facts.Off |= isPotted ? 0 : bit;
        _facts.Plain |= isPotted ? clean & bit : 0;
    }
}
