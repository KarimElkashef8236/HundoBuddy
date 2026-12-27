using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using Phase = HundoBuddy.Tennis.Phase; // Other parts of the game have these, too.
using PlayMode = HundoBuddy.Tennis.PlayMode;

/// <summary>
/// One PC with everything about the table that needs no Unity: who is there, the match, the panel's pages and buttons, and
/// the book. A robot moves the bat and nothing else: it presses no button and never says that it is ready.
///
/// What is left of TableTennis is written here once more, in the same order: carrying out what the talk decides, and the
/// few buttons that TennisButtons leaves to it.
/// </summary>
internal sealed class StuckSeat
{
    private const double Lead = 0.03;
    public const int Rate = 60;

    /// <summary>Everything to the other PC, in one line, as Nitrox sends it. Some of it never arrives.</summary>
    private sealed class Wire : ITennisLink
    {
        private readonly BadLink _line;
        private readonly Random _chance;

        public Wire(BadLink line, int seed)
        {
            _line = line;
            _chance = new Random(seed);
        }

        public double Lost;

        public void Event(byte type, byte data, in Seven floats, bool isUrgent)
        {
            if (Lost == 0 || _chance.NextDouble() >= Lost)
            {
                _line.Event(type, data, floats, isUrgent);
            }
        }

        public void Stream(double head, in Seven bat, bool hasCopy, in Seven copy, bool hasHand, in Seven hand) =>
            _line.Stream(head, bat, hasCopy, copy, hasHand, hand);

        public void Sheet(string text) => _line.Sheet(text);
    }

    private readonly Wire _wire;
    private readonly Random _chance;
    private readonly double _apart; // Seconds that his clock is ahead.
    private readonly List<ushort> _others = new();
    private Robot _robot;
    private MatchKeeper _keeper;
    private string _file = "";      // What a crash leaves of the book.
    private double _shown;
    private bool _isTuning;

    public readonly ushort Id;
    public readonly string Name;
    public readonly BadLink Out;    // To the other one.
    public StuckSeat Friend;

    public TennisTalk Talk { get; private set; }
    public TennisGame Game { get; private set; }
    public TennisButtons Buttons { get; private set; }
    public TennisRecords Book { get; private set; }
    public double Now { get; private set; }
    public bool IsAt { get; private set; }

    /// <summary>His game has crashed, and he is on his way back.</summary>
    public bool IsGone { get; private set; }

    /// <summary>He has switched the table off in the game's options, and listens to nobody.</summary>
    public bool IsOff { get; private set; }

    // What happens to him. An alarm is for both.
    public bool HasSeenCard = true, IsTurning, IsFar, IsWindowOpen, IsAlarm, IsHeadsetOff;

    /// <summary>What the ship's log has of each match. More than one line would be wrong.</summary>
    public readonly Dictionary<uint, List<string>> Log = new();

    public StuckSeat(ushort id, string name, LineKind line, double lost, double apart, int seed)
    {
        Id = id;
        Name = name;
        Out = new BadLink(line, seed);
        _wire = new Wire(Out, seed + 1) { Lost = lost };
        _apart = apart;
        _chance = new Random(seed + 2);
        StartGame();
    }

    private void StartGame()
    {
        Book = TennisRecords.Read(_file);
        _keeper = new MatchKeeper(() => Book, LogMatch, (_, _) => { });
        Talk = new TennisTalk(_chance.Next()) { Me = Id };
        Game = new TennisGame(() => Now);
        Buttons = new TennisButtons(Game, Talk, _ => { });
        IsAt = IsTurning = IsFar = IsWindowOpen = IsHeadsetOff = _isTuning = IsOff = false;
        Talk.SayHello(true);
    }

    private void LogMatch(string[] names, string score, int longest)
    {
        if (!Log.TryGetValue(Game.Match.MatchId, out List<string> lines))
        {
            Log[Game.Match.MatchId] = lines = new List<string>();
        }
        lines.Add(score);
    }

    // ---------- What he does ----------

