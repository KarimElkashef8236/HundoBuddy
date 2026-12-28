using System;
using BepInEx.Configuration;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The pool table: when it is there, who plays, and what happens in which order. The counterpart of TableTennis, and like
/// it only a conductor: what is played and with whom is decided in PoolEvening, what the hands do in MyCue, and everything
/// else in one of the other classes in src/Pool.
///
/// Whoever has a cue has balls to hit from the first second. And nobody can be stuck: every way out goes through Leave,
/// which gives everything back, one thing after the other, even when one of them fails.
/// </summary>
internal sealed partial class PoolTable : IHallGuest
{
    /// <summary>The section of the settings.</summary>
    internal const string Section = "Pool";

    private const float LooksAlongCue = 8f; // Seconds that somebody may look at a shot from down there, and stand still.

    private static readonly PoolTable Guest = new();
    private static readonly PoolEvening Evening = new(Environment.TickCount, () => new PoolWire(), NameOf, new PoolWire());
    private static readonly MyCue Cue = new();
    private static readonly Action<int> Take = TakeCue, Took = hand => HallGames.Took(HallKind.Pool, hand);

    private static ConfigEntry<bool> _table, _hasTipDot, _showsLine, _mayJump, _hasSecondTouch, _isStrict, _isCalled, _isOneHanded, _doesChalkCount;
    private static ConfigEntry<LineHelp> _lineHelp;
    private static ConfigEntry<SteadyHelp> _steady;
    private static ConfigEntry<HandMagnet> _magnet;
    private static ConfigEntry<MatchLength> _length;
    private static ConfigEntry<ClothSpeed> _cloth;
    private static ConfigEntry<float> _vibration;

    private static bool _isAt, _isBroken, _isEasySaid;
    private static SubRoot _ship;   // Whose child the root is.
    private static Transform _root; // The middle of the cloth. Everything is measured from here.
    private static PoolStandPlan _plan;

    private static PoolTalk Talk => Evening.Talk;

    /// <summary>I have a cue in the hand and play with a friend. Pictures of the photo wall wait then, as they do for the tennis.</summary>
    public static bool IsPlaying => _isAt && Evening.IsShared;

    /// <summary>There is a pool on this PC. The wall with the cues has to be there then, whatever the tennis is set to.</summary>
    internal static bool IsOn => _table != null && _table.Value && !_isBroken;

    /// <summary>The settings.</summary>
    public static void Bind(ConfigFile config)
    {
        _table = config.Bind(Section, "Table", true, "A pool table in the Cyclops. Take a cue from the games wall to play.");
        _lineHelp = config.Bind(Section, "Line", LineHelp.CueLine,
            "Off: nothing. Cue line: from the cue to the first ball. Path: also where the balls go.");
        _hasTipDot = config.Bind(Section, "TipDot", true, "Shows where the tip meets the cue ball.");
        _steady = config.Bind(Section, "Steady", SteadyHelp.Off,
            "Half: a shaking hand moves the line only half as much. Lock: holds the line while you pull the trigger of the cue hand.");
        _magnet = config.Bind(Section, "HandMagnet", HandMagnet.Calm,
            "Calm: the bridge stands where your hand is. Strong: the cue and the bridge come to you from far. Off: only the trigger puts the cue on your hand.");
        _showsLine = config.Bind(Section, "ShowMyLine", true, "Your friend may see your line.");
        _mayJump = config.Bind(Section, "JumpShots", true, "A cue that is lifted high can make the ball jump.");
        _hasSecondTouch = config.Bind(Section, "SecondTouch", true,
            "A cue that goes on hits the cue ball again when another ball right in front has stopped it, as on a real table.");
        _isStrict = config.Bind(Section, "DoubleHits", false,
            "Touching the ball twice is a foul, as on a real table. Counts from the next game on, for both of you when you begin it.");
        _isCalled = config.Bind(Section, "Calls", true,
            "A ball only counts if it was meant. Straight pots need no word. Counts from the next game on, for both of you when you begin it.");
        _length = config.Bind(Section, "Length", MatchLength.Normal,
            "How long a match is. Counts from the next game on, for both of you when you begin it.");
        _cloth = config.Bind(Section, "Cloth", ClothSpeed.Normal,
            "How far a ball rolls. Snooker has a fast cloth unless you choose Slow. Counts from the next game on, for both of you when you begin it.");
        _isOneHanded = config.Bind(Section, "OneHand", false, "One controller: its trigger lays the cue on a rest.");
        _doesChalkCount = config.Bind(Section, "ChalkMatters", false,
            "The tip slips more easily with every shot, until you touch the chalk on the table with it.");
        _vibration = config.Bind(Section, "Vibration", 1f, new ConfigDescription(
            "How strongly the cue vibrates.", new AcceptableValueRange<float>(0f, 1.5f)));
    }

