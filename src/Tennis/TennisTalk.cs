using System;
using System.Collections.Generic;

namespace HundoBuddy.Tennis;

internal enum TalkKind : byte
{
    None,
    Start,         // A new match begins: Id, Round, Rules, KeptMatch, and End is where I stand from now on.
    MoveToEnd,     // Somebody was a moment faster: I stand at End now.
    Taken,         // Both ends are taken, so I'm not at the table any more.
    FriendWaits,   // Who took a bat while I'm not at the table.
    FriendCame,    // Who took the other bat.
    FriendLeft,    // Who isn't there any more.
    FriendSaidNo,
    FriendOffers,  // Rules, Help and KeptMatch say what.
}

/// <summary>What the winner of the lot wants before a match. With the other end, the friend serves first.</summary>
internal enum Lot : byte { None, Serve, Receive, OtherEnd }

/// <summary>Something the talk at the table has decided, for the game to carry out.</summary>
internal struct TalkNews
{
    public TalkKind Kind;
    public ushort Who;
    public Side End;
    public uint MatchId, KeptMatch;
    public byte Round;
    public MatchRules Rules;
    public HelpLevel Help;
}

/// <summary>
/// Who stands where, and when a match begins: what the games at one table say to each other before the first ball.
///
/// Each game hears of the others a moment late, so two players can do the same thing at once: take the same bat, press
/// "Play for points", or press "Yes" while the other one takes the question back. Each of these has one answer that both
/// games come to by themselves. Only the player at end A ever starts a match, so there can't be two at once.
///
/// No game objects and no clock, so all of that can be tried out thousands of times. What it wants to be sent lies in
/// TryMessage, and what the game has to do lies in TryNews.
/// </summary>
internal sealed partial class TennisTalk
{
    internal const byte Version = 1;

    // Seconds. The one who asked waits a little longer than the question is shown, so a late "yes" isn't lost.
    private static double _offerLasts = 60, _lateYes = 5;
    private static double _slowest = 3;       // Whatever was said before a match began has arrived by then,
    private static double _slowestEver = 20;  // even if the line was stuck for a while.
    private static double _longestRally = 8;  // The computer leaves then, even if the ball is still in play.
    private static double _sayAgain = 4;      // Whoever is at the table repeats where. More than _slowest.
    private static double _askAgain = 2;      // What waits for an answer is repeated, because one of the two may have got lost.

    private sealed class Friend
    {
        public ushort Id;
        public Side End;
        public bool IsAboard, HasTable, IsOther; // IsOther: another version of these messages.
        public byte Spot;
        public HelpLevel Help;
        public double LooksUntil = double.NegativeInfinity; // He looks on at my game: see TennisTalk.Crowd.cs.
    }

    private readonly List<Friend> _friends = new();
    private readonly Queue<TableMessage> _messages = new();
    private readonly Queue<TalkNews> _news = new();
    private readonly Random _chance;
    private Friend _opponent;
    private TableMessage _mine, _theirs; // The two offers. What is None: not open.
    private TableMessage _start;         // My last one, until the friend says that he plays that match.
    private uint _offers, _answered;     // The number of my last offer, and of the friend's last one that is settled.
    private bool _wasYes;                // What I said to that one.
    private double _cameAt, _mineAt, _askedAt, _theirsAt, _nextHello;
    private byte _round;
    private uint _matchId, _matchBefore;
    private bool _haveSwapped; // This match began with both of us changing places.
    private bool _asksLater;   // Somebody was to be asked while nobody could be told where I stand.
    private bool? _hasWonLot;  // For my next offer. Drawn once, or somebody would ask again until they win.
    private TableMessage _yes; // What I said yes with, in case it got lost.

    public TennisTalk(int seed)
    {
        _chance = new Random(seed);
        _offers = (uint)_chance.Next(1 << 24);
    }

    /// <summary>My number in Nitrox. The lower one was there first.</summary>
    public ushort Me { get; set; }

    /// <summary>Where I stand. None: not at the table.</summary>
    public Side End { get; private set; }

    public HelpLevel Help { get; set; }

