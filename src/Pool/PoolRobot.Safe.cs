using System;
using System.Collections.Generic;

namespace HundoBuddy.Pool;

/// <summary>
/// What it does when nothing can be potted: hit a ball that is on, without a foul, and leave you as little as it can. Also
/// the break, the ball in its hand, and the way round over the cushions when every ball is hidden.
/// </summary>
internal sealed partial class PoolRobot
{
    // ---------- The ball in the hand ----------

    // From behind the line: so many places along and across, and behind a ball: so many angles, and how far away.
    private const int PlacesAlong = 4, PlacesAcross = 11;
    private static readonly double[] Angles = { 0, 0.22, -0.22, 0.45, -0.45, 0.75, -0.75 };
    private static readonly double[] Distances = { 0.35, 0.22, 0.6 };

    /// <summary>Looks at one more place for the cue ball, or at the places behind one more ball.</summary>
    private bool TryPlaces(int step, out int cost)
    {
        cost = 1;
        if (_now.Hand == CueBallHand.Anywhere)
        {
            int pocket = step % 6, ball = 1 + step / 6;
            if (PoolBalls.Has(_direct, ball)
                && _look.TryWay(_lie, ball, pocket, 0, out double wayX, out double wayY, out double away, out double room))
            {
                cost = 12;
                PlaceBehind(ball, pocket, wayX, wayY, away, room);
            }
            return ball < PoolBalls.Most;
        }
        int at = step / PoolBalls.Most, one = step % PoolBalls.Most;
        if (one == 0 || !PoolBalls.Has(_direct, one) || !TryGrid(at, out double x, out double y))
        {
            return at < PlacesAlong * PlacesAcross;
        }
        for (int pocket = 0; pocket < _table.Pockets.Length; pocket++)
        {
            cost++;
            if (_look.TryPot(_lie, one, pocket, x, y, out RobotPot pot))
            {
                pot.Score = pot.Chance * Worth(one, _now.On);
                AddPot(pot);
            }
        }
        return true;
    }

    private void PlaceBehind(int ball, int pocket, double wayX, double wayY, double away, double room)
    {
        foreach (double far in Distances)
        {
            foreach (double angle in Angles)
            {
                double x = wayX, y = wayY;
                Turn(ref x, ref y, angle);
                double cueX = _lie.XOf(ball) - 2 * _body.R * wayX - far * x, cueY = _lie.YOf(ball) - 2 * _body.R * wayY - far * y;
                if (IsPlace(ref cueX, ref cueY) && _look.TryHit(_lie, ball, wayX, wayY, away, room, cueX, cueY, out RobotPot pot))
                {
                    pot.Pocket = (byte)pocket;
                    pot.Score = pot.Chance * Worth(ball, _now.On);
                    AddPot(pot);
                }
            }
        }
    }

    private bool TryGrid(int at, out double x, out double y)
    {
        double back = (at / PlacesAcross + 0.3) / PlacesAlong, across = 2.0 * (at % PlacesAcross) / (PlacesAcross - 1) - 1;
        if (_table.DRadius > 0)
        {
            // Rows of the half circle.
            double deep = 0.9 * back * _table.DRadius;
            x = _table.LineX - deep;
            y = across * Math.Sqrt(Math.Max(0, _table.DRadius * _table.DRadius - deep * deep));
        }
        else
        {
            x = _table.LineX - back * (0.5 * _table.Length + _table.LineX - 0.12);
            y = across * (0.5 * _table.Width - 0.09);
        }
        return IsPlace(ref x, ref y);
    }

    /// <summary>Whether the cue ball may be put there. Makes it the place where it really will lie.</summary>
    private bool IsPlace(ref double x, ref double y)
    {
        _after.Put(PoolBalls.Cue, x, y);
        x = _after.XOf(PoolBalls.Cue);
        y = _after.YOf(PoolBalls.Cue);
        double air = 0.001, radius = _body.R + air, line = _table.LineX - 0.0005;
        if (Math.Abs(x) > 0.5 * _table.Length - radius || Math.Abs(y) > 0.5 * _table.Width - radius
            || _lie.Nearest(x, y, PoolBalls.Bit(PoolBalls.Cue), out _) < 2 * _body.R + air)
        {
            return false;
        }
        if (_now.Hand == CueBallHand.Anywhere)
        {
            return true;
        }
        double dx = x - _table.LineX, d = _table.DRadius - 0.0005;
        return x <= line && (_table.DRadius <= 0 || dx * dx + y * y <= d * d);
    }

