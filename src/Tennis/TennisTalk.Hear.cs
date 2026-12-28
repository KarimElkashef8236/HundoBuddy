namespace HundoBuddy.Tennis;

/// <summary>What the others say, and what follows from it.</summary>
internal sealed partial class TennisTalk
{
    // ---------- What the others say ----------

    /// <summary>
    /// While my table is switched off I listen to nobody. But whoever still counts on me has to hear that it is gone, or he
    /// waits for ever when my word for it got lost.
    /// </summary>
    public void HearWhileOff(in TableMessage message)
    {
        if (message.DoesAsk || message.MatchId != 0)
        {
            SayGone();
        }
    }

    public void Hear(ushort sender, in TableMessage message, bool isAboard, double now)
    {
        Friend friend = Find(sender);
        if (friend == null)
        {
            _friends.Add(friend = new Friend { Id = sender });
        }
        if (message.What is TableKind.Hello or TableKind.Join)
        {
            friend.IsOther = message.Version != Version;
        }
        if (friend.IsOther)
        {
            Lost(friend);
            return;
        }
        friend.IsAboard = isAboard;
        if (message.What == TableKind.LooksOn)
        {
            LooksOn(friend, message, now);
            return;
        }
        friend.Help = message.Help; // Each message has it. It may have been changed since the last "hello".
        switch (message.What)
        {
            case TableKind.Hello:
            case TableKind.Join:
                Placed(friend, message, now);
                break;
            case TableKind.Leave:
            case TableKind.Gone:
                friend.HasTable &= message.What != TableKind.Gone;
                friend.End = Side.None;
                Lost(friend);
                LookForOpponent(now);
                break;
            case TableKind.Offer when ReferenceEquals(friend, _opponent):
                Offered(message, now);
                break;
            case TableKind.No when ReferenceEquals(friend, _opponent) && IsMyOfferOpen && message.MatchId == _mine.MatchId:
                _mine = default;
                _news.Enqueue(new TalkNews { Kind = TalkKind.FriendSaidNo, Who = sender });
                break;
            case TableKind.No when ReferenceEquals(friend, _opponent) && DoesFriendOffer && message.MatchId == _theirs.MatchId:
                Settled(isYes: false); // Taken back.
                break;
            case TableKind.Start when End == Side.None:
                Say(TableKind.Hello); // He hasn't heard that I left.
                break;
            case TableKind.Yes when ReferenceEquals(friend, _opponent) && End == Side.A && IsMyOfferOpen && message.MatchId == _mine.MatchId:
                Begin(IsLotOpen(_mine) ? Chosen(_mine, message) : _mine, now);
                break;
            case TableKind.Start when ReferenceEquals(friend, _opponent) && HasMatch && message.MatchId == _matchId && message.Round == _round:
                Say(TableKind.Hello); // It came twice, or they haven't heard that I have it.
                break;
            case TableKind.Start when ReferenceEquals(friend, _opponent) && End == Side.B:
                Started(message, Sides.Other(message.Side == Side.None ? Side.A : message.Side), now);
                Say(TableKind.Hello);
                break;
        }
    }

    private void Placed(Friend friend, in TableMessage message, double now)
    {
        bool isHello = message.What == TableKind.Hello, isOpponent = ReferenceEquals(friend, _opponent);
        friend.HasTable = true;
        friend.Spot = message.Spot;
        bool isBefore = message.MatchId != 0 && message.MatchId == _matchBefore;
        if (isOpponent && (message.MatchId == _matchId || (_haveSwapped && message.Side == Sides.Other(End))))
        {
            // He has heard of the match. Or his game started anew and he took that end by himself: then he waits for me.
            _nextHello = IsStartUnheard ? now : _nextHello; // Now everybody may hear where I stand.
            _start = default;
        }
        bool isOld = isOpponent && HasMatch && message.MatchId != _matchId
            && now - _cameAt < (isBefore || _start.What != TableKind.None ? _slowestEver : _slowest);
        if (isOld && _haveSwapped && message.Side == End)
        {
            return; // Sent before they heard that we have changed places. They aren't here any more.
        }
        if (friend.End != message.Side)
        {
            friend.End = message.Side;
            Lost(friend);
        }
        if (IsHere(friend) && End != Side.None && friend.End == End)
        {
            Settle(friend);
        }
        else if (!isHello && End == Side.None && IsHere(friend) && friend.End != Side.None)
        {
            _news.Enqueue(new TalkNews { Kind = TalkKind.FriendWaits, Who = friend.Id });
        }
        LookForOpponent(now);
        if (HasMatch && !isOld && ReferenceEquals(friend, _opponent) && message.MatchId != _matchId)
        {
            HasMatch = false; // One of us has lost something: his game started anew, for example. So begin again.
            _cameAt = now;
            _nextHello = now;
        }
        if (message.DoesAsk || (End == Side.None && message.MatchId != 0))
        {
            SayHello(false); // Whoever plays has to hear that I have left, even if my goodbye got lost.
        }
    }
}
