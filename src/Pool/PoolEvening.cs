using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>What the settings say about a match that I begin.</summary>
internal struct PoolWants
{
    public MatchLength Length;
    public ClothSpeed Cloth;
    public bool IsCalled, IsStrict;
}

/// <summary>
/// One evening at the pool table on this PC: what is played, with whom, and what becomes of it when somebody comes or goes.
///
/// Whoever has a cue always has balls to hit: until a game is chosen it is a knock-up, with a friend who comes to the same
/// table. A match never gets lost by itself. When the friend goes it waits, when I go it is kept until the session ends,
/// and it goes on by itself as soon as both are back.
///
/// Pure: it knows no ship, no hands and no clock of its own. The conductor (PoolTable) tells it the time and carries out
/// what is outside of it.
/// </summary>
internal sealed partial class PoolEvening
{
    // Seconds: until I ask a friend who has come to share the balls, when I was first and when he was. Whoever has
    // struck already asks at once, so his balls are the ones that stay.
    private static double _asksAfter = 1.0, _asksLate = 2.5;
    /// <summary>So long without a word: the board and the panel say so. And from when on he is back.</summary>
    private static double _silentFor = 6, _isBack = 4;
    /// <summary>He is heard for so long, but nothing comes of our match. Longer than its messages are apart.</summary>
    private static double _aloneFor = 5;
    private static double _saysFor = 3.5; // Seconds that the referee's words stay on the board.

    /// <summary>A match, and what belongs to it on this PC.</summary>
    private sealed class Table
    {
        public PoolMatch Match;
        /// <summary>The computer that plays against me, or null.</summary>
        public RobotSeat Robot;
        /// <summary>Whom I play with, by name, because his number changes when he comes back. Null: nobody.</summary>
        public string Friend;
        /// <summary>Only until somebody chooses a game.</summary>
        public bool IsKnockUp;
        /// <summary>The friend is gone, and it waits for him.</summary>
        public bool IsCut;
        public int Shots;

        public bool IsPractice => Match.Rules.Game == PoolGame.Practice;

        public bool IsOver => Match.Now.Phase == PoolPhase.Match;

        /// <summary>Nobody has to wait here for the friend: it is over, or nothing of it has ever come from him.</summary>
        public bool IsNothing => IsOver || Match.IsEmpty;

        /// <summary>Somebody would miss it. Not the balls that were shared with a friend: he goes on with them.</summary>
        public bool IsWorthKeeping => !IsKnockUp && Shots > 0 && !Match.IsEmpty && !IsOver && !(IsPractice && Friend != null);
    }

    /// <summary>
    /// The films, each of 10 MB: one for the match that is played, and another one only while an old match is kept. A new
    /// one for every match would be a lot of garbage in the middle of the evening.
    /// </summary>
    private sealed class Films : PoolKit
    {
        private readonly PoolKit _kit;
        private PoolRun _one, _other;

        public Films(PoolKit kit) => _kit = kit;

        /// <summary>Of the match that is kept. Null: none.</summary>
        public PoolRun Taken;

        public override PoolJudge Judge(in PoolRules rules, Side first) => _kit.Judge(rules, first);

        public override ShotWatch Watch(in PoolRules rules) => _kit.Watch(rules);

        public override PoolRun Run() => Taken == null || !ReferenceEquals(_one, Taken) ? _one ??= _kit.Run() : _other ??= _kit.Run();

        public void Drop()
        {
            _one = Taken;
            _other = null;
        }
    }

    private readonly Func<IPoolLine> _line;
    private readonly Func<ushort, string> _nameOf;
    private readonly Films _films;
    private readonly Random _chance;
    private readonly Queue<PoolNews> _told = new();
    private readonly Queue<string> _lines = new();
    private Table _now, _kept;
    private double _time;

    // The question that this PC asks by itself, about which table, and what was said about it then.
    private double _asksAt = double.PositiveInfinity, _askedAt;
    private Table _asked;
    private uint _askedKept;
    private bool _isAskedByItself, _waitsForWord;
    private double _aloneSince = double.PositiveInfinity; // See CallBack.

