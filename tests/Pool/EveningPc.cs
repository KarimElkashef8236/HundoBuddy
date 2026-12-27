using System;
using System.Collections.Generic;
using HundoBuddy;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// One PC with everything of the pool that isn't Unity: the evening, the talk, the match, the computer player, and somebody
/// who presses the buttons of the panel. His shots are those of a computer player, so racks are really won.
/// </summary>
internal sealed class EveningPc
{
    private readonly BallView[] _before = new BallView[PoolBalls.Most], _after = new BallView[PoolBalls.Most];
    private readonly Random _random;
    private RobotSeat _hand;
    private PoolMatch _handOf;
    private double _nextLook, _nextStream;
    private int _greeted;

    public EveningPc(ushort id, string name, double clock, int seed, PoolLevel skill)
    {
        Id = id;
        Name = name;
        Clock = clock;
        Skill = skill;
        _random = new Random(seed);
        Out = new PoolBadLine(seed + 1);
        Evening = new PoolEvening(seed + 2, () => Out, NameOf, Out) { MyName = name, Wants = new PoolWants { Cloth = ClothSpeed.Normal, IsCalled = true } };
        Evening.Talk.Me = id;
    }

    public readonly ushort Id;
    public readonly string Name;
    public readonly double Clock;
    public readonly PoolLevel Skill;
    public readonly PoolBadLine Out;
    public readonly PoolEvening Evening;
    public readonly FriendCue Cue = new();
    public readonly List<string> Lines = new(), Faults = new();
    public readonly List<PoolTalkNews> Outside = new();
    public readonly List<PoolNews> News = new();

    /// <summary>The game runs. Not: it has crashed, and nothing of it is there.</summary>
    public bool IsOn = true;
    /// <summary>He sees pictures. Not: his headset is off, or the game stands still.</summary>
    public bool HasPictures = true;
    public bool IsAboard = true;
    /// <summary>An alarm or a menu.</summary>
    public bool IsStopped;
    /// <summary>He strikes when it is his turn, sets up the next rack, and answers what he is asked with yes, if the panel lets him.</summary>
    public bool Plays = true, Answers = true;
    /// <summary>How often a second he presses any button at all that is on the panel, and hangs up his cue or takes one.</summary>
    public double Presses, Walks;
    /// <summary>How often a second he strikes the cue ball anywhere, while nobody plays a game.</summary>
    public double Practises;
    public Func<PanelButton, bool> MayPress = button => button != PanelButton.Leave;

    /// <summary>He stands near the table while he has no cue.</summary>
    public bool Looks;
    /// <summary>The strikes that he has seen while he looked on.</summary>
    public int Seen;

    /// <summary>All others in the session. The first one is his friend, whom he plays with.</summary>
    public readonly List<EveningPc> Others = new();
    public EveningPc Friend => Others[0];
    public PoolPage Page;
    public PanelButton[] Buttons = { };
    public double Jump;
    public string JumpAt = "";
    public int Shots, Pressed;
    public double Now, Shown;

    public PoolMatch Match => Evening.Match;

    /// <summary>The match that he looks at.</summary>
    public PoolMatch SeenMatch => Evening.Onlooker.Match;

    /// <summary>Where his tip is. It always moves, so that a cue that stands still is noticed.</summary>
    public static CueMessage CueAt(double shown) =>
        new() { Tip = new V3(Math.Sin(shown), 0.2, 0.1), Way = new V3(1, 0, 0), State = CueState.InBothHands, Fist = 1 };

    private string NameOf(ushort id) => Others.Find(one => one.Id == id)?.Name ?? "Player " + id;

    public void Take()
    {
        if (!Evening.Take(Now))
        {
            Fault("no cue to take");
        }
    }

    public void Fault(string what)
    {
        if (Faults.Count < 5)
        {
            Faults.Add($"{Name} at {Now - Clock:0.0} s: {what}");
        }
    }

    private FriendCue CueOf(ushort id) => Evening.Talk.HasOpponent && Evening.Talk.Opponent == id ? Cue : Evening.Onlooker.CueOf(id);