    // ---------- The break ----------

    /// <summary>Hard and full into the front ball, from the side, where more falls than from the middle.</summary>
    private Idea Break()
    {
        double sign = _chance.Next(2) == 0 ? 1 : -1, x = _table.LineX - 0.02,
            y = sign * (0.45 + 0.2 * _chance.NextDouble()) * 0.5 * _table.Width;
        if (!IsPlace(ref x, ref y))
        {
            x = _table.CueBallStart.x;
            y = _table.CueBallStart.y;
        }
        _lie.Nearest(_table.LineX, 0, PoolBalls.Bit(PoolBalls.Cue), out int front);
        Idea idea = At(x, y, front, 0, _skill.Break, 0.05 * _body.R);
        idea.Worth = 1;
        return idea;
    }

    /// <summary>A strike at a ball that goes past its middle on one side.</summary>
    /// <param name="past">Of two radii: 0 full, near 1 or -1 only just.</param>
    private Idea At(double x, double y, int ball, double past, double speed, double high)
    {
        double dx = _lie.XOf(ball) - x, dy = _lie.YOf(ball) - y, far = Math.Sqrt(dx * dx + dy * dy);
        (dx, dy, far) = far > 1e-6 ? (dx / far, dy / far, far) : (1, 0, 1); // Without any ball it is played along the table.
        Turn(ref dx, ref dy, Math.Asin(Math.Max(-1, Math.Min(1, past * 2 * _body.R / far))));
        var idea = new Idea
        {
            CueX = x, CueY = y, WayX = dx, WayY = dy, Speed = speed, High = high, Ball = (byte)ball, Pocket = 7, IsSafe = true,
            IsMoved = x != _lie.XOf(0) || y != _lie.YOf(0),
        };
        Lift(ref idea, 0);
        return idea;
    }

