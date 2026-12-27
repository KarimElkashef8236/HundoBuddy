using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// Everything about one shot that isn't in its film: what was said before it, what the referee has to know of it, and
/// where the balls are put afterwards. This one is enough for practice, where nobody asks for more than what has fallen.
/// </summary>
internal class ShotWatch
{
    protected readonly PoolLayout Lies = new();
    protected PoolFacts Seen;

    /// <summary>Hears the shot. Null: nobody does.</summary>
    public virtual ShotLog Log => null;

    /// <summary>Known once <see cref="Work"/> is done.</summary>
    public virtual PoolFacts Facts => Seen;

    /// <summary>The balls with those that were put back. The cue ball may be missing, and a new rack isn't in it.</summary>
    public virtual PoolLayout Placed => Lies;

    /// <summary>Before the film starts.</summary>
    /// <param name="layout">With the cue ball where it is struck.</param>
    /// <param name="said">What was called.</param>
    public virtual void Before(in PoolSituation now, TablePlan table, PoolLayout layout, in PoolStrike strike, in PoolFacts said) => Seen = said;

    /// <summary>The film is known to its end.</summary>
    /// <param name="judge">As it stands before this shot.</param>
    public virtual void Look(PoolJudge judge, PoolRun run)
    {
        Seen.Potted = Seen.Off = 0;
        Seen.Pockets = 0;
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            int pocket = PoolBalls.Has(run.Off, ball) ? -1 : run.PocketOf(ball);
            if (pocket >= 0)
            {
                Seen.Potted |= PoolBalls.Bit(ball);
                Seen.Pockets |= (ulong)pocket << (3 * ball);
            }
        }
        Seen.Off = run.Off;
        Seen.IsCueBallPotted = PoolBalls.Has(Seen.Potted, PoolBalls.Cue);
        Seen.IsCueBallOff = PoolBalls.Has(Seen.Off, PoolBalls.Cue);
        Seen.Potted &= ~PoolBalls.Bit(PoolBalls.Cue);
        Seen.Off &= ~PoolBalls.Bit(PoolBalls.Cue);
        Lies.CopyFrom(run.End);
    }

    /// <returns>True once there is nothing left to look at.</returns>
    public virtual bool Work(int places) => true;
}

/// <summary>The one for a match with rules: the log of the shot, and the look at the table after it.</summary>
internal sealed class RefereeWatch : ShotWatch
{
    private readonly ShotLog _log = new();
    private readonly AfterLook _look = new();

    public override ShotLog Log => _log;

    public override PoolFacts Facts => _look.Facts;

    public override PoolLayout Placed => _look.Placed;

    public override void Before(in PoolSituation now, TablePlan table, PoolLayout layout, in PoolStrike strike, in PoolFacts said)
    {
        PoolFacts before = said;
        strike.Level(out double wayX, out double wayY);
        before.Aim = (byte)Aimed(layout, now.On, wayX, wayY, table.Radius);
        before.TouchingBefore = PoolSight.TouchingCueBall(layout, table.Radius);
        before.SightBefore = PoolSight.AtStrike(in now, layout, table);
        _log.Before = before;
    }

    /// <summary>
    /// What the cue points at, for the price of a foul at snooker. Somebody whose line leads to the blue has played for the
    /// blue, also when he hits a red at the edge on the way there. When only a red is on that line, he played for the red.
    /// </summary>
    /// <returns>0 when there is nothing on the line.</returns>
    internal static int Aimed(PoolLayout layout, uint on, double wayX, double wayY, double radius)
    {
        double x = layout.XOf(PoolBalls.Cue), y = layout.YOf(PoolBalls.Cue), nearest = double.MaxValue;
        int aimed = 0;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            double dx = layout.XOf(ball) - x, dy = layout.YOf(ball) - y, along = dx * wayX + dy * wayY, beside = Math.Abs(dx * wayY - dy * wayX);
            if (!PoolBalls.Has(layout.On, ball) || along <= 0 || beside >= 2 * radius)
            {
                continue;
            }
            bool isOn = PoolBalls.Has(on, ball), isBestOn = aimed != 0 && PoolBalls.Has(on, aimed);
            if (isOn != isBestOn ? isOn : along < nearest)
            {
                nearest = along;
                aimed = ball;
            }
        }
        return aimed;
    }

    public override void Look(PoolJudge judge, PoolRun run) => _look.Start(judge, _log.Facts, run.End);

    public override bool Work(int places) => _look.Work(places);
}

/// <summary>What a match is made of. The tests have a referee of their own in here.</summary>
internal class PoolKit
{
    public static readonly PoolKit Usual = new();

    public virtual PoolJudge Judge(in PoolRules rules, Side first) =>
        rules.Game == PoolGame.Practice ? new PoolPractice(rules, 0) : new PoolReferee(rules, first);

    public virtual ShotWatch Watch(in PoolRules rules) => rules.Game == PoolGame.Practice ? new ShotWatch() : new RefereeWatch();

    /// <summary>Its film takes 10 MB, so a match makes a single one.</summary>
    public virtual PoolRun Run() => new();
}