    public void Hear(EveningPc from, in PoolBadLine.Parcel p)
    {
        double shown = Now + 0.02;
        PoolMatch match = Evening.MatchWith(from.Id);
        switch (p.Type)
        {
            case PeerEvents.PoolTable when PoolCodec.TryRead(p.Floats, out PoolTableMessage message):
                Evening.Talk.Hear(from.Id, message, IsAboard && from.IsAboard, Now);
                Step(Now);
                break;
            case 0:
                match?.HearSheet(p.Sheet);
                break;
            case 1 when PoolCodec.TryRead(p.Floats, out CueMessage cue):
                CueOf(from.Id)?.Hear(p.Head, cue, Now);
                if (p.HasOther && PoolCodec.TryRead(p.Other, out CueMessage other, PoolCodec.OtherCueEntry))
                {
                    Evening.Onlooker.OtherCueOf(from.Id)?.Hear(p.Head, other, Now);
                }
                break;
            case PeerEvents.PoolSeen:
                Evening.Onlooker.Hear(from.Id, p.Data, p.Floats, shown);
                break;
            case 2:
                Evening.Onlooker.HearSheet(from.Id, p.Sheet);
                break;
            case PeerEvents.PoolStrike when PoolCodec.TryRead(p.Floats, out StrikeMessage strike):
                match?.Hear(strike, Cue.SeenAt(strike.At, shown));
                break;
            case PeerEvents.PoolTouches when PoolCodec.TryRead(p.Data, p.Floats, out TouchMessage touches):
                match?.Hear(touches);
                break;
            case PeerEvents.PoolAct when PoolCodec.TryRead(p.Floats, out ActMessage act):
                match?.Hear(act);
                break;
            case PeerEvents.PoolBeat when PoolCodec.TryRead(p.Floats, out PoolBeat beat):
                match?.Hear(beat, Now);
                break;
            default:
                Fault("a message that can't be read: " + p.Type);
                break;
        }
    }

    public void Step(double now)
    {
        Now = now;
        LookAround();
        while (Evening.TryStep(now, out PoolTalkNews outside))
        {
            Outside.Add(outside);
            if (outside.Kind == PoolTalkKind.Taken)
            {
                Evening.Leave();
            }
        }
        while (Evening.Talk.TryMessage(out PoolTableMessage message))
        {
            Out.Table(message);
        }
        while (Evening.TryLine(out string line))
        {
            Lines.Add(line);
            if (line.Length > PoolWords.Longest || line.Contains("  ") || line.StartsWith(" ", StringComparison.Ordinal))
            {
                Fault("a bad line: " + line);
            }
        }
    }

    private void LookAround()
    {
        if (Now < _nextLook)
        {
            return;
        }
        _nextLook = Now + 0.25;
        var players = new List<ushort>();
        foreach (EveningPc other in Others)
        {
            if (other.IsOn)
            {
                players.Add(other.Id);
            }
        }
        Evening.Talk.Keep(players);
        foreach (EveningPc other in Others)
        {
            if (other.IsOn)
            {
                Evening.Talk.SetAboard(other.Id, IsAboard && other.IsAboard, Now);
            }
        }
        if (players.Count > _greeted)
        {
            Evening.Talk.SayHello(doesAsk: true);
        }
        _greeted = players.Count;
    }

    /// <summary>One picture.</summary>
    public void Picture(double dt)
    {
        if (!Evening.IsAt || !HasPictures)
        {
            if (Walks > 0 && Now_(Walks, dt) && HasPictures && IsAboard && Evening.Talk.FreeEnd != Side.None)
            {
                Take();
            }
            else if (HasPictures && !Evening.IsAt)
            {
                LookOn(dt);
            }
            return;
        }
        Shown = Now + 0.02;
        for (int i = 0; i < 40 && !Evening.Work(4000); i++)
        {
        }
        PoolMatch match = Match;
        match.Balls(Math.Max(Shown - dt, 0), _before);
        Evening.Play(Shown, IsStopped);
        Look(match);
        while (Evening.TryNews(out PoolNews news))
        {
            News.Add(news);
            Shots += news.Kind == PoolNewsKind.Struck ? 1 : 0;
        }
        if (Shown >= _nextStream)
        {
            _nextStream = Shown + 0.05;
            bool isRobot = Evening.TryRobot(Shown, out CueView robot);
            bool hasOther = !isRobot & Cue.TryCue(Shown, out CueMessage other) && Evening.Talk.HasOpponent || isRobot;
            Out.Stream(Shown, CueAt(Shown), hasOther && Evening.HasCrowd, isRobot ? MyCue.ToMessage(robot, isLeft: false) : other);
        }
        ReadPanel();
        if (Plays)
        {
            Hand(match, dt);
        }
        if (Presses > 0 && Buttons.Length > 0 && Now_(Presses, dt))
        {
            PanelButton button = Buttons[_random.Next(Buttons.Length)];
            if (MayPress(button))
            {
                Press(button);
            }
        }
        if (Walks > 0 && Now_(Walks, dt))
        {
            Evening.Leave();
        }
    }

