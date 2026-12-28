using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

internal enum PoolTalkKind : byte
{
    None,
    /// <summary>A friend stands at the pool table and I don't.</summary>
    FriendWaits,
    FriendCame, FriendLeft, FriendOffers, FriendSaidNo,
    /// <summary>A match begins, with <see cref="PoolTalkNews.Rules"/>.</summary>
    Start,
    /// <summary>He wants to play the other game, and he has agreed to it.</summary>
    FriendWantsSwitch, SwitchAgreed,
    /// <summary>Both cues were taken in the same moment, and his PC was first.</summary>
    Taken,
    /// <summary>He was a moment faster and stands where I was put, so I go to <see cref="PoolTalkNews.End"/>: A is the table's head.</summary>
    MoveToEnd,
}

internal struct PoolTalkNews
{
    public PoolTalkKind Kind;
    public ushort Who;
    /// <summary>With <see cref="PoolTalkKind.Start"/>: my side of that match. In one that goes on it can be another than at the wall.</summary>
    public Side End;
    public byte Number;
    public PoolRules Rules;
    public Side First;
    public HallKind To;
    /// <summary>
    /// Not 0: an old match goes on, see <see cref="PoolMatch.Kept"/>. Whoever hasn't kept it makes a new one with the same
    /// rules and calls <see cref="PoolMatch.JoinLate"/>.
    /// </summary>
    public uint Kept;
}

/// <summary>
/// Who has a cue, and how a match with a friend begins. The same way as at the tennis table: the one with the lower
/// number in Nitrox decides when two things happen at once, and everything is said again until it was heard. Side A is
/// whoever took a cue first.
///
/// Pure. The conductor carries messages out and in.
/// </summary>
internal sealed partial class PoolTalk
{
    // Seconds. The one who asked waits a little longer than the question is shown, so a late "yes" isn't lost.
    private static double _offerLasts = 60, _lateYes = 5;
    /// <summary>Whatever was said before a match began has arrived by then, even if the line was stuck for a while.</summary>
    private static double _slowest = 3, _slowestEver = 20;
    private static double _askAgain = 1, _sayAgain = 3;
    /// <summary>Whoever has a cue says so every few seconds. When that stops, his goodbye got lost.</summary>
    private static double _silentFor = 13;
    /// <summary>Whoever looks on says so every three seconds. After so long without a word he is taken to be gone.</summary>
    private static double _looksFor = 8;
    /// <summary>So long somebody who has just been put at the table may still be seen where he was before.</summary>
    private static double _bodyLate = 1;

    private sealed class Friend
    {
        public ushort Id;
        public Side End, Place; // Place: see PoolTalk.Place.
        public bool IsAboard, HasTable, IsOther; // IsOther: another version of these messages.
        public PoolHelp Help;
        public PoolRules Rules;
        public uint Kept;
        public byte LastStart; // The number of the last match that began with him, and when.
        public double StartedAt, HeardAt, JoinedAt = double.NegativeInfinity;
        public double LookedAt = double.NegativeInfinity; // When he said last that he looks at my balls, and what he has of them.
        public byte Seen;
        public uint SeenKept;
    }

    private readonly List<Friend> _friends = new();
    private readonly Queue<PoolTableMessage> _messages = new();
    private readonly Queue<PoolTalkNews> _news = new();
    private Friend _opponent;
    private double _cameAt, _nextHello;

    public PoolTalk(int seed)
    {
        var chance = new Random(seed);
        _offers = (byte)chance.Next(256);
        _number = (byte)chance.Next(256);
    }

    public ushort Me { get; set; }

    public PoolHelp Help { get; set; }

    /// <summary>Of a match that waits in memory after an alarm, or 0. The friend hears it, see <see cref="FriendsKept"/>.</summary>
    public uint Kept { get; set; }

    /// <summary>My side. None: I have no cue.</summary>
    public Side End { get; private set; }

    /// <summary>The cue that I would take. None: both are taken.</summary>
    public Side FreeEnd => End != Side.None ? End : At(Side.A) == null ? Side.A : At(Side.B) == null ? Side.B : Side.None;

    /// <summary>
    /// The end of the table where I stand: A is its head, B its foot, None is anywhere else. It has nothing to do with my
    /// side in the match, because everybody walks round the table. The others hear it every few seconds.
    /// </summary>
    public Side Place { get; set; }

