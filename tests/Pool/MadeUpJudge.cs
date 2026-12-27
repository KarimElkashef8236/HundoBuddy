using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// A referee whose rules are nonsense, but who asks for everything that a real one can ask for: spots, new racks, choices,
/// fourteen balls, fixes. So the match and its messages can be tried without the rules of eight games. What he decides
/// hangs on every bit of the facts, so two PCs that have different ones are found out.
/// </summary>
internal sealed class MadeUpJudge : PoolJudge
{
    private const int ShotsInRack = 4;

    private struct State
    {
        public PoolSituation Now;
        public uint Sum;
        public int Shots, Warnings;
    }

    private State _now, _before;
    private bool _mayFix;
    private PoolFix _last;

    public MadeUpJudge(in PoolRules rules, Side first) : base(rules)
    {
        _now.Now = new PoolSituation
        {
            Game = rules.Game, Phase = first == Side.None ? PoolPhase.Lot : PoolPhase.Break, Turn = first == Side.None ? Side.A : first,
            Breaker = first,
            Hand = CueBallHand.Line, Left = All, On = All, TimeA = -1, TimeB = -1, LivesA = rules.LivesA, LivesB = rules.LivesB,
        };
    }

    public override PoolSituation Now => _now.Now;

    private uint All => Rules.Game switch
    {
        PoolGame.NineBall => 0x3FEu,
        PoolGame.TenBall => 0x7FEu,
        PoolGame.Snooker => ((1u << Rules.Reds) - 1) << 1 | PoolBalls.Colours,
        _ => PoolBalls.Reds,
    };

    public override void Step(in PoolAct act)
    {
        Say.Clear();
        Spots.Clear();
        Rack = PoolRackWish.None;
        State was = _now;
        PoolPhase phase = _now.Now.Phase;
        bool isOver = phase is PoolPhase.Over or PoolPhase.Match;
        switch (act.Kind)
        {
            case PoolActKind.Shot when phase is PoolPhase.Break or PoolPhase.Shot or PoolPhase.Choice && act.Who == _now.Now.Turn:
                _before = _now;
                _mayFix = true;
                _last = IsFoul(act.Facts) ? PoolFix.WasFoul : PoolFix.WasGood;
                Judge(act.Facts, _last);
                return;
            case PoolActKind.Choose when phase == PoolPhase.Choice && act.Who == _now.Now.Turn && (_now.Now.Choices & act.Choice) != 0:
                _mayFix = false;
                Choose(act.Choice);
                return;
            case PoolActKind.Lot when phase == PoolPhase.Lot:
                _now.Now.Turn = _now.Now.Breaker = act.Who;
                _now.Now.Phase = PoolPhase.Break;
                return;
            case PoolActKind.Next when phase == PoolPhase.Over:
                NewRack(Sides.Other(_now.Now.Breaker));
                return;
            case PoolActKind.GiveUp when !isOver && phase != PoolPhase.Lot:
                Say.Add(PoolCodes.GivenUp);
                Win(Sides.Other(act.Who));
                _mayFix = false;
                return;
            case PoolActKind.Stalemate when !isOver && phase != PoolPhase.Lot:
                if (!act.IsAgreed)
                {
                    Say.Add(PoolCodes.NeedsYes);
                    return;
                }
                NewRack(_now.Now.Breaker);
                Say.Add(PoolCodes.Stalemate);
                return;
            case PoolActKind.Fix when _mayFix && act.Fix != _last:
                bool isWorse = (int)act.Fix > (int)_last == (act.Who == _before.Now.Turn);
                if (!act.IsAgreed && !isWorse)
                {
                    Say.Add(PoolCodes.NeedsYes);
                    return;
                }
                _now = _before;
                _last = act.Fix;
                if (act.Fix == PoolFix.PlayAgain)
                {
                    Rack = PoolRackWish.BallsBack;
                    _mayFix = false;
                }
                else
                {
                    Judge(act.Facts, act.Fix);
                }
                Say.Insert(0, PoolCodes.Corrected);
                return;
            case PoolActKind.Fix when _mayFix:
                Say.Add(PoolCodes.NothingToChange);
                return;
            default:
                Say.Add(PoolCodes.NotNow);
                _now = was;
                return;
        }
    }

    private static bool IsFoul(in PoolFacts facts) => facts.IsCueBallPotted || facts.IsCueBallOff || facts.HiddenBy % 5 == 4;

