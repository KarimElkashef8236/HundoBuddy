using System;

namespace HundoBuddy.Tennis;

// Who wants what kind of match, and the one moment in which it begins for both.
internal sealed partial class TennisTalk
{
    // ---------- Matches ----------

    /// <summary>I want to play for points, play again, go on with a match of another day, or go back to the warm-up.</summary>
    /// <param name="kept">Its number, or 0.</param>
    /// <param name="myEnd">Where I stood in that match. None when it doesn't matter.</param>
    public void Offer(in MatchRules rules, uint kept, Side myEnd, double now)
    {
        if (_opponent == null)
        {
            return;
        }
        var offer = new TableMessage
        {
            What = TableKind.Offer, Version = Version, Spot = MySpot, Side = myEnd == Side.None ? End : myEnd, Rules = rules, Help = Help, KeptMatch = kept,
            MatchId = NextOffer(),
        };
        if (DoesFriendOffer)
        {
            // They were a moment faster. With another wish, the one of the player at A is asked, see Offered.
            if (IsSameWish(_theirs, offer))
            {
                Answer(true, now);
                return;
            }
            if (End != Side.A)
            {
                return;
            }
            Settled(isYes: false);
        }
        _mine = offer;
        _mineAt = _askedAt = now;
        _messages.Enqueue(_mine);
    }

    /// <summary>
    /// Each question has a number, and the answer has the same one. So a yes can't count for something else that was asked
    /// in the meantime, and a question that comes twice isn't shown twice. Never 0.
    /// </summary>
    private uint NextOffer() => _offers = _offers % ((1 << 24) - 1) + 1;

    /// <summary>The friend's question isn't open any more.</summary>
    private void Settled(bool isYes)
    {
        _answered = _theirs.MatchId;
        _wasYes = isYes;
        _theirs = default;
    }

    // ---------- The lot ----------

    /// <summary>
    /// Before the first match the lot says who may choose: to serve, to receive, or the other end. After that the one who
    /// received first serves first, as long as we go on.
    /// </summary>
    private bool IsLotOpen(in TableMessage offer) =>
        offer.Rules.Mode == PlayMode.Match && offer.KeptMatch == 0 && offer.Rules.First == Side.None && LastFirst == Side.None;

    /// <summary>I am about to ask for a match, and may choose. If not, the friend may, or chance decides.</summary>
    public bool HasWonLot()
    {
        if (_opponent == null || DoesFriendOffer || LastFirst != Side.None)
        {
            return false;
        }
        _hasWonLot ??= _chance.Next(2) == 0;
        return _hasWonLot.Value;
    }

    /// <summary>The friend asks for a match, and may not choose himself. An older version doesn't know that there is a choice.</summary>
    public bool IsMyLot => IsFriendNew && DoesFriendOffer && IsLotOpen(_theirs);

    /// <summary>I have asked for a match, and the friend may choose.</summary>
    public bool IsFriendsLot => IsFriendNew && IsMyOfferOpen && IsLotOpen(_mine);

    /// <summary>Puts a choice into the rules.</summary>
    /// <returns>Where I stand then.</returns>
    public Side Choose(Lot choice, ref MatchRules rules)
    {
        Side end = choice == Lot.OtherEnd ? Sides.Other(End) : End;
        rules.First = choice == Lot.None ? Side.None : choice == Lot.Serve ? end : Sides.Other(end);
        return end;
    }

    // My offer with what the friend's yes says. An older version says nothing.
    private static TableMessage Chosen(TableMessage mine, in TableMessage yes)
    {
        if (yes.Rules.First != Side.None && yes.Side != Side.None)
        {
            mine.Rules.First = yes.Rules.First;
            mine.Side = Sides.Other(yes.Side);
        }
        return mine;
    }

    /// <summary>I press "Yes" or "Not yet", or take back my own question.</summary>
    /// <param name="choice">When the lot is mine.</param>
    public void Answer(bool isYes, double now, Lot choice = Lot.None)
    {
        TableMessage theirs = _theirs;
        if (DoesFriendOffer)
        {
            MatchRules chosen = default;
            Side end = IsMyLot ? Choose(choice, ref chosen) : End;
            Settled(isYes);
            if (isYes && End == Side.A)
            {
                theirs.Rules.First = chosen.First != Side.None ? chosen.First : theirs.Rules.First;
                theirs.Side = chosen.First != Side.None ? Sides.Other(end) : theirs.Side;
                Begin(theirs, now, isTheirs: true);
                return;
            }
            _yes = new TableMessage { Rules = chosen, Side = end };
            SayAnswer(theirs.MatchId);
        }
        else if (IsMyOfferOpen)
        {
            Say(TableKind.No, _mine.MatchId);
            _mine = default;
        }
    }

    private void SayAnswer(uint number)
    {
        if (!_wasYes)
        {
            Say(TableKind.No, number);
            return;
        }
        _messages.Enqueue(new TableMessage
        {
            What = TableKind.Yes, Version = Version, Spot = MySpot, Side = _yes.Side, Rules = _yes.Rules, Help = Help, MatchId = number,
        });
    }

    /// <summary>
    /// The rules for "Play again": the same ones, also when they were the friend's. But if you have changed your settings
    /// since then, you want those. The other one serves first, see Begin.
    /// </summary>
    /// <param name="mineThen">My settings when the last match began.</param>
    public static MatchRules RulesAgain(MatchRules played, in MatchRules mineThen, in MatchRules mineNow)
    {
        bool isSame = mineThen.Serve == mineNow.Serve && mineThen.BestOf == mineNow.BestOf && mineThen.ChangeEnds == mineNow.ChangeEnds;
        MatchRules rules = isSame ? played : mineNow;
        rules.First = Side.None;
        return rules;
    }

