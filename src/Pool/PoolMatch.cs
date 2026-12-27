using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum PoolMoment : byte
{
    /// <summary>All balls lie still. Somebody strikes, chooses, or the rack is over.</summary>
    Rest,
    /// <summary>The balls run.</summary>
    Shot,
    /// <summary>They lie still, and for a moment the board says what happened and balls go back on their spots.</summary>
    Settle,
    /// <summary>The friend has struck, but his result isn't here yet.</summary>
    Waits,
}

internal enum PoolNewsKind : byte
{
    None,
    /// <summary>A shot has begun. <see cref="PoolNews.At"/> is when the tip meets the ball.</summary>
    Struck,
    /// <summary>The referee has spoken, and the balls lie still in the picture. Now the board may say it.</summary>
    Called,
    /// <summary>It is somebody's turn.</summary>
    Turn,
    /// <summary>Balls are put on their spots or in a new rack.</summary>
    Placed,
    /// <summary>The friend asks something, has answered, or has pointed at a pocket.</summary>
    Asked, Answered, PocketCalled,
    /// <summary>The coin has decided who breaks.</summary>
    Coin,
    RackOver, MatchOver,
}

internal struct PoolNews
{
    public PoolNewsKind Kind;
    public Side Who;
    public double At;
    public PoolWish Wish;
    public bool IsYes;
    public byte Pocket;
}

/// <summary>
/// One match on this PC, from the first rack to the last: the balls, the referee, whose turn it is, and what is sent. The
/// same class for a friend, for the computer player and for practice; only the owned sides differ.
///
/// One PC has the word at any time: that of whoever is at the table. It strikes, judges and sends, and its sheet wins.
/// The other one plays the same shot from the same numbers, so it sees everything at the same time and only corrects what
/// lies elsewhere. Between two shots nothing moves, so a lost line or a pause needs no rule: the match just waits.
///
/// Every change has a number: the shot, and how many changes there were since its strike. Strike 5 is (5, 0), its result
/// (5, 1), and what is chosen after it (5, 2). Both PCs make the same changes in the same order, and a missing number is
/// noticed. See PoolMatch.Line.cs for that, and PoolMatch.Acts.cs for the changes.
///
/// Pure: no clock of its own, no Unity, no garbage while it runs.
/// </summary>
internal sealed partial class PoolMatch
{
    // Seconds that the match waits after the balls lie still, and in which balls are carried to where they belong.
    private static double _settle = 0.6, _settleRack = 1.0, _carry = 0.4, _glide = 0.35, _quick = 0.12;
    private static double _longestPause = 1;
    private static double _finds = 0.7; // Seconds that a ball stays where it was let go until its new place is known.
    // Metres that a ball is lifted while it is carried, from where on it is carried and doesn't just slide, and from where
    // on that is so for every ball: a longer way over the cloth would look like a shot.
    private static double _lift = 0.06, _slides = 0.03, _far = 0.2;
    /// <summary>
    /// The result is sent so long after the strike at the earliest: until then the tip may still touch the ball again.
    /// </summary>
    private static double _mayTouch = 0.65;
    /// <summary>One place of the look at the table takes about as long as so many steps of the physics.</summary>
    private static int _stepsForPlace = 8;

    /// <summary>With owned, for somebody who only looks on: nothing is decided here, and whatever comes is how it is.</summary>
    internal const Side Nobody = (Side)3;

    private const byte NoPocket = 7;
    private const int MostTouches = 63;

    private readonly PoolKit _kit;
    private readonly Random _chance;
    private readonly Queue<PoolNews> _news = new(16);
    private readonly PoolLayout _before = new(), _end = new(), _work = new();
    private readonly PoolTouch[] _touches = new PoolTouch[MostTouches];

