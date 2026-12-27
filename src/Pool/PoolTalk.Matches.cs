using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// Who wants to play what, and the one moment in which it begins for both. Only the PC with the lower number ever starts
/// a match, so there can't be two at once.
/// </summary>
internal sealed partial class PoolTalk
{
    private PoolTableMessage _mine, _theirs; // The two questions: a match, or the other game. Without a word: not open.
    private PoolTableMessage _start;         // Mine, until the friend says that he plays that match.
    private ushort _theirsFrom, _answeredTo;
    private byte _offers, _answered;         // The number of my last question, and of the last one that I have answered.
    private bool _wasYes;
    private double _mineAt, _askedAt, _theirsAt;
    private byte _number, _match, _matchBefore; // Of the last match at all, of the one with the opponent, of the one before.

    /// <summary>A match with the opponent has begun and hasn't been left.</summary>
    public bool HasMatch => _match != 0;

    public bool IsMyOfferOpen => _mine.Word != PoolTableWord.None;

    /// <summary>I have asked for the other game, and he hasn't answered yet.</summary>
    public bool IsMySwitchOpen => _mine.Word == PoolTableWord.Switch;

    public bool DoesFriendOffer => _theirs.Word != PoolTableWord.None;

    public void Offer(in PoolRules rules, double now) => Offer(rules, Side.None, 0, End, now);

    /// <summary>I want to play this, or go on with a match that was cut off.</summary>
    /// <param name="first">Who breaks, or None for the coin.</param>
    /// <param name="kept">Of the old match, or 0.</param>
    /// <param name="mySide">In that match.</param>
    public void Offer(in PoolRules rules, Side first, uint kept, Side mySide, double now)
    {
        if (_opponent != null)
        {
            Ask(new PoolTableMessage { Word = PoolTableWord.Offer, Rules = rules, First = first, Kept = kept, Side = mySide }, _opponent, now);
        }
    }

    /// <summary>
    /// I want to play the other game. The other player is my opponent here, or whoever is aboard and knows the pool table
    /// while we both play tennis.
    /// </summary>
    public void AskSwitch(HallKind to, double now)
    {
        Friend friend = _opponent;
        for (int i = 0; friend == null && i < _friends.Count; i++)
        {
            friend = IsHere(_friends[i]) ? _friends[i] : null;
        }
        if (friend != null)
        {
            Ask(new PoolTableMessage { Word = PoolTableWord.Switch, To = to, Side = End }, friend, now);
        }
    }

    private void Ask(PoolTableMessage question, Friend friend, double now)
    {
        if (DoesFriendOffer)
        {
            // He was a moment faster. With another wish the one of the lower number is asked, see Offered.
            if (IsSameWish(_theirs, question))
            {
                Answer(true, now);
                return;
            }
            if (_theirsFrom < Me)
            {
                return;
            }
            Settled(isYes: false);
        }
        question.Version = PoolCodec.Version;
        question.Number = _offers = After(_offers);
        question.Help = Help;
        _mine = question;
        _mineAt = _askedAt = now;
        _messages.Enqueue(_mine);
    }

    /// <summary>
    /// Each question and each match has a number, and the answer has the same one. So a yes can't count for something else
    /// that was asked in the meantime. Never 0.
    /// </summary>
    private static byte After(byte number) => (byte)(number % 255 + 1);

    /// <summary>The friend's question isn't open any more. When he asks it again, he hasn't heard the answer.</summary>
    private void Settled(bool isYes)
    {
        _answered = _theirs.Number;
        _answeredTo = _theirsFrom;
        _wasYes = isYes;
        _theirs = default;
    }

    /// <summary>I press "Yes" or "Not yet", or take back my own question.</summary>
    public void Answer(bool isYes, double now)
    {
        PoolTableMessage theirs = _theirs;
        if (DoesFriendOffer)
        {
            Settled(isYes);
            Say(isYes ? PoolTableWord.Yes : PoolTableWord.No, theirs.Number);
            if (isYes)
            {
                Agreed(theirs, isTheirs: true, _theirsFrom, now);
            }
        }
        else if (IsMyOfferOpen)
        {
            Say(PoolTableWord.No, _mine.Number);
            _mine = default;
        }
    }

    /// <summary>The same kind of thing. The rules needn't be the same: then those of the lower number count.</summary>
    private static bool IsSameWish(in PoolTableMessage one, in PoolTableMessage other) =>
        one.Word == other.Word && one.To == other.To && one.Kept == other.Kept && one.Rules.Game == other.Rules.Game;

