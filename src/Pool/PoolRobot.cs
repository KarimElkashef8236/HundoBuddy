using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What the computer player does with its turn.</summary>
internal struct RobotPlan
{
    /// <summary>Not None: it chooses this instead of a shot.</summary>
    public PoolChoice Choice;
    /// <summary>Where it puts the cue ball first. Only when the ball is in its hand.</summary>
    public bool MovesCueBall;
    public double CueX, CueY;
    public PoolStrike Strike;
    /// <summary>7: no pocket is called.</summary>
    public byte CalledPocket;
    public bool IsSafety, IsPushOut;
    /// <summary>The colour of snooker that it means, or 0.</summary>
    public byte Aim;
}

/// <summary>
/// The computer player (POOL.md 9). It looks for legal shots, tries the best of them with the real physics, and then
/// strikes with the error of a human hand. Works in small pieces, so nobody sees it think, and gives a plan that goes the
/// same way as a player's strike.
/// </summary>
internal sealed partial class PoolRobot
{
    /// <summary>
    /// All that it thinks about one turn, in steps of the physics: about 15 ms in the tests, twice as much in the game.
    /// Half a millisecond in each picture makes that a little less than a second. A safe shot on Hard takes up to twice as
    /// much, and a break nearly that.
    /// </summary>
    internal static int MostThought = 100000;

    // A break is played once in a rack, and each try of one takes ten times as long as another shot.
    private static double _breakTakes = 1.6, _safeTakes = 2;

    private const int CostOfRoll = 300;

    /// <summary>Whoever has thought for longer than this part of <see cref="MostThought"/> doesn't take his time any more.</summary>
    private const double LongThought = 0.8;

    private readonly PoolSkill _skill;
    private readonly Random _chance;
    private readonly PoolTrial _trial = new();
    private readonly PoolSurvey _look = new();
    private readonly PoolLayout _lie = new(), _after = new();
    private readonly PoolRobotCue _cue;

    private PoolSituation _now;
    private PoolRules _rules;
    private TablePlan _table;
    private TableBody _body;
    private PocketFeel _feel;
    private PoolAim _aim;
    private IEnumerator<int> _thought; // It and what it calls are a few small objects in each turn, the only garbage.
    private RobotPlan _plan;
    private double _way; // How far its cue ball is off, in radians.
    private int _spent, _most, _firstTry;
    private bool _stands = true;

    public PoolRobot(PoolLevel skill, int seed)
    {
        _skill = PoolSkill.Of(skill);
        _chance = new Random(seed);
        _cue = new PoolRobotCue(seed);
    }

    /// <summary>Its turn begins.</summary>
    /// <param name="judge">Only read.</param>
    public void Start(PoolJudge judge, PoolLayout layout)
    {
        _now = judge.Now;
        _rules = judge.Rules;
        if (_table == null || _table.Kind != _rules.Table || _body != TableBodies.Of(_rules.Table, _rules.Cloth))
        {
            _table = TablePlan.Of(_rules.Table);
            _body = TableBodies.Of(_rules.Table, _rules.Cloth);
            _feel = PocketFeel.Of(_rules.Table, _rules.Cloth);
            _aim = new PoolAim(_table, _body);
            _way = _skill.Way(_body, CueKinds.Of(_table.Kind, CueKind.Usual).EndMass);
        }
        _lie.CopyFrom(layout);
        _cue.Leave(_table, _lie.XOf(PoolBalls.Cue), _lie.YOf(PoolBalls.Cue));
        _spent = _ideaCount = 0;
        _most = (int)(MostThought * (_now.Phase == PoolPhase.Break ? _breakTakes : 1));
        _firstTry = _chance.Next(64); // Two turns alike needn't be played alike.
        _plan = new RobotPlan { CalledPocket = 7 };
        _stands = false;
        ReadTable();
        _look.Set(_table, _feel, _way, _skill.Throw);
        _thought = Think().GetEnumerator();
    }

    /// <summary>
    /// Goes on thinking for so many steps of the physics, about a third of a millionth of a second each in the game. One can
    /// cost two hundred when many balls press on one another, so ask for 200 at a time and look at the clock in between.
    /// </summary>
    /// <returns>True once the plan stands. After two seconds of work at most, with whatever is the best until then.</returns>
    public bool Work(int steps)
    {
        while (steps > 0 && !_stands)
        {
            int cost;
            if (_spent > _most)
            {
                Decide();
                break;
            }
            if (!_trial.IsDone)
            {
                cost = _trial.Step();
            }
            else if (!_look.IsDone)
            {
                cost = _look.Step();
            }
            else if (!_feel.IsReady)
            {
                _feel.Learn(); // Once for each table, and not counted: it is worth it for the whole evening.
                steps -= CostOfRoll;
                continue;
            }
            else if (_thought.MoveNext())
            {
                cost = 1 + _thought.Current;
            }
            else
            {
                Decide();
                break;
            }
            steps -= cost;
            _spent += cost;
        }
        return _stands;
    }

    /// <summary>It has thought for long enough: the best until now becomes the plan. For a PC that is slower than ours.</summary>
    public void Hurry()
    {
        if (!_stands)
        {
            Decide();
        }
    }

    public RobotPlan Plan => _plan;

    /// <summary>How many steps the last plan took, and what it means to do. For the tests.</summary>
    internal int Spent => _spent;

    internal Idea Played { get; private set; }

    /// <summary>The last strike as it was meant, without the error of a hand. For the tests.</summary>
    internal PoolStrike Meant { get; private set; }