    /// <summary>
    /// Both want a new match, or both want the same old one, or both want no match at all. The rules needn't be the same.
    /// </summary>
    private static bool IsSameWish(in TableMessage one, in TableMessage other) =>
        one.Rules.Mode == other.Rules.Mode && one.KeptMatch == other.KeptMatch;

    private void Offered(in TableMessage message, double now)
    {
        if (message.MatchId == _theirs.MatchId)
        {
            return; // Said again. It is on the panel already.
        }
        if (message.MatchId == _answered)
        {
            SayAnswer(_answered); // They haven't heard it.
            return;
        }
        if (IsMyOfferOpen && !IsSameWish(_mine, message))
        {
            // Both asked at once, for different things. Nobody has said yes to anything, so the player at B is asked.
            if (End == Side.A)
            {
                return;
            }
            _mine = default;
        }
        if (!IsMyOfferOpen)
        {
            _theirs = message;
            _theirsAt = now;
            _news.Enqueue(new TalkNews
            {
                Kind = TalkKind.FriendOffers, Who = _opponent.Id, Rules = message.Rules, Help = message.Help, KeptMatch = message.KeptMatch,
            });
            return;
        }
        // Both asked at once for the same, so both have said yes. The player at A begins, with the rules of A.
        TableMessage mine = _mine;
        _mine = default;
        _theirs = message;
        _yes = new TableMessage { Side = End };
        Settled(isYes: true);
        if (End == Side.A)
        {
            Begin(mine, now);
        }
    }

    private void Begin(in TableMessage offer, double now, bool isTheirs = false)
    {
        Side mine = isTheirs ? Sides.Other(offer.Side) : offer.Side;
        MatchRules rules = Clean(offer.Rules);
        if (rules.First == Side.None)
        {
            rules.First = LastFirst != Side.None ? Sides.Other(LastFirst) : _chance.Next(2) == 0 ? Side.A : Side.B;
        }
        var start = new TableMessage
        {
            What = TableKind.Start,
            Version = Version,
            Spot = MySpot,
            Side = mine == Side.None ? Side.A : mine,
            Round = (byte)((_round + 1) & 3),
            Rules = rules,
            Help = Help,
            MatchId = offer.KeptMatch != 0 ? offer.KeptMatch : (uint)_chance.Next(1, 1 << 24),
            KeptMatch = offer.KeptMatch,
        };
        _messages.Enqueue(start);
        Started(start, start.Side, now);
        _start = start;
        _askedAt = now;
    }

    private void Started(in TableMessage start, Side mine, double now)
    {
        _haveSwapped = End != mine;
        End = mine;
        _opponent.End = Sides.Other(mine);
        _matchBefore = _matchId;
        _start = default;
        _matchId = start.MatchId;
        _round = start.Round;
        MatchRules rules = Clean(start.Rules);
        _mine = _theirs = default;
        _cameAt = now;
        HasMatch = true;
        _hasWonLot = null;
        LastFirst = rules.Mode == PlayMode.Match ? rules.First : Side.None;
        _news.Enqueue(new TalkNews
        {
            Kind = TalkKind.Start, Who = _opponent.Id, End = mine, MatchId = start.MatchId, KeptMatch = start.KeptMatch, Round = start.Round,
            Rules = rules, Help = start.Help,
        });
    }

    /// <summary>Comes from another PC, so it can be anything. Both games clean it in the same way.</summary>
    private static MatchRules Clean(MatchRules rules)
    {
        if (rules.Mode != PlayMode.Match)
        {
            return new MatchRules { Mode = PlayMode.Free, BestOf = 1, First = rules.First };
        }
        rules.BestOf = rules.BestOf is 1 or 3 or 5 or 7 ? rules.BestOf : (byte)3;
        rules.Serve = rules.Serve > ServeRules.Strict ? ServeRules.Normal : rules.Serve;
        return rules;
    }

    /// <summary>I play alone now, for example against the computer. The number keeps the ball of the last match away.</summary>
    public byte NextRound() => _round = (byte)((_round + 1) & 3);

    /// <summary>Every frame.</summary>
    /// <param name="isBallDead">Nothing is lost if the game I am playing alone ends now.</param>
    public void Tick(double now, bool isBallDead)
    {
        if (_mine.What != TableKind.None && now - _mineAt > _offerLasts + _lateYes)
        {
            _mine = default;
            _news.Enqueue(new TalkNews { Kind = TalkKind.FriendSaidNo, Who = Opponent });
        }
        if ((IsMyOfferOpen || _start.What != TableKind.None) && now - _askedAt > _askAgain)
        {
            _askedAt = now;
            if (_start.What != TableKind.None)
            {
                _messages.Enqueue(_start); // First, because a start closes every question.
            }
            if (IsMyOfferOpen)
            {
                _messages.Enqueue(_mine);
            }
        }
        if (_theirs.What != TableKind.None && now - _theirsAt > _offerLasts)
        {
            Settled(isYes: false);
        }
        if (_opponent != null && !HasMatch && End == Side.A && (isBallDead || now - _cameAt > _longestRally))
        {
            Begin(new TableMessage { Rules = new MatchRules { Mode = PlayMode.Free, BestOf = 1 }, Side = Side.A }, now);
        }
        if (End != Side.None && !IsStartUnheard && now > _nextHello)
        {
            // Two games that disagree, for whatever reason, find out by this and begin again. And when no match begins with
            // somebody who should be there, he is asked whether he still is.
            _nextHello = now + _sayAgain;
            Say(TableKind.Hello, doesAsk: _asksLater || (HasOpponent && !HasMatch));
            _asksLater = false;
        }
    }
}