    /// <summary>Where I am put when I come: the first one at the head, the second one at the foot, but not where somebody stands.</summary>
    /// <param name="isSeenAtHead">Somebody's body stands there, with a cue or without. That is newer than what was said, so it counts for more.</param>
    public Side FreePlace(bool isSeenAtHead = false, bool isSeenAtFoot = false)
    {
        int head = (isSeenAtHead ? 2 : 0) + (IsSomebodyAt(Side.A) ? 1 : 0), foot = (isSeenAtFoot ? 2 : 0) + (IsSomebodyAt(Side.B) ? 1 : 0);
        return head < foot ? Side.A : head > foot || FreeEnd == Side.B ? Side.B : Side.A;
    }

    /// <summary>
    /// He has said just now at which end he was put. His body comes with other messages, which may be later, so this once
    /// what he said is newer than what is seen of him.
    /// </summary>
    public bool HasJustCome(ushort player, double now) =>
        Find(player) is Friend friend && IsHere(friend) && friend.End != Side.None && friend.Place != Side.None && now - friend.JoinedAt < _bodyLate;

    private bool IsSomebodyAt(Side place)
    {
        foreach (Friend friend in _friends)
        {
            if (IsHere(friend) && friend.End != Side.None && friend.Place == place)
            {
                return true;
            }
        }
        return false;
    }

    public bool HasOpponent => _opponent != null;

    public ushort Opponent => _opponent?.Id ?? 0;

    public PoolHelp FriendsHelp => _opponent?.Help ?? default;

    /// <summary>The same as mine: nothing was played since, so the match can go on just as it lies.</summary>
    public uint FriendsKept => _opponent?.Kept ?? 0;

    /// <summary>Somebody else in this ship has a cue in the hand.</summary>
    public bool IsFriendAtTable => At(Side.A) != null || At(Side.B) != null;

    /// <summary>Seconds since the opponent has said anything. Somebody with a cue does so every few seconds.</summary>
    public double Quiet(double now) => _opponent == null ? double.PositiveInfinity : now - _opponent.HeardAt;

    /// <summary>Those who have a cue in this ship, for whoever has to know who plays what. They are added to the list.</summary>
    public void FriendsAtTable(List<ushort> into)
    {
        foreach (Friend friend in _friends)
        {
            if (IsHere(friend) && friend.End != Side.None)
            {
                into.Add(friend.Id);
            }
        }
    }

    /// <summary>What the friends at the table play, for somebody who only looks on.</summary>
    public PoolRules FriendsRules => (At(Side.A) ?? At(Side.B))?.Rules ?? default;

    /// <summary>His own, also while I only look on.</summary>
    public PoolHelp HelpOf(ushort player) => Find(player)?.Help ?? default;

    /// <summary>Whom I see when I look on: the same one as before while he is there, else whoever took a cue first.</summary>
    public bool TryPlayer(ushort before, out ushort player, out Side end)
    {
        Friend a = At(Side.A), b = At(Side.B), seen = b != null && (a == null || b.Id == before) ? b : a;
        player = seen?.Id ?? 0;
        end = seen?.End ?? Side.None;
        return seen != null;
    }

    /// <summary>Which cue this player has. None: not in my ship, or none.</summary>
    public Side EndOf(ushort player) => Find(player) is Friend friend && IsHere(friend) ? friend.End : Side.None;

    /// <summary>Whoever has the other cue at this player's table. Null: nobody.</summary>
    public ushort? PlayerBeside(ushort player)
    {
        Friend a = At(Side.A), other = a != null && a.Id != player ? a : At(Side.B);
        return other != null && other.Id != player ? other.Id : null;
    }

    /// <summary>I have no cue and look at his balls. Said every few seconds, and when I have something new.</summary>
    /// <param name="number">Of the match as I have it, or 0.</param>
    public void SayLooksOn(Side end, byte number, uint kept) => _messages.Enqueue(new PoolTableMessage
    {
        Word = PoolTableWord.LooksOn, Version = PoolCodec.Version, Number = number, Side = end, Help = Help, Kept = kept, Rules = Rules,
    });

