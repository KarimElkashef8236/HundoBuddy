using System;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// What goes to the friend's PC and what comes from it. Messages can come twice, late, in another order or never.
///
/// Whoever makes a change says so, again and again, until the friend's beat says that he has it. Whoever sees by a beat
/// that he has missed something, or that the two PCs have a different match, asks for all of it. The newer state counts;
/// when both are equally new, that of whoever made the last change; and when both believe that they did, player A's. So
/// the two always end up with the same match, whatever got lost.
/// </summary>
internal sealed partial class PoolMatch
{
    // Seconds.
    private static double _beatEvery = 2, _beatGap = 0.1, _wantEvery = 2;
    /// <summary>What wasn't heard is said again after so long, a mail later than an event, and all of it less often while he is silent.</summary>
    private static double _eventAgain = 0.6, _mailAgain = 2, _silentFor = 4, _silentTimes = 4;
    /// <summary>Two PCs that differ for longer than this don't differ only because a message is on its way.</summary>
    private static double _differsFor = 1, _strikeWaits = 0.5;
    /// <summary>No film of his shots begins later than so long from now.</summary>
    private static double _mostAhead = 1;
    /// <summary>A result that hasn't come so long after my film has ended.</summary>
    private static double _resultWaits = 4;
    private static double _questionLasts = 60, _questionEvery = 1, _questionSilent = 5, _requestLasts = 5, _requestEvery = 0.7;

    private enum Said : byte { Nothing, Strike, Act, Result }

    private readonly ActMessage[] _inbox = new ActMessage[16]; // Changes that come after one that I haven't made yet.
    private readonly TouchMessage[] _early = new TouchMessage[8]; // Touches of a shot that hasn't begun here.
    private int _inboxCount, _earlyCount;
    private StrikeMessage _held;
    private bool _isHeld;
    private double _heldAt, _heldSince;

    // My last change, until the friend has it.
    private Said _said;
    private ActMessage _act;
    private string _resultText;
    private byte _saidShot, _saidNumber, _saidAfterShot, _saidAfterNumber;
    private double _saidAt;

    private PoolBeat _theirs;
    private bool _hasBeat, _isBeatDue = true;
    private bool _wants;             // Something here is wrong. Only the whole match from the friend can mend that.
    private bool _isBehind, _isStuck; // Something is missing for too long. If it comes after all, everything is well again.
    private bool _isEmpty; // I have come late, and nothing here means anything yet.
    private double _heardAt, _beatAt = double.NegativeInfinity, _wantAt = double.NegativeInfinity, _differsSince = double.PositiveInfinity;

    private string _whole; // Heard, but the balls are still running here.
    private byte _wholeShot, _wholeNumber;

    private ActMessage _question, _request;
    private double _questionAt, _questionNext, _questionHeard, _requestAt, _requestNext;
    private int _questions, _answered = -1;
    private PoolWish _answer;

    private Side Friend => Sides.Other(Me);

    /// <summary>The two PCs have a different match. I ask for his, and until then nothing can be done here.</summary>
    private bool IsLost => _wants || _isBehind || _isStuck;

    private bool IsMyQuestion => _question.Wish != PoolWish.None && _question.Who == Me;

    // ---------- Sending ----------

    /// <summary>A change was sent. It follows on the version that is given.</summary>
    private void Sent(Said what, byte shot, byte number, byte afterShot, byte afterNumber)
    {
        _said = what;
        _saidShot = shot;
        _saidNumber = number;
        _saidAfterShot = afterShot;
        _saidAfterNumber = afterNumber;
        _saidAt = _shown;
    }

    /// <summary>In every picture, after the match has gone on.</summary>
    private void Talk()
    {
        TakeHeld();
        if (_whole != null && Moment is PoolMoment.Rest or PoolMoment.Settle)
        {
            TakeWhole();
        }
        if (_isUnsent && _shown - RunBegan >= _mayTouch)
        {
            SendResult();
        }
        Compare();
        if (Moment == PoolMoment.Waits && _shown - _waitsSince > _resultWaits)
        {
            _wants = true;
        }
        if (IsLost && _shown - _wantAt >= _wantEvery)
        {
            _wantAt = _shown;
            _line.Act(new ActMessage { Game = Number, Shot = _shot, Number = _number, Wish = PoolWish.WantSheet, Who = Me, IsAsked = true });
        }
        SayAgain();
        AskAgain();
        if (!_isEmpty && _shown - _beatAt >= (_isBeatDue ? _beatGap : _beatEvery))
        {
            SendBeat();
        }
    }

