using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// Whole matches with the real balls, from the rack to the winner: strike, film, log, look, referee, balls back, next one.
/// The player is no robot: he only knows where a ball has to be met to go into a pocket, and has a slightly shaky hand.
/// </summary>
internal sealed class RealMatches
{
    private const int Matches = 100;

    private readonly Random _chance;
    private readonly PoolReferee _match;
    private readonly PoolRules _rules;
    private readonly TablePlan _table;
    private readonly PoolRun _run;
    private readonly ShotLog _log;
    private readonly AfterLook _look;
    private readonly PoolLayout _layout = new(), _before = new(), _missed = new(), _end = new();
    private string _fault;
    private int _shots;

    private RealMatches(PoolRules rules, int seed, PoolRun run, ShotLog log, AfterLook look)
    {
        _rules = rules;
        _chance = new Random(seed);
        _table = TablePlan.Of(rules.Table);
        _run = run;
        _log = log;
        _look = look;
        _match = new PoolReferee(in rules, seed % 2 == 0 ? Side.A : Side.B);
    }

    public static void Run()
    {
        PoolGame[] games = { PoolGame.EightBall, PoolGame.NineBall, PoolGame.TenBall, PoolGame.Straight, PoolGame.Blackball, PoolGame.Snooker, PoolGame.Killer,
            PoolGame.Speed };
        var run = new PoolRun();
        var log = new ShotLog();
        var look = new AfterLook();
        int shots = 0, won = 0, most = 0;
        var said = new HashSet<byte>();
        var faults = new List<string>();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < Matches && faults.Count < 4; i++)
        {
            PoolRules rules = PoolRules.Usual(games[i % 8], MatchLength.Short);
            rules.TargetA = rules.TargetB = 18;
            rules.Table = i % 16 == 9 ? TableSize.Pool9 : rules.Table;
            var one = new RealMatches(rules, 100 + i, run, log, look);
            one.Play(said);
            shots += one._shots;
            most = Math.Max(most, one._shots);
            won += one._match.Now.Winner != Side.None ? 1 : 0;
            if (one._fault != null)
            {
                faults.Add($"{rules.Game}, match {i}, shot {one._shots}: {one._fault}");
            }
        }
        Program.Check($"real matches: {Matches} with the real balls, each with a winner, every ball once on the table or down", faults.Count == 0 && won == Matches,
            faults.Count > 0 ? string.Join(" | ", faults) : $"{won} won, {shots} shots, at most {most} in one, {clock.ElapsedMilliseconds} ms, {said.Count} things said");
        byte[] often = { PoolCodes.Potted, PoolCodes.Missed, PoolCodes.Scratch, PoolCodes.WrongBall, PoolCodes.NoRail, PoolCodes.Solids, PoolCodes.FreeBall,
            PoolCodes.FoulAndMiss,
            PoolCodes.FourteenBalls, PoolCodes.Spotted, PoolCodes.LifeLost, PoolCodes.TimeSet, PoolCodes.OnLastBall, PoolCodes.FreeShot, PoolCodes.RackWon };
        string never = string.Join(" ", often.Where(code => !said.Contains(code)).Select(PoolCases.Word));
        Program.Check("real matches: everything that is usual happens in them", never == "", "never: " + never);
    }

    private void Play(HashSet<byte> said)
    {
        Rerack();
        while (_match.Now.Phase != PoolPhase.Match && _fault == null)
        {
            PoolSituation now = _match.Now;
            switch (now.Phase)
            {
                case PoolPhase.Lot:
                    Step(new PoolAct { Kind = PoolActKind.Lot, Who = _chance.Next(2) == 0 ? Side.A : Side.B });
                    break;
                case PoolPhase.Over:
                    Step(new PoolAct { Kind = PoolActKind.Next });
                    break;
                case PoolPhase.Choice when _chance.Next(3) == 0:
                    PoolChoice[] open = Enumerable.Range(0, 6).Select(i => (PoolChoice)(1 << i)).Where(choice => (now.Choices & choice) != 0).ToArray();
                    Step(new PoolAct { Kind = PoolActKind.Choose, Choice = open[_chance.Next(open.Length)] });
                    break;
                default:
                    Strike();
                    if (_chance.Next(40) == 0 && _match.MayFix)
                    {
                        Fix();
                    }
                    break;
            }
            said.UnionWith(_match.Say);
            Compare();
            _fault ??= _shots > 1500 ? "never ends" : null;
        }
    }

    private void Step(PoolAct act)
    {
        _match.Step(in act);
        if (_match.Say.Contains(PoolCodes.NotNow))
        {
            _fault = act.Kind + " isn't allowed";
        }
        Rack(_missed);
    }

    /// <summary>What the referee wants to have done with the table.</summary>
    private void Rack(PoolLayout back)
    {
        switch (_match.Rack)
        {
            case PoolRackWish.Full:
                Rerack();
                break;
            case PoolRackWish.Fourteen:
                PoolRacks.SetFourteen(_table, 0xFFFE & ~_layout.On, _chance, _layout);
                break;
            case PoolRackWish.BallsBack:
                _layout.CopyFrom(back);
                break;
        }
    }

    private void Rerack() => PoolRacks.Set(_rules.Game, _table, _rules.Reds, _chance, _layout);

    /// <summary>"Wrong call?", and both agree. The table is made anew from the end of the shot.</summary>
    private void Fix()
    {
        PoolAct act = new() { Kind = PoolActKind.Fix, Fix = (PoolFix)_chance.Next(3), Who = _chance.Next(2) == 0 ? Side.A : Side.B, IsAgreed = true };
        _match.Step(in act);
        if (!_match.Say.Contains(PoolCodes.Corrected))
        {
            return;
        }
        _layout.CopyFrom(_end);
        AfterLook.PutBack(_match, _layout);
        Rack(_before);
    }

    /// <summary>The balls that lie there are those that the referee has in the game, each once, and none in another one.</summary>
    private void Compare()
    {
        PoolSituation now = _match.Now;
        if (now.Phase >= PoolPhase.Over)
        {
            return;
        }
        uint balls = _layout.On & ~1u;
        if (balls != now.Left)
        {
            _fault ??= $"on the table {ShotLogTests.Show(balls)}, in the game {ShotLogTests.Show(now.Left)}. Said {PoolCases.Show(_match, "say")}";
        }
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (PoolBalls.Has(balls, ball) && _layout.Nearest(_layout.XOf(ball), _layout.YOf(ball),
                PoolBalls.Bit(ball) | (_match.Now.Hand == CueBallHand.No ? 0 : 1u), out int next) < 2 * _table.Radius - 0.0001)
            {
                _fault ??= $"balls {ball} and {next} lie in each other. Said {PoolCases.Show(_match, "say")}";
            }
        }
        if (now.Hand == CueBallHand.No && !PoolBalls.Has(_layout.On, PoolBalls.Cue))
        {
            _fault ??= $"no cue ball, and nobody has it in the hand. Said {PoolCases.Show(_match, "say")}";
        }
    }

    // ---------- The player ----------

    private void Strike()
    {
        PoolSituation now = _match.Now;
        PlaceCueBall(in now);
        _before.CopyFrom(_layout);
        double best = Best(_layout.XOf(0), _layout.YOf(0), in now, out double wayX, out double wayY, out double speed);
        if (now.Phase == PoolPhase.Break)
        {
            int front = PoolBalls.Lowest(now.On);
            (wayX, wayY, speed) = (_layout.XOf(front) - _layout.XOf(0), _layout.YOf(front) - _layout.YOf(0), 6 + _chance.NextDouble());
        }
        else if (best <= 0)
        {
            Anything(in now, out wayX, out wayY);
            speed = 1 + 2 * _chance.NextDouble();
        }
        double shake = 0.003 * (_chance.NextDouble() + _chance.NextDouble() - 1), x = wayX - shake * wayY, y = wayY + shake * wayX;
        PoolStrike strike = PoolStrike.Round(new V3(x, y, -0.04 * Math.Sqrt(x * x + y * y)), speed, 0, 0, CueKind.Usual, false);
        PoolFacts before = ShotLog.Nothing;
        before.SightBefore = PoolSight.AtStrike(in now, _layout, _table);
        before.Clock = (ushort)(200 + 5 * _shots + _chance.Next(50));
        before.IsPushOut = now.MayPushOut && _chance.Next(8) == 0;
        _log.Before = before;
        _run.Start(_rules.Table, _rules.Cloth, _layout, in strike, _log);
        while (!_run.Work(1000))
        {
        }
        _shots++;
        PoolFacts facts = _log.Facts;
        _end.CopyFrom(_run.End);
        uint gone = facts.Potted | facts.Off | (facts.IsCueBallPotted || facts.IsCueBallOff ? 1u : 0);
        if ((gone & _end.On) != 0 || (gone | _end.On) != _before.On || (facts.Potted & facts.Off) != 0)
        {
            _fault = $"of {ShotLogTests.Show(_before.On)} lie there {ShotLogTests.Show(_end.On)}, and gone are {ShotLogTests.Show(gone)}";
        }
        int check = _match.Check();
        _look.Start(_match, in facts, _end);
        while (!_look.Work(40))
        {
        }
        if (_match.Check() != check)
        {
            _fault = "the look has changed the match";
        }
        PoolAct act = new() { Kind = PoolActKind.Shot, Who = now.Turn, Facts = _look.Facts };
        _match.Step(in act);
        _layout.CopyFrom(_look.Placed);
        var again = new PoolLayout();
        again.CopyFrom(_end);
        AfterLook.PutBack(_match, again);
        if (_match.Rack == PoolRackWish.None && again.Check() != _layout.Check())
        {
            _fault = $"the look has put the balls elsewhere than the referee says: " +
                $"{ShotLogTests.Show(again.On)} and {ShotLogTests.Show(_layout.On)}. Said {PoolCases.Show(_match, "say")}";
        }
        _missed.CopyFrom(_before);
        Rack(_missed);
    }

    /// <summary>In the hand it goes where the best shot is, of eighty places by chance.</summary>
    private void PlaceCueBall(in PoolSituation now)
    {
        bool isThere = PoolBalls.Has(_layout.On, PoolBalls.Cue);
        if (now.Hand == CueBallHand.No || (now.Hand == CueBallHand.Optional && isThere && _chance.Next(2) == 0))
        {
            return;
        }
        _layout.Take(PoolBalls.Cue);
        double best = double.MinValue, bestX = 0, bestY = 0;
        for (int i = 0; i < 80 || best == double.MinValue; i++)
        {
            double right = now.Hand == CueBallHand.Anywhere ? _table.Length / 2 - 2 * _table.Radius : _table.LineX - 0.001, left = -_table.Length / 2 + 2 * _table.Radius;
            double x = left + (right - left) * _chance.NextDouble(), y = (_chance.NextDouble() - 0.5) * (_table.Width - 4 * _table.Radius);
            if (_table.DRadius > 0 && now.Hand != CueBallHand.Anywhere && (x - _table.LineX) * (x - _table.LineX) + y * y > _table.DRadius * _table.DRadius)
            {
                continue;
            }
            if (_layout.Nearest(x, y, 0, out _) < 2 * _table.Radius + 0.0005)
            {
                continue;
            }
            double worth = now.Phase == PoolPhase.Break ? 0 : Best(x, y, in now, out _, out _, out _);
            if (worth > best)
            {
                (best, bestX, bestY) = (worth, x, y);
            }
        }
        _layout.Put(PoolBalls.Cue, bestX, bestY);
    }

    /// <returns>How easy the easiest pot is, 0 when there is none.</returns>
    private double Best(double x, double y, in PoolSituation now, out double wayX, out double wayY, out double speed)
    {
        double best = wayX = wayY = speed = 0, width = 2 * _table.Radius;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (!PoolBalls.Has(now.On & _layout.On, ball))
            {
                continue;
            }
            double ballX = _layout.XOf(ball), ballY = _layout.YOf(ball);
            foreach (PocketPlan pocket in _table.Pockets)
            {
                double px = pocket.MouthX - ballX, py = pocket.MouthY - ballY, far = Math.Sqrt(px * px + py * py);
                double metX = ballX - width * px / far, metY = ballY - width * py / far, dx = metX - x, dy = metY - y, near = Math.Sqrt(dx * dx + dy * dy);
                double cut = (dx * px + dy * py) / (near * far), into = (px * pocket.AxisX + py * pocket.AxisY) / far;
                if (cut < 0.35 || into < (pocket.DropX == 0 ? 0.6 : 0.3) || !IsWayFree(x, y, metX, metY, ball)
                    || !IsWayFree(ballX, ballY, pocket.MouthX, pocket.MouthY, ball))
                {
                    continue;
                }
                double worth = cut * cut / ((0.3 + near) * (0.3 + far));
                if (worth > best)
                {
                    (best, wayX, wayY) = (worth, dx, dy);
                    speed = Math.Min(4, 1.1 + 0.5 * near + 0.9 * far / cut);
                }
            }
        }
        return best;
    }

    private bool IsWayFree(double x, double y, double toX, double toY, int but)
    {
        double dx = toX - x, dy = toY - y, far = Math.Sqrt(dx * dx + dy * dy), width = 2 * _table.Radius;
        for (int ball = 1; ball < PoolBalls.Most; ball++)
        {
            if (ball == but || !PoolBalls.Has(_layout.On, ball))
            {
                continue;
            }
            double bx = _layout.XOf(ball) - x, by = _layout.YOf(ball) - y, along = Math.Max(0, Math.Min(far, (bx * dx + by * dy) / far)),
                sideX = bx - along * dx / far, sideY = by - along * dy / far;
            if (sideX * sideX + sideY * sideY < width * width)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>No pot: onto a ball that can be hit, else somewhere.</summary>
    private void Anything(in PoolSituation now, out double wayX, out double wayY)
    {
        double x = _layout.XOf(0), y = _layout.YOf(0);
        foreach (int ball in Enumerable.Range(1, 21).Where(ball => PoolBalls.Has(_match.Now.On & _layout.On, ball)).OrderBy(_ => _chance.Next()))
        {
            if (IsWayFree(x, y, _layout.XOf(ball), _layout.YOf(ball), ball))
            {
                double aside = 0.03 * (_chance.NextDouble() - 0.5);
                (wayX, wayY) = (_layout.XOf(ball) - x, _layout.YOf(ball) - y + aside);
                return;
            }
        }
        double around = 2 * Math.PI * _chance.NextDouble();
        (wayX, wayY) = (Math.Cos(around), Math.Sin(around));
    }
}