    /// <summary>Hooks, messages, and what the wall calls.</summary>
    public static void Register()
    {
        PoolWire.Register();
        PoolWire.OnTable = HeardTable;
        PoolWire.MatchWith = Evening.MatchWith;
        PoolWire.CueOf = CueOf;
        PoolWire.Onlooker = Evening.Onlooker;
        HallGames.LeavePool = () => Leave(null);
        HallGames.SeenPool = TryLookAt;
        HallGames.IsPoolOn = () => _isAt || Talk.IsFriendAtTable;
        HallGames.FriendsAtPool = Talk.FriendsAtTable;
        HallGames.KnowsPool = Talk.KnowsPool;
        HallGames.AskFriend = AskFriend;
        HallGames.IsAsked = () => Talk.DoesFriendOffer && _isSwitchAsked;
        HallGames.Answer = isYes => Talk.Answer(isYes, TennisHub.Now);
        // Only noted: this comes in the middle of reading a message.
        HandSync.PeerFound += () => _isSomebodyNew = true;
    }

    /// <summary>Every frame: friends, alarms, the panel, and the sounds of the strike that may come.</summary>
    public static void Tick()
    {
        double now = TennisHub.Now;
        bool isOn = IsOn;
        HallGames.TakeCue = isOn ? Take : null;
        TennisPlace.TakeCue = isOn ? Took : null;
        Evening.HasNoTennis = !HallGames.HasTennis;
        if (_isAt && MustLeave(isOn, out string why))
        {
            Plugin.Log.LogInfo($"The pool is over for now: {why ?? $"on {isOn}, in the hall {HallStand.IsHeld}, table {(bool)_root}, same ship {_ship && TennisPlace.Ship == _ship}"}");
            Leave(why);
        }
        LookAround(now, isOn);
        CarryOut(now);
        if (_isAt)
        {
            Play(now);
        }
        SendAll();
        ShowAboard(now);
        PoolWire.Tick();
    }

    /// <summary>The session has ended. Everything back as it was.</summary>
    public static void Reset()
    {
        Leave(null);
        Evening.Clear();
        LookAway();
        Safely(ClearTable);
        PoolWire.Reset();
        ForgetFriends();
    }

    /// <summary>
    /// It failed too often and is off until the game starts again. Reset has forgotten who is there, so the friend would
    /// stand there with a ghost for the rest of the evening. He is told right here.
    /// </summary>
    public static void TurnedOff()
    {
        _isBroken = true;
        HallGames.TakeCue = null;
        TennisPlace.TakeCue = null;
        SayGone();
    }

    private static void SayGone()
    {
        Talk.SayGone();
        SendAll();
    }

    // ---------- Coming and going ----------

