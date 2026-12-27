using System;

namespace HundoBuddy.Tennis;

/// <summary>What the friend's PC says, and what it is told.</summary>
internal sealed partial class TennisMatch
{
    private const double BeatEvery = 2.0, SheetEvery = 1.0;
    private const double PlayStream = 1.0 / 60.0, RestStream = 1.0 / 20.0;
    private const double EarlyEnough = 0.002;    // Seconds that a packet may go out before its time, so that no frame is wasted.
    private const double FriendGone = 0.5;       // Seconds. An older pose or ready sign says nothing any more.
    private const double KeepsBall = 0.25;       // Seconds that the ball stays in the hand when his ready sign goes off.
    private const double MostAlong = 0.040;      // Seconds that a ball may be on its way when I see it first.
    private const double SurelyLate = 1.0;       // Seconds between that ball and the one that his packets tell of.
    private const double LongestTrip = 1.5;

    private double _nextStream = double.NegativeInfinity, _nextBeat = double.NegativeInfinity;
    private double _nextSheet = double.NegativeInfinity;
    private bool _isHurry;                       // Something was said in this frame. The copy of it goes out at once.
    private byte _sequence;

    private uint _echo;                          // The stamp of his last beat, and when it came.
    private double _echoAt;
    private bool _hasEcho, _hasMeasured;
    private double _trip = 0.09;                 // Seconds from my hit until my picture shows that he sees the ball.
    private byte _tripOf;                        // The ball of mine that is still to be measured, or 0.

    private BatMessage _hisBat;
    private uint _hisStamp;
    private double _hisBatAt = double.NegativeInfinity, _hisReadyAt = double.NegativeInfinity;
    private int _hisRate;

    private HandMessage _hisHand;
    private uint _hisHandStamp;
    private double _hisHandAt = double.NegativeInfinity;
    private bool _hasHisHand;

    // A hit of his that no picture has shown yet.
    private bool _hasNewBall, _isOldNews;
    private HitMessage _newHit;
    private double _newAlong;

    // ---------- Hearing ----------

    /// <summary>A message that arrives for sure, with the bytes and floats that the friend's match gave to its link.</summary>
    public void OnEvent(byte type, byte data, in Seven floats, double now)
    {
        SetClock(now);
        switch (type)
        {
            case Codec.HitEvent when Codec.TryRead(data, floats, Round, _friend, out HitMessage hit):
                HearFriend();
                Take(new ChainLink { Kind = LinkKind.Hit, Hit = hit }, double.NaN);
                break;
            case Codec.EndEvent when Codec.TryRead(floats, Round, out EndMessage end) && end.N == data:
                HearFriend();
                Take(new ChainLink { Kind = LinkKind.End, End = end }, 0.0);
                break;
            case Codec.RuleEvent when Codec.TryRead(floats, Round, out RuleMessage rule) && rule.N == data:
                HearFriend();
                Take(new ChainLink { Kind = LinkKind.Rule, Rule = rule }, 0.0);
                break;
            case Codec.AskEvent when Codec.TryRead(data, floats, Round, out AskMessage ask):
                HearFriend();
                if (!_waitsForSheet)
                {
                    _chain.TakeAsk(ask);
                }
                break;
            case Codec.BeatEvent when Codec.TryRead(data, floats, Round, out BeatMessage beat):
                HearFriend();
                TakeBeat(beat);
                break;
        }
    }

    /// <summary>A packet that may get lost: his bat, his free hand, and a copy of the last thing he said.</summary>
    /// <param name="shown">The moment for which the next frame is drawn, about.</param>
    public void OnStream(double head, bool hasBat, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand, double shown)
    {
        if (!StreamHead.TryRead(head, out StreamHead read))
        {
            return;
        }
        bool isNewest = false;
        if (hasBat && Codec.TryRead(bat, Round, out BatMessage his))
        {
            HearFriend();
            _friendTime.Take(shown, read, his);
            double since = Codec.Since(read.Stamp, _hisStamp);
            isNewest = double.IsNegativeInfinity(_hisBatAt) || since > 0.0 || since < -FriendGone;
            if (isNewest)
            {
                _hisBat = his;
                _hisStamp = read.Stamp;
                _hisBatAt = shown;
                _hisReadyAt = his.IsReady ? shown : _hisReadyAt;
            }
        }
        if (hasCopy)
        {
            TakeCopy(read, copy, shown);
        }
        // A packet from before his last message can come after it, with a hand that isn't there any more.
        if (hasHand && isNewest && Truth.Phase == Phase.Hold && Truth.Word == _friend && Codec.TryRead(hand, Round, out HandMessage free))
        {
            _hisHand = free;
            _hisHandStamp = read.Stamp;
            _hisHandAt = shown;
            LookOnHisBat(!_hasHisHand);
            _hasHisHand = true;
        }
    }

