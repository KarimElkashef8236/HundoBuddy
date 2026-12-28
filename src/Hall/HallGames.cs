using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddy.Halls;

/// <summary>
/// Which game is played in the ship. There is one hall, so there is one game at a time: whoever takes a bat gets the
/// table tennis, whoever takes a cue the pool, and the second one joins the game that runs, whatever he takes.
/// Whoever only looks on plays nothing: see HallWatcher.
/// </summary>
internal static class HallGames
{
    private const double LookEvery = 1, RestFor = 5; // Seconds.

    private static readonly List<ushort> Ids = new();
    private static double _nextLook;

    /// <summary>The two conductors, by <see cref="HallKind"/>. Set while they register.</summary>
    internal static Action<int> TakeBat, TakeCue;

    /// <summary>Ends a game on this PC and starts it, without the wall and in one blink. Set by the conductors as well.</summary>
    internal static Action LeaveTennis, LeavePool;

    /// <summary>Somebody plays it in this ship: I, or a friend.</summary>
    internal static Func<bool> IsTennisOn, IsPoolOn;

    /// <summary>The friends who play it in this ship, by their numbers in Nitrox. They are added to the list.</summary>
    internal static Action<List<ushort>> FriendsAtTennis, FriendsAtPool;

    /// <summary>
    /// Whether this friend's HundoBuddy has the pool. An older one stays at the tennis table, and then two games in one
    /// ship are nobody's mistake. Set by the conductor of the pool.
    /// </summary>
    internal static Func<ushort, bool> KnowsPool;

    /// <summary>
    /// Asks the friend who plays with me whether he wants the other game. False: nobody has to be asked. When he says yes,
    /// both conductors call <see cref="Switch"/>. Set by the conductor of the pool, whose messages have the word for it.
    /// </summary>
    internal static Func<HallKind, bool> AskFriend;

    /// <summary>
    /// The other way round: the friend at my table of table tennis wants to play pool, and I haven't answered yet. Set by the
    /// conductor of the pool as well. The other one says how a line gets on its board.
    /// </summary>
    internal static Func<bool> IsAsked;
    internal static Action<bool> Answer;
    internal static Action<string> SayAtTennis;

    /// <summary>The game of a friend at which I could look. Set by the conductors as well.</summary>
    internal delegate bool LooksAt(out SeenHall seen);
    internal static LooksAt SeenTennis, SeenPool;

    /// <summary>"Play me", from whoever looks on to whoever plays.</summary>
    internal static readonly StepIn Asks = new(Environment.TickCount);

    // What the game itself has to say. Other answers for the tests.
    internal static Func<HallKind> AskMine = () => !TennisStand.IsHeld || HallWatcher.Kind != HallKind.None ? HallKind.None
        : TennisStand.HasGuest ? HallKind.Pool : HallKind.Tennis;
    internal static Func<bool> AskWindow = () => TennisStand.HasOpenWindow; // Then there is no way to another table, only out of this one.
    internal static Func<int> AskMe = () => NitroxBridge.InSession(out ushort me) ? me : -1;
    internal static Action ClearHall = HallRoom.Clear;
    internal static Action<string> Say = said => GameMessages.Show(said);

    /// <summary>There is a pool on this PC, and it works.</summary>
    public static bool HasPool => TakeCue != null;

    /// <summary>The same for the table tennis.</summary>
    public static bool HasTennis => TakeBat != null;

    /// <summary>What I play myself.</summary>
    public static HallKind Mine => AskMine();

    /// <summary>The game that runs in this ship. Mine, when a friend who has no pool plays the other one.</summary>
    public static HallKind Running => Mine != HallKind.None ? Mine : IsOn(HallKind.Tennis) ? HallKind.Tennis
        : IsOn(HallKind.Pool) ? HallKind.Pool : HallKind.None;

    /// <summary>
    /// In the middle of <see cref="Switch"/>. The hall stays as it is while the one conductor puts his things away and the
    /// other one gets his out, so you only see that there is another table.
    /// </summary>
    internal static bool IsSwitching { get; private set; }

    /// <summary>Called by the plugin. The conductors say in their own Register what they can do.</summary>
    public static void Register()
    {
        _nextLook = 0;
        TennisWire.OnStepIn = (sender, message) => Asks.Hear(sender, message, (ushort)Math.Max(0, AskMe()), Mine, TennisHub.Now);
    }

    private static bool IsOn(HallKind kind) => (kind == HallKind.Pool ? IsPoolOn : IsTennisOn)?.Invoke() == true;