    /// <summary>Where the folded table stands, as far as this game sees it.</summary>
    public byte MySpot { get; set; }

    /// <summary>Who served first in the match that is over, so that the other one does in the next. None: by chance.</summary>
    public Side LastFirst { get; set; }

    /// <summary>The friend's HundoBuddy also lets the winner of the lot choose. An older one can only follow my choice.</summary>
    public bool IsFriendNew { get; set; }

    /// <summary>A match with the opponent has begun and hasn't been left.</summary>
    public bool HasMatch { get; private set; }

    public bool HasOpponent => _opponent != null;
    public ushort Opponent => _opponent?.Id ?? 0;
    public HelpLevel FriendsHelp => _opponent?.Help ?? HelpLevel.Off;
    public bool IsMyOfferOpen => _mine.What != TableKind.None;
    public bool DoesFriendOffer => _theirs.What != TableKind.None;

    public bool TryMessage(out TableMessage message) => TryTake(_messages, out message);

    public bool TryNews(out TalkNews news) => TryTake(_news, out news);

    private static bool TryTake<T>(Queue<T> from, out T thing)
    {
        bool any = from.Count > 0;
        thing = any ? from.Dequeue() : default;
        return any;
    }

    // ---------- Who is there ----------

    /// <summary>The players of the session, a few times a second. Whoever is missing has left.</summary>
    public void Keep(List<ushort> players)
    {
        for (int i = _friends.Count - 1; i >= 0; i--)
        {
            if (!players.Contains(_friends[i].Id))
            {
                Friend gone = _friends[i];
                _friends.RemoveAt(i);
                Lost(gone);
            }
        }
    }

    /// <summary>Whether this player is in the same ship as I am. Somebody at the table of another ship isn't at mine.</summary>
    public void SetAboard(ushort id, bool isAboard, double now)
    {
        Friend friend = Find(id);
        if (friend == null || friend.IsAboard == isAboard)
        {
            return;
        }
        friend.IsAboard = isAboard;
        if (!isAboard)
        {
            Lost(friend);
        }
        else if (End != Side.None && friend.End == End)
        {
            Settle(friend); // They were there all the time, and have said so to deaf ears.
        }
        LookForOpponent(now);
    }

    /// <summary>Whether this player is known to have a table. A friend with the setting off never says so.</summary>
    public bool HasTable(ushort id) => Find(id)?.HasTable == true;

    /// <summary>Whether this player's HundoBuddy speaks another language at the table.</summary>
    public bool IsOther(ushort id) => Find(id)?.IsOther == true;

    /// <summary>Somebody else in this ship stands at the table.</summary>
    public bool IsFriendAtTable => At(Side.A) != null || At(Side.B) != null;

    /// <summary>The same, by their numbers in Nitrox.</summary>
    public void FriendsAtTable(List<ushort> ids)
    {
        if (At(Side.A) is Friend a)
        {
            ids.Add(a.Id);
        }
        if (At(Side.B) is Friend b)
        {
            ids.Add(b.Id);
        }
    }

    /// <summary>Where the folded table stands. Whoever was in the session first decides.</summary>
    public byte Spot
    {
        get
        {
            ushort first = Me;
            byte spot = MySpot;
            foreach (Friend friend in _friends)
            {
                if (IsHere(friend) && friend.Id < first)
                {
                    first = friend.Id;
                    spot = friend.Spot;
                }
            }
            return spot;
        }
    }

    private static bool IsHere(Friend friend) => friend.IsAboard && friend.HasTable && !friend.IsOther;