    /// <summary>
    /// The same message as an event, often sooner. The packet has a stamp, too, so it tells how late it is itself. The ball
    /// starts that much further along, or less far when the packet is early.
    /// </summary>
    private void TakeCopy(in StreamHead head, in Seven copy, double shown)
    {
        switch (head.Copy)
        {
            case CopyKind.Hit when Codec.TryRead(head.N, copy, Round, _friend, out HitMessage hit):
                double along = head.BallAge + _friendTime.Lateness(head.Stamp, shown);
                Take(new ChainLink { Kind = LinkKind.Hit, Hit = hit }, along);
                if (!_hasNewBall && _drawn == Drawn.Incoming && hit.N == _inN && along - (shown - _inZero) > SurelyLate)
                {
                    // A packet can't say how old a ball is after four seconds, so the usual way to measure this finds nothing
                    // then. Without this the longest cuts of the line cost a point.
                    _isLateKnown = true;
                    _late = double.PositiveInfinity;
                }
                break;
            case CopyKind.End when Codec.TryRead(copy, Round, out EndMessage end):
                Take(new ChainLink { Kind = LinkKind.End, End = end }, 0.0);
                break;
            case CopyKind.Rule when Codec.TryRead(copy, Round, out RuleMessage rule):
                Take(new ChainLink { Kind = LinkKind.Rule, Rule = rule }, 0.0);
                break;
        }
    }

    /// <summary>The whole match of the friend. The longer one counts.</summary>
    public void OnSheet(string text, double now)
    {
        SetClock(now);
        if (!TryOpenSheet(text, out string sheet))
        {
            return; // Of another match, or no sheet at all.
        }
        HearFriend();
        if (_chain.TakeSheet(sheet, Me == Side.B))
        {
            TakeOver();
        }
        BeInStep();
    }

    /// <param name="along">Seconds that the ball of a hit has been flying already. NaN: only the message itself knows.</param>
    private void Take(in ChainLink link, double along)
    {
        if (_waitsForSheet)
        {
            return;
        }
        Arrival arrival = _chain.Take(link, _now);
        if (arrival == Arrival.Known && _hasNewBall && link.Kind == LinkKind.Hit && link.Hit.N == _newHit.N && !double.IsNaN(along))
        {
            _newAlong = along; // The copy came right behind the event, and knows more.
        }
        ChainLink next = link;
        while (arrival == Arrival.Applied)
        {
            if (next.Kind == LinkKind.Hit)
            {
                _hasNewBall = true;
                _isOldNews = false;
                _newHit = next.Hit;
                _newAlong = double.IsNaN(along) ? next.Hit.Age : along;
            }
            Applied(next);
            if (!_chain.TryNextHeld(out next))
            {
                break;
            }
            along = double.NaN;
            arrival = _chain.Take(next, _now);
        }
    }

    private void TakeBeat(in BeatMessage beat)
    {
        if (!_hasEcho)
        {
            _nextBeat = _now; // An answer at once, so that he knows the way there and back before the first ball.
        }
        _hasEcho = true;
        _echo = beat.Stamp;
        _echoAt = _now;
        _hisRate = beat.Rate;
        if (beat.Echo != 0 && !_hasMeasured)
        {
            double trip = Codec.Since(Codec.StampOf(_now), beat.Echo) - beat.Held;
            _trip = trip >= 0.0 && trip < LongestTrip ? trip : _trip;
        }
        if (_chain.TakeBeat(beat.N, beat.Checksum, _now) == Arrival.Known && beat.N == Codec.NumberOf(_chain.Count))
        {
            BeInStep();
        }
    }

    /// <summary>
    /// His packets say when each ball of mine began in his picture. That corrects the ball that is on its way, once, and
    /// the guess for the next one.
    /// </summary>
    private void MeasureTrip()
    {
        if (_tripOf == 0 || !_friendTime.TryBallStart(_tripOf, out double start))
        {
            return;
        }
        _tripOf = 0;
        double trip = Math.Max(0.0, start - _outZero);
        if (trip < LongestTrip)
        {
            _trip = _hasMeasured ? 0.8 * _trip + 0.2 * trip : trip;
            _hasMeasured = true;
            _slide.Correct(start, _shown);
        }
    }

    /// <summary>His last packet said that a serve may come.</summary>
    public bool IsFriendReady => _shown - _hisBatAt < FriendGone && _hisBat.IsReady;