    // As it stands, the one that the next change is made in, and one for questions such as "may this be fixed?".
    private PoolJudge _judge, _next, _try;
    private TablePlan _table;
    private ShotWatch _watch;
    private PracticeBook _book; // Null in a match with rules.
    private bool _isPractice;
    private Side _owned;
    private IPoolLine _line;
    private byte _shot, _number, _numberBefore; // Before: of the last change before this shot.
    private Side _author, _striker;
    private StrikeMessage _strike;
    private PoolFacts _facts;     // Of the last shot.
    private int _touchCount;      // All from 0 to here are known.
    private ulong _touchesThere;
    private bool _isMine;         // This PC judges the shot that runs.
    private bool _isLooking, _isUnsent, _isCompared;
    private byte _calledBall, _calledPocket = NoPocket;
    private bool _isSafety, _isPushOut;
    private double _shown, _settledAt, _restSince, _waitsSince, _clock;
    private bool _hasStepped, _isTurnNew = true;
    private ShotResult _result = new(), _ahead = new(), _spare = new(); // Of this shot, and of the one after it, which can be early.

    /// <param name="number">Of the match, so that a message of the last one can't disturb this one.</param>
    /// <param name="me">Whom this PC plays for.</param>
    /// <param name="owned">
    /// The side whose acts are made on this PC. None: both of them, against the computer and in practice. Or <see cref="Nobody"/>.
    /// </param>
    /// <param name="first">Who breaks. None: the coin.</param>
    /// <param name="line">Null when nobody else plays.</param>
    public PoolMatch(byte number, Side me, Side owned, in PoolRules rules, Side first, int seed, IPoolLine line)
        : this(number, me, owned, rules, first, seed, line, PoolKit.Usual)
    {
    }

    internal PoolMatch(byte number, Side me, Side owned, in PoolRules rules, Side first, int seed, IPoolLine line, PoolKit kit)
    {
        Number = number;
        Me = me;
        _owned = owned;
        _line = line;
        _kit = kit;
        _chance = new Random(seed);
        _questions = _chance.Next(0x7FFF);
        SetRules(rules, first);
        Run = kit.Run();
        for (int i = 0; i < _ways.Length; i++)
        {
            _ways[i] = Rot.None;
        }
        PoolPlaces.Rack(rules.Game, _table, rules.Reds, line != null ? PoolPlaces.Seed(number, rules) : _chance.Next(), Layout);
        LieOnPractice();
    }

    /// <summary>They only ever change when a friend goes on with another match than I have kept.</summary>
    private void SetRules(in PoolRules rules, Side first = Side.A)
    {
        if (_judge != null && _judge.Rules.Equals(rules))
        {
            return;
        }
        _table = TablePlan.Of(rules.Table);
        _judge = _kit.Judge(rules, first);
        _next = _kit.Judge(rules, first);
        _try = _kit.Judge(rules, first);
        _watch = _kit.Watch(rules);
        _isPractice = rules.Game == PoolGame.Practice;
        _book = _isPractice ? new PracticeBook() : null;
    }

    public byte Number { get; private set; }

    public Side Me { get; }

    /// <summary>Null, or where every shot goes as well while somebody looks on. It changes nothing in the match.</summary>
    public IPoolCrowd Crowd { get; set; }

    /// <summary>Whose shot runs or was the last one.</summary>
    public Side Striker => _striker;

    public PoolRules Rules => _judge.Rules;

    /// <summary>How it stands. While the balls run it is still what it was before the shot.</summary>
    public PoolSituation Now => _judge.Now;

    public PoolJudge Judge => _judge;

    public PoolMoment Moment { get; private set; }

    /// <summary>Where the balls lie, or lay before the shot that runs.</summary>
    public PoolLayout Layout { get; } = new();

    /// <summary>The shot that runs or was the last one. For its sounds.</summary>
    public PoolRun Run { get; }

    /// <summary>When the running shot began, on the clock of <see cref="Step"/>.</summary>
    public double RunBegan { get; private set; }

    /// <summary>This PC has the word: it is the turn of an owned side.</summary>
    public bool HasWord => _owned == Side.None || _owned == Word;