    private Friend Find(ushort id)
    {
        foreach (Friend friend in _friends)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }
        return null;
    }

    /// <summary>Whoever stands at this end. With two of them, the one who counts.</summary>
    private Friend At(Side end)
    {
        Friend best = null;
        foreach (Friend friend in _friends)
        {
            if (IsHere(friend) && friend.End == end && end != Side.None && (best == null || friend.Id < best.Id))
            {
                best = friend;
            }
        }
        return best;
    }

    // ---------- Coming and going ----------

    /// <summary>Where I would stand. None: both ends are taken.</summary>
    public Side FreeEnd => End != Side.None ? End : At(Side.A) == null ? Side.A : At(Side.B) == null ? Side.B : Side.None;

    /// <summary>I take a bat. False when both ends are taken.</summary>
    public bool Join(double now)
    {
        if (End != Side.None)
        {
            return true;
        }
        Side end = FreeEnd;
        if (end == Side.None)
        {
            return false;
        }
        End = end;
        Say(TableKind.Join);
        LookForOpponent(now);
        return true;
    }

    /// <summary>I hang up the bat. Safe to call at any time.</summary>
    public void Leave()
    {
        if (End == Side.None)
        {
            return;
        }
        End = Side.None;
        Forget();
        Say(TableKind.Leave);
    }

    /// <summary>The session is over: nobody is there, and nothing has to be sent.</summary>
    public void Clear()
    {
        _friends.Clear();
        _messages.Clear();
        _news.Clear();
        End = Side.None;
        Forget();
    }

    /// <summary>"I have a table", with all that others have to know.</summary>
    /// <param name="doesAsk">The others shall say the same.</param>
    public void SayHello(bool doesAsk)
    {
        if (IsStartUnheard)
        {
            _asksLater |= doesAsk;
            return;
        }
        Say(TableKind.Hello, doesAsk);
    }

    /// <summary>
    /// We two change places for this match, and the friend hasn't said yet that he knows. If the start got lost and he heard
    /// that I stand at his end now, he would think that I had taken his place. So until then only the start is said, again
    /// and again.
    /// </summary>
    private bool IsStartUnheard => _haveSwapped && _start.What != TableKind.None;

    /// <summary>"I have no table any more", because I have switched it off.</summary>
    public void SayGone() => Say(TableKind.Gone);

    private void Say(TableKind what, bool doesAsk = false) => Say(what, HasMatch ? _matchId : 0, doesAsk);

    /// <param name="number">Of a match, or of the question that this answers.</param>
    private void Say(TableKind what, uint number, bool doesAsk = false) => _messages.Enqueue(new TableMessage
    {
        What = what,
        Version = Version,
        Spot = MySpot,
        Side = End,
        DoesAsk = doesAsk,
        Help = Help,
        MatchId = number,
    });

    private void Forget()
    {
        _opponent = null;
        HasMatch = false;
        _haveSwapped = false;
        LastFirst = Side.None;
        _hasWonLot = null;
        _mine = _theirs = _start = default;
        _answered = 0;
    }

    private void Lost(Friend friend)
    {
        if (ReferenceEquals(friend, _opponent))
        {
            Forget();
            _news.Enqueue(new TalkNews { Kind = TalkKind.FriendLeft, Who = friend.Id });
        }
    }

    private void LookForOpponent(double now)
    {
        if (End == Side.None || _opponent != null)
        {
            return;
        }
        _opponent = At(Sides.Other(End));
        if (_opponent != null)
        {
            HasMatch = false;
            LastFirst = Side.None;
            _cameAt = now;
            _news.Enqueue(new TalkNews { Kind = TalkKind.FriendCame, Who = _opponent.Id });
        }
    }

    // ---------- Two at the same end ----------

    /// <summary>
    /// Both think they have this end, and the lower number keeps it. Nothing else may count, such as who is in a match
    /// already: that changes while the messages are on their way, and then two players make way for each other. Whoever
    /// comes later can't claim an end at all, because they see that it is taken.
    /// </summary>
    private void Settle(Friend friend)
    {
        if (friend.Id > Me)
        {
            friend.End = Side.None; // Until they say where they went.
            SayHello(false);
            return;
        }
        Side other = Sides.Other(End);
        if (At(other) is Friend third && !ReferenceEquals(third, friend))
        {
            End = Side.None;
            Forget();
            Say(TableKind.Leave);
            _news.Enqueue(new TalkNews { Kind = TalkKind.Taken });
            return;
        }
        End = other;
        Forget();
        Say(TableKind.Join);
        _news.Enqueue(new TalkNews { Kind = TalkKind.MoveToEnd, End = End });
    }
}