    private void Offered(Friend friend, in PoolTableMessage message, double now)
    {
        if (message.Number == _theirs.Number && DoesFriendOffer && friend.Id == _theirsFrom)
        {
            return; // Said again. It is on the panel already.
        }
        if (DoesFriendOffer && friend.Id != _theirsFrom)
        {
            return; // One after the other. He asks again.
        }
        if (message.Kept != 0 && _match != 0 && now - _cameAt < _slowest)
        {
            return; // On its way since before he heard that we play already. If he still wants it, he asks again.
        }
        if (message.Number == _answered && friend.Id == _answeredTo)
        {
            Say(_wasYes ? PoolTableWord.Yes : PoolTableWord.No, _answered);
            return;
        }
        if (IsMyOfferOpen && !IsSameWish(_mine, message))
        {
            // Both asked at once, for different things. Nobody has said yes to anything, so the higher number is asked.
            if (Me < friend.Id)
            {
                return;
            }
            _mine = default;
        }
        _theirs = message;
        _theirsFrom = friend.Id;
        _theirsAt = now;
        if (IsMyOfferOpen)
        {
            // Both asked at once for the same, so both have said yes.
            PoolTableMessage agreed = _mine;
            _mine = default;
            Settled(isYes: true);
            Agreed(agreed, isTheirs: false, friend.Id, now);
            return;
        }
        bool isSwitch = message.Word == PoolTableWord.Switch;
        _news.Enqueue(new PoolTalkNews
        {
            Kind = isSwitch ? PoolTalkKind.FriendWantsSwitch : PoolTalkKind.FriendOffers, Who = friend.Id, To = message.To, Rules = message.Rules,
            First = message.First, Kept = isSwitch ? 0 : message.Kept, Number = message.Number,
        });
    }

    private void Answered(Friend friend, in PoolTableMessage message, double now)
    {
        if (IsMyOfferOpen && message.Number == _mine.Number && (ReferenceEquals(friend, _opponent) || _opponent == null))
        {
            PoolTableMessage mine = _mine;
            _mine = default;
            if (message.Word == PoolTableWord.Yes)
            {
                Agreed(mine, isTheirs: false, friend.Id, now);
            }
            else
            {
                _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.FriendSaidNo, Who = friend.Id });
            }
        }
        else if (message.Word == PoolTableWord.No && DoesFriendOffer && message.Number == _theirs.Number && friend.Id == _theirsFrom)
        {
            Settled(isYes: false); // Taken back.
        }
    }

    /// <summary>Both want it. A match is started by the lower number, and the other one waits for that.</summary>
    private void Agreed(in PoolTableMessage what, bool isTheirs, ushort friend, double now)
    {
        if (what.Word == PoolTableWord.Switch)
        {
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.SwitchAgreed, Who = friend, To = what.To });
        }
        else if (Me < friend && _opponent != null)
        {
            Side side = what.Side == Side.None ? End : isTheirs ? Sides.Other(what.Side) : what.Side;
            _start = what;
            _start.Word = PoolTableWord.Start;
            _start.Version = PoolCodec.Version;
            _start.Side = side;
            _start.Number = NextNumber();
            _start.Help = Help;
            _askedAt = now;
            _messages.Enqueue(_start);
            Started(_start, side, now);
        }
    }

    private void HearStart(Friend friend, in PoolTableMessage message, double now)
    {
        if (message.Number == _match)
        {
            SayHello(false); // It came twice, or he hasn't heard that I have it.
            return;
        }
        bool isNewer = friend.LastStart == 0 || (sbyte)(message.Number - friend.LastStart) > 0;
        if (isNewer || now - friend.StartedAt > _slowestEver)
        {
            _start = default;
            Started(message, Sides.Other(message.Side == Side.None ? friend.End : message.Side), now);
            SayHello(false);
        }
    }

    private void Started(in PoolTableMessage start, Side mine, double now)
    {
        _matchBefore = _match;
        _match = _number = _opponent.LastStart = start.Number;
        _opponent.StartedAt = _cameAt = now;
        _mine = _theirs = default;
        _news.Enqueue(new PoolTalkNews
        {
            Kind = PoolTalkKind.Start, Who = _opponent.Id, End = mine, Number = start.Number, Rules = start.Rules, First = start.First,
            Kept = start.Kept,
        });
    }

    /// <summary>I play alone now. The number keeps messages of the last match away.</summary>
    public byte NextNumber() => _number = After(_number);

    /// <summary>Every frame.</summary>
    public void Tick(double now)
    {
        foreach (Friend friend in _friends)
        {
            // Not my opponent: a line that is cut for a minute doesn't end a match.
            bool isGone = friend.End != Side.None && !ReferenceEquals(friend, _opponent) && now - friend.HeardAt > _silentFor;
            friend.End = isGone ? Side.None : friend.End;
        }
        if (IsMyOfferOpen && now - _mineAt > _offerLasts + _lateYes)
        {
            _mine = default;
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.FriendSaidNo, Who = Opponent });
        }
        if ((IsMyOfferOpen || _start.Word != PoolTableWord.None) && now - _askedAt > _askAgain)
        {
            _askedAt = now;
            if (_start.Word != PoolTableWord.None)
            {
                _messages.Enqueue(_start); // First, because a start closes every question.
            }
            if (IsMyOfferOpen)
            {
                _messages.Enqueue(_mine);
            }
        }
        if (DoesFriendOffer && now - _theirsAt > _offerLasts)
        {
            Settled(isYes: false);
        }
        if (End != Side.None && now > _nextHello)
        {
            // Two games that disagree, for whatever reason, find out by this. And when nothing begins with somebody who
            // should be there, he is asked whether he still is.
            _nextHello = now + _sayAgain;
            Say(PoolTableWord.Hello, _match, doesAsk: HasOpponent && !HasMatch);
        }
    }
}