    /// <summary>One picture of somebody else's match, as the game does it.</summary>
    private void LookOn(double dt)
    {
        Shown = Now + 0.02;
        PoolMatch match = Evening.LookOn(Now, Looks && IsAboard) ? SeenMatch : null;
        if (match == null)
        {
            return;
        }
        for (int i = 0; i < 40 && !Evening.Work(4000); i++)
        {
        }
        match.Balls(Math.Max(Shown - dt, 0), _before);
        Evening.Onlooker.Play(Shown);
        Look(match);
        while (Evening.Onlooker.TryNews(out PoolNews news))
        {
            Seen += news.Kind == PoolNewsKind.Struck ? 1 : 0;
        }
        PoolWords.Lines board = Evening.SeenBoard(Shown, "Take the other cue");
        if (string.IsNullOrEmpty(board.Main) || board.Main.Length > PoolWords.Longest || Evening.Clock < -1)
        {
            Fault("a bad board for somebody who looks on: " + board.Main);
        }
    }

    private bool Now_(double perSecond, double dt) => _random.NextDouble() < perSecond * dt;

    /// <summary>
    /// No ball may be drawn further from where it was than the fastest one goes in a picture. But one that has fallen into a
    /// pocket comes back from above.
    /// </summary>
    private void Look(PoolMatch match)
    {
        match.Balls(Shown, _after);
        for (int i = 0; i < PoolBalls.Most; i++)
        {
            double far = _before[i].IsThere && _after[i].IsThere && _before[i].Place.z > 0 ? (_before[i].Place - _after[i].Place).Len : 0;
            if (far > Jump)
            {
                Jump = far;
                JumpAt = $"{Name}, ball {i}, {match.Moment}, {match.Rules.Game}, shot {match.Version >> 8}.{match.Version & 255}, "
                    + $"{_before[i].Place.x:0.00}/{_before[i].Place.y:0.00}/{_before[i].Place.z:0.00} to "
                    + $"{_after[i].Place.x:0.00}/{_after[i].Place.y:0.00}/{_after[i].Place.z:0.00}";
            }
        }
    }

    public void ReadPanel()
    {
        Page = Evening.Page(new PoolAround { HasSeenDanger = true, HasRoomBelow = true, HasLowerButtons = true }, out PoolPageFacts facts);
        Buttons = PoolPages.Buttons(Page, facts);
        bool hasWayOut = Array.IndexOf(Buttons, PanelButton.Leave) >= 0 || Array.IndexOf(Buttons, PanelButton.Back) >= 0;
        if (Buttons.Length > 6 || !hasWayOut || string.IsNullOrEmpty(PoolPages.Title(Page, facts)))
        {
            Fault($"the page {Page} has {Buttons.Length} buttons, {(hasWayOut ? "a" : "no")} way out, title \"{PoolPages.Title(Page, facts)}\"");
        }
        if (Page != PoolPage.Asked && Evening.Talk.DoesFriendOffer && Evening.Talk.Quiet(Now) < 2)
        {
            Fault($"the friend asks for something, and on the page {Page} there is no answer to it");
        }
        PoolWords.Lines board = Evening.Board(Shown, out _);
        if (string.IsNullOrEmpty(board.Main) && Match.Now.Phase != PoolPhase.Lot)
        {
            Fault("nothing is on the board");
        }
    }

    public void Press(PanelButton button)
    {
        Pressed++;
        if (button == PanelButton.Leave)
        {
            Evening.Leave();
        }
        else
        {
            Evening.Press(button, Now);
        }
    }

    /// <summary>Presses these, one after the other. Each has to be on the page that is there by then.</summary>
    public bool Press(params PoolButton[] buttons)
    {
        foreach (PoolButton button in buttons)
        {
            ReadPanel();
            if (Array.IndexOf(Buttons, (PanelButton)button) < 0)
            {
                Fault($"no button {button} on the page {Page}: {string.Join(", ", Buttons)}");
                return false;
            }
            Press((PanelButton)button);
        }
        ReadPanel();
        return true;
    }