    /// <summary>Whose PC has the word. A coin is thrown by that of whoever took a cue first.</summary>
    private Side Word
    {
        get
        {
            PoolSituation now = Now;
            return now.Phase == PoolPhase.Lot ? Side.A : now.Turn;
        }
    }

    /// <summary>I may strike right now.</summary>
    public bool MayStrike => MayBeStruckBy(Me);

    /// <summary>What I may do with the cue ball right now.</summary>
    public CueBallHand Hand => MayBeStruckBy(Me) ? Now.Hand : CueBallHand.No;

    /// <summary>The last shot can still be called wrong, or taken back.</summary>
    public bool MayFix { get; private set; }

    /// <summary>The question that is open, and who asked it.</summary>
    public PoolWish OpenWish => _question.Wish;

    public Side Asker => _question.Wish != PoolWish.None ? _question.Who : Side.None;

    /// <summary>With <see cref="PoolWish.AskFix"/>: what the asker wants.</summary>
    public PoolFix OpenFix => _question.Fix;

    /// <summary>The pocket that was called for this shot, 7 for none.</summary>
    public byte CalledPocket => _calledPocket;

    /// <summary>The colour that was named, 0 for none, and what else was said before the shot.</summary>
    public byte NamedColour => _calledBall;

    public bool IsSafety => _isSafety;

    public bool IsPushOut => _isPushOut;

    /// <summary>Practice.</summary>
    public bool CanUndo => _isPractice && _book.CanUndo;

    public bool CanRedo => _isPractice && _book.CanRedo;

    public bool HasShot => _isPractice && _book.HasShot;

    /// <summary>Nothing has come from the friend for so many seconds.</summary>
    public double Silence => _line == null ? 0 : Math.Max(0, _shown - _heardAt);

    /// <summary>How long somebody has been thinking about this shot. 0 while anything moves.</summary>
    public double Thinking => Moment == PoolMoment.Rest ? Math.Max(0, _shown - _restSince) : 0;

    /// <summary>Speed pool: seconds since the break. It stands while the balls run, because nobody may strike then.</summary>
    public double Clock => _clock + (Rules.Game == PoolGame.Speed && Now.Phase == PoolPhase.Shot ? Thinking : 0);

    /// <summary>
    /// The check number of the match as it stands, never 0. After an alarm two PCs that have the same one can simply go on.
    /// </summary>
    public uint Kept => (((uint)Layout.Check() << 16 | (uint)Fold(_judge.Check())) ^ (uint)Version) | 1;

    /// <summary>The number of the last shot, and behind it that of the last change since then.</summary>
    internal int Version => _shot << 8 | _number;

    private bool Owns(Side who) => who != Side.None && (_owned == Side.None || _owned == who);

    private bool MayBeStruckBy(Side who)
    {
        if (Moment != PoolMoment.Rest || !Owns(who) || !PoolBalls.Has(Layout.On, PoolBalls.Cue) || IsLost)
        {
            return false;
        }
        PoolSituation now = Now;
        return _isPractice || (now.Turn == who
            && (now.Phase is PoolPhase.Break or PoolPhase.Shot || (now.Phase == PoolPhase.Choice && (now.Choices & PoolChoice.Play) != 0)));
    }

    // ---------- A shot ----------

    /// <summary>The last strike, whoever's it was. For its sound.</summary>
    public PoolStrike LastStrike => _strike.Strike;

