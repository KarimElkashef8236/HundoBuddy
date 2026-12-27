using System;

namespace HundoBuddy.Pool;

/// <summary>
/// How a pocket takes balls that come from the side: between which two ways past its middle they fall. Nobody has written
/// that down for our tables, so the computer player rolls a few balls into its pockets once, with the real physics, before
/// it plays on a table for the first time.
/// </summary>
internal sealed class PocketFeel
{
    private const int Angles = 4, Tries = 27, Halvings = 3;
    private const double Reach = 0.065, FromAway = 0.22, RollSpeed = 1.5;

    // Seen from the way out of the table: corner pockets first, then the middle ones, whose mouths are flatter.
    private static readonly double[] Steps = { Math.PI / 12, Math.PI / 9 };
    private static readonly PocketFeel[] Known = new PocketFeel[6 * 3]; // Only finished ones, which never change again.

    private readonly TablePlan _table;
    private readonly ClothSpeed _cloth;
    private readonly TableBody _body;
    private readonly PoolSim _sim;
    private readonly PoolBall _ball = new();
    private readonly PoolBall[] _balls;
    private readonly double[] _low = new double[2 * Angles], _high = new double[2 * Angles];
    private int _angle, _try, _run, _bestRun, _bestEnd;
    private double _in, _out;

    private PocketFeel(TableSize table, ClothSpeed cloth)
    {
        _table = TablePlan.Of(table);
        _cloth = cloth;
        _body = TableBodies.Of(table, cloth);
        _sim = new PoolSim(_body);
        _balls = new[] { _ball };
    }

    /// <summary>What is known of this table already, or an empty one that has to learn first.</summary>
    public static PocketFeel Of(TableSize table, ClothSpeed cloth) => Known[(int)table * 3 + (int)cloth] ?? new PocketFeel(table, cloth);

    public bool IsReady => _angle >= 2 * Angles;

    /// <summary>One more ball. About 260 of them, and then it knows this table for good.</summary>
    public void Learn()
    {
        double wide = 2 * Reach / (Tries - 1);
        if (_try < Tries)
        {
            _run = Falls(-Reach + _try * wide) ? _run + 1 : 0;
            if (_run > _bestRun || (_run > 0 && _run == _bestRun && 2 * _try - _run < Tries))
            {
                _bestRun = _run;
                _bestEnd = _try;
            }
            _try++;
            if (_try == Tries)
            {
                _low[_angle] = -Reach + (_bestEnd - _bestRun + 1) * wide;
                _high[_angle] = -Reach + _bestEnd * wide;
                _in = _low[_angle];
                _out = _in - wide;
            }
            return;
        }
        // The edges lie between two of these balls: halve the way between them.
        int turn = _try++ - Tries;
        double middle = 0.5 * (_in + _out);
        if (_bestRun > 0 && Falls(middle))
        {
            _in = middle;
        }
        else
        {
            _out = middle;
        }
        if (turn == Halvings - 1)
        {
            _low[_angle] = _in;
            _in = _high[_angle];
            _out = _in + wide;
        }
        else if (turn == 2 * Halvings - 1)
        {
            _high[_angle] = _bestRun > 0 ? _in : _low[_angle] - 1e-6;
            _angle++;
            _try = _run = _bestRun = 0;
            if (IsReady)
            {
                Known[(int)_table.Kind * 3 + (int)_cloth] = this;
            }
        }
    }

    private bool Falls(double past)
    {
        PocketPlan pocket = _table.Pockets[_angle < Angles ? 0 : Angles];
        double turn = _angle % Angles * Steps[_angle / Angles], sine = Math.Sin(turn), cosine = Math.Cos(turn);
        double dx = pocket.AxisX * cosine - pocket.AxisY * sine, dy = pocket.AxisX * sine + pocket.AxisY * cosine;
        double x = pocket.MouthX - dx * FromAway - dy * past, y = pocket.MouthY - dy * FromAway + dx * past;
        if (Math.Abs(x) > 0.5 * _table.Length - _body.R || Math.Abs(y) > 0.5 * _table.Width - _body.R)
        {
            return false;
        }
        _ball.x = x;
        _ball.y = y;
        _ball.z = _body.R;
        _ball.vx = RollSpeed * dx;
        _ball.vy = RollSpeed * dy;
        _ball.vz = _ball.wz = _ball.zb = 0;
        _ball.wx = -_ball.vy / _body.R;
        _ball.wy = _ball.vx / _body.R;
        _ball.Mode = BallMode.Table;
        _ball.Pocket = -1;
        _ball.Still = _ball.Hung = 0;
        _sim.Start(_balls, null);
        while (_sim.Tick < 1000 && _ball.Mode < BallMode.Down && _sim.Step())
        {
            // On its way back it won't fall any more.
            if (_ball.vx * dx + _ball.vy * dy < 0 && (_ball.x - pocket.MouthX) * dx + (_ball.y - pocket.MouthY) * dy < -0.06)
            {
                break;
            }
        }
        return _ball.Mode == BallMode.Down && _ball.Pocket == (_angle < Angles ? 0 : Angles);
    }

