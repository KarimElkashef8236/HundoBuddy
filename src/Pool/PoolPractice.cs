using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>Nobody decides anything: every ball may be hit, nothing is a foul, and whoever wants to strikes.</summary>
internal sealed class PoolPractice : PoolJudge
{
    private uint _left;
    private Side _turn = Side.A;

    public PoolPractice(in PoolRules rules, uint left) : base(rules)
    {
        _left = left;
    }

    public override PoolSituation Now => new()
    {
        Game = PoolGame.Practice, Phase = PoolPhase.Shot, Turn = _turn, Breaker = Side.A, Hand = CueBallHand.Anywhere,
        Left = _left, On = _left, TimeA = -1, TimeB = -1,
    };

    /// <summary>Balls were taken from the table or put back on it.</summary>
    public void Lie(uint balls) => _left = balls & ~PoolBalls.Bit(PoolBalls.Cue);

    public override void Step(in PoolAct act)
    {
        if (act.Kind == PoolActKind.Shot)
        {
            _left &= ~(act.Facts.Potted | act.Facts.Off);
            _turn = act.Who != Side.None ? act.Who : _turn;
        }
    }

    public override void CopyFrom(PoolJudge other)
    {
        var from = (PoolPractice)other;
        Rules = from.Rules;
        _left = from._left;
        _turn = from._turn;
    }

    public override int Check() => (int)_left * 2 + (_turn == Side.A ? 0 : 1);

    public override void Write(BitBook to)
    {
        to.Put(_left, PoolBalls.Most);
        to.Put(_turn == Side.B);
    }

    public override bool TryRead(BitBook from)
    {
        _left = from.Take(PoolBalls.Most);
        _turn = from.TakeFlag() ? Side.B : Side.A;
        return !from.IsPastEnd;
    }
}
