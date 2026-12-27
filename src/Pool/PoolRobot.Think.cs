using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>How it comes to a shot: which pots there are, how each could be played, what comes after it.</summary>
internal sealed partial class PoolRobot
{
    /// <summary>One way to play this turn, and what it is worth. The best one is played.</summary>
    internal struct Idea
    {
        public double CueX, CueY, WayX, WayY, Rise, Speed, High;
        /// <summary>
        /// How likely the ball falls, and what comes after it when it does and when it doesn't. Of a safe shot: how likely
        /// it hits what it is meant to hit.
        /// </summary>
        public double Chance, Good, Bad, Worth;
        /// <summary>The ball that is hit first, the one that falls, and where.</summary>
        public byte Ball, Falls, Pocket;
        public bool IsSafe, IsMoved, IsFoul, IsTested;
    }

    private const int MostIdeas = 24, MostPots = 12;

    // Pots that are less likely are no plan: then it plays safe.
    private static double _leastChance = 0.15;

    // How much the next ball counts against this one, and the steepest cue (its rise for each metre).
    private static double _nextCounts = 0.8, _steepest = 0.5;

    // The three speeds: so fast is the other ball at the pocket. And the three heights of the tip, in radii.
    private static readonly double[] Paces = { 0.9, 0.45, 1.9 };
    private static readonly double[] Heights = { 0.0, 0.33, -0.35 };

    // Whoever doesn't think of the next ball only tries these, until the cue ball stays on the table: in the middle, and
    // below it when it would follow the other one into the pocket.
    private static readonly int[] Plain = { 0, 6, 8 };

    private readonly Idea[] _ideas = new Idea[MostIdeas];
    private readonly RobotPot[] _pots = new RobotPot[MostPots];
    private int _ideaCount, _potCount;
    private Idea _tried;

    private IEnumerable<int> Think()
    {
        if (_now.Phase == PoolPhase.Break && _rules.Game != PoolGame.Snooker && _rules.Game != PoolGame.Straight)
        {
            Keep(Break());
            yield break;
        }
        foreach (int cost in See())
        {
            yield return cost;
        }
        if (Chose())
        {
            yield break;
        }
        foreach (int cost in Pots())
        {
            yield return cost;
        }
        if (_ideaCount == 0 || BestChance() < _leastChance || (_skill.PlaysSafe && BestWorth() < SureEnough))
        {
            _most = _skill.PlaysSafe ? (int)(_safeTakes * MostThought) : _most;
            foreach (int cost in Safe())
            {
                yield return cost;
            }
            if (_ideaCount == 0 || BestWorth() <= -0.8 * _foul) // Nothing that is no foul.
            {
                foreach (int cost in Kicks())
                {
                    yield return cost;
                }
            }
        }
        foreach (int cost in Again())
        {
            yield return cost;
        }
    }

    // A pot that is worth so much needs no thought about playing safe.
    private const double SureEnough = 0.75;

    // Which part of its time is gone at most after the pots, after the safe shots and after the ways over the cushions.
    private const double UntilPots = 0.55, UntilSafe = 0.6, UntilKicks = 0.9;

    private bool IsPast(double part) => _spent > part * _most;

    /// <summary>Which pots there are, from where the cue ball lies or from where it may be put.</summary>
    private IEnumerable<int> See()
    {
        _potCount = 0;
        if (_now.Hand is CueBallHand.No or CueBallHand.Optional)
        {
            Price(_now.On);
            _look.Start(_lie, _direct);
            yield return 1;
            for (int i = 0; i < _look.Count; i++)
            {
                AddPot(_look.Pots[i]);
            }
        }
        for (int step = 0; _now.Hand != CueBallHand.No && TryPlaces(step, out int cost); step++)
        {
            yield return cost;
        }
        if (_skill.LooksAhead && _now.Hand == CueBallHand.No && (_potCount == 0 || _pots[0].Chance < 0.6))
        {
            // Nothing that is easy: does one ball send another one into a pocket?
            for (int first = 1; first < PoolBalls.Most; first++)
            {
                for (int second = 1; second < PoolBalls.Most && PoolBalls.Has(_direct, first); second++)
                {
                    if (second != first && PoolBalls.Has(MayFall, second))
                    {
                        AddSeconds(first, second);
                        yield return 4;
                    }
                }
            }
        }
    }

    private void AddSeconds(int first, int second)
    {
        for (int pocket = 0; pocket < _table.Pockets.Length; pocket++)
        {
            if (_look.TrySecond(_lie, first, second, pocket, _lie.XOf(0), _lie.YOf(0), out RobotPot pot))
            {
                pot.Score = pot.Chance * Worth(second, _now.On);
                AddPot(pot);
            }
        }
    }