    public void TakeBat()
    {
        if (IsAt || IsGone || IsOff || Talk.FreeEnd == Side.None)
        {
            return;
        }
        IsAt = true;
        IsTurning = IsFar = false;
        Talk.Join(Now);
        if (Game.Kind == GameKind.None)
        {
            KnockUp();
        }
    }

    public void Leave()
    {
        if (!IsAt)
        {
            return;
        }
        IsAt = false;
        PutMatchAway();
        Talk.Leave();
        Game.Stop();
        ForgetPages();
        IsWindowOpen = false;
    }

    public void SwitchOff()
    {
        Leave();
        Talk.SayGone();
        IsOff = true;
    }

    public void SwitchOn()
    {
        IsOff = false;
        Talk.SayHello(true);
    }

    /// <summary>His PC is off from one moment to the next. Only what is in the file is left.</summary>
    public void Crash()
    {
        IsGone = true;
        IsAt = false;
        Out.Clear();
        Friend.Out.Clear();
    }

    public void ComeBack()
    {
        IsGone = false;
        HasSeenCard = _chance.Next(3) > 0;
        StartGame();
    }

    /// <summary>A finger on a button. Nothing happens when it doesn't count.</summary>
    public bool Press(PanelButton button)
    {
        if (!IsAt || !Buttons.CanPress(button))
        {
            return false;
        }
        PageKind page = Buttons.Page;
        if (Buttons.Press(button, Now))
        {
            return true;
        }
        switch (button)
        {
            case PanelButton.AllFree:
                HasSeenCard = true;
                break;
            case PanelButton.Friendly:
                PlayRobot(GameKind.Computer, RobotLevel.Friendly);
                break;
            case PanelButton.Club:
                PlayRobot(GameKind.Computer, RobotLevel.Club);
                break;
            case PanelButton.Strong:
                PlayRobot(GameKind.Computer, RobotLevel.Strong);
                break;
            case PanelButton.Machine:
                PlayMachine();
                break;
            case PanelButton.PlayForPoints:
                Talk.Offer(Rules, 0, Side.None, Now);
                break;
            case PanelButton.IServe:
            case PanelButton.IReceive:
            case PanelButton.OtherEnd:
                MatchRules rules = Rules;
                Side end = Talk.Choose(TennisPages.LotFor(button), ref rules);
                Talk.Offer(rules, 0, end, Now);
                break;
            case PanelButton.GoOn when TryKept(out KeptMatch kept):
                Talk.Offer(kept.Rules, kept.Id, kept.EndOf(Name), Now);
                break;
            case PanelButton.Again when Game.Kind == GameKind.Machine:
                PlayMachine();
                break;
            case PanelButton.Again when Game.Kind == GameKind.Computer:
                PlayRobot(GameKind.Computer, Game.Level);
                break;
            case PanelButton.Again:
                Talk.Offer(TennisTalk.RulesAgain(Game.Match.Truth.Rules, Rules, Rules), 0, Side.None, Now);
                break;
            case PanelButton.StandHere:
                IsTurning = true;
                break;
            case PanelButton.GameMenu:
                IsWindowOpen = true;
                break;
            case PanelButton.Leave:
                Leave();
                break;
            case PanelButton.Back when page == PageKind.LookAhead:
                IsTurning = false;
                break;
            case PanelButton.Back when page is PageKind.Computer or PageKind.Over or PageKind.Machine:
                KnockUp();
                break;
            case PanelButton.Keep:
                Buttons.Open(PageKind.None);
                break;
        }
        return true;
    }

    /// <summary>The trigger, after "Stand here".</summary>
    public void PullTrigger()
    {
        if (IsTurning)
        {
            IsTurning = IsFar = false;
        }
    }

    // ---------- What is played ----------

    private static MatchRules Rules => new() { Mode = PlayMode.Match, BestOf = 1, Serve = ServeRules.Normal, ChangeEnds = true };

    private void KnockUp() => PlayRobot(GameKind.KnockUp, RobotLevel.KnockUp);