    private void SendBeat()
    {
        _beatAt = _shown;
        _isBeatDue = false;
        Heard(out byte shot, out byte number);
        _line.Beat(new PoolBeat
        {
            Game = Number, Shot = _shot, Number = _number, Lies = Layout.Check(), Judge = Fold(_judge.Check()), Author = _author,
            IsMoving = Moment is PoolMoment.Shot or PoolMoment.Waits, HeardShot = shot, HeardNumber = number,
        });
    }

    /// <summary>
    /// Right after the strike the result is known, but the tip may still catch the ball again. So it isn't sent before
    /// that is over, and once more if a touch came all the same.
    /// </summary>
    private void SendResult()
    {
        _isUnsent = false;
        if (_line == null)
        {
            return;
        }
        _resultText = PoolSheet.Shot(Number, _shot, _striker, _result.Facts, _result.End, _result.Placed, _result.Check, _result.Touches);
        _line.Sheet(_resultText);
        Sent(Said.Result, _shot, 1, _shot, 0);
    }

    private void SendTouches()
    {
        if (_line == null && Crowd == null || _touchCount == 0)
        {
            return;
        }
        var message = new TouchMessage { Game = Number, Shot = _shot, Count = (byte)Math.Min(TouchMessage.Most, _touchCount) };
        message.From = (byte)(_touchCount - message.Count);
        for (int i = 0; i < message.Count; i++)
        {
            message[i] = _touches[message.From + i];
        }
        _line?.Touches(message);
        Crowd?.Touched(message);
    }

    /// <summary>What the friend doesn't have, as far as I know: my last change if it is only that, else the whole match.</summary>
    private void SayAgain()
    {
        if (_said == Said.Nothing || (_hasBeat && Ahead(_saidShot, _saidNumber, _theirs.HeardShot, _theirs.HeardNumber) <= 0))
        {
            return;
        }
        double after = (_said == Said.Result ? _mailAgain : _eventAgain) * (Silence > _silentFor ? _silentTimes : 1);
        if (_shown - _saidAt < after)
        {
            return;
        }
        _saidAt = _shown;
        if (_hasBeat && Ahead(_saidAfterShot, _saidAfterNumber, _theirs.HeardShot, _theirs.HeardNumber) > 0)
        {
            _line.Sheet(PoolSheet.Whole(this));
            return;
        }
        switch (_said)
        {
            case Said.Strike:
                _line.Strike(_strike);
                SendTouches();
                break;
            case Said.Act:
                _line.Act(_act);
                break;
            default:
                _line.Sheet(_resultText);
                break;
        }
    }

    // ---------- Which of us is right ----------

    /// <summary>How much newer one state is than another. The numbers begin again after 255.</summary>
    private static int Ahead(byte shot, byte number, byte thanShot, byte thanNumber)
    {
        int shots = (sbyte)(shot - thanShot);
        return shots != 0 ? shots * 256 : (sbyte)(number - thanNumber);
    }

    /// <summary>The newest state that I could reach with all that has arrived.</summary>
    private void Heard(out byte shot, out byte number)
    {
        shot = _shot;
        number = _number;
        for (bool goesOn = true; goesOn;)
        {
            byte next = (byte)(number + 1), after = (byte)(shot + 1);
            bool hasResult = (shot == _shot && !_isMine && _result.IsThere) || (_ahead.IsThere && _ahead.Shot == shot);
            if (FindHeld(shot, next) >= 0 || (number == 0 && hasResult))
            {
                number = next;
            }
            else if (_isHeld && _held.Shot == after)
            {
                shot = after;
                number = 0;
            }
            else
            {
                goesOn = false;
            }
        }
        if (_whole != null && Ahead(_wholeShot, _wholeNumber, shot, number) > 0)
        {
            shot = _wholeShot;
            number = _wholeNumber;
        }
    }

    /// <summary>With two different matches that are equally new.</summary>
    private bool IsFriendRight(Side author) => _owned == Nobody || (author == _author && author != Side.None ? author : Side.A) == Friend;