    /// <summary>A hand has closed around a cue on the wall. 0 is the left one, which is the hand that holds it from now on.</summary>
    internal static void TakeCue(int hand)
    {
        SubRoot ship = TennisPlace.Ship;
        if (_isAt || !ship || !IsOn || !TennisHub.MayVisit || TennisStand.IsHeld)
        {
            return;
        }
        if (!XRSettings.enabled && HallHands.Instead == null)
        {
            GameMessages.Show("You need a headset to play pool.");
            return;
        }
        Side end = Talk.FreeEnd;
        if (end == Side.None)
        {
            GameMessages.Show("The table is taken.");
            return;
        }
        double now = TennisHub.Now;
        Settle();
        PutRoot(ship, TablePlan.Of(Evening.RulesFor(Evening.LastGame).Table));
        Talk.Place = FreePlace(ship, now);
        _plan.StandAt(Talk.Place);
        int plays = HandFor(hand);
        HallHands.IsCueLeft = plays == 0;
        if (!HallStand.Take(ship, _plan, Guest))
        {
            ClearTable(); // Shown again in this frame if a friend plays.
            GameMessages.Show("You can't play right now. Close all windows and hold both controllers.");
            return;
        }
        _isAt = true;
        try
        {
            PoolHands.IsLeft = plays == 0;
            Cue.Arrive();
            ArriveAnew(now);
            if (!Evening.Take(now))
            {
                Leave("The table is taken.");
                return;
            }
            Build(ship);
            HearCue(SoundStock.CueOut);
            TellOfOldFriend();
            bool isTold = true;
            if (plays != hand)
            {
                PoolBoard.Tell(plays == 0 ? "Cue in your left hand, as last time" : "Cue in your right hand, as last time");
            }
            if (TableEyes.IsSitting && !_isEasySaid && _steady.Value == SteadyHelp.Off)
            {
                _isEasySaid = true;
                PoolBoard.Tell("Sitting? \"Aiming help\" on the panel makes it easier.");
            }
            else if (_lineHelp.Value == LineHelp.Off && HandHint.Count("pool-line-off", 3))
            {
                PoolBoard.Tell("Your aiming line is off. \"Aiming help\" on the panel shows it."); // One press switches three things off.
            }
            else
            {
                isTold = plays != hand;
            }
            if (!isTold && HallHands.HasLowerButtons && HandHint.Count("pool-buttons", 3)) // Not on the panel: these two are quicker.
            {
                PoolBoard.Tell(plays == 0 ? "X: stand behind the ball. A: bend down." : "A: stand behind the ball. X: bend down.");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("pool-build", $"The pool table couldn't be built. {e}");
            Guest.Broken();
        }
    }

    /// <summary>The settings, where they are needed. They can be changed in the middle of a shot.</summary>
    private static void Settle()
    {
        Evening.Wants = new PoolWants { Length = _length.Value, Cloth = _cloth.Value, IsCalled = _isCalled.Value, IsStrict = _isStrict.Value };
        Talk.Help = new PoolHelp { Line = _lineHelp.Value, HasTipDot = _hasTipDot.Value, Steady = _steady.Value, ShowsLine = _showsLine.Value };
        if (_isAt)
        {
            HallStand.WaitWithHeight(_isLow || Cue.IsPlanted || Cue.Held >= 0 ? float.PositiveInfinity : LooksAlongCue);
            if (HallStand.TryEyes(out Vector3 eyes, out _))
            {
                V3 at = PoolAxes.ToTable(eyes);
                Talk.Place = _plan.EndAt(PoolStandPlan.SpotOf(at.x, at.y)); // A friend who comes isn't put there.
            }
        }
    }

    /// <summary>At which end I am put. Not where a friend's body stands, whether he has a cue or not.</summary>
    private static Side FreePlace(SubRoot ship, double now)
    {
        bool isAtHead = false, isAtFoot = false;
        foreach (ushort player in Players)
        {
            bool isSeen = IsAboard(player) && !Talk.HasJustCome(player, now); // Else his body may still be at the table that we leave.
            GameObject body = isSeen ? NitroxBridge.BodyOf(NitroxBridge.FindRemote(player)) : null;
            Side end = body ? _plan.EndAt(HallSums.Ground(ship.transform.InverseTransformPoint(body.transform.position))) : Side.None;
            isAtHead |= end == Side.A;
            isAtFoot |= end == Side.B;
        }
        return Talk.FreePlace(isAtHead, isAtFoot);
    }

    /// <summary>Where the table stands.</summary>
    private static void PutRoot(SubRoot ship, TablePlan table)
    {
        if (!_root || _ship != ship)
        {
            ClearTable();
            _ship = ship;
            _root = new GameObject("HundoBuddy pool").transform;
            _root.SetParent(ship.transform, false);
        }
        _root.localPosition = HeightOf(table);
        _plan = new PoolStandPlan(_root, table);
    }

    /// <summary>A cue slides out of its place on the wall, or back into it.</summary>
    private static void HearCue(string sound)
    {
        if (MainCamera.camera && _ship)
        {
            SoundStock.Play(sound, MainCamera.camera.transform.position, 1f, _ship.transform);
        }
    }

    private static Vector3 HeightOf(TablePlan table) => new(HallRoom.MiddleX, HallRoom.Floor + (float)table.BedHeight, HallRoom.MiddleZ);

    private static void Build(SubRoot ship)
    {
        PoolLook.Build(_root, _plan.Table);
        PoolBoard.Build(_root, _plan.Table);
        PoolSpeaker.Want();
        HallPanel.Build(_root, button => PoolPages.Button(button), PoolPages.IsPair);
        HallRoom.Build(ship, HallKind.Pool);
    }

    /// <summary>Whatever ends it at once, without a question.</summary>
    /// <param name="why">For the player. Null when they know anyway.</param>
    private static bool MustLeave(bool isOn, out string why)
    {
        why = null;
        if (!isOn || !HallStand.IsHeld || !_root || !_ship || TennisPlace.Ship != _ship)
        {
            return true;
        }
        if (Evening.IsShared && !PoolWire.IsThere)
        {
            why = "Something went wrong with the connection of the table. See the log.";
            return true;
        }
        return false;
    }

    /// <summary>Out of the hall, with everything back as it was. Safe to call at any time.</summary>
    /// <param name="said">One line for the player, or null.</param>
    internal static void Leave(string said)
    {
        if (TennisStand.HasGuest) // I and the game's buttons come first, everything else can wait. The tennis isn't ours to end.
        {
            Safely(HallStand.Give);
        }
        if (!_isAt)
        {
            return;
        }
        _isAt = false;
        Safely(Evening.Leave);
        Safely(PoolFriend.LetGo);
        Safely(HallRoom.Clear);
        Safely(HallPanel.Clear);
        Safely(PoolSpeaker.Clear);
        Safely(ClearTable); // Shown again in this frame if a friend goes on playing.
        FriendsCue.Clear();
        ForgetWatches();
        if (said != null)
        {
            GameMessages.Show(said);
        }
    }

    private static void ClearTable()
    {
        PoolLook.Clear();
        PoolBoard.Clear();
        if (_root)
        {
            UnityEngine.Object.Destroy(_root.gameObject);
        }
        _root = null;
        _ship = null;
        _isShownAboard = false;
    }

    private static void Safely(Action part)
    {
        try
        {
            part();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("pool-leave-" + part.Method.Name, $"Something of the pool table couldn't be put away. {e}");
        }
    }

    /// <summary>A part of it failed too often. The rest of the game goes on without a table.</summary>
    public void Broken()
    {
        _isBroken = true;
        Leave("Something went wrong at the table. See the log.");
        SayGone();
    }
}