    /// <summary>The strike of a player or of the computer. It is rounded here, sent, and played from the rounded numbers.</summary>
    /// <param name="who">Whose it is. Has to be an owned side, and its turn.</param>
    /// <param name="at">When the tip met the ball, on the clock of <see cref="Step"/>.</param>
    /// <param name="stamp">The same moment for the friend: the lowest 16 bits of the milliseconds of the cue stream.</param>
    public bool Strike(Side who, in PoolStrike strike, double at, int stamp)
    {
        if (!MayBeStruckBy(who))
        {
            return false;
        }
        var message = new StrikeMessage
        {
            Game = Number, Shot = (byte)(_shot + 1), CueX = Layout.X[PoolBalls.Cue], CueY = Layout.Y[PoolBalls.Cue], Strike = strike,
            Check = CheckBefore(Layout, _number), At = stamp & 0xFFFF,
        };
        if (_line != null)
        {
            _line.Strike(message);
            Sent(Said.Strike, message.Shot, 0, _shot, _number);
        }
        Begin(message, who, at - PoolStrike.TouchAt, isMine: true);
        return true;
    }

    /// <summary>
    /// The tip has met the cue ball again: a push, a double hit, or a cue that is held against the rolling ball. The film
    /// is changed on both PCs.
    /// </summary>
    public bool Touch(Side who, in PoolTouch touch)
    {
        if (Moment != PoolMoment.Shot || !_isMine || who != _striker || _touchCount >= MostTouches || !Run.Touch(touch))
        {
            return false;
        }
        Remember(_touchCount, touch);
        LookAgain();
        SendTouches();
        return true;
    }

    /// <param name="isMine">This PC judges it.</param>
    private void Begin(in StrikeMessage strike, Side who, double began, bool isMine)
    {
        Keep();
        Start(strike, who, began, isMine);
        Crowd?.Struck(strike, began + PoolStrike.TouchAt);
    }

    private void Start(in StrikeMessage strike, Side who, double began, bool isMine)
    {
        Layout.X[PoolBalls.Cue] = strike.CueX;
        Layout.Y[PoolBalls.Cue] = strike.CueY;
        Layout.On |= PoolBalls.Bit(PoolBalls.Cue);
        _before.CopyFrom(Layout);
        if (strike.Shot != _shot)
        {
            _book?.KeepShot(Layout);
        }
        PoolSituation now = Now;
        _clock = now.Phase == PoolPhase.Break ? 0 : Clock;
        _strike = strike;
        _striker = who;
        _isMine = isMine;
        if (strike.Shot != _shot)
        {
            _numberBefore = _number;
        }
        _shot = strike.Shot;
        _number = 0;
        _author = isMine ? Me : Sides.Other(Me);
        _touchCount = 0;
        _touchesThere = 0;
        _isCompared = _isTurnNew = false;
        MayFix = false;
        DropQuestion();
        if (_ahead.IsThere && _ahead.Shot == _shot)
        {
            (_result, _ahead) = (_ahead, _result); // It was here before its strike.
        }
        else
        {
            _result.IsThere = false;
        }
        _ahead.IsThere = false;
        LookAgain(isNew: true);
        var said = new PoolFacts
        {
            CalledBall = _calledBall, CalledPocket = _calledPocket, IsSafety = _isSafety, IsPushOut = _isPushOut, Clock = Tenths(_clock),
        };
        // The friend's PC listens as well. So it can judge the shot by itself if whoever struck is gone.
        _watch.Before(in now, _table, Layout, strike.Strike, in said);
        Run.Start(Rules.Table, Rules.Cloth, Layout, strike.Strike, _watch.Log);
        RunBegan = began;
        Moment = PoolMoment.Shot;
        TakeEarlyTouches();
        Fade(_quick, isCarried: false);
        Say(PoolNewsKind.Struck, who, began + PoolStrike.TouchAt);
        _isBeatDue = true;
    }

    private static ushort Tenths(double seconds) => (ushort)Math.Min(ushort.MaxValue, seconds * 10);

    private void LookAgain(bool isNew = false)
    {
        _isLooking = _isUnsent = false;
        if (_isMine && !isNew)
        {
            _result.IsThere = false; // What was known of this shot isn't true any more.
        }
    }

    private void Remember(int at, in PoolTouch touch)
    {
        _touches[at] = touch;
        _touchesThere |= 1UL << at;
        while (_touchCount < MostTouches && (_touchesThere >> _touchCount & 1) != 0)
        {
            _touchCount++;
        }
    }

