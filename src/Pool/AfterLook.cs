using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The look at the table after a shot. It is known long before the balls lie still in the picture, so it is worked out in
/// small pieces: which spots are taken, where balls are put back, and then how the next player sees his balls. With the
/// cue ball in the D that are hundreds of places, which would be a hitch in one frame.
/// </summary>
internal sealed class AfterLook
{
    private static double _grid = 0.0125; // Metres between two places in the D: about 860 of them at 12 ft.

    private readonly PoolLayout _placed = new();
    private PoolFacts _facts;
    /// <summary>Plays the shot on trial, because the rules know who is next and what he may hit.</summary>
    private PoolReferee _trial;
    private TablePlan _table;
    private uint _on;
    private bool _isDone = true, _isInHand;
    private int _row, _place;

    /// <param name="judge">As it stands before this shot. It isn't changed.</param>
    /// <param name="end">Where the balls lie at the end of the shot.</param>
    public void Start(PoolJudge judge, in PoolFacts facts, PoolLayout end)
    {
        _facts = facts;
        _placed.CopyFrom(end);
        _isDone = true;
        if (judge is not PoolReferee referee)
        {
            return; // Practice: nothing is put back and nobody is next.
        }
        PoolRules rules = referee.Rules;
        _table = TablePlan.Of(rules.Table);
        _facts.SightAfter = 3;
        _facts.HiddenBy = 0;
        _facts.TouchingAfter = 0;
        _facts.TakenSpots = Taken(end);
        LookAtRack(rules.Game, end);
        _trial ??= new PoolReferee(in rules, Side.A);
        _trial.CopyFrom(referee);
        var act = new PoolAct { Kind = PoolActKind.Shot, Facts = _facts };
        _trial.Step(in act);
        PutBack(_trial, _placed);
        PoolSituation next = _trial.Now;
        bool isPlayed = next.Phase is PoolPhase.Shot or PoolPhase.Choice;
        if (!isPlayed || _trial.Rack != PoolRackWish.None)
        {
            return;
        }
        _facts.TouchingAfter = PoolSight.TouchingCueBall(_placed, _table.Radius);
        // Only snooker asks how the next one sees his balls, and only when it is his turn: for the free ball.
        bool isNew = next.Turn != referee.Now.Turn;
        if (rules.Game == PoolGame.Snooker && isNew)
        {
            _on = next.On;
            _isInHand = !PoolBalls.Has(_placed.On, PoolBalls.Cue);
            _isDone = false;
            _facts.SightAfter = 0;
            _row = _place = 0;
        }
    }

    /// <returns>True once it is done.</returns>
    public bool Work(int places)
    {
        for (; places > 0 && !_isDone; places--)
        {
            if (_isInHand)
            {
                LookFromTheD();
            }
            else
            {
                double x = _placed.XOf(PoolBalls.Cue), y = _placed.YOf(PoolBalls.Cue);
                _facts.SightAfter = (byte)PoolSight.From(x, y, _placed, _on, _table.Radius);
                _facts.HiddenBy = (byte)(_facts.SightAfter < 3 ? PoolSight.Hider(_placed, _on, _table.Radius) : 0);
                _isDone = true;
            }
        }
        return _isDone;
    }

    /// <summary>With everything that is known only now. This is what is sent and judged.</summary>
    public PoolFacts Facts => _facts;

    /// <summary>The balls with those that were put back on their spots. A new rack isn't in it: see <see cref="PoolJudge.Rack"/>.</summary>
    public PoolLayout Placed => _placed;

    /// <summary>
    /// The next place in the D, row by row from the line, each row from one end of the half circle to the other. After a
    /// foul it only matters whether there is one from where both edges are free, so the first of those ends it.
    /// </summary>
    private void LookFromTheD()
    {
        double back = _row * _grid, radius = _table.DRadius;
        if (back > radius)
        {
            _isDone = true;
            return;
        }
        double half = Math.Sqrt(radius * radius - back * back);
        int count = Math.Max(1, (int)Math.Ceiling(2 * half / _grid));
        double x = _table.LineX - back, y = -half + 2 * half * _place / count;
        if (++_place > count)
        {
            _place = 0;
            _row++;
        }
        if (_placed.Nearest(x, y, 0, out _) < 2 * _table.Radius)
        {
            return; // There is no room for the cue ball.
        }
        _facts.SightAfter = Math.Max(_facts.SightAfter, (byte)PoolSight.Quick(x, y, _placed, _on, _table.Radius));
        _isDone = _facts.SightAfter == 3;
    }

    // ---------- Balls and spots ----------

    /// <summary>A spot is taken when no ball can be put on it without touching another one.</summary>
    private byte Taken(PoolLayout end)
    {
        int taken = 0;
        for (int i = 0; i < _table.ColourSpots.Length; i++)
        {
            bool isFree = end.Nearest(_table.ColourSpots[i].x, _table.ColourSpots[i].y, 0, out _) >= 2 * _table.Radius + PoolSight.Touching;
            taken |= isFree ? 0 : 1 << i;
        }
        return (byte)taken;
    }

    /// <summary>
    /// Puts the balls of <see cref="PoolJudge.Spots"/> on their places. After "Wrong call?" the table has to be made anew
    /// like this, from where the balls lay at the end of the shot.
    /// </summary>
    public static void PutBack(PoolJudge judge, PoolLayout layout)
    {
        TablePlan table = TablePlan.Of(judge.Rules.Table);
        foreach (PoolSpotting spot in judge.Spots)
        {
            PoolPlaces.PutBack(table, layout, spot);
        }
    }

    // ---------- Straight pool ----------

    /// <summary>Whether the last ball and the cue ball are in the way of the next fourteen.</summary>
    private void LookAtRack(PoolGame game, PoolLayout end)
    {
        uint left = end.On & ~1u;
        if (game != PoolGame.Straight || PoolBalls.Count(left) > 1)
        {
            return;
        }
        int last = PoolBalls.Lowest(left);
        _facts.LastBallAt = last < 0 ? NearRack.Potted : Where(end, last, 14);
        _facts.CueBallAt = PoolBalls.Has(end.On, PoolBalls.Cue) ? Where(end, PoolBalls.Cue, last < 0 ? 15 : 14) : NearRack.Free;
    }

    /// <param name="balls">15: the new rack has a ball in front, too.</param>
    private NearRack Where(PoolLayout end, int ball, int balls)
    {
        double x = end.XOf(ball), y = end.YOf(ball), near = 2 * _table.Radius + PoolSight.SnookerAir;
        for (int row = balls == 15 ? 0 : 1; row < 5; row++)
        {
            for (int i = 0; i <= row; i++)
            {
                double dx = _table.FootSpotX + row * Math.Sqrt(3) * _table.Radius - x, dy = (2 * i - row) * _table.Radius - y;
                if (dx * dx + dy * dy < near * near)
                {
                    return NearRack.InTheRack;
                }
            }
        }
        double headX = _table.HeadSpotX - x;
        return headX * headX + y * y < near * near ? NearRack.OnHeadSpot : x < _table.LineX ? NearRack.BehindTheLine : NearRack.Free;
    }
}