    /// <summary>When there was no time to think at all: the nearest ball that can be hit, in the middle.</summary>
    private Idea Straight()
    {
        double x = _lie.XOf(0), y = _lie.YOf(0);
        if (_now.Hand is CueBallHand.Line or CueBallHand.Anywhere)
        {
            const int places = PlacesAlong * PlacesAcross;
            for (int at = 0; at < places && !TryGrid((at + PlacesAcross / 2) % places, out x, out y); at++)
            {
            }
        }
        int nearest = 0;
        double least = double.MaxValue;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(_now.On, ball))
            {
                continue;
            }
            double dx = _lie.XOf(ball) - x, dy = _lie.YOf(ball) - y, far = Math.Sqrt(dx * dx + dy * dy);
            bool isFree = _look.Free(_lie, x, y, dx / far, dy / far, far, ball) > 0;
            double price = far + (isFree ? 0 : 10) + (PoolBalls.Has(_direct, ball) ? 0 : 20);
            if (price < least)
            {
                least = price;
                nearest = ball;
            }
        }
        return At(x, y, nearest, 0, 1.8, 0);
    }

    // ---------- Safe shots ----------

    // Three numbers for each try that fill a room evenly, however many of them are taken: the powers of 1 / 1.2207.
    private static readonly double[] Evenly = { 0.8191725134, 0.6710436067, 0.5497004779 };

    /// <summary>Between 0 and 1. Which: one of three numbers that have nothing to do with one another.</summary>
    private static double Even(int number, int which)
    {
        double value = (number + 1) * Evenly[which];
        return value - Math.Floor(value);
    }

    /// <summary>Tries shots at balls that are on: thick and thin, soft and hard, and keeps those that leave you little.</summary>
    private IEnumerable<int> Safe()
    {
        int wanted = _now.Phase == PoolPhase.Break ? 40 : _skill.PlaysSafe ? 110 : _skill.LooksAhead ? 18 : 9, tried = 0;
        for (int number = _firstTry; number < _firstTry + 12 * wanted && tried < wanted && !IsPast(UntilSafe); number++)
        {
            yield return 2;
            if (!(_now.Phase == PoolPhase.Break ? TryThinBreak(number) : TrySafe(number)))
            {
                continue;
            }
            tried++;
            Play(Err(in _tried, 0));
            yield return 1;
            Fate fate = Judge(7);
            bool isMine = LookAfter(fate);
            yield return 1;
            _tried.Bad = SafeWorth(fate, isMine);
            _tried.Worth = _tried.Chance * _tried.Bad - (1 - _tried.Chance) * _foul;
            if (_skill.PlaysSafe && !_tried.IsFoul && _tried.Worth > BestWorth() - 0.3)
            {
                // A good one, or only a lucky one? Once more with a shaking hand.
                Play(Err(in _tried, 1));
                yield return 1;
                fate = Judge(7);
                isMine = LookAfter(fate);
                yield return 1;
                _tried.IsFoul = false;
                _tried.Bad = 0.5 * (_tried.Bad + SafeWorth(fate, isMine));
                _tried.Worth = _tried.Chance * _tried.Bad - (1 - _tried.Chance) * _foul;
            }
            Keep(_tried);
        }
    }

    /// <summary>Begins to look at what a safe shot has left.</summary>
    /// <returns>Whether it stays its own turn.</returns>
    private bool LookAfter(Fate fate)
    {
        _tried.IsFoul = fate is Fate.Foul or Fate.Lost;
        bool isMine = IsAlone || (fate == Fate.Good && !IsCalledSafe && GoesOn);
        if (fate is Fate.Good or Fate.Miss)
        {
            Look(Next(fate, isMine));
        }
        return isMine;
    }

    private double SafeWorth(Fate fate, bool isMine) => fate switch
    {
        Fate.Foul => -_foul,
        Fate.Lost => -Rack,
        Fate.Won => Rack,
        _ => isMine ? 0.3 + 0.5 * _look.Value : -Math.Max(0.3, _yours) * _look.Value,
    };

    private bool TrySafe(int number)
    {
        uint away = _touching & _now.On, may = away != 0 ? away : _direct;
        if (may == 0)
        {
            return false;
        }
        int count = PoolBalls.Count(may), skip = number % count, ball = 0;
        for (uint left = may; skip >= 0; left &= left - 1, skip--)
        {
            ball = PoolBalls.Lowest(left);
        }
        double x = _lie.XOf(0), y = _lie.YOf(0);
        if (_now.Hand is CueBallHand.Line or CueBallHand.Anywhere && !TryGrid(number * 7 % (PlacesAlong * PlacesAcross), out x, out y))
        {
            return false;
        }
        double part = Even(number, 1), high = Heights[(int)(Heights.Length * Even(number, 2))] * _body.R;
        if (away != 0)
        {
            // It may be played away from the ball that it touches, anywhere and softly.
            _tried = At(x, y, ball, 0, 0.5 + 1.2 * part, 0);
            Turn(ref _tried.WayX, ref _tried.WayY, 2 * Math.PI * Even(number, 0));
            _tried.Chance = 1;
            return _look.Free(_lie, x, y, _tried.WayX, _tried.WayY, 0.1, -1) > 0 && Lift(ref _tried, 1);
        }
        return TryPast(x, y, ball, 1.94 * Even(number, 0) - 0.97, 3.2 * part * part, high);
    }

    /// <summary>
    /// The break of snooker and of straight pool: from the side at one of the two outer balls, on its outer half, so that
    /// little opens and the cue ball comes back over the cushions.
    /// </summary>
    private bool TryThinBreak(int number)
    {
        int side = number % 2 == 0 ? 1 : -1, ball = 0;
        double most = double.MinValue;
        for (int i = 1; i < PoolBalls.Most; i++)
        {
            double at = side * _lie.YOf(i) + 0.1 * _lie.XOf(i);
            if (PoolBalls.Has(_now.On, i) && at > most)
            {
                most = at;
                ball = i;
            }
        }
        double wide = _table.DRadius > 0 ? 0.95 * _table.DRadius : 0.5 * _table.Width - 0.09;
        double x = _table.LineX - 0.03, y = (2 * Even(number / 2, 0) - 1) * wide;
        return IsPlace(ref x, ref y) && TryPast(x, y, ball, side * (0.1 + 0.8 * Even(number / 2, 1)), 1 + 2.2 * Even(number / 2, 2), 0);
    }

    /// <param name="harder">M/s of the tip above what it needs to get there.</param>
    private bool TryPast(double x, double y, int ball, double past, double harder, double high)
    {
        double far = Math.Sqrt(Square(_lie.XOf(ball) - x) + Square(_lie.YOf(ball) - y));
        _tried = At(x, y, ball, past, _aim.TipSpeed(NeedsRail ? 0.35 : 0.2, high, far) + harder, high);
        double reach = far * Math.Cos(Math.Asin(Math.Min(1, Math.Abs(past) * 2 * _body.R / far)));
        double free = _look.Free(_lie, x, y, _tried.WayX, _tried.WayY, reach, ball), edge = (1 - Math.Abs(past)) * 2 * _body.R / far;
        _tried.Chance = 0.25 * (1 + PoolSurvey.Within(edge / _way)) * (1 + PoolSurvey.Within(free / _way));
        return free > 0.002 && _tried.Rise < _steepest;
    }

    private static double Square(double value) => value * value;

    // ---------- Over the cushions ----------

    // So many directions all round, the most cushions and the longest way in metres.
    private const int Fan = 720, MostRails = 4, MostKicks = 16;
    private const double LongestWay = 11, SteepestKick = 1.2; // With balls all round, the cue has to come from above.

    private readonly byte[] _fanHits = new byte[Fan], _fanRails = new byte[Fan];
    private readonly Kick[] _kicks = new Kick[MostKicks];
    private int _kickCount;

    /// <summary>Directions side by side that all reach the same ball over as many cushions.</summary>
    private struct Kick
    {
        public double Turn, Far, Score;
        public byte Ball, Rails;
    }

    /// <summary>
    /// No ball that is on can be hit in a straight way: all round over one cushion and up to four, first with lines as on
    /// paper, and the widest gaps of those then with the real physics, put right until they hit.
    /// </summary>
    private IEnumerable<int> Kicks()
    {
        double x = _lie.XOf(0), y = _lie.YOf(0);
        if (_now.Hand is CueBallHand.Line or CueBallHand.Anywhere)
        {
            Idea place = Straight();
            x = place.CueX;
            y = place.CueY;
        }
        for (int i = 0; i < Fan; i++)
        {
            Trace(x, y, 2 * Math.PI * i / Fan, out _fanHits[i], out _fanRails[i], out _);
            if (i % 8 == 7)
            {
                yield return 12;
            }
        }
        SortKicks(x, y);
        yield return 10;
        bool isLegal = false;
        for (int i = 0; i < 3 * _kickCount && !IsPast(UntilKicks) && !(isLegal && i >= _kickCount); i++)
        {
            Kick kick = _kicks[i % _kickCount];
            double hard = i < _kickCount ? 1 : i < 2 * _kickCount ? 1.35 : 0.75; // The same ones again when all were fouls.
            double turn = kick.Turn, lastTurn = 0, lastMiss = 0, speed = hard * Math.Min(4.5, 1.1 + 0.75 * kick.Far + 0.3 * kick.Rails);
            for (int again = 0; again < 5; again++)
            {
                _tried = At(x, y, kick.Ball, 0, speed, 0);
                _tried.WayX = Math.Cos(turn);
                _tried.WayY = Math.Sin(turn);
                Lift(ref _tried, 0);
                if (_tried.Rise > SteepestKick)
                {
                    break;
                }
                _trial.Watch(_lie.XOf(kick.Ball), _lie.YOf(kick.Ball), kick.Rails);
                Play(Err(in _tried, 0));
                yield return 1;
                Fate fate = Judge(7);
                if (fate is not Fate.Foul and not Fate.Lost || (_trial.First & _now.On) != 0 || again == 4)
                {
                    bool isMine = LookAfter(fate);
                    yield return 1;
                    isLegal |= !_tried.IsFoul;
                    _tried.Chance = 0.7;
                    _tried.Worth = _tried.Bad = SafeWorth(fate, isMine) + ((_trial.First & _now.On) != 0 ? 0.1 * _foul : 0);
                    Keep(_tried);
                    break;
                }
                double miss = _trial.PassedBy;
                if (miss == 0 || Math.Abs(miss) > 0.6)
                {
                    break;
                }
                // Behind a cushion left is right: so much more to the left here is so much more to the right there.
                double each = again > 0 && Math.Abs(turn - lastTurn) > 1e-6 ? (miss - lastMiss) / (turn - lastTurn) : 0;
                each = Math.Abs(each) < 0.3 * kick.Far ? (kick.Rails % 2 == 0 ? 1 : -1) * kick.Far : each;
                lastTurn = turn;
                lastMiss = miss;
                turn -= Math.Max(-0.12, Math.Min(0.12, miss / each));
            }
        }
    }

    /// <summary>Follows the cue ball as if cushions were mirrors.</summary>
    /// <param name="ball">What it hits first when that is a ball that is on, else 0.</param>
    private void Trace(double x, double y, double turn, out byte ball, out byte rails, out double far)
    {
        double dx = Math.Cos(turn), dy = Math.Sin(turn), wide = 2 * _body.R;
        double limitX = 0.5 * _table.Length - _body.R, limitY = 0.5 * _table.Width - _body.R, corner = 2.6 * _body.R;
        far = 0;
        for (rails = 0; rails <= MostRails; rails++)
        {
            double toX = Math.Abs(dx) > 1e-9 ? ((dx > 0 ? limitX : -limitX) - x) / dx : 99;
            double toY = Math.Abs(dy) > 1e-9 ? ((dy > 0 ? limitY : -limitY) - y) / dy : 99;
            double least = Math.Max(0, Math.Min(toX, toY));
            int hit = 0;
            for (int i = 1; i < PoolBalls.Most; i++)
            {
                if (!PoolBalls.Has(_lie.On, i))
                {
                    continue;
                }
                double ox = _lie.XOf(i) - x, oy = _lie.YOf(i) - y, along = ox * dx + oy * dy, beside = ox * dy - oy * dx;
                if (along <= 0 || Math.Abs(beside) >= wide)
                {
                    continue;
                }
                double at = along - Math.Sqrt(wide * wide - beside * beside);
                if (at < least)
                {
                    least = at;
                    hit = i;
                }
            }
            far += least;
            if (hit != 0 || far > LongestWay)
            {
                ball = (byte)(PoolBalls.Has(rails == 0 ? _direct : _now.On & ~_touching, hit) ? hit : 0);
                return;
            }
            x += least * dx;
            y += least * dy;
            bool isEnd = toX < toY; // At the head or the foot of the table.
            if (isEnd ? Math.Abs(y) > limitY - corner : Math.Abs(x) > limitX - corner
                || (_table.Pockets.Length > 4 && Math.Abs(x) < corner))
            {
                break; // Into a pocket.
            }
            dx = isEnd ? -dx : dx;
            dy = isEnd ? dy : -dy;
        }
        ball = 0;
    }

    /// <summary>Which directions go together, and the best of them first: wide ones with few cushions.</summary>
    private void SortKicks(double x, double y)
    {
        _kickCount = 0;
        int start = 0;
        while (start < Fan && _fanHits[start] == _fanHits[Fan - 1] && _fanRails[start] == _fanRails[Fan - 1])
        {
            start++;
        }
        for (int i = start; i < start + Fan;)
        {
            int from = i, at = i % Fan;
            while (i < start + Fan && _fanHits[i % Fan] == _fanHits[at] && _fanRails[i % Fan] == _fanRails[at])
            {
                i++;
            }
            i = Math.Max(i, from + 1);
            if (_fanHits[at] == 0)
            {
                continue;
            }
            var kick = new Kick { Ball = _fanHits[at], Rails = _fanRails[at], Turn = Math.PI * (from + i - 1) / Fan };
            Trace(x, y, kick.Turn, out _, out _, out kick.Far);
            kick.Score = (i - from) / (1.0 + kick.Rails);
            int place = _kickCount < MostKicks ? _kickCount++ : MostKicks - 1;
            if (place == MostKicks - 1 && _kickCount == MostKicks && _kicks[place].Score >= kick.Score)
            {
                continue;
            }
            for (; place > 0 && _kicks[place - 1].Score < kick.Score; place--)
            {
                _kicks[place] = _kicks[place - 1];
            }
            _kicks[place] = kick;
        }
    }
}