    private void PlayRobot(GameKind kind, RobotLevel level)
    {
        PutMatchAway();
        MatchRules rules = kind == GameKind.Computer ? Rules : new MatchRules { Mode = PlayMode.Free, BestOf = 1 };
        rules.First = Talk.End;
        Game.PlayRobot(kind, level, Talk.End, Talk.NextRound(), rules, HelpLevel.ALittle, BatKind.AllRound, _chance.Next(), 0);
        NewGame();
    }

    private void PlayMachine()
    {
        Game.PlayMachine(MachineProgram.Easy, Talk.End, HelpLevel.ALittle, BatKind.AllRound, _chance.Next());
        NewGame();
    }

    private void Begin(in TalkNews start)
    {
        PutMatchAway();
        var match = new TennisMatch(start.MatchId, start.Round, start.End, start.Rules, HelpLevel.ALittle, BatKind.AllRound, _wire);
        if (start.KeptMatch != 0)
        {
            KeptMatch.GoOn(match, Book.Kept(Name, Friend.Name));
        }
        Game.PlayFriend(match, start.Rules.Mode == PlayMode.Match ? GameKind.Points : GameKind.WarmUp, HelpLevel.ALittle, BatKind.AllRound);
        NewGame();
    }

    private void NewGame()
    {
        ForgetPages();
        _robot = new Robot(RobotLevel.Club, _chance.Next()) { Bat = BatKind.AllRound };
        if (KeptMatch.TryRead(Book.Kept(Name, Friend.Name), out KeptMatch kept) && kept.IsOver && Game.Match?.MatchId != kept.Id)
        {
            _keeper.PutAwayLate(kept, 1, 1);
        }
    }

    private void ForgetPages()
    {
        Buttons.Clear();
        Tune(false);
    }

    private void Tune(bool isOn)
    {
        if (isOn != _isTuning)
        {
            _isTuning = isOn;
            Game.TryOut(isOn, _chance.Next());
        }
    }

    // ---------- The book ----------

    private string NameA => Game.Me == Side.A ? Name : Friend.Name;
    private string NameB => Game.Me == Side.A ? Friend.Name : Name;

    private bool TryKept(out KeptMatch kept)
    {
        kept = default;
        return Talk.HasOpponent && KeptMatch.TryRead(Book.Kept(Name, Friend.Name), out kept) && !kept.IsOver && kept.EndOf(Name) != Side.None;
    }

    private void KeepMatch()
    {
        if (Game.Kind == GameKind.Points)
        {
            _keeper.Keep(Game.Match, NameA, NameB);
            _file = Book.Write();
        }
    }

    private void PutMatchAway()
    {
        if (Game.Kind == GameKind.Points)
        {
            _keeper.PutAway(Game.Match, NameA, NameB, 1, 1);
            _file = Book.Write();
        }
    }

    // ---------- Each picture ----------

    public void Step(double time)
    {
        Out.Time = Friend.Out.Time = time;
        Now = time + _apart;
        if (IsGone)
        {
            return;
        }
        Hear();
        _others.Clear();
        if (!Friend.IsGone)
        {
            _others.Add(Friend.Id);
        }
        Talk.Keep(_others);
        Talk.SetAboard(Friend.Id, true, Now);
        if (IsAt)
        {
            Play();
        }
        CarryOut();
        while (Talk.TryMessage(out TableMessage message))
        {
            if (!Friend.IsGone)
            {
                _wire.Event(Codec.TableEvent, (byte)message.What, Codec.Pack(message), false);
            }
        }
        if (IsAt && !IsHeadsetOff)
        {
            Draw();
        }
    }

    private TennisMatch MatchWithFriend =>
        IsAt && Talk.HasMatch && Talk.Opponent == Friend.Id && Game.Kind is GameKind.WarmUp or GameKind.Points ? Game.Match : null;