    /// <summary>A few steps of what is still to be computed: the shot, and after it the look at the table.</summary>
    /// <returns>True when there is nothing left to do. The conductor calls it until a millisecond is used up.</returns>
    public bool Work(int steps)
    {
        if (Moment is not (PoolMoment.Shot or PoolMoment.Waits))
        {
            return true;
        }
        if (!Run.IsDone)
        {
            Run.Work(steps);
            return false;
        }
        if (!_isMine || _result.IsThere)
        {
            return true;
        }
        if (!_isLooking)
        {
            _isLooking = true;
            _watch.Look(_judge, Run);
        }
        else if (_watch.Work(Math.Max(1, steps / _stepsForPlace)))
        {
            MakeResult();
        }
        return false;
    }

    /// <summary>The PC with the word knows how the shot ends long before the balls lie still in the picture.</summary>
    private void MakeResult()
    {
        _result.Shot = _shot;
        _result.Who = _striker;
        _result.Facts = _watch.Facts;
        _result.Facts.Clock = Tenths(_clock);
        _result.End.CopyFrom(Run.End);
        _result.Placed.CopyFrom(_watch.Placed);
        _next.CopyFrom(_judge);
        _next.Step(new PoolAct { Kind = PoolActKind.Shot, Who = _striker, Facts = _result.Facts });
        Racked(_next, _next.Rack, _chance.Next(), _result.Placed);
        _result.Check = _next.Check();
        _result.Touches.Clear();
        for (int i = 0; i < _touchCount; i++)
        {
            _result.Touches.Add(_touches[i]);
        }
        _result.IsThere = _isUnsent = true;
    }

    /// <summary>The film is over in the picture. Only now anybody may hear what the referee thinks of it.</summary>
    private void Over()
    {
        if (_result.IsThere && (_isMine || _result.Touches.Count >= _touchCount))
        {
            Judged();
        }
        else if (_isMine)
        {
            return; // Still looking at the table. That takes a few pictures at the most.
        }
        else if (Moment == PoolMoment.Shot)
        {
            Moment = PoolMoment.Waits;
            _waitsSince = _shown;
            _isBeatDue = true;
        }
        if (Moment == PoolMoment.Waits && _whole != null)
        {
            TakeWhole();
        }
    }

    /// <summary>The result of the shot becomes how the match stands, on both PCs.</summary>
    private void Judged()
    {
        if (_isUnsent)
        {
            SendResult();
        }
        Keep();
        if (!_isMine)
        {
            _next.CopyFrom(_judge);
            _next.Step(new PoolAct { Kind = PoolActKind.Shot, Who = _result.Who, Facts = _result.Facts });
            _wants = _next.Check() != _result.Check; // Then something was different before this shot already.
        }
        (_judge, _next) = (_next, _judge);
        _result.IsThere = false;
        _facts = _result.Facts;
        _clock = _facts.Clock / 10.0;
        _end.CopyFrom(_result.End);
        bool isMoved = !IsSame(_result.Placed, _result.End), isRacked = _judge.Rack is PoolRackWish.Full or PoolRackWish.Fourteen;
        Layout.CopyFrom(_result.Placed);
        LieOnPractice();
        _number = 1;
        ForgetCalls();
        Moment = PoolMoment.Settle;
        _settledAt = _shown + (isRacked ? _settleRack : _settle);
        Say(PoolNewsKind.Called, _striker, _shown);
        Changed(isMoved);
    }

    private void ForgetCalls()
    {
        _calledBall = 0;
        _calledPocket = NoPocket;
        _isSafety = _isPushOut = false;
    }

    private void LieOnPractice() => (_judge as PoolPractice)?.Lie(Layout.On);

    // ---------- Every picture ----------