    /// <summary>Somebody in this ship looks at my balls and has no cue.</summary>
    public bool HasOnlooker(double now)
    {
        foreach (Friend friend in _friends)
        {
            if (LooksOn(friend, now))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>One of them hasn't said yet that he has this match just as it is.</summary>
    public bool DoesOnlookerLack(byte number, uint kept, double now)
    {
        foreach (Friend friend in _friends)
        {
            if (LooksOn(friend, now) && (friend.Seen != number || friend.SeenKept != kept))
            {
                return true;
            }
        }
        return false;
    }

    private bool LooksOn(Friend friend, double now) =>
        End != Side.None && friend.End == Side.None && friend.IsAboard && !friend.IsOther && now - friend.LookedAt < _looksFor;

    /// <summary>What I play. Everybody aboard sees the right table by it.</summary>
    public PoolRules Rules { get; set; }

    /// <summary>He has said that he knows the pool table. Somebody with an older version never says so.</summary>
    public bool KnowsPool(ushort player) => Find(player) is Friend { HasTable: true, IsOther: false };

    /// <summary>His pool table speaks another language, because one of us has an older HundoBuddy.</summary>
    public bool IsOther(ushort player) => Find(player)?.IsOther == true;

    public bool TryMessage(out PoolTableMessage message) => TryTake(_messages, out message);

    public bool TryNews(out PoolTalkNews news) => TryTake(_news, out news);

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
    public void SetAboard(ushort player, bool isAboard, double now)
    {
        Friend friend = Find(player);
        if (friend == null || friend.IsAboard == isAboard)
        {
            return;
        }
        friend.IsAboard = isAboard;
        if (!isAboard)
        {
            Lost(friend);
        }
        else if (IsHere(friend) && End != Side.None && friend.End == End)
        {
            Settle(friend);
        }
        LookForOpponent(now);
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

    /// <summary>Whoever has this cue. With two of them, the one who counts.</summary>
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

    /// <summary>"I have a pool table", with all that others have to know.</summary>
    /// <param name="doesAsk">The others shall say the same.</param>
    public void SayHello(bool doesAsk) => Say(PoolTableWord.Hello, _match, doesAsk);

    /// <summary>I have switched it off.</summary>
    public void SayGone() => Say(PoolTableWord.Gone, 0);

    /// <summary>I take a cue. False when both are taken.</summary>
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
        Place = Place == Side.None ? FreePlace() : Place;
        End = end;
        Say(PoolTableWord.Join, 0, doesAsk: true);
        _nextHello = now + _askAgain; // Once more soon, in case it got lost.
        LookForOpponent(now);
        return true;
    }

    /// <summary>I hang it up. Safe to call at any time.</summary>
    public void Leave()
    {
        Place = Side.None;
        if (End == Side.None)
        {
            return;
        }
        if (DoesFriendOffer)
        {
            Answer(false, 0); // Whoever goes has said no.
        }
        End = Side.None;
        Forget();
        _mine = default;
        Say(PoolTableWord.Leave, 0);
    }

    /// <summary>The session is over: nobody is there, and nothing has to be sent.</summary>
    public void Clear()
    {
        _friends.Clear();
        _messages.Clear();
        _news.Clear();
        End = Place = Side.None;
        Forget();
        _mine = default;
        _answered = 0;
    }

    /// <param name="number">Of a match, or of the question that this answers.</param>
    private void Say(PoolTableWord word, byte number, bool doesAsk = false) => _messages.Enqueue(new PoolTableMessage
    {
        Word = word, Version = PoolCodec.Version, Number = number, Side = End, First = End == Side.None ? Side.None : Place, DoesAsk = doesAsk,
        Help = Help, Kept = Kept, Rules = Rules,
    });

    private void Forget()
    {
        _opponent = null;
        _match = _matchBefore = 0;
        _theirs = _start = default;
        if (_mine.Word != PoolTableWord.Switch)
        {
            _mine = default; // Else he may have said yes and gone to the other game already. When I ask again, I hear it.
        }
    }

    private void Lost(Friend friend)
    {
        if (ReferenceEquals(friend, _opponent))
        {
            Forget();
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.FriendLeft, Who = friend.Id });
        }
        else if (_theirsFrom == friend.Id)
        {
            _theirs = default;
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
            _cameAt = now;
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.FriendCame, Who = _opponent.Id });
        }
    }

    /// <summary>
    /// Both think they have this cue, and the lower number keeps it. Nothing else may count: that changes while the messages
    /// are on their way, and then two players make way for each other.
    /// </summary>
    private void Settle(Friend friend)
    {
        if (friend.Id > Me)
        {
            friend.End = Side.None; // Until he says where he went.
            SayHello(false);
            return;
        }
        Side other = Sides.Other(End);
        Forget();
        if (At(other) is Friend third && !ReferenceEquals(third, friend))
        {
            End = Side.None;
            Say(PoolTableWord.Leave, 0);
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.Taken, Who = friend.Id });
            return;
        }
        End = other;
        if (Place != Side.None && Place == friend.Place)
        {
            Place = Sides.Other(Place); // Both were put there, one inside the other. Whoever has walked away since stays where he is.
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.MoveToEnd, Who = friend.Id, End = Place });
        }
        Say(PoolTableWord.Join, 0);
    }

    // ---------- What the others say ----------

    public void Hear(ushort sender, in PoolTableMessage message, bool isAboard, double now)
    {
        Friend friend = Find(sender);
        if (friend == null)
        {
            _friends.Add(friend = new Friend { Id = sender });
        }
        friend.IsOther = message.Version != PoolCodec.Version;
        if (friend.IsOther)
        {
            Lost(friend);
            return;
        }
        friend.IsAboard = isAboard;
        friend.Help = message.Help;
        // Whoever looks on has no cue. If I believe that he has one, his goodbye got lost, and this is no word from a player.
        friend.HeardAt = message.Word == PoolTableWord.LooksOn && friend.End != Side.None ? friend.HeardAt : now;
        switch (message.Word)
        {
            case PoolTableWord.Hello:
            case PoolTableWord.Join:
                friend.Kept = message.Kept;
                friend.Place = message.First;
                friend.JoinedAt = message.Word == PoolTableWord.Join ? now : friend.JoinedAt;
                friend.Rules = PoolCodec.IsSane(message.Rules) ? message.Rules : PoolRules.Usual(PoolGame.EightBall);
                Placed(friend, message, now);
                break;
            case PoolTableWord.Leave:
            case PoolTableWord.Gone:
                friend.HasTable = message.Word != PoolTableWord.Gone;
                friend.End = Side.None;
                Lost(friend);
                LookForOpponent(now);
                break;
            case PoolTableWord.LooksOn:
                friend.LookedAt = message.Side == End ? now : double.NegativeInfinity;
                friend.Seen = message.Number;
                friend.SeenKept = message.Kept;
                break;
            case PoolTableWord.Offer when ReferenceEquals(friend, _opponent):
            case PoolTableWord.Switch when friend.HasTable && isAboard:
                Offered(friend, message, now);
                break;
            case PoolTableWord.Yes or PoolTableWord.No:
                Answered(friend, message, now);
                break;
            case PoolTableWord.Start when End == Side.None:
                SayHello(false); // He hasn't heard that I left.
                break;
            case PoolTableWord.Start when ReferenceEquals(friend, _opponent) && friend.Id < Me:
                HearStart(friend, message, now);
                break;
        }
    }

    private void Placed(Friend friend, in PoolTableMessage message, double now)
    {
        friend.HasTable = true;
        bool isOpponent = ReferenceEquals(friend, _opponent), isOtherMatch = isOpponent && _match != 0 && message.Number != _match;
        if (isOpponent && message.Number == _match)
        {
            _start = default; // He has heard of the match.
        }
        // Sent before he heard of it. That was over long ago.
        bool isOld = isOtherMatch && now - _cameAt < (message.Number == _matchBefore || _start.Word != PoolTableWord.None ? _slowestEver : _slowest);
        if (friend.End != message.Side)
        {
            friend.End = message.Side;
            Lost(friend);
        }
        else if (isOtherMatch && !isOld)
        {
            Lost(friend); // His game has started anew, for example. So he has come back.
        }
        if (IsHere(friend) && End != Side.None && friend.End == End)
        {
            Settle(friend);
        }
        else if (message.Word == PoolTableWord.Join && End == Side.None && IsHere(friend) && friend.End != Side.None)
        {
            _news.Enqueue(new PoolTalkNews { Kind = PoolTalkKind.FriendWaits, Who = friend.Id });
        }
        LookForOpponent(now);
        if (message.DoesAsk || (End == Side.None && message.Number != 0))
        {
            SayHello(false); // Whoever plays has to hear that I have left, even if my goodbye got lost.
        }
    }
}