    private void Compare()
    {
        _isBehind = false;
        if (!_hasBeat)
        {
            return;
        }
        Heard(out byte shot, out byte number);
        bool isStill = !_theirs.IsMoving && Moment is PoolMoment.Rest or PoolMoment.Settle;
        bool isOther = _theirs.Author != _author || (isStill && (_theirs.Lies != Layout.Check() || _theirs.Judge != Fold(_judge.Check())));
        if (Ahead(_theirs.Shot, _theirs.Number, shot, number) <= 0
            && !(isOther && _theirs.Shot == _shot && _theirs.Number == _number && IsFriendRight(_theirs.Author)))
        {
            _differsSince = double.PositiveInfinity;
            return;
        }
        _differsSince = Math.Min(_differsSince, _shown);
        _isBehind = _shown - _differsSince > _differsFor;
    }

    // ---------- What the friend does ----------

    /// <param name="at">When his cue meets the ball in the picture here, on the clock of <see cref="Step"/>.</param>
    public void Hear(in StrikeMessage message, double at)
    {
        if (_line == null || message.Game != Number)
        {
            return;
        }
        _heardAt = _shown;
        _isBeatDue = true;
        int ahead = (sbyte)(message.Shot - _shot);
        if (ahead == 1 && !_isHeld)
        {
            _held = message;
            _heldAt = at;
            _heldSince = _shown;
            _isHeld = true;
            TakeHeld();
        }
        else if (ahead == 0 && _number == 0 && (_isMine || _owned == Nobody) && IsFriendRight(Friend) && !IsSame(message, _strike))
        {
            // On the practice table both have struck in the same moment, and his strike counts. Whoever only looks on hears
            // both of them then, and the later one is the one that counts.
            if (Fits(message, _numberBefore))
            {
                Begin(message, Friend, Begins(at), isMine: false);
                _said = Said.Nothing;
            }
            else
            {
                _wants = true;
            }
        }
    }

    /// <summary>
    /// When the film of his strike begins here. While it runs nothing else can happen in the match, not even giving up. So
    /// whatever was said about the time, it begins now or in a moment.
    /// </summary>
    private double Begins(double at) => Math.Max(_shown, Math.Min(at - PoolStrike.TouchAt, _shown + _mostAhead));

    private static bool IsSame(in StrikeMessage one, in StrikeMessage other) =>
        one.Check == other.Check && one.CueX == other.CueX && one.CueY == other.CueY && one.Strike.Equals(other.Strike);

    /// <summary>With the cue ball where he struck it, everything is here as it was there.</summary>
    private bool Fits(in StrikeMessage message, byte number)
    {
        _work.CopyFrom(Layout);
        _work.X[PoolBalls.Cue] = message.CueX;
        _work.Y[PoolBalls.Cue] = message.CueY;
        _work.On |= PoolBalls.Bit(PoolBalls.Cue);
        return CheckBefore(_work, number) == message.Check;
    }

    public void Hear(in TouchMessage message)
    {
        if (_line == null || message.Game != Number)
        {
            return;
        }
        _heardAt = _shown;
        if (message.Shot == _shot)
        {
            Take(message);
        }
        else if (message.Shot == (byte)(_shot + 1) && _earlyCount < _early.Length)
        {
            _early[_earlyCount++] = message;
        }
    }

    private void Take(in TouchMessage message)
    {
        for (int i = 0; i < message.Count; i++)
        {
            Take(message.From + i, message[i]);
        }
        Crowd?.Touched(message);
    }

    private void Take(int at, in PoolTouch touch)
    {
        bool isRunning = Moment is PoolMoment.Shot or PoolMoment.Waits && !_isMine;
        if (!isRunning || at >= MostTouches || (_touchesThere >> at & 1) != 0 || !Run.Touch(touch))
        {
            return;
        }
        Remember(at, touch);
        _isCompared = false;
        Moment = PoolMoment.Shot; // The film goes on, although it was over.
    }

    private void TakeEarlyTouches()
    {
        for (int i = 0; i < _earlyCount; i++)
        {
            if (_early[i].Shot == _shot)
            {
                Take(_early[i]);
            }
        }
        _earlyCount = 0;
        TakeTouches(_result);
    }

    /// <summary>A result brings all of them along.</summary>
    private void TakeTouches(ShotResult result)
    {
        for (int i = 0; result.IsThere && i < result.Touches.Count; i++)
        {
            Take(i, result.Touches[i]);
        }
    }

    public void Hear(in ActMessage message)
    {
        if (_line == null || message.Game != Number || message.Who != Friend)
        {
            HearForMe(message);
            return;
        }
        HearFrom(message);
    }