    /// <summary>A hand has closed around something on the games wall.</summary>
    /// <param name="hand">0 is the left one.</param>
    public static void Took(HallKind kind, int hand)
    {
        if (kind == HallKind.None || Mine != HallKind.None)
        {
            return;
        }
        // When both games run, somebody has an older HundoBuddy, and then you may choose whom you join.
        Start(IsOn(kind) ? kind : HallRules.Joins(Running, kind), kind, hand);
    }

    /// <param name="instead">When the first one doesn't work on this PC.</param>
    private static void Start(HallKind kind, HallKind instead, int hand)
    {
        Action<int> take = TakeFor(kind) ?? TakeFor(instead);
        if (take != null && ReferenceEquals(take, TakeCue))
        {
            HallHands.IsCueLeft = hand == 0;
        }
        take?.Invoke(hand);
    }

    private static Action<int> TakeFor(HallKind kind) => kind == HallKind.Pool ? TakeCue : kind == HallKind.Tennis ? TakeBat : null;

    /// <summary>The button on the panel: to the other game at once, or after the friend at the table has said yes.</summary>
    /// <returns>True when he has to agree first.</returns>
    public static bool Want(HallKind to)
    {
        if (TakeFor(to) == null || to == Mine)
        {
            return false;
        }
        bool isAsked = AskFriend?.Invoke(to) ?? Lowest(Mine, mustKnow: false) >= 0; // Nobody is left alone at a table without a word.
        if (!isAsked)
        {
            Switch(to);
        }
        return isAsked;
    }

    /// <summary>A friend at the table tennis has the pool as well, so he can come along.</summary>
    public static bool CanFriendCome => KnowsPool != null && Lowest(HallKind.Tennis, mustKnow: true) >= 0;

    /// <summary>From one game to the other, with the hand that has the bat or the cue. The conductors have asked the friend before.</summary>
    public static void Switch(HallKind to)
    {
        HallKind from = Mine;
        if (from == HallKind.None || from == to || TakeFor(to) == null || IsSwitching || AskWindow())
        {
            return;
        }
        _nextLook = TennisHub.Now + RestFor; // Until everybody has heard of it, a friend still counts as somebody at the other table.
        int hand = TennisHands.IsLeft ? 0 : 1; // The same for both games.
        IsSwitching = true;
        try
        {
            (from == HallKind.Pool ? LeavePool : LeaveTennis)?.Invoke();
            Start(to, to, hand);
        }
        finally
        {
            IsSwitching = false;
            if (Mine != to)
            {
                ClearHall(); // It didn't work. Nobody may be left in a hall that nobody looks after.
            }
        }
    }

    /// <summary>Every frame: two friends who took a bat and a cue in the same moment end up at the same table.</summary>
    public static void Tick()
    {
        double now = TennisHub.Now;
        Look(now);
        HallWatcher.Tick(now);
        WatchKey.Tick(UnityEngine.Time.unscaledTime);
        ChangeOver(now);
        HallAside.Tick(Mine, now);
    }

    // ---------- Looking on ----------

    /// <summary>There is a game of a friend that I can see.</summary>
    public static bool TrySee(HallKind kind, out SeenHall seen)
    {
        seen = default;
        return (kind == HallKind.Pool ? SeenPool : kind == HallKind.Tennis ? SeenTennis : null)?.Invoke(out seen) == true;
    }

    /// <summary>What a friend plays in this ship while I play nothing, and one of those who do.</summary>
    public static HallKind TheirGame(out ushort player)
    {
        player = 0;
        HallKind kind = Mine != HallKind.None ? HallKind.None : Running;
        int lowest = kind == HallKind.None ? -1 : Lowest(kind, mustKnow: false);
        if (lowest < 0)
        {
            return HallKind.None;
        }
        player = (ushort)lowest;
        return kind;
    }

    internal static string WordFor(HallKind kind) => kind == HallKind.Pool ? "pool" : "table tennis";

    /// <summary>What my "Play me" has led to. With a yes I go over to the table without leaving the hall.</summary>
    private static void ChangeOver(double now)
    {
        Asks.Tick(now);
        while (Asks.TryMessage(out TableMessage message))
        {
            TennisWire.SendTable(message);
        }
        StepNews news = Asks.TakeNews();
        if (news != StepNews.Yes)
        {
            HallWatcher.Answered(news, now);
            return;
        }
        HallKind to = HallWatcher.Kind;
        if (to == HallKind.None || to != Asks.Wants)
        {
            return; // I have gone meanwhile. The other place stays free, and he plays on.
        }
        if (AskWindow()) // Then I can't take anything in my hand.
        {
            Say("Your friend said yes. Close the window and press \"Play me\" again.");
            return;
        }
        IsSwitching = true;
        try
        {
            HallWatcher.Leave(null);
            Start(to, to, TennisHands.IsLeft ? 0 : 1);
        }
        finally
        {
            IsSwitching = false;
            if (Mine != to)
            {
                ClearHall();
            }
        }
    }