    /// <param name="line">Makes the way to the friend for a new match.</param>
    /// <param name="nameOf">A friend's name by his number.</param>
    /// <param name="crowd">The way to those who only look on. Null: nobody can.</param>
    public PoolEvening(int seed, Func<IPoolLine> line, Func<ushort, string> nameOf, IPoolCrowd crowd = null, PoolKit kit = null)
    {
        _chance = new Random(seed);
        _line = line;
        _nameOf = nameOf;
        _crowd = crowd;
        _films = new Films(kit ?? PoolKit.Usual);
        Talk = new PoolTalk(_chance.Next());
        Onlooker = new PoolOnlooker(Talk, _films);
        Talk.Rules = _rules = PoolRules.Usual(PoolGame.EightBall);
    }

    public PoolTalk Talk { get; }

    /// <summary>The settings, as they are now. They count from the next match on.</summary>
    public PoolWants Wants { get; set; }

    public string MyName { get; set; } = "You";

    /// <summary>The table tennis is switched off here, or it has failed. Then nobody can go over to it.</summary>
    public bool HasNoTennis { get; set; }

    /// <summary>I have a cue in the hand.</summary>
    public bool IsAt => _now != null;

    /// <summary>What is played. Null while I am not at the table.</summary>
    public PoolMatch Match => _now?.Match;

    /// <summary>The friend and I look at the same balls.</summary>
    public bool IsShared { get; private set; }

    /// <summary>The match waits: the friend is gone, or nothing comes from him any more.</summary>
    public bool IsCut => _now != null && !_now.IsPractice && (_now.IsCut || IsSilent);

    /// <summary>I share the table with somebody of whom nothing comes any more.</summary>
    public bool IsSilent => IsShared && _now.Match.Silence > _silentFor;

    public bool IsKnockUp => _now?.IsKnockUp == true;

    /// <summary>The friend is at the table, and something has come from him just now.</summary>
    private bool IsFriendHeard => Talk.HasOpponent && Talk.Quiet(_time) < _isBack;

    /// <summary>
    /// Our match waits here, and the friend is at the table all the same: he has pressed "Play on alone" while the line was
    /// dead. Nobody may read then that there is no word from him. While my question is on its way it isn't said yet.
    /// </summary>
    private bool IsFriendAlone => IsCut && IsFriendHeard && _now.Friend == FriendsName && !(Talk.IsMyOfferOpen && _time - _askedAt < _isBack);

    /// <summary>One of us has asked the other something with a button, and he is there: that goes before waiting for him.</summary>
    private bool IsQuestionOpen => IsFriendHeard && (Talk.DoesFriendOffer || (Talk.IsMyOfferOpen && !_isAskedByItself));

    /// <summary>An old match that can go on. With a friend only while he is here.</summary>
    public bool HasKept => _kept != null && (Talk.HasOpponent ? _kept.Friend == FriendsName : _kept.Friend == null);

    public string FriendsName => Talk.HasOpponent ? _nameOf(Talk.Opponent) : _now?.Friend ?? "Your friend";

    /// <summary>What the match has to say, for the sounds and the hands. As <see cref="PoolMatch.TryNews"/>.</summary>
    public bool TryNews(out PoolNews news)
    {
        bool any = _told.Count > 0;
        news = any ? _told.Dequeue() : default;
        return any;
    }

    /// <summary>One line for the board, over everything else for a few seconds.</summary>
    public bool TryLine(out string line)
    {
        bool any = _lines.Count > 0;
        line = any ? _lines.Dequeue() : null;
        return any;
    }

    private void Say(string line) => _lines.Enqueue(line);

    // ---------- Coming and going ----------

    /// <summary>I have taken a cue. False when both are taken: then nothing has changed.</summary>
    public bool Take(double now)
    {
        _time = now;
        if (IsAt)
        {
            return true;
        }
        if (!Talk.Join(now))
        {
            return false;
        }
        ForgetQuestion();
        Onlooker.Away(); // I have balls of my own now, on the same film.
        KnockUp();
        return true;
    }

    /// <summary>I hang it up. A match that isn't finished is kept. Safe at any time.</summary>
    public void Leave()
    {
        if (IsAt)
        {
            PutAway();
            _now = null;
            _films.Drop();
        }
        IsShared = false;
        ForgetQuestion();
        ClosePages();
        _told.Clear();
        _lines.Clear();
        Talk.Kept = KeptWithFriend;
        Talk.Leave();
    }

    /// <summary>The session is over, and with it everything that was kept.</summary>
    public void Clear()
    {
        Leave();
        LookAway();
        _kept = null;
        _films.Taken = null;
        _films.Drop();
        Talk.Kept = 0;
        Talk.Clear();
    }