    private void Judge(in PoolFacts facts, PoolFix call)
    {
        ref PoolSituation now = ref _now.Now;
        Side who = now.Turn;
        bool isFoul = call == PoolFix.WasFoul, wasBreak = now.Phase == PoolPhase.Break;
        uint gone = facts.Potted | facts.Off;
        int points = PoolBalls.Count(facts.Potted);
        _now.Sum = Mix(Mix(Mix(_now.Sum, gone), (uint)facts.Pockets), facts.Clock ^ (uint)facts.CalledPocket << 16 ^ (uint)facts.CalledBall << 20
            ^ (facts.IsSafety ? 1u << 28 : 0) ^ (facts.IsPushOut ? 1u << 29 : 0));
        _now.Shots++;
        now.Phase = PoolPhase.Shot;
        now.Choices = PoolChoice.None;
        now.MayPushOut = wasBreak;
        now.MayNameColour = Rules.Game == PoolGame.Snooker && points > 0;
        now.Hand = CueBallHand.No;
        if (who == Side.A)
        {
            now.PointsA += points;
        }
        else
        {
            now.PointsB += points;
        }
        for (int ball = PoolBalls.Most - 1; ball >= PoolBalls.FirstColour; ball--)
        {
            if (Rules.Game == PoolGame.Snooker && PoolBalls.Has(gone, ball))
            {
                Spots.Add(new PoolSpotting { Ball = (byte)ball, Spot = (PoolSpot)((int)PoolSpot.Yellow + ball - PoolBalls.FirstColour) });
                gone &= ~PoolBalls.Bit(ball);
            }
        }
        if (isFoul && PoolBalls.Has(gone, 8) && Rules.Game != PoolGame.Snooker)
        {
            Spots.Add(new PoolSpotting { Ball = 8, Spot = PoolSpot.Foot });
            gone &= ~PoolBalls.Bit(8);
        }
        now.Left &= ~gone;
        now.On = now.Left;
        if (isFoul)
        {
            Say.Add(facts.IsCueBallOff ? PoolCodes.CueBallOff : PoolCodes.Scratch);
            now.Hand = _now.Shots % 3 == 0 ? CueBallHand.Line : CueBallHand.Anywhere;
            now.Turn = Sides.Other(who);
        }
        else if (points == 0)
        {
            now.Turn = Sides.Other(who);
        }
        if (Rules.Game == PoolGame.Straight && PoolBalls.Count(now.Left) <= 5)
        {
            now.Left = now.On = All;
            Rack = PoolRackWish.Fourteen;
        }
        if (_now.Shots >= ShotsInRack || now.Left == 0)
        {
            Win(now.PointsA > now.PointsB ? Side.A : now.PointsB > now.PointsA ? Side.B : who);
        }
        else if (facts.HiddenBy % 5 == 3 || (wasBreak && points == 0 && !isFoul))
        {
            now.Phase = PoolPhase.Choice;
            now.Choices = PoolChoice.Play | PoolChoice.Again | PoolChoice.Back
                | (wasBreak ? PoolChoice.RackForMe | PoolChoice.RackForYou : PoolChoice.Anywhere);
        }
    }

    private void Choose(PoolChoice choice)
    {
        ref PoolSituation now = ref _now.Now;
        Side me = now.Turn, other = Sides.Other(me);
        now.Phase = PoolPhase.Shot;
        now.Choices = PoolChoice.None;
        switch (choice)
        {
            case PoolChoice.Again:
                now.Turn = other;
                break;
            case PoolChoice.Back:
                _now = _before;
                _now.Now.Phase = PoolPhase.Shot;
                _now.Warnings = _before.Warnings + 1;
                _now.Shots++;
                Rack = PoolRackWish.BallsBack;
                break;
            case PoolChoice.RackForMe:
                NewRack(me);
                break;
            case PoolChoice.RackForYou:
                NewRack(other);
                break;
            case PoolChoice.Anywhere:
                now.Hand = CueBallHand.Anywhere;
                break;
        }
    }

    private void NewRack(Side breaker)
    {
        ref PoolSituation now = ref _now.Now;
        now.Phase = PoolPhase.Break;
        now.Choices = PoolChoice.None;
        now.Turn = now.Breaker = breaker;
        now.Winner = Side.None;
        now.Hand = CueBallHand.Line;
        now.Left = now.On = All;
        now.PointsA = now.PointsB = 0;
        now.MayPushOut = now.MayNameColour = false;
        _now.Shots = 0;
        _mayFix = false;
        Rack = PoolRackWish.Full;
    }

    private void Win(Side who)
    {
        ref PoolSituation now = ref _now.Now;
        now.RacksA += who == Side.A ? 1 : 0;
        now.RacksB += who == Side.B ? 1 : 0;
        bool isEnd = (who == Side.A ? now.RacksA : now.RacksB) >= Rules.Race(who);
        now.Phase = isEnd ? PoolPhase.Match : PoolPhase.Over;
        now.Choices = PoolChoice.None;
        now.Winner = who;
        now.Hand = CueBallHand.No;
        Say.Add(isEnd ? PoolCodes.MatchWon : PoolCodes.RackWon);
    }

    public override void CopyFrom(PoolJudge other)
    {
        var from = (MadeUpJudge)other;
        _now = from._now;
        _before = from._before;
        _mayFix = from._mayFix;
        _last = from._last;
        Rack = from.Rack;
        Copy(from.Say, Say);
        Copy(from.Spots, Spots);
    }

    private static void Copy<T>(System.Collections.Generic.List<T> from, System.Collections.Generic.List<T> to)
    {
        to.Clear();
        foreach (T one in from)
        {
            to.Add(one);
        }
    }

    private static uint Mix(uint sum, uint value) => (sum ^ value ^ value >> 15) * 16777619 ^ sum >> 13;