    /// <summary>Goes on to this moment. The shot is worked out ahead by <see cref="Work"/>.</summary>
    /// <param name="shown">When the picture is seen.</param>
    public void Step(double shown)
    {
        if (!_hasStepped)
        {
            _hasStepped = true; // One that was read from a sheet has begun something already, but at no time.
            RunBegan += shown;
            _settledAt += shown;
            _fadeAt += shown;
            _heardAt = _heldSince = _restSince = _shown = shown;
        }
        if (shown - _shown > _longestPause)
        {
            _restSince += shown - _shown; // Nobody was at the table in the meantime, so nobody has been thinking.
        }
        _shown = Math.Max(_shown, shown);
        _isKept = false;
        if (Moment is PoolMoment.Shot or PoolMoment.Waits)
        {
            LeadToTruth();
            if (Run.IsDone && _shown >= RunBegan + Run.Known)
            {
                Over();
            }
        }
        if (Moment == PoolMoment.Settle && _shown >= _settledAt)
        {
            Moment = PoolMoment.Rest;
            _restSince = _shown;
        }
        if (Moment == PoolMoment.Rest)
        {
            if (_isTurnNew)
            {
                _isTurnNew = false;
                if (Now.Phase < PoolPhase.Over && Now.Phase != PoolPhase.Lot)
                {
                    Say(PoolNewsKind.Turn, Now.Turn, _shown);
                }
            }
            if (Now.Phase == PoolPhase.Lot && HasWord && !IsLost)
            {
                Make(new ActMessage { Wish = PoolWish.Coin, Who = _chance.Next(2) == 0 ? Side.A : Side.B });
            }
        }
        if (_line != null)
        {
            Talk();
        }
    }

    /// <summary>
    /// The friend's result is here and my film ends elsewhere: the balls are led there in its last half second. The result
    /// is almost always here seconds before that.
    /// </summary>
    private void LeadToTruth()
    {
        if (_isMine || _isCompared || !_result.IsThere || !Run.IsDone || _result.Touches.Count < _touchCount)
        {
            return;
        }
        _isCompared = true;
        if (_result.End.Check() != Run.End.Check())
        {
            Keep();
            Run.Lead(_result.End);
            Fade(_glide, isCarried: false);
        }
    }

    // ---------- The picture ----------

    private readonly BallView[] _was = new BallView[PoolBalls.Most];
    private readonly V3[] _off = new V3[PoolBalls.Most];
    private readonly Rot[] _ways = new Rot[PoolBalls.Most];
    private double _fadeAt = double.NegativeInfinity, _fadeFor = 1;
    private bool _isCarried, _isKept; // Kept: there was no picture since then.

    /// <summary>The balls in this picture.</summary>
    public void Balls(double shown, BallView[] views)
    {
        _isKept = false;
        Draw(shown, views);
    }