    private uint KeptWithFriend => _kept?.Friend != null ? _kept.Match.Kept : 0;

    /// <summary>What was played until now makes way. It is kept if somebody would miss it.</summary>
    private void PutAway()
    {
        if (IsShared)
        {
            _now.Match.GoOn(_now.Match.Number, Side.None, null);
        }
        IsShared = false;
        _now.Robot?.Step(_now.Match, _time, isStopped: true); // Else it would strike at once when the match goes on, long after its stroke.
        if (_now.IsWorthKeeping && !(_now.IsPractice && _kept?.IsPractice == false)) // Balls of my own never push out a match.
        {
            Keep(_now);
        }
    }

    private void Keep(Table table)
    {
        _kept = table;
        _films.Taken = table?.Match.Run;
        Talk.Kept = KeptWithFriend;
    }

    private void Play(Table table)
    {
        _now = table;
        if (ReferenceEquals(table, _kept))
        {
            Keep(null);
        }
        Talk.Rules = table.Match.Rules;
        _saidUntil = double.NegativeInfinity;
        _said.Clear();
        ClosePages();
    }

    /// <summary>A few balls to hit until somebody chooses a game: those of the last one.</summary>
    private void KnockUp() => Practise(_rules.Game, isKnockUp: true);

    private void Practise(PoolGame game, bool isKnockUp)
    {
        PoolRules rules = RulesFor(game);
        rules.Game = PoolGame.Practice;
        var match = new PoolMatch(Talk.NextNumber(), Side.A, Side.None, rules, Side.A, _chance.Next(), null, _films);
        match.Do(Side.A, PoolWish.Rack, rack: game);
        Play(new Table { Match = match, IsKnockUp = isKnockUp });
    }

    private void PlayRobot(PoolRules rules, PoolLevel level, Side first)
    {
        PutAway();
        _level = level;
        var match = new PoolMatch(Talk.NextNumber(), Side.A, Side.None, rules, first, _chance.Next(), null, _films);
        Play(new Table { Match = match, Robot = new RobotSeat(level, Side.B, rules.Table, _chance.Next(), _now.Robot) });
    }

    // ---------- The friend ----------

    /// <summary>Every frame: what the friend wants, and what follows from it.</summary>
    /// <returns>True for news that this can do nothing with: they are about what is outside of the table.</returns>
    public bool TryStep(double now, out PoolTalkNews outside)
    {
        _time = now;
        Talk.Tick(now);
        while (Talk.TryNews(out outside))
        {
            if (!IsAt || !Hear(outside))
            {
                return true;
            }
        }
        CallBack(now);
        AskByItself(now);
        TellCrowd(now);
        return false;
    }