    /// <summary>A change can be about me although the friend's PC has made it: the coin is mine, or I have asked for something.</summary>
    private void HearForMe(in ActMessage message)
    {
        if (_line != null && message.Game == Number && !message.IsAsked && message.Wish is not (PoolWish.Yes or PoolWish.No or PoolWish.Withdraw))
        {
            HearFrom(message);
        }
    }

    private void HearFrom(in ActMessage message)
    {
        _heardAt = _shown;
        if (message.Wish == PoolWish.WantSheet)
        {
            if (_isEmpty)
            {
                BeginAnew(); // He waits for my balls and I for his: nobody has any.
            }
            _line.Sheet(PoolSheet.Whole(this));
        }
        else if (message.IsAsked)
        {
            HearAsked(message);
        }
        else if (message.Wish is PoolWish.Yes or PoolWish.No or PoolWish.Withdraw)
        {
            HearAnswer(message);
        }
        else
        {
            _isBeatDue = true;
            if (Ahead(message.Shot, message.Number, _shot, _number) > 0 && FindHeld(message.Shot, message.Number) < 0)
            {
                Hold(message);
                TakeHeld();
            }
        }
    }

    private int FindHeld(byte shot, byte number)
    {
        for (int i = 0; i < _inboxCount; i++)
        {
            if (_inbox[i].Shot == shot && _inbox[i].Number == number)
            {
                return i;
            }
        }
        return -1;
    }

    private void Hold(in ActMessage message)
    {
        for (int i = _inboxCount - 1; i >= 0; i--)
        {
            if (Ahead(_inbox[i].Shot, _inbox[i].Number, _shot, _number) <= 0)
            {
                _inbox[i] = _inbox[--_inboxCount];
            }
        }
        if (_inboxCount < _inbox.Length) // Else it isn't said to be heard, and comes again.
        {
            _inbox[_inboxCount++] = message;
        }
    }

    /// <summary>
    /// The friend can be ahead of my picture: his balls lay still a moment earlier. What he has done since then waits until
    /// they do so here, too. And until my first picture: before it this match doesn't know what time it is, and a shot that
    /// began then would begin hours from now.
    /// </summary>
    private void TakeHeld()
    {
        _isStuck = false;
        if (!_hasStepped)
        {
            return;
        }
        while (Moment == PoolMoment.Rest && !_wants && FindHeld(_shot, (byte)(_number + 1)) is int at and >= 0)
        {
            ActMessage act = _inbox[at];
            _inbox[at] = _inbox[--_inboxCount];
            _said = Said.Nothing;
            _wants = !Carry(act, isMine: false); // It can't be made here, so something else is different, too.
        }
        if (!_isHeld || Moment != PoolMoment.Rest)
        {
            return;
        }
        int ahead = (sbyte)(_held.Shot - _shot);
        if (ahead == 1 && Fits(_held, _number))
        {
            _isHeld = false;
            _said = Said.Nothing;
            Begin(_held, Friend, Begins(_heldAt), isMine: false);
        }
        else if (ahead <= 0)
        {
            _isHeld = false;
        }
        else
        {
            // Something that he did before this strike may still be on its way. If it isn't, I need all of it.
            _isStuck = _shown - _heldSince > _strikeWaits;
        }
    }

    public void Hear(in PoolBeat message, double now)
    {
        if (_line == null || message.Game != Number)
        {
            return;
        }
        _heardAt = now;
        _theirs = message;
        _hasBeat = true;
    }

    public void HearSheet(string text)
    {
        BitBook book = PoolSheet.Open(text, out bool isWhole);
        if (book == null || _line == null)
        {
            return;
        }
        if (isWhole)
        {
            HearWhole(text, book);
            return;
        }
        if (!PoolSheet.TryRead(book, out byte game, _spare) || game != Number)
        {
            return;
        }
        _heardAt = _shown;
        _isBeatDue = true;
        int ahead = (sbyte)(_spare.Shot - _shot);
        if (ahead == 0 && _number == 0 && _isMine)
        {
            _wants |= IsFriendRight(Friend); // Both have struck, and his strike never came.
        }
        else if (ahead == 0 && _number == 0 && !(_result.IsThere && _result.Touches.Count > _spare.Touches.Count))
        {
            (_result, _spare) = (_spare, _result);
            _result.IsThere = true;
            _isCompared = false;
            TakeTouches(_result);
        }
        else if (ahead == 1)
        {
            (_ahead, _spare) = (_spare, _ahead);
            _ahead.IsThere = true;
        }
    }

    // ---------- Questions ----------