    /// <summary>Each pot softly and hard, high and low, and what comes after it.</summary>
    private IEnumerable<int> Pots()
    {
        int ways = _skill.LooksAhead ? Paces.Length * Heights.Length : Plain.Length;
        for (int i = 0; i < _potCount; i++)
        {
            RobotPot pot = _pots[i];
            for (int way = 0; way < ways; way++)
            {
                // Whatever comes after it, it can't be better than what is there already. But a few to choose from there
                // have to be: a shaking hand may turn the best one into a foul.
                bool isWorse = _skill.LooksAhead ? _ideaCount >= 4 && Most(pot) <= BestWorth() : i > 3;
                if (IsPast(UntilPots) || pot.Chance < 0.5 * _leastChance || isWorse)
                {
                    break;
                }
                bool isFree = TryStart(pot, _skill.LooksAhead ? way : Plain[way]);
                double wayX = pot.WayX, wayY = pot.WayY;
                for (int turn = 0; isFree && turn < 3; turn++)
                {
                    isFree = TryAim(pot, wayX, wayY);
                    if (!isFree)
                    {
                        break;
                    }
                    Play(Err(in _tried, 0));
                    yield return 1;
                    if (!PoolBalls.Has(_trial.First, pot.Ball))
                    {
                        isFree = false; // Something is in the way after all, or the ball hopped over it.
                        break;
                    }
                    double off = Math.Atan2(pot.WayX * _trial.HitY - pot.WayY * _trial.HitX,
                        pot.WayX * _trial.HitX + pot.WayY * _trial.HitY);
                    if (Math.Abs(off) < 0.0015)
                    {
                        break;
                    }
                    Turn(ref wayX, ref wayY, -off);
                }
                if (!isFree)
                {
                    continue;
                }
                Fate fate = Judge(pot.Pocket);
                bool isBad = _tried.IsFoul = fate is Fate.Foul or Fate.Lost;
                _tried.Chance *= fate is Fate.Good or Fate.Won ? 1 : 0.3;
                _tried.Good = fate == Fate.Won ? Rack : Worth(Falls(pot), _now.On);
                _tried.Bad = fate == Fate.Lost ? -Rack : isBad ? -_foul : 0;
                if (_skill.LooksAhead && fate == Fate.Good)
                {
                    Look(Next(fate, GoesOn));
                    yield return 1;
                    _tried.Good += (GoesOn ? _nextCounts : -0.3 * _yours) * _look.Value;
                }
                if (_skill.LooksAhead && !isBad)
                {
                    uint next = Next(Fate.Miss, IsAlone);
                    Hang(pot);
                    Look(next);
                    yield return 1;
                    _tried.Bad = (IsAlone ? 0.5 : -_yours) * _look.Value;
                }
                _tried.Worth = _tried.Chance * _tried.Good + (1 - _tried.Chance) * _tried.Bad;
                if (!_skill.LooksAhead)
                {
                    _tried.Worth *= 0.75 + 0.25 * _chance.NextDouble(); // It doesn't always see the easiest one.
                }
                Keep(_tried);
                if (!_skill.LooksAhead && !isBad)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// The best one once more, with a shaking hand: is it still good when it goes wrong a little? If not, the next one,
    /// until the best of all is one that has been tested.
    /// </summary>
    private IEnumerable<int> Again()
    {
        int tries = _skill.PlaysSafe ? 6 : _skill.LooksAhead ? 3 : 0;
        for (int round = 0; round < MostIdeas && tries > 0 && _ideaCount > 0; round++)
        {
            int best = Best(false);
            if (_ideas[best].IsTested)
            {
                break;
            }
            double good = 0, bad = 0;
            int goods = 0, bads = 0, fouls = _ideas[best].IsFoul ? 1 : 0;
            int turn = 0;
            for (; turn < tries; turn++)
            {
                if (turn == 3 && _ideas[best].IsSafe)
                {
                    Idea soon = _ideas[best];
                    Weigh(ref soon, good, goods, bad, bads, fouls, turn + 1);
                    if (soon.Worth < BestTested() - 0.15)
                    {
                        break; // It won't come up to the best one any more.
                    }
                }
                _tried = _ideas[best];
                Play(Err(in _tried, 1));
                yield return 1;
                Fate fate = Judge(_tried.IsSafe ? 7 : _tried.Pocket);
                if (fate is Fate.Foul or Fate.Lost)
                {
                    fouls++;
                    continue;
                }
                bool isGood = !_tried.IsSafe && fate is Fate.Good or Fate.Won;
                double value = Rack;
                if (fate != Fate.Won)
                {
                    bool isMine = IsAlone || (fate == Fate.Good && GoesOn && !(_tried.IsSafe && IsCalledSafe));
                    Look(Next(fate, isMine));
                    yield return 1;
                    value = (isMine ? _nextCounts : -_yours) * _look.Value + (isGood ? Worth(_tried.Falls, _now.On) : 0);
                }
                good += isGood ? value : 0;
                bad += isGood ? 0 : value;
                goods += isGood ? 1 : 0;
                bads += isGood ? 0 : 1;
            }
            Weigh(ref _ideas[best], good, goods, bad, bads, fouls, turn + 1);
        }
    }

    /// <summary>From what happened with a shaking hand to what the idea is really worth.</summary>
    private void Weigh(ref Idea idea, double good, int goods, double bad, int bads, int fouls, int tries)
    {
        double whenGood = (idea.Good + good) / (1 + goods), whenBad = idea.IsFoul && bads > 0 ? bad / bads : (idea.Bad + bad) / (1 + bads);
        // What was worked out before counts as much as two tries.
        double foul = idea.IsSafe ? (fouls + 2 * (1 - idea.Chance)) / (tries + 2) : (double)fouls / tries;
        idea.Worth = (1 - foul) * (idea.IsSafe ? whenBad : idea.Chance * whenGood + (1 - idea.Chance) * whenBad) - foul * _foul;
        idea.IsTested = true;
    }

    /// <summary>Begins to look at the table after a shot, with the eyes of whoever plays on.</summary>
    private void Look(uint on)
    {
        Price(on);
        _look.Start(_after, on);
    }

    private void Play(in PoolStrike strike)
    {
        _after.CopyFrom(_lie);
        _after.Put(PoolBalls.Cue, _tried.CueX, _tried.CueY);
        _trial.Start(_rules.Table, _rules.Cloth, _after, in strike);
        _trial.Wanted = _touching == 0 && !IsAlone ? _now.On : ~0u;
    }

    // ---------- Pots ----------

    private void AddPot(in RobotPot pot)
    {
        // Not the same ball into the same pocket from five places: two of them are enough.
        int same = 0, worst = -1;
        for (int i = 0; i < _potCount; i++)
        {
            if (_pots[i].Ball == pot.Ball && _pots[i].Pocket == pot.Pocket)
            {
                same++;
                worst = i;
            }
        }
        int at;
        if (same >= 2)
        {
            if (_pots[worst].Score >= pot.Score)
            {
                return;
            }
            at = worst;
        }
        else if (_potCount < MostPots)
        {
            at = _potCount++;
        }
        else if (_pots[MostPots - 1].Score < pot.Score)
        {
            at = MostPots - 1;
        }
        else
        {
            return;
        }
        for (; at > 0 && _pots[at - 1].Score < pot.Score; at--)
        {
            _pots[at] = _pots[at - 1];
        }
        _pots[at] = pot;
    }

    private static int Falls(in RobotPot pot) => pot.Second != 0 ? pot.Second : pot.Ball;

    /// <summary>The most that a pot can be worth, with the best that could come after it.</summary>
    private double Most(in RobotPot pot)
    {
        double worth = Worth(Falls(pot), _now.On);
        return pot.Chance * (worth >= Rack ? Rack : worth + (GoesOn ? 1.2 * _nextCounts * BestNext : 0));
    }

    /// <summary>What the best ball after this one can be worth.</summary>
    private double BestNext => _rules.Game switch
    {
        PoolGame.Snooker => Worth(PoolBalls.Black, 0),
        PoolGame.EightBall or PoolGame.Blackball => PoolBalls.Count(_now.On) == 1 ? Rack : 1,
        PoolGame.NineBall or PoolGame.TenBall => PoolBalls.Count(_now.Left) == 2 ? Rack : 1,
        _ => 1,
    };

    /// <summary>The first half of an idea: how hard, how high and from where.</summary>
    private bool TryStart(in RobotPot pot, int way)
    {
        double high = Heights[way / Paces.Length] * _body.R, pace = Paces[way % Paces.Length];
        pace = pot.Second != 0 ? _aim.SpeedAtBall(pot.SecondWay, pot.SecondCut, pace) : pace;
        double speed = _aim.TipSpeed(_aim.SpeedAtBall(pot.BallWay, pot.Cut, pace), high, pot.CueWay);
        _tried = new Idea
        {
            CueX = pot.CueX, CueY = pot.CueY, High = high, Speed = speed, Ball = pot.Ball, Falls = (byte)Falls(pot),
            Pocket = pot.Pocket, Chance = pot.Chance,
            IsMoved = pot.CueX != _lie.XOf(0) || pot.CueY != _lie.YOf(0),
        };
        return speed < Hardest;
    }

    // Nobody plays a pot harder than this, in m/s of the tip.
    private const double Hardest = 5.5;

    private bool TryAim(in RobotPot pot, double wayX, double wayY)
    {
        if (!_aim.TryWay(pot.CueX, pot.CueY, _lie.XOf(pot.Ball), _lie.YOf(pot.Ball), wayX, wayY, _tried.Speed, _tried.High,
            out _tried.WayX, out _tried.WayY))
        {
            return false;
        }
        return Lift(ref _tried, pot.Chance);
    }

    /// <summary>Lifts the cue over what is behind the cue ball. A steep cue makes every shot harder.</summary>
    private bool Lift(ref Idea idea, double chance)
    {
        idea.Rise = _aim.Rise(_lie, idea.CueX, idea.CueY, idea.WayX, idea.WayY, idea.High);
        idea.Chance = chance * (1 - 0.8 * Math.Max(0, Math.Min(1, (idea.Rise - 0.12) / (_steepest - 0.12))));
        return idea.Rise < _steepest;
    }

    private static void Turn(ref double x, ref double y, double angle)
    {
        double sine = Math.Sin(angle), cosine = Math.Cos(angle), old = x;
        x = x * cosine - y * sine;
        y = y * cosine + old * sine;
    }

    /// <summary>A missed ball often stays in the jaws of its pocket. That is what you would find then.</summary>
    private void Hang(in RobotPot pot)
    {
        int ball = Falls(pot);
        PocketPlan pocket = _table.Pockets[pot.Pocket];
        double x = pocket.MouthX - 1.5 * _body.R * pocket.AxisX, y = pocket.MouthY - 1.5 * _body.R * pocket.AxisY;
        if (!PoolBalls.Has(_after.On, ball) && _after.Nearest(x, y, 0, out _) > 2 * _body.R)
        {
            _after.Put(ball, x, y);
        }
    }

    // ---------- Ideas ----------

    private void Keep(in Idea idea)
    {
        if (_ideaCount < MostIdeas)
        {
            _ideas[_ideaCount++] = idea;
            return;
        }
        int worst = 0;
        for (int i = 1; i < MostIdeas; i++)
        {
            worst = _ideas[i].Worth < _ideas[worst].Worth ? i : worst;
        }
        if (_ideas[worst].Worth < idea.Worth)
        {
            _ideas[worst] = idea;
        }
    }

    /// <param name="onlyTested">When there is one that has been tested.</param>
    /// <returns>The number of the best idea.</returns>
    private int Best(bool onlyTested)
    {
        int best = 0;
        for (int i = 1; i < _ideaCount; i++)
        {
            bool isSurer = onlyTested && _ideas[i].IsTested && !_ideas[best].IsTested;
            bool isLess = onlyTested && !_ideas[i].IsTested && _ideas[best].IsTested;
            best = isSurer || (!isLess && _ideas[i].Worth > _ideas[best].Worth) ? i : best;
        }
        return best;
    }

    private double BestWorth()
    {
        double best = double.MinValue;
        for (int i = 0; i < _ideaCount; i++)
        {
            best = Math.Max(best, _ideas[i].Worth);
        }
        return best;
    }

    /// <summary>What the best of those is worth that have been tried with a shaking hand.</summary>
    private double BestTested()
    {
        double best = double.MinValue;
        for (int i = 0; i < _ideaCount; i++)
        {
            best = _ideas[i].IsTested ? Math.Max(best, _ideas[i].Worth) : best;
        }
        return best;
    }

    private double BestChance()
    {
        double best = 0;
        for (int i = 0; i < _ideaCount; i++)
        {
            best = Math.Max(best, _ideas[i].Chance);
        }
        return best;
    }

    // ---------- Choices ----------

    /// <summary>
    /// After a foul or a weak break: it plays when a ball is there that it pots four times out of ten, else it lets you play.
    /// </summary>
    private bool Chose()
    {
        if (_now.Phase != PoolPhase.Choice)
        {
            return false;
        }
        PoolChoice may = _now.Choices;
        if ((may & PoolChoice.Play) != 0 && _potCount > 0 && _pots[0].Chance > 0.4)
        {
            return false; // A shot says "play".
        }
        PoolChoice wants = (may & PoolChoice.Anywhere) != 0 ? PoolChoice.Anywhere
            : (may & PoolChoice.RackForMe) != 0 ? PoolChoice.RackForMe
            : (may & PoolChoice.Back) != 0 && _skill.PlaysSafe ? PoolChoice.Back
            : (may & PoolChoice.Again) != 0 ? PoolChoice.Again
            : (may & PoolChoice.Back) != 0 ? PoolChoice.Back
            : (may & PoolChoice.Play) != 0 ? PoolChoice.None : may & (PoolChoice)(-(int)may);
        _plan.Choice = wants;
        return wants != PoolChoice.None;
    }
}