    /// <param name="turn">Between the way of the ball and the way out of the table: above 0 when the ball turns to the left.</param>
    /// <param name="low">How far to the left of the pocket's middle the ball may pass at least and at most. Metres.</param>
    /// <returns>False when no ball falls from there.</returns>
    public bool TryEdges(int pocket, double turn, out double low, out double high)
    {
        int kind = pocket < 4 ? 0 : 1;
        double at = Math.Abs(turn) / Steps[kind], over = at - (Angles - 1);
        int i = Math.Min((int)at, Angles - 2);
        double share = Math.Min(at, Angles - 1) - i;
        low = _low[kind * Angles + i] + share * (_low[kind * Angles + i + 1] - _low[kind * Angles + i]);
        high = _high[kind * Angles + i] + share * (_high[kind * Angles + i + 1] - _high[kind * Angles + i]);
        if (over > 0)
        {
            double middle = 0.5 * (low + high), left = Math.Max(0, 1 - 2 * over); // Closed half a step further.
            low = middle + (low - middle) * left;
            high = middle + (high - middle) * left;
        }
        if (turn < 0)
        {
            (low, high) = (-high, -low);
        }
        return high > low;
    }
}

/// <summary>A pot that somebody could try.</summary>
internal struct RobotPot
{
    public byte Ball, Pocket;
    /// <summary>The ball that falls when it isn't the one that is hit first, or 0.</summary>
    public byte Second;
    /// <summary>How likely it falls when this player tries.</summary>
    public double Chance;
    /// <summary>How likely it falls when it is hit right, times what it is worth. For choosing between pots.</summary>
    public double Score;
    /// <summary>Which way the first ball has to go, length one.</summary>
    public double WayX, WayY;
    /// <summary>Metres that the cue ball and the ball have to go, and the cosine of the cut.</summary>
    public double CueWay, BallWay, Cut;
    /// <summary>The same for the second ball, when there is one.</summary>
    public double SecondWay, SecondCut;
    /// <summary>Where the cue ball lies for it.</summary>
    public double CueX, CueY;
}

/// <summary>
/// Looks over a table as a player does: which balls go into which pockets, from here, and how surely. Only lines and
/// angles, no physics, so that it can look a hundred times in one turn. One ball after the other.
/// </summary>
internal sealed class PoolSurvey
{
    public const int Most = 10;

    // The thinnest cut that somebody tries.
    private static double _thinnest = Math.Cos(76 * Math.PI / 180);

    // Pockets take a little more than it has learned with a ball that isn't slow.
    private static double _kinder = 1.2;

    private readonly PoolLayout _layout = new();
    private PocketFeel _feel;
    private TablePlan _table;
    private double _way, _throw; // How far this player is off: PoolSkill.Way and Throw.
    private uint _on;
    private int _ball = PoolBalls.Most;

    /// <summary>The best ones first.</summary>
    public readonly RobotPot[] Pots = new RobotPot[Most];

    public int Count { get; private set; }

    /// <summary>What each ball is worth when it falls. Set by whoever asks, for all looks after that.</summary>
    public readonly double[] Worth = new double[PoolBalls.Most];

    public bool IsDone => _ball >= PoolBalls.Most;

    public void Set(TablePlan table, PocketFeel feel, double way, double thrown)
    {
        _table = table;
        _feel = feel;
        _way = way;
        _throw = thrown;
    }

    /// <param name="on">Balls that may be hit and should fall.</param>
    public void Start(PoolLayout layout, uint on)
    {
        _layout.CopyFrom(layout);
        _on = on & layout.On;
        _ball = PoolBalls.Has(layout.On, PoolBalls.Cue) ? 1 : PoolBalls.Most;
        Count = 0;
    }

    /// <summary>The next ball.</summary>
    /// <returns>What it cost, in steps of the physics.</returns>
    public int Step()
    {
        while (_ball < PoolBalls.Most && !PoolBalls.Has(_on, _ball))
        {
            _ball++;
        }
        if (_ball >= PoolBalls.Most)
        {
            return 1;
        }
        int cost = 1;
        for (int pocket = 0; pocket < _table.Pockets.Length; pocket++)
        {
            cost++;
            if (TryPot(_layout, _ball, pocket, _layout.XOf(0), _layout.YOf(0), out RobotPot pot))
            {
                Add(pot);
            }
        }
        _ball++;
        return cost;
    }