    /// <summary>
    /// Something that only counts when both want it. A call that is changed to the disadvantage of whoever asks needs no
    /// yes, and against the computer nothing does.
    /// </summary>
    private bool Ask(ActMessage act)
    {
        if (_isPractice)
        {
            act.Wish = act.Wish == PoolWish.AskTakeBack ? PoolWish.Undo : act.Wish == PoolWish.AskSameAgain ? PoolWish.SameShot : PoolWish.None;
            return Make(act);
        }
        if (!IsPossible(Asked(act, isAgreed: true)))
        {
            return false;
        }
        if (_line == null || (HasWord && !NeedsYes(act)))
        {
            return Make(act);
        }
        if (_question.Wish != PoolWish.None)
        {
            return !IsMyQuestion && IsSameWish(_question, act) && Answer(act.Who, PoolWish.Yes);
        }
        act.Game = Number;
        act.Shot = _shot;
        act.Number = _number;
        act.IsAsked = true;
        act.X = _questions = (_questions + 1) & 0x7FFF;
        _question = act;
        _questionAt = _shown;
        _questionNext = _shown + _questionEvery;
        _line.Act(act);
        return true;
    }

    private PoolAct Asked(in ActMessage act, bool isAgreed) => act.Wish == PoolWish.AskStalemate
        ? new PoolAct { Kind = PoolActKind.Stalemate, Who = act.Who, IsAgreed = isAgreed } : Fixing(act, isAgreed);

    private bool NeedsYes(in ActMessage act) => act.Wish != PoolWish.AskFix || !IsPossible(Fixing(act, isAgreed: false));

    private static bool IsSameWish(in ActMessage one, in ActMessage other) =>
        one.Wish == other.Wish && (one.Wish != PoolWish.AskFix || one.Fix == other.Fix);

    private void DropQuestion()
    {
        _question = default;
        _request = default;
    }

    private bool Answer(Side who, PoolWish answer)
    {
        ActMessage asked = _question;
        if (asked.Wish == PoolWish.None || IsMyQuestion != (answer == PoolWish.Withdraw))
        {
            return false;
        }
        _question = default;
        if (answer != PoolWish.Withdraw)
        {
            _answered = asked.X;
            _answer = answer;
            if (answer == PoolWish.Yes && HasWord)
            {
                return Agree(asked);
            }
        }
        SendAnswer(answer, asked.X, asked.Wish);
        return true;
    }

    /// <summary>Both want it, and I have the word.</summary>
    private bool Agree(ActMessage asked)
    {
        asked.IsAsked = false;
        return Make(asked);
    }

    private void SendAnswer(PoolWish answer, int question, PoolWish about) => _line.Act(new ActMessage
    {
        Game = Number, Shot = _shot, Number = _number, Wish = answer, Who = Me, About = (byte)about, X = question,
    });

    private void HearAsked(in ActMessage message)
    {
        bool isCalm = Moment is PoolMoment.Rest or PoolMoment.Settle && !IsLost;
        if (message.Shot != _shot || message.Number != _number || !isCalm)
        {
            // Asked about something that isn't so any more: the answer to it may have got lost, and it must not come up as a
            // new question. If he still wants it once he knows how it stands, he asks again.
            _isBeatDue = true;
            return;
        }
        if (message.Wish is PoolWish.NextRack or PoolWish.GiveUp)
        {
            if (HasWord)
            {
                Agree(message);
            }
            return;
        }
        if (message.Wish is < PoolWish.AskFix or > PoolWish.AskSameAgain)
        {
            return;
        }
        if (message.X == _answered)
        {
            SendAnswer(_answer, message.X, message.Wish); // He hasn't heard it.
            return;
        }
        if (IsMyQuestion)
        {
            if (IsSameWish(_question, message))
            {
                if (HasWord)
                {
                    Agree(_question); // Both have asked for the same, so both have said yes. Else his PC sees that.
                }
                return;
            }
            if (Me == Side.A)
            {
                return; // Two different ones at once: that of A is asked, and B's PC sees that by itself.
            }
            Say(PoolNewsKind.Answered, Friend, _shown, _question.Wish);
        }
        if (HasWord && !NeedsYes(message))
        {
            Agree(message);
            return;
        }
        _questionHeard = _shown;
        if (_question.X != message.X || _question.Wish != message.Wish || IsMyQuestion)
        {
            _question = message;
            _questionAt = _shown;
            Say(PoolNewsKind.Asked, message.Who, _shown, message.Wish);
        }
    }