    private bool Hear(in PoolTalkNews news)
    {
        switch (news.Kind)
        {
            case PoolTalkKind.FriendCame:
                Say(FriendsName + " is at the table");
                _asksAt = _time + (_now.IsCut || _now.Shots > 0 || _kept?.Friend != null ? 0 : Talk.End == Side.A ? _asksAfter : _asksLate);
                return true;
            case PoolTalkKind.FriendLeft:
                FriendLeft();
                return true;
            case PoolTalkKind.FriendOffers:
                _offer = news;
                if (IsWelcome(news))
                {
                    Talk.Answer(true, _time);
                }
                else if (IsCut && !_now.IsNothing && _now.Friend == FriendsName && news.Rules.Game == PoolGame.Practice)
                {
                    Talk.Answer(false, _time); // He has come back with a rack of his own, but our match waits for him here.
                    Part();
                    _asksAt = _time;
                }
                else
                {
                    Turn(PoolPage.Danger);
                }
                return true;
            case PoolTalkKind.FriendSaidNo:
                Say(FriendsName + ": not yet");
                ForgetQuestion();
                return true;
            case PoolTalkKind.Start:
                Start(news);
                return true;
            case PoolTalkKind.FriendWantsSwitch when HasNoTennis && news.To == HallKind.Tennis:
                Talk.Answer(false, _time); // With a yes he would go over alone.
                Say(PoolWords.Short(FriendsName) + " wants table tennis, but yours is off");
                return true;
            case PoolTalkKind.FriendWantsSwitch:
                _offer = news;
                Turn(PoolPage.Danger);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Nobody has to be asked: he goes on with our match, or shares the balls while neither of us plays anything. Every
    /// other wish is on the panel, because a match against the computer would be gone.
    /// </summary>
    private bool IsWelcome(in PoolTalkNews offer) => offer.Kept != 0
        && (_now.IsKnockUp || (IsShared && _now.IsPractice) || (IsFriendAlone && _now.IsNothing) || IsOurs(_now, offer, Side.None));

    /// <summary>This table is the one that the friend means.</summary>
    private bool IsOurs(Table table, in PoolTalkNews news, Side me) => table?.Friend != null && !table.IsPractice && table.Friend == FriendsName
        && table.Match.Rules.Equals(news.Rules) && (me == Side.None || table.Match.Me == me);

    /// <summary>He has gone, or his game has. A match with rules waits for him, everything else goes on without him.</summary>
    private void FriendLeft()
    {
        ForgetQuestion();
        if (!IsShared)
        {
            return;
        }
        IsShared = false;
        if (_now.Match.IsEmpty)
        {
            Say(_now.Friend + " has left."); // Before I had anything of his match.
            KnockUp();
            return;
        }
        _now.Match.GoOn(_now.Match.Number, Side.None, null);
        _now.IsCut = !_now.IsPractice && !_now.IsOver;
        Talk.Kept = _now.IsCut ? _now.Match.Kept : KeptWithFriend;
        ClosePages();
        Say(_now.IsCut ? _now.Friend + " has left. The game waits." : _now.Friend + " has left.");
        _now.Friend = _now.IsCut ? _now.Friend : null;
    }

    /// <summary>Both want it, so it begins, or goes on.</summary>
    private void Start(in PoolTalkNews news)
    {
        string friend = FriendsName;
        bool isAsked = _asked != null && news.Kept == _askedKept && _asked.Match.Me == news.End && _asked.Match.Rules.Equals(news.Rules);
        Table table = news.Kept == 0 ? null : isAsked ? _asked : IsOurs(_now, news, news.End) ? _now : IsOurs(_kept, news, news.End) ? _kept : null;
        ForgetQuestion();
        if (table != null && ReferenceEquals(table, _now))
        {
            IsShared = false;
        }
        else
        {
            PutAway();
        }
        if (table != null)
        {
            table.Match.GoOn(news.Number, news.End, _line());
        }
        else
        {
            var match = new PoolMatch(news.Number, news.End, news.End, news.Rules, news.First, _chance.Next(), _line(), _films);
            if (news.Kept != 0)
            {
                match.JoinLate();
            }
            table = new Table { Match = match, Shots = news.Kept != 0 ? 1 : 0 };
        }
        bool isPractice = news.Rules.Game == PoolGame.Practice;
        table.IsKnockUp = isPractice && (!isAsked || table.IsKnockUp);
        table.IsCut = false;
        table.Friend = friend;
        IsShared = true;
        Remember(news.Rules);
        Play(table);
        Say(!isPractice && news.Kept != 0 ? "The match goes on" : isPractice ? "Choose a game on the panel, or just play" : PoolWords.Name(news.Rules.Game)
            + " with " + PoolWords.Short(friend));
    }

    /// <summary>
    /// Whoever is at the table with a friend shares it with him, without a button. A match with him that waits comes first,
    /// also when I practise until he is back. Only out of a match against the computer nobody is taken away.
    /// </summary>
    private void AskByItself(double now)
    {
        if (!(now >= _asksAt) || !IsAt)
        {
            return;
        }
        if (!Talk.HasOpponent || IsShared)
        {
            _asksAt = double.PositiveInfinity;
            return;
        }
        if (Talk.IsMyOfferOpen || Talk.DoesFriendOffer || (_waitsForWord && Talk.Quiet(now) > _isBack))
        {
            return;
        }
        // After "Play on alone" also with balls that I have chosen myself: Practise has left it to this to ask for them.
        bool isMine = _now.IsKnockUp || (_waitsForWord && _now.IsPractice);
        _asksAt = double.PositiveInfinity;
        _waitsForWord = false;
        string friend = FriendsName;
        Table table = _now.IsCut && _now.Friend == friend ? _now : _now.IsPractice && _kept?.Friend == friend ? _kept : isMine ? _now : null;
        if (table != null)
        {
            Ask(table, now);
            _isAskedByItself = true;
        }
    }

    /// <summary>
    /// After a dead line the friend plays something without me, and I would wait for him for good if his PC doesn't ask for
    /// our match: he may have asked for something else in the meantime, or never got a shot of it. So mine asks him, once.
    /// When nothing waits for him I get balls to hit, too, and he is asked to share them.
    /// </summary>
    private void CallBack(double now)
    {
        if (!IsAt || !IsShared || !IsFriendAlone || Talk.DoesFriendOffer || Talk.IsMyOfferOpen)
        {
            _aloneSince = double.PositiveInfinity;
            return;
        }
        _aloneSince = Math.Min(_aloneSince, now);
        if (now - _aloneSince < _aloneFor)
        {
            return;
        }
        if (_now.IsNothing)
        {
            Say(PoolWords.Short(FriendsName) + " plays on alone");
            PutAway();
            KnockUp();
        }
        else
        {
            Part();
        }
        _asksAt = now;
    }

    /// <summary>He plays something without me, so nothing is shared any more. Our match waits for him on this PC.</summary>
    private void Part()
    {
        if (IsShared)
        {
            IsShared = false;
            _now.Match.GoOn(_now.Match.Number, Side.None, null);
            _now.IsCut = true;
            Talk.Kept = _now.Match.Kept;
        }
    }

    /// <summary>I want the friend to come to this table of mine.</summary>
    private void Ask(Table table, double now)
    {
        _asked = table;
        _askedKept = table.Match.Kept;
        _askedAt = now;
        _isAskedByItself = false;
        Talk.Offer(table.Match.Rules, Side.None, _askedKept, table.Match.Me, now);
    }

    private void ForgetQuestion()
    {
        _asked = null;
        _askedKept = 0;
        _isAskedByItself = _waitsForWord = false;
        _asksAt = double.PositiveInfinity;
    }

    /// <summary>The match with this player, for whoever brings his messages.</summary>
    public PoolMatch MatchWith(ushort player) => IsShared && Talk.HasOpponent && Talk.Opponent == player ? _now.Match : null;

    // ---------- Every picture ----------

    /// <summary>Goes on to this moment.</summary>
    /// <param name="isStopped">An alarm or a menu: the computer doesn't strike now. Balls that roll do so to the end.</param>
    public void Play(double shown, bool isStopped)
    {
        PoolMatch match = _now.Match;
        _now.Robot?.Step(match, shown, isStopped);
        if (!_now.IsCut || match.Moment != PoolMoment.Rest)
        {
            match.Step(shown); // While it waits for the friend no time is counted, for speed pool.
        }
        while (match.TryNews(out PoolNews news))
        {
            Hear(news, shown);
            _told.Enqueue(news);
        }
        while (_told.Count > 64)
        {
            _told.Dequeue(); // Nobody wants them.
        }
    }

    /// <summary>A little of what can be worked out ahead, in my match or in the one that I look at.</summary>
    /// <returns>True when there is nothing left to do.</returns>
    public bool Work(int steps) => _now == null ? Onlooker.Match?.Work(steps) != false
        : _now.Match.Work(steps) && (_now.Robot == null || _now.Robot.Work(steps));

    private void Hear(in PoolNews news, double shown)
    {
        switch (news.Kind)
        {
            case PoolNewsKind.Struck:
                _now.Shots++;
                _saidUntil = double.NegativeInfinity;
                break;
            case PoolNewsKind.Called:
                _said.Clear();
                _said.AddRange(_now.Match.Judge.Say);
                _striker = news.Who;
                _saidUntil = shown + _saysFor;
                break;
            case PoolNewsKind.Coin:
                Say(NameOf(news.Who) + " wins the coin toss");
                break;
            case PoolNewsKind.Answered when !news.IsYes:
                Say(FriendsName + ": no");
                break;
            case PoolNewsKind.MatchOver:
                Talk.Kept = KeptWithFriend;
                break;
        }
    }

    /// <summary>The computer, for whoever draws it. Null when it doesn't play.</summary>
    public RobotSeat Robot => _now?.Robot;

    /// <summary>The computer's cue for the picture. False when none is there.</summary>
    public bool TryRobot(double shown, out CueView view)
    {
        view = default;
        _now?.Robot?.Cue(shown, _now.Match.Layout, out view);
        return _now?.Robot != null;
    }

    public bool WillRobotStrike(double within, double shown, out double at, out double speed)
    {
        at = speed = 0;
        return _now?.Robot != null && _now.Robot.WillStrike(within, shown, out at, out speed);
    }
}