    private void Draw(double shown, BallView[] views)
    {
        Plain(shown, views);
        double part = (shown - _fadeAt) / _fadeFor;
        if (!(part < 1))
        {
            Lift(views);
            return;
        }
        part = Math.Max(0, part);
        double left = 1 - part * part * (3 - 2 * part);
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            V3 off = _off[i];
            bool isLifted = _isCarried && off.x * off.x + off.y * off.y > _slides * _slides;
            double up = isLifted ? 4 * _lift * part * (1 - part) : 0;
            views[i].Place = V3.Add(V3.Add(views[i].Place, off, left), new V3(0, 0, up), 1);
        }
        Lift(views);
    }

    // The ball that somebody carries, or -1, where his hand is, and when he let go of it.
    private int _inHand = -1;
    private V3 _handAt;
    private double _letGoAt = double.PositiveInfinity;
    private bool _isLaid; // It has been put down already. The picture of the friend's hand is a moment older than his word.

    /// <summary>Every picture: somebody has this ball in his hand, so it is drawn there. -1: nobody has one.</summary>
    /// <param name="at">The middle of the ball.</param>
    public void Hold(int ball, V3 at)
    {
        if (ball >= 0 && Moment is PoolMoment.Rest or PoolMoment.Settle)
        {
            if (!_isLaid || ball != _inHand)
            {
                _isLaid = false;
                _inHand = ball;
                _handAt = at;
                _letGoAt = double.PositiveInfinity;
            }
            return;
        }
        if (_inHand < 0)
        {
            return;
        }
        _letGoAt = Math.Min(_letGoAt, _shown);
        if (_isLaid || _shown - _letGoAt > _finds)
        {
            Keep(); // Nobody says where it lies now, so it goes back to where it was.
            bool isBack = !_isLaid;
            _inHand = -1;
            _isLaid = false;
            if (isBack)
            {
                Fade(_carry, isCarried: true);
            }
        }
    }

    private void Lift(BallView[] views)
    {
        if (_inHand >= 0 && !_isLaid && Moment is PoolMoment.Rest or PoolMoment.Settle)
        {
            views[_inHand].IsThere = true;
            views[_inHand].Place = _handAt;
        }
    }

    private void Plain(double shown, BallView[] views)
    {
        if (Moment is PoolMoment.Shot or PoolMoment.Waits)
        {
            Run.At(shown - RunBegan, views);
            return;
        }
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            views[i].IsThere = PoolBalls.Has(Layout.On, i);
            views[i].Place = new V3(Layout.XOf(i), Layout.YOf(i), _table.Radius);
            views[i].Way = _ways[i];
        }
    }

    /// <summary>
    /// Before anything is changed: how the balls are drawn now. Whatever happens then, <see cref="Fade"/> goes on from
    /// there, so no ball ever jumps, also when a sheet says that it lies somewhere else. Several changes can come between two
    /// pictures. Nobody has seen what was between them, so only the first one looks.
    /// </summary>
    private void Keep()
    {
        if (!_isKept)
        {
            Draw(_shown, _was);
            _isKept = true;
        }
    }

    /// <param name="isCarried">Balls go through the air to their new places, as if somebody put them there. One that has to go far always does.</param>
    private void Fade(double seconds, bool isCarried)
    {
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            _ways[i] = _was[i].IsThere ? _was[i].Way : _ways[i];
        }
        Plain(_shown, _plain);
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            if (!isCarried && _was[i].IsThere && _plain[i].IsThere && (_was[i].Place - _plain[i].Place).Len > _far)
            {
                (seconds, isCarried) = (Math.Max(seconds, _carry), true); // His hand has put it there right before he struck.
            }
        }
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            bool isNew = !_was[i].IsThere; // It comes down from above.
            _off[i] = !_plain[i].IsThere ? default : isNew ? new V3(0, 0, isCarried ? _lift : 0) : V3.Add(_was[i].Place, _plain[i].Place, -1);
        }
        _fadeAt = _shown;
        _fadeFor = seconds;
        _isCarried = isCarried;
    }

    private readonly BallView[] _plain = new BallView[PoolBalls.Most];

    // ---------- What the board and the sounds have to know ----------

    public bool TryNews(out PoolNews news)
    {
        bool any = _news.Count > 0;
        news = any ? _news.Dequeue() : default;
        return any;
    }

    private void Say(PoolNewsKind kind, Side who, double at, PoolWish wish = PoolWish.None, bool isYes = false) =>
        _news.Enqueue(new PoolNews { Kind = kind, Who = who, At = at, Wish = wish, IsYes = isYes, Pocket = _calledPocket });

    /// <summary>
    /// How everything stands before a strike. Also a change that moves no ball, such as "I play from here": when it got
    /// lost, the shot would look right and be judged wrong.
    /// </summary>
    private int CheckBefore(PoolLayout lies, byte number) => lies.Check() ^ Fold(_judge.Check()) ^ number * 257;

    /// <summary>32 bits as 16, so that every one of them counts.</summary>
    private static int Fold(int check) => (check >> 16 ^ check) & 0xFFFF;
}