    private static string _question, _questionName;

    /// <summary>Somebody who looks on wants to play me: what the panel asks. Null: nobody does. The same text as long as it is he.</summary>
    public static string Question
    {
        get
        {
            if (!Asks.IsAsked(Mine, out ushort who))
            {
                return null;
            }
            string name = NameOf(who);
            if (name != _questionName)
            {
                _questionName = name;
                _question = $"{name} watches you and wants to play you.";
            }
            return _question;
        }
    }

    // ---------- Names ----------

    private const double KeepsName = 5; // Seconds. His number may belong to somebody else later.
    private static readonly Dictionary<ushort, KeyValuePair<double, string>> Names = new();

    /// <summary>As the ship's log writes it. Never put into HundoBuddy's own log. May be asked in every frame.</summary>
    internal static string NameOf(ushort player)
    {
        double now = TennisHub.Now;
        if (Names.TryGetValue(player, out KeyValuePair<double, string> known) && now < known.Key)
        {
            return known.Value;
        }
        string name = WallBook.PlayerName(NitroxBridge.NameOf(NitroxBridge.FindRemote(player), player));
        name = known.Value == name ? known.Value : name; // The same text again, so nobody writes it anew.
        Names[player] = new KeyValuePair<double, string>(now + KeepsName, name);
        return name;
    }

    internal static void Look(double now)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        HallKind mine = Mine;
        int me = mine == HallKind.None || KnowsPool == null ? -1 : AskMe();
        if (me < 0)
        {
            return;
        }
        HallKind other = mine == HallKind.Pool ? HallKind.Tennis : HallKind.Pool;
        int there = Lowest(other, mustKnow: other == HallKind.Tennis), here = Lowest(mine, mustKnow: false);
        if (there < 0)
        {
            return;
        }
        // Who plays with me stays with me, so for all of us the lowest number at the table counts.
        HallKind wanted = HallRules.After(mine, (ushort)(here < 0 ? me : Math.Min(me, here)), other, (ushort)there);
        if (wanted != mine && TakeFor(wanted) != null && !AskWindow()) // With a window open, again in a second.
        {
            Say(wanted == HallKind.Pool ? "Your friend was quicker, so you two play pool." : "Your friend was quicker, so you two play table tennis.");
            Switch(wanted);
        }
    }

    /// <summary>The lowest number of a friend at a game. -1: there is none.</summary>
    private static int Lowest(HallKind kind, bool mustKnow)
    {
        Ids.Clear();
        (kind == HallKind.Pool ? FriendsAtPool : FriendsAtTennis)?.Invoke(Ids);
        int lowest = -1;
        foreach (ushort id in Ids)
        {
            if ((lowest < 0 || id < lowest) && (!mustKnow || KnowsPool(id)))
            {
                lowest = id;
            }
        }
        return lowest;
    }

    /// <summary>The session has ended. The conductors put their own things away.</summary>
    public static void Reset()
    {
        _nextLook = 0;
        IsSwitching = false;
        HallWatcher.Leave(null);
        WatchKey.Remove();
        HallAside.Clear();
        Asks.Clear();
        RoomTalk.Clear();
        Names.Clear();
    }
}

/// <summary>The decisions of <see cref="HallGames"/>, as sums.</summary>
internal static class HallRules
{
    /// <summary>What there is to do for somebody who hears that a friend plays.</summary>
    /// <param name="thing">What one takes from the wall for it.</param>
    public static string Invitation(bool canWatch, bool hasHeadset, string thing) => !hasHeadset
        ? canWatch ? "You can watch in the middle room." : "You need a headset to join."
        : canWatch ? "Watch or join at the games wall." : $"Take the other {thing} to join.";

    /// <summary>What somebody plays who takes this from the wall.</summary>
    public static HallKind Joins(HallKind running, HallKind taken) => running != HallKind.None ? running : taken;

    /// <summary>
    /// Both have started a game in the same moment. The one with the lower number in Nitrox keeps his, on both PCs.
    /// </summary>
    /// <returns>What I have to play.</returns>
    public static HallKind After(HallKind mine, ushort me, HallKind theirs, ushort friend) =>
        mine == HallKind.None || theirs == HallKind.None || mine == theirs || me < friend ? mine : theirs;
}