    /// <summary>Whether it takes a shot for a foul, from where the balls lay at the start of its turn. For the tests.</summary>
    /// <param name="ball">The one that it says it plays at.</param>
    internal bool IsFoul(in PoolStrike strike, int ball)
    {
        _tried = new Idea { CueX = _lie.XOf(0), CueY = _lie.YOf(0), Ball = (byte)ball };
        Play(strike);
        while (!_trial.IsDone)
        {
            _trial.Step();
        }
        return Judge(7) is Fate.Foul or Fate.Lost;
    }

    // ---------- Its cue ----------

    /// <summary>
    /// Its cue for the picture: it walks up, aims, takes two or three trial strokes and strikes exactly at the end.
    /// </summary>
    /// <param name="seconds">Since the plan stood.</param>
    /// <param name="strikesAt">Seconds at which its tip meets the ball.</param>
    public void Pose(double seconds, TablePlan table, PoolLayout layout, out CueView view, out double strikesAt) =>
        _cue.Pose(seconds, table, layout, out view, out strikesAt);

    /// <summary>
    /// Its cue while you play and while it thinks: upright, a step away from the table, where it is in nobody's way. It goes
    /// to the cue ball as soon as its turn has begun.
    /// </summary>
    /// <param name="shown">Any clock that goes on evenly.</param>
    public void Wait(double shown, TablePlan table, out CueView view) => _cue.Wait(shown, table, out view);

    /// <summary>Seconds after its strike until it carries its cue away again.</summary>
    public double Leaves => _cue.Leaves;

    /// <summary>It isn't its turn.</summary>
    public void Rest() => _cue.Rest();

    /// <summary>Where you are, so that it keeps out of your way. In each picture, before its cue is asked for.</summary>
    public void See(in RobotRoom room) => _cue.See(room);

    /// <summary>A match begins. After the last one with the computer it goes on from where it is.</summary>
    public void Enter(TablePlan table, PoolRobot before) => _cue.Enter(table, before?._cue);

    /// <summary>You stand where it has to stand for its shot.</summary>
    public bool IsInWay => _cue.IsInWay;

    /// <summary>It has waited long enough for you to step aside.</summary>
    public void Crowd() => _cue.Crowd();

    /// <summary>It is on its way to its shot, and you don't let it by.</summary>
    public bool IsHeld => _cue.IsHeld;

    /// <summary>So often it was put somewhere else while you saw nothing.</summary>
    public int Jumps => _cue.Jumps;

    // ---------- The plan ----------

    private void Decide()
    {
        _stands = true;
        _thought = null;
        if (_plan.Choice != PoolChoice.None)
        {
            return;
        }
        if (_ideaCount == 0)
        {
            Keep(Straight());
        }
        Idea best = _ideas[Best(true)];
        Played = best;
        Meant = Err(in best, 0);
        _plan.MovesCueBall = _now.Hand is CueBallHand.Anywhere or CueBallHand.Line || (_now.Hand == CueBallHand.Optional && best.IsMoved);
        _plan.CueX = best.CueX;
        _plan.CueY = best.CueY;
        _plan.CalledPocket = best.IsSafe || !NeedsPocket || _now.Phase == PoolPhase.Break ? (byte)7 : best.Pocket;
        _plan.IsSafety = best.IsSafe && _now.Phase != PoolPhase.Break && _rules.Game is PoolGame.EightBall or PoolGame.Straight;
        _plan.Aim = (byte)(_rules.Game == PoolGame.Snooker && best.Ball >= PoolBalls.FirstColour ? best.Ball : 0);
        _plan.Strike = Err(in best, 1);
        _lie.Put(PoolBalls.Cue, best.CueX, best.CueY);
        _cue.Set(_plan.Strike, _table, _body, _lie, _rules.Game == PoolGame.Speed, _spent > LongThought * MostThought, _chance.Next());
    }

    private bool NeedsPocket => _rules.Game is PoolGame.EightBall or PoolGame.TenBall or PoolGame.Straight;

    /// <summary>The strike of an idea as a hand does it.</summary>
    /// <param name="share">Of the usual error. 0: exactly as meant.</param>
    private PoolStrike Err(in Idea idea, double share)
    {
        double turn = 0, speed = idea.Speed, side = 0, high = idea.High;
        if (share > 0)
        {
            // Whoever strikes hard or lifts the cue is less exact, and whoever rolls the ball softly more.
            double strain = Math.Min(1.3, 0.88 + 0.06 * idea.Speed + 1.2 * Math.Max(0, idea.Rise - 0.08));
            turn = share * strain * _skill.Turn * Bell();
            speed *= 1 + share * _skill.Speed * Bell();
            side = share * _skill.Offset * Bell();
            high += share * _skill.Offset * Bell();
            double off = Math.Sqrt(side * side + high * high), most = SafeOffset * _body.R;
            if (off > most)
            {
                side *= most / off;
                high *= most / off;
            }
        }
        double sine = Math.Sin(turn), cosine = Math.Cos(turn);
        var way = new V3(idea.WayX * cosine - idea.WayY * sine, idea.WayY * cosine + idea.WayX * sine, -idea.Rise);
        return PoolStrike.Round(way, Math.Max(0.15, speed), side, high, CueKind.Usual, _rules.IsStrict);
    }

    // The tip slips from half a radius on. A mistake in the place never makes it a miscue.
    private const double SafeOffset = 0.44;

    /// <summary>A bell curve with a deviation of one, without the rare throws that no player makes.</summary>
    private double Bell()
    {
        for (int i = 0; i < 8; i++)
        {
            double value = Math.Sqrt(-2 * Math.Log(1 - _chance.NextDouble())) * Math.Cos(2 * Math.PI * _chance.NextDouble());
            if (Math.Abs(value) < 2.4)
            {
                return value;
            }
        }
        return 0;
    }
}