    private void Hand(PoolMatch match, double dt)
    {
        bool isFriends = Evening.Talk.DoesFriendOffer || (match.OpenWish != PoolWish.None && match.Asker != match.Me);
        if (Answers && isFriends && Array.IndexOf(Buttons, PanelButton.Yes) >= 0 && Now_(1.5, dt))
        {
            Press(PanelButton.Yes);
            return;
        }
        if (Evening.IsCut || match.Rules.Game == PoolGame.Practice)
        {
            if (Practises > 0 && match.MayStrike && !IsStopped && Now_(Practises, dt))
            {
                double way = 2 * Math.PI * _random.NextDouble();
                PoolStrike strike = PoolStrike.Round(new V3(Math.Cos(way), Math.Sin(way), -0.05), 1 + 4 * _random.NextDouble(), 0, 0,
                    CueKind.Usual, match.Rules.IsStrict);
                match.Strike(match.Me, strike, Shown, 0);
            }
            return;
        }
        if (match.Now.Phase == PoolPhase.Over && match.Moment == PoolMoment.Rest && Now_(1, dt))
        {
            match.Do(match.Me, PoolWish.NextRack);
        }
        if (!ReferenceEquals(match, _handOf))
        {
            _handOf = match;
            _hand = new RobotSeat(Skill, match.Me, match.Rules.Table, _random.Next());
        }
        _hand.Step(match, Shown, IsStopped);
        for (int i = 0; i < 40 && !_hand.Work(4000); i++)
        {
        }
    }

    public override string ToString() => $"{Name}: " + (Match != null ? $"{Page} {On(Match)} {(Evening.IsShared ? "shared" : "alone")}{(Evening.IsCut ? " cut" : "")}"
        : SeenMatch != null ? "looks on at " + On(SeenMatch) : "away");

    private static string On(PoolMatch match) => $"{match.Rules.Game} {match.Version >> 8}.{match.Version & 255} {match.Moment} {match.Now.Phase} "
        + $"turn {match.Now.Turn} me {match.Me} {match.Kept:x8}";
}

/// <summary>Two of them in one ship, or three, and the time.</summary>
internal sealed class EveningPair
{
    private readonly int _seed;
    private int _games;

    public EveningPc A, B, C;
    public double Time, Dt = 1 / 30.0;
    public double Loss, Doubled, Fastest = 0.03, Slowest = 0.05;
    public readonly List<string> Faults = new();
    /// <summary>B's PC stands still. What is sent to him waits, and is there all at once when it goes on.</summary>
    public bool IsBStuck;
    private double _jump;
    private string _jumpAt = "";

    /// <param name="isLowerFirst">A has the lower number in Nitrox, which decides when two things happen at once.</param>
    public EveningPair(int seed, bool isLowerFirst = true)
    {
        _seed = seed;
        A = Make(isLowerFirst ? (ushort)1 : (ushort)4, "Ada");
        B = Make(isLowerFirst ? (ushort)2 : (ushort)3, "Ben");
        Meet();
    }

    private EveningPc Make(ushort id, string name) =>
        new(id, name, name == "Ada" ? 100.25 : 7000.5, _seed * 100 + 10 * ++_games, PoolLevel.Hard);

    private void Meet()
    {
        foreach (EveningPc pc in All)
        {
            pc.Others.Clear();
            foreach (EveningPc other in All)
            {
                if (other != pc)
                {
                    pc.Others.Add(other);
                }
            }
            while (pc.Out.Also.Count < pc.Others.Count - 1)
            {
                pc.Out.Also.Add(new PoolBadLine(_seed + 7777 + pc.Id));
            }
            for (int i = 0; i < pc.Others.Count; i++)
            {
                PoolBadLine line = WayTo(pc, i);
                (line.Loss, line.Doubled, line.Fastest, line.Slowest, line.Time) = (Loss, Doubled, Fastest, Slowest, Time);
            }
        }
    }

    private EveningPc[] All => C == null ? new[] { A, B } : new[] { A, B, C };

    /// <summary>What a PC sends to the others goes over a line of its own to each of them.</summary>
    private static PoolBadLine WayTo(EveningPc from, int other) => other == 0 ? from.Out : from.Out.Also[other - 1];

    /// <summary>A third player comes into the ship.</summary>
    public EveningPair WithThird(ushort id = 7)
    {
        C = new EveningPc(id, "Cleo", 333.75, _seed * 100 + 77, PoolLevel.Hard);
        Meet();
        return this;
    }