    /// <summary>What it is worth to be at the table now: the best pot, and a little for having a second one.</summary>
    public double Value => Count == 0 ? 0 : Pots[0].Score + (Count > 1 ? 0.2 * Pots[1].Score : 0);

    private void Add(RobotPot pot)
    {
        pot.Score = pot.Chance * Worth[pot.Ball];
        if (pot.Chance < 0.01)
        {
            return;
        }
        int at = Count < Most ? Count++ : Most - 1;
        if (at == Most - 1 && Count == Most && Pots[at].Score >= pot.Score && Pots[at].Chance > 0)
        {
            return;
        }
        for (; at > 0 && Pots[at - 1].Score < pot.Score; at--)
        {
            Pots[at] = Pots[at - 1];
        }
        Pots[at] = pot;
    }

    /// <summary>Whether a ball can go into a pocket from where it lies, whatever is to hit it.</summary>
    /// <param name="but">Another ball that isn't in the way. 0: only the cue ball isn't.</param>
    /// <param name="away">Metres to the pocket.</param>
    /// <param name="room">Half of the angle in which it falls.</param>
    public bool TryWay(PoolLayout layout, int ball, int pocket, int but, out double wayX, out double wayY, out double away, out double room)
    {
        PocketPlan plan = _table.Pockets[pocket];
        double x = layout.XOf(ball), y = layout.YOf(ball), dx = plan.MouthX - x, dy = plan.MouthY - y;
        wayX = wayY = away = room = 0;
        bool isInMouth = dx * plan.AxisX + dy * plan.AxisY < 0.5 * _table.Radius;
        if (isInMouth)
        {
            dx = plan.DropX - x; // It hangs in the pocket already.
            dy = plan.DropY - y;
        }
        away = Math.Sqrt(dx * dx + dy * dy);
        if (away < 1e-4)
        {
            return false;
        }
        dx /= away;
        dy /= away;
        double turn = Math.Atan2(plan.AxisX * dy - plan.AxisY * dx, plan.AxisX * dx + plan.AxisY * dy), low, high;
        if (isInMouth)
        {
            low = -0.7 * plan.DropRadius;
            high = -low;
        }
        else if (!_feel.TryEdges(pocket, turn, out low, out high))
        {
            return false;
        }
        low = Math.Atan2(low, away);
        high = Math.Atan2(high, away);
        double wide = 2 * _table.Radius;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (i == ball || i == but || !PoolBalls.Has(layout.On, i))
            {
                continue;
            }
            double ox = layout.XOf(i) - x, oy = layout.YOf(i) - y, along = ox * dx + oy * dy, beside = dx * oy - dy * ox;
            double far = Math.Sqrt(ox * ox + oy * oy);
            if (along <= 0 || along > away + _table.Radius || Math.Abs(beside) > wide + 0.1 * far)
            {
                continue;
            }
            double at = Math.Atan2(beside, along), half = far > wide ? Math.Asin(wide / far) : 0.5 * Math.PI;
            if (at > 0.5 * (low + high))
            {
                high = Math.Min(high, at - half);
            }
            else
            {
                low = Math.Max(low, at + half);
            }
            if (high - low < 0.002)
            {
                return false;
            }
        }
        double aim = 0.5 * (low + high), sine = Math.Sin(aim), cosine = Math.Cos(aim);
        wayX = dx * cosine - dy * sine;
        wayY = dy * cosine + dx * sine;
        room = 0.5 * (high - low);
        return true;
    }

    /// <summary>The pot of one ball into one pocket with the cue ball at some place.</summary>
    public bool TryPot(PoolLayout layout, int ball, int pocket, double cueX, double cueY, out RobotPot pot)
    {
        pot = default;
        if (!TryWay(layout, ball, pocket, 0, out double wayX, out double wayY, out double away, out double room))
        {
            return false;
        }
        return TryHit(layout, ball, wayX, wayY, away, room, cueX, cueY, out pot) && Set(ref pot, pocket, 0);
    }

    private static bool Set(ref RobotPot pot, int pocket, int second)
    {
        pot.Pocket = (byte)pocket;
        pot.Second = (byte)second;
        return true;
    }

    // A second ball is only sent into a pocket from this near, and this many times are as sure as they look.
    private static double _nearSecond = 0.6, _sure = 0.8;

    /// <summary>One ball sends another one into a pocket.</summary>
    public bool TrySecond(PoolLayout layout, int first, int second, int pocket, double cueX, double cueY, out RobotPot pot)
    {
        pot = default;
        double x = layout.XOf(first), y = layout.YOf(first), dx = layout.XOf(second) - x, dy = layout.YOf(second) - y;
        double wide = 2 * _table.Radius, apart = Math.Sqrt(dx * dx + dy * dy);
        if (apart > _nearSecond || !TryWay(layout, second, pocket, first, out double wayX, out double wayY, out double away,
            out double room))
        {
            return false;
        }
        double toX = wayX, toY = wayY, far = 0, open = 0.5, cut = 1;
        if (apart < wide + 0.001)
        {
            // They touch: the second one goes where the line through both of them points, however it is hit.
            if (Math.Abs(Math.Atan2(wayX * dy - wayY * dx, wayX * dx + wayY * dy)) > 0.8 * room)
            {
                return false;
            }
        }
        else
        {
            toX = dx - wide * wayX;
            toY = dy - wide * wayY;
            far = Math.Sqrt(toX * toX + toY * toY);
            toX /= far;
            toY /= far;
            cut = toX * wayX + toY * wayY;
            open = Math.Min(open, room * wide * cut / far);
            if (cut < 0.5 || Free(layout, x, y, toX, toY, far, second) <= 0)
            {
                return false;
            }
        }
        if (!TryHit(layout, first, toX, toY, far, open, cueX, cueY, out pot))
        {
            return false;
        }
        pot.Chance *= _sure;
        pot.SecondWay = away;
        pot.SecondCut = cut;
        return Set(ref pot, pocket, second);
    }

    /// <summary>Whether the cue ball can send a ball on a way.</summary>
    /// <param name="room">Half of the angle in which it may go.</param>
    public bool TryHit(PoolLayout layout, int ball, double wayX, double wayY, double away, double room, double cueX, double cueY,
        out RobotPot pot)
    {
        pot = default;
        double wide = 2 * _table.Radius, ghostX = layout.XOf(ball) - wide * wayX, ghostY = layout.YOf(ball) - wide * wayY;
        if (Math.Abs(ghostX) > 0.5 * _table.Length - 0.98 * _table.Radius || Math.Abs(ghostY) > 0.5 * _table.Width - 0.98 * _table.Radius)
        {
            return false;
        }
        double dx = ghostX - cueX, dy = ghostY - cueY, far = Math.Sqrt(dx * dx + dy * dy);
        if (far > 1e-6)
        {
            dx /= far;
            dy /= far;
        }
        double cut = far > 1e-6 ? dx * wayX + dy * wayY : 1;
        if (cut < _thinnest)
        {
            return false;
        }
        double free = Free(layout, cueX, cueY, dx, dy, far, ball);
        if (free <= 0)
        {
            return false;
        }
        double toBall = _way * far / (wide * cut), wrong = Math.Sqrt(toBall * toBall + _throw * _throw);
        pot.Ball = (byte)ball;
        pot.WayX = wayX;
        pot.WayY = wayY;
        pot.CueWay = far;
        pot.BallWay = away;
        pot.Cut = cut;
        pot.CueX = cueX;
        pot.CueY = cueY;
        pot.Chance = Within(_kinder * room / wrong) * (0.5 + 0.5 * Within(free / _way));
        return true;
    }

    /// <summary>The angle between a way of the cue ball and the nearest ball beside it. 0 or less: something is in the way.</summary>
    public double Free(PoolLayout layout, double x, double y, double dx, double dy, double far, int but)
    {
        double least = 0.5, wide = 2 * _table.Radius;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            if (i == but || !PoolBalls.Has(layout.On, i))
            {
                continue;
            }
            double ox = layout.XOf(i) - x, oy = layout.YOf(i) - y, along = ox * dx + oy * dy, beside = Math.Abs(dx * oy - dy * ox);
            if (along <= 0 || beside > wide + 0.5 * along || (beside < wide && along - Math.Sqrt(wide * wide - beside * beside) > far)
                || (beside >= wide && along > far))
            {
                continue;
            }
            double away = Math.Sqrt(ox * ox + oy * oy);
            least = Math.Min(least, Math.Atan2(beside, along) - (away > wide ? Math.Asin(wide / away) : 0.5 * Math.PI));
        }
        return least;
    }

    /// <summary>How likely an error stays within so many times its usual size, on both sides.</summary>
    public static double Within(double times) => times <= 0 ? 0 : Math.Sqrt(1 - Math.Exp(-2 * times * times / Math.PI));
}