    private void HearAnswer(in ActMessage message)
    {
        if (message.Wish == PoolWish.Withdraw)
        {
            _question = _question.Wish != PoolWish.None && !IsMyQuestion && _question.X == message.X ? default : _question;
            _answered = message.X; // One that was asked before that and comes late doesn't count any more.
            _answer = PoolWish.No;
        }
        else if (!IsMyQuestion || _question.X != message.X)
        {
            return;
        }
        else if (message.Wish == PoolWish.No)
        {
            Say(PoolNewsKind.Answered, Friend, _shown, _question.Wish);
            _question = default;
        }
        else if (HasWord && Moment is PoolMoment.Rest or PoolMoment.Settle)
        {
            Agree(_question);
        }
    }

    /// <summary>"Please do that, you have the word."</summary>
    private bool Request(ActMessage act)
    {
        if (!IsPossible(new PoolAct { Kind = act.Wish == PoolWish.NextRack ? PoolActKind.Next : PoolActKind.GiveUp, Who = act.Who }))
        {
            return false;
        }
        act.Game = Number;
        act.Shot = _shot;
        act.Number = _number;
        act.IsAsked = true;
        _request = act;
        _requestAt = _shown;
        _requestNext = _shown + _requestEvery;
        _line.Act(act);
        return true;
    }

    /// <summary>Questions and requests are said again until something comes of them.</summary>
    private void AskAgain()
    {
        if (_request.Wish != PoolWish.None && _shown >= _requestNext)
        {
            _requestNext = _shown + _requestEvery;
            if (_request.Shot != _shot || _request.Number != _number || _shown - _requestAt > _requestLasts)
            {
                _request = default;
            }
            else
            {
                _line.Act(_request);
            }
        }
        if (_question.Wish == PoolWish.None)
        {
            return;
        }
        if (!IsMyQuestion)
        {
            // He has taken it back, or he is gone.
            _question = _shown - _questionHeard > _questionSilent || _shown - _questionAt > _questionLasts ? default : _question;
        }
        else if (_shown - _questionAt > _questionLasts)
        {
            Say(PoolNewsKind.Answered, Friend, _shown, _question.Wish);
            Answer(Me, PoolWish.Withdraw);
        }
        else if (_shown >= _questionNext)
        {
            _questionNext = _shown + _questionEvery;
            _question.Number = _number; // A pocket was called since then, for example, and the question is still open.
            _line.Act(_question);
        }
    }

    // ---------- Alone, and together again ----------

    /// <summary>
    /// Right after making it: the friend plays this match already, and this one is only a place to put it. Nothing can be
    /// done here until he has sent all of it.
    /// </summary>
    public void JoinLate()
    {
        _isEmpty = _wants = _line != null;
        Layout.Clear();
    }

    /// <summary>I have come late, and nothing of the match has arrived yet.</summary>
    public bool IsEmpty => _isEmpty;

    /// <summary>With the first rack of this match. It is the same on both PCs, whoever of the two comes to it.</summary>
    private void BeginAnew()
    {
        _isEmpty = _wants = false;
        PoolRules rules = _judge.Rules;
        PoolPlaces.Rack(rules.Game, _table, rules.Reds, PoolPlaces.Seed(Number, rules), Layout);
        LieOnPractice();
    }

    /// <summary>
    /// The match goes on after a break: with the friend, who may have the same or an older or newer state of it, or alone
    /// if he is gone. A shot of his that was running then is judged here.
    /// </summary>
    /// <param name="number">Of the match from now on, the same on both PCs.</param>
    /// <param name="owned">None: I play for both from now on.</param>
    /// <param name="line">Null: alone.</param>
    public void GoOn(byte number, Side owned, IPoolLine line)
    {
        Number = number;
        _owned = owned;
        _line = line;
        DropQuestion();
        _said = Said.Nothing;
        _inboxCount = _earlyCount = 0;
        _isHeld = _hasBeat = _isBehind = _isStuck = false;
        _wants = _isEmpty && line != null;
        _whole = null;
        _answered = -1;
        _differsSince = double.PositiveInfinity;
        _heardAt = _shown;
        _isBeatDue = true;
        if (Moment is PoolMoment.Shot or PoolMoment.Waits)
        {
            bool isMine = line == null || _author == Me;
            _result.IsThere &= isMine == _isMine || !isMine;
            _isLooking &= isMine == _isMine;
            _isMine = isMine;
            _isUnsent = isMine && _result.IsThere;
        }
    }
}