    public EveningPair Bad()
    {
        (Loss, Doubled, Fastest, Slowest) = (0.2, 0.1, 0.03, 0.2);
        Meet();
        return this;
    }

    public EveningPair Good()
    {
        (Loss, Doubled, Fastest, Slowest) = (0, 0, 0.03, 0.05);
        Meet();
        return this;
    }

    /// <summary>His game has crashed and begins anew. Nitrox gives him another number then.</summary>
    public void RestartB()
    {
        Collect(B);
        B = Make((ushort)(B.Id + 5), B.Name);
        Meet();
    }

    public void Cut(double seconds)
    {
        A.Out.CutFrom = B.Out.CutFrom = Time; // Between these two. A third one still hears both.
        A.Out.CutUntil = B.Out.CutUntil = Time + seconds;
    }

    public void Step()
    {
        Time += Dt;
        EveningPc[] all = All;
        foreach (EveningPc pc in all)
        {
            pc.Now = Time + pc.Clock;
            for (int i = 0; i < pc.Others.Count; i++)
            {
                WayTo(pc, i).Time = Time;
            }
        }
        foreach (EveningPc from in all)
        {
            for (int i = 0; i < from.Others.Count; i++)
            {
                if (!(IsBStuck && from.Others[i] == B))
                {
                    Carry(from, WayTo(from, i), from.Others[i]);
                }
            }
        }
        foreach (EveningPc pc in all)
        {
            if (pc.IsOn && !(IsBStuck && pc == B))
            {
                pc.Step(Time + pc.Clock);
                pc.Picture(Dt);
            }
        }
    }

    private static void Carry(EveningPc from, PoolBadLine way, EveningPc to)
    {
        while (way.TryNext(out PoolBadLine.Parcel parcel))
        {
            if (to.IsOn && from.IsOn)
            {
                to.Hear(from, parcel);
            }
        }
    }

    public void Run(double seconds)
    {
        for (double end = Time + seconds; Time < end;)
        {
            Step();
        }
    }

    public bool Until(Func<bool> isSo, double seconds)
    {
        for (double end = Time + seconds; Time < end;)
        {
            Step();
            if (isSo())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Both look at the same balls and know the same of them.</summary>
    public bool IsSame => A.Evening.IsShared && B.Evening.IsShared && A.Match.Number == B.Match.Number && A.Match.Me != B.Match.Me
        && A.Match.Moment == PoolMoment.Rest && B.Match.Moment == PoolMoment.Rest && A.Match.Version == B.Match.Version
        && A.Match.Kept == B.Match.Kept;

    /// <summary>A plays B at this game, by the buttons.</summary>
    public bool Agree(PoolButton game)
    {
        if (!A.Evening.IsAt)
        {
            A.Take();
        }
        if (!B.Evening.IsAt)
        {
            B.Take();
        }
        if (!Until(() => IsSame, 20))
        {
            Faults.Add("they never shared the balls: " + this);
            return false;
        }
        bool isPressed = A.Press(PoolButton.OtherGame);
        if (game is not (PoolButton.EightBall or PoolButton.NineBall or PoolButton.Snooker))
        {
            A.Press(PanelButton.NextPage);
        }
        isPressed &= A.Press(game, PoolButton.WithFriend) && (game == PoolButton.Blackball || A.Press(PoolButton.Start));
        PoolPages.TryGame((PanelButton)game, out PoolGame wanted);
        if (isPressed && Until(() => IsSame && A.Match.Rules.Game == wanted, 30))
        {
            return true;
        }
        Faults.Add($"no match of {wanted} began: {this}");
        return false;
    }

    private void Collect(EveningPc pc)
    {
        Faults.AddRange(pc.Faults);
        if (pc.Jump > _jump)
        {
            (_jump, _jumpAt) = (pc.Jump, pc.JumpAt);
        }
    }

    /// <summary>
    /// Whatever was wrong on one of the PCs. A ball at 12 m/s goes 0.4 m in a picture of this length, and when the friend has
    /// struck it from another place than it had here, it glides there on top of that.
    /// </summary>
    public string Wrong
    {
        get
        {
            foreach (EveningPc pc in All)
            {
                Collect(pc);
            }
            if (_jump > 0.5)
            {
                Faults.Add($"a ball jumps {1000 * _jump:0} mm: {_jumpAt}");
            }
            return string.Join(" | ", Faults);
        }
    }

    public override string ToString() => $"{A}; {B}; {(C != null ? C + "; " : "")}{Time:0} s";
}