    public override int Check()
    {
        uint sum = Mix(Of(_now), Of(_before));
        return (int)Mix(sum, (uint)_last | (_mayFix ? 8u : 0));
    }

    private static uint May(in PoolSituation now) => (now.MayPushOut ? 1u : 0) | (now.MayNameColour ? 2u : 0);

    private static uint Of(in State state)
    {
        PoolSituation now = state.Now;
        uint sum = Mix(state.Sum, (uint)now.Phase | (uint)now.Turn << 4 | (uint)now.Breaker << 6 | (uint)now.Winner << 8 | (uint)now.Hand << 10);
        sum = Mix(Mix(sum, now.Left), (uint)now.Choices | May(now) << 8 | (uint)state.Shots << 10 | (uint)state.Warnings << 20);
        return Mix(sum, (uint)(now.PointsA | now.PointsB << 8 | now.RacksA << 16 | now.RacksB << 24));
    }

    public override void Write(BitBook to)
    {
        Write(to, _now);
        Write(to, _before);
        to.Put(_mayFix);
        to.Put((uint)_last, 2);
    }

    private static void Write(BitBook to, in State state)
    {
        PoolSituation now = state.Now;
        foreach (uint part in new[]
        {
            state.Sum, (uint)state.Shots, (uint)state.Warnings, (uint)now.Phase, (uint)now.Turn, (uint)now.Breaker, (uint)now.Winner,
                (uint)now.Hand,
            now.Left, now.On, (uint)now.Choices, May(now), (uint)now.PointsA, (uint)now.PointsB, (uint)now.RacksA, (uint)now.RacksB,
        })
        {
            to.Put(part, 32);
        }
    }

    public override bool TryRead(BitBook from)
    {
        State now = Read(from), before = Read(from);
        bool mayFix = from.TakeFlag();
        var last = (PoolFix)from.Take(2);
        if (from.IsPastEnd)
        {
            return false;
        }
        _now = now;
        _before = before;
        _mayFix = mayFix;
        _last = last;
        Say.Clear();
        Spots.Clear();
        Rack = PoolRackWish.None;
        return true;
    }

    private State Read(BitBook from)
    {
        State state = default;
        state.Sum = from.Take(32);
        state.Shots = (int)from.Take(32);
        state.Warnings = (int)from.Take(32);
        uint may;
        state.Now = new PoolSituation
        {
            Game = Rules.Game, Phase = (PoolPhase)from.Take(32), Turn = (Side)from.Take(32), Breaker = (Side)from.Take(32),
            Winner = (Side)from.Take(32),
            Hand = (CueBallHand)from.Take(32), Left = from.Take(32), On = from.Take(32), Choices = (PoolChoice)from.Take(32),
            MayPushOut = ((may = from.Take(32)) & 1) != 0, MayNameColour = (may & 2) != 0, PointsA = (int)from.Take(32),
            PointsB = (int)from.Take(32), RacksA = (int)from.Take(32),
            RacksB = (int)from.Take(32), TimeA = -1, TimeB = -1, LivesA = Rules.LivesA, LivesB = Rules.LivesB,
        };
        return state;
    }
}

/// <summary>
/// The look at the table, as long as the real one takes, with facts that depend on every ball. Whoever judged a shot of
/// his friend by himself would get the same ones only if his film had the same bits.
/// </summary>
internal sealed class MadeUpWatch : ShotWatch
{
    private int _left;

    public override void Look(PoolJudge judge, PoolRun run)
    {
        base.Look(judge, run);
        uint sum = 2166136261;
        for (int ball = 0; ball < PoolBalls.Most; ball++)
        {
            sum = PoolBalls.Has(run.End.On, ball) ? (sum ^ (uint)run.End.X[ball]) * 16777619 ^ (uint)run.End.Y[ball] : sum * 31;
        }
        Seen.HiddenBy = (byte)((sum >> 7 & 0xFFFF) % PoolBalls.Most);
        Seen.TakenSpots = (byte)(sum >> 12 & 63);
        var trial = new MadeUpJudge(judge.Rules, Side.A);
        trial.CopyFrom(judge);
        trial.Step(new PoolAct { Kind = PoolActKind.Shot, Facts = Seen });
        foreach (PoolSpotting spot in trial.Spots)
        {
            PoolPlaces.PutBack(TablePlan.Of(judge.Rules.Table), Lies, spot);
        }
        _left = 200;
    }

    public override bool Work(int places)
    {
        _left -= places;
        return _left <= 0;
    }
}

/// <summary>A match with the made-up referee. The films are used again, because one of them takes 10 MB.</summary>
internal sealed class MadeUpKit : PoolKit
{
    private readonly PoolRun _run = new();

    public override PoolJudge Judge(in PoolRules rules, Side first) =>
        rules.Game == PoolGame.Practice ? base.Judge(rules, first) : new MadeUpJudge(rules, first);

    public override ShotWatch Watch(in PoolRules rules) => rules.Game == PoolGame.Practice ? base.Watch(rules) : new MadeUpWatch();

    public override PoolRun Run() => _run;
}