    private void Hear()
    {
        while (Friend.Out.TryNext(out BadLink.Parcel parcel))
        {
            if (parcel.Sheet != null)
            {
                MatchWithFriend?.OnSheet(parcel.Sheet, Now);
            }
            else if (parcel.IsStream)
            {
                MatchWithFriend?.OnStream(parcel.Head, true, parcel.Floats, parcel.HasCopy, parcel.Copy, parcel.HasHand, parcel.Hand, Now + Lead);
            }
            else if (parcel.Type != Codec.TableEvent)
            {
                MatchWithFriend?.OnEvent(parcel.Type, parcel.Data, parcel.Floats, Now);
            }
            else if (Codec.TryRead(parcel.Data, parcel.Floats, out TableMessage message))
            {
                if (IsOff)
                {
                    Talk.HearWhileOff(message);
                    continue;
                }
                Talk.Hear(Friend.Id, message, true, Now);
                CarryOut();
            }
        }
    }

    private void Play()
    {
        Game.StopFor(IsAlarm, IsHeadsetOff, IsWindowOpen || IsFar);
        Game.Poll(Now);
        bool isDecided = false;
        while (Game.TryTold(out _))
        {
            isDecided = true;
        }
        if (isDecided)
        {
            KeepMatch();
        }
        Buttons.See(new AroundPanel
        {
            HasSeenCard = HasSeenCard, HasKept = TryKept(out _), IsTurning = IsTurning, IsFar = IsFar, IsWindowOpen = IsWindowOpen,
        }, Now);
        Tune(Buttons.Page is PageKind.Sits or PageKind.Times or PageKind.TimesMore);
    }

    private void CarryOut()
    {
        Talk.Tick(Now, Game.IsBallDead);
        while (Talk.TryNews(out TalkNews news))
        {
            switch (news.Kind)
            {
                case TalkKind.Start when IsAt:
                    Begin(news);
                    break;
                case TalkKind.MoveToEnd or TalkKind.FriendLeft when IsAt:
                    KnockUp();
                    break;
                case TalkKind.Taken when IsAt:
                    Leave();
                    break;
                case TalkKind.FriendOffers when IsAt:
                    Buttons.Open(PageKind.None);
                    break;
            }
        }
    }

    private void Draw()
    {
        double shown = Now + Lead;
        FrameInput input = default;
        if (Game.Match is TennisMatch match)
        {
            IReferee truth = match.Truth;
            Picture picture = match.Picture;
            var view = new RobotView
            {
                Me = match.Me, Word = truth.Word, Phase = truth.Phase, IsSecondServe = truth.IsSecondServe,
                Incoming = match.Incoming, IncomingZero = match.IncomingZero,
                HasBall = picture.HasBall, IsBallHeld = picture.IsBallHeld, Ball = picture.Ball, BallSpeed = picture.BallSpeed,
                HasFriendBat = picture.HasFriendBat, FriendBat = picture.FriendBat.Place,
            };
            _robot.Play(view, Now, shown, Rate, out input);
        }
        input.Now = Now;
        input.Shown = shown;
        input.Rate = Rate;
        input.IsNewPath |= shown - _shown > 0.1;
        input.IsReady &= !IsWindowOpen && !_isTuning && !IsTurning;
        _shown = shown;
        Game.Play(ref input, out _);
        while (Game.TryNews(out _))
        {
            // Nobody listens. What concerns the score comes out of TryTold as well.
        }
    }

    public override string ToString() => IsGone ? $"{Name} gone" : !IsAt ? $"{Name} away"
        : $"{Name} {Talk.End} {Game.Kind} {Game.Phase} on {Buttons.Page}{(Buttons.IsDim ? " (dim)" : "")}"
            + (Game.Match == null ? "" : $" {Game.Match.Truth.Score.A}:{Game.Match.Truth.Score.B} #{Game.Match.Count} of {Game.Match.MatchId}/{Game.Match.Round}")
            + (Game.IsReady ? "" : " not ready") + (Game.IsFriendReady ? "" : " friend not ready") + (Talk.HasMatch ? "" : " no match");
}