    // ---------- Saying ----------

    /// <summary>My own change of the match. Goes out at once, as an event and as a copy with the bat.</summary>
    /// <returns>False when it can't be, and then nothing has happened.</returns>
    private bool Say(ref ChainLink link)
    {
        if (!_chain.Commit(ref link))
        {
            return false;
        }
        switch (link.Kind)
        {
            case LinkKind.Hit:
                _link.Event(Codec.HitEvent, link.Hit.N, Codec.Pack(link.Hit, Round), true);
                break;
            case LinkKind.End:
                _link.Event(Codec.EndEvent, link.End.N, Codec.Pack(link.End, Round), true);
                break;
            default:
                _link.Event(Codec.RuleEvent, link.Rule.N, Codec.Pack(link.Rule, Round), true);
                break;
        }
        _isHurry = true;
        Applied(link);
        return true;
    }

    private void SendAsk(in AskMessage ask) => _link.Event(Codec.AskEvent, ask.Number, Codec.Pack(ask, Round), false);

    /// <summary>What goes out by itself now and then: a sign of life with the open questions, and the whole match when it is needed.</summary>
    private void KeepInTouch()
    {
        if (_now >= _nextBeat)
        {
            _nextBeat = _now + BeatEvery;
            uint stamp = Codec.StampOf(_now);
            var beat = new BeatMessage
            {
                N = Codec.NumberOf(_chain.Count), Checksum = Truth.Checksum() & Codec.ChecksumMask,
                Rate = (byte)Math.Max(0, Math.Min(255, _input.Rate)),
                Stamp = stamp == 0 ? 1 : stamp, Echo = _hasEcho ? _echo : 0, Held = _hasEcho ? _now - _echoAt : 0.0,
            };
            _link.Event(Codec.BeatEvent, beat.N, Codec.Pack(beat, Round), false);
            for (int next = 0; !_waitsForSheet && _chain.TryOpenAsk(ref next, out AskMessage ask);)
            {
                SendAsk(ask);
            }
        }
        bool needsSheet = _chain.IsStuck(_now) || _waitsForSheet || _wasCut;
        if (needsSheet && _now >= _nextSheet)
        {
            _nextSheet = _now + SheetEvery;
            _wasCut = false;
            _link.Sheet(ToSheet());
        }
        TellQuestion();
    }

    /// <summary>My bat and what belongs to it: sixty times a second while a ball is in the air, and at once with a hit.</summary>
    private void SendStream()
    {
        bool isPlay = ChainRules.IsRally(Truth.Phase) || _serve.State != BallHand.None;
        double period = isPlay ? PlayStream : RestStream;
        _nextStream = Math.Min(_nextStream, _shown + period);
        if (!_isHurry && _shown < _nextStream - EarlyEnough)
        {
            return;
        }
        _isHurry = false;
        _nextStream = Math.Max(_nextStream + period, _shown);

        var head = new StreamHead { Stamp = Codec.StampOf(_shown) };
        ChainLink link = default;
        bool hasCopy = !_waitsForSheet && _chain.TryCopy(out link);
        Seven copy = hasCopy ? CopyOf(link, ref head) : default;
        if (head.Copy != CopyKind.Hit && _drawn == Drawn.Incoming)
        {
            head.N = _inN;
            head.BallAge = _shown - _inZero;
        }
        var bat = new BatMessage
        {
            Pose = _myBat, Bat = IsFriendNew ? _bat : _bat.ForOldFriend, IsPen = _input.IsPen && IsFriendNew, IsLeft = _input.IsLeft,
            IsTracked = _input.Bat.IsValid || _track.IsGuessed, IsReady = _isReady, Sequence = _sequence++,
        };
        bool hasHand = HasWord && Truth.Phase == Phase.Hold;
        _link.Stream(head.Pack(), Codec.Pack(bat, Round), hasCopy, copy, hasHand, hasHand ? Codec.Pack(MyHand(), Round) : default);
    }

    private Seven CopyOf(in ChainLink link, ref StreamHead head)
    {
        switch (link.Kind)
        {
            case LinkKind.Hit:
                head.Copy = CopyKind.Hit;
                head.N = link.Hit.N; // Its own ball, also when that isn't the one that I see.
                head.BallAge = _shown - _outZero;
                return Codec.Pack(link.Hit, Round);
            case LinkKind.End:
                head.Copy = CopyKind.End;
                return Codec.Pack(link.End, Round);
            default:
                head.Copy = CopyKind.Rule;
                return Codec.Pack(link.Rule, Round);
        }
    }
}
