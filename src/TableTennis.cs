using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

using PlayMode = HundoBuddy.Tennis.PlayMode; // Unity has one, too.

/// <summary>
/// The table tennis table: who is at it, what is played, and the way out.
///
/// It brings the parts together. The place (TennisPlace) says that somebody took a bat, the talk (TennisTalk) knows who
/// stands where and when a match begins, the game (TennisGame) is what is being played, and the pages (TennisPages) say
/// what the panel offers. This only carries out what they decide.
///
/// Nobody waits for anybody: whoever is alone at the table has the computer at the other end from the first second. And
/// nobody can be stuck: every way out goes through Leave, which gives everything back, one thing after the other, even
/// when one of them fails.
/// </summary>
internal static partial class TableTennis
{
    internal enum Games { One = 1, Three = 3, Five = 5, Seven = 7 }

    private const string Section = "TableTennis";
    private static readonly ModVersion FirstWithRubbers = new(0, 8, 0); // Also the first that lets the winner of the lot choose.
    private const float LookEvery = 0.25f; // Seconds between two looks at who is there.
    private const float StandsStill = 3f, AwaitsServe = 8f; // Seconds. Whoever waits for a serve stands still and bends his knees.

    private static readonly TennisTalk Talk = new(Environment.TickCount);
    private static readonly TennisGame Game = new(() => TennisHub.Now);
    private static readonly TennisButtons Buttons = new(Game, Talk, Say);
    private static readonly System.Random Chance = new();
    private static readonly Action<int> Take = TakeBat;

    private static ConfigEntry<bool> _table, _changeEnds, _stepWithStick;
    private static ConfigEntry<HelpLevel> _help;
    private static ConfigEntry<Games> _bestOf;
    private static ConfigEntry<ServeRules> _serveRules;
    private static ConfigEntry<BatKind> _redSide, _blackSide;
    private static ConfigEntry<BallColour> _ballColour;
    private static ConfigEntry<float> _vibration;

    private static bool _isAt; // You have a bat in the hand.
    private static Side _end;  // Where you were put.
    private static Transform _builtOn; // The TableRoot that has a table on it.
    private static bool _isTableShown, _isBroken;

    /// <summary>You are at the table with a friend, so nothing big may be sent.</summary>
    public static bool IsPlaying => _isAt && Talk.HasOpponent;

    public static void Bind(ConfigFile config)
    {
        _table = config.Bind(Section, "Table", true, "A table tennis table in the middle room of the Cyclops. Take a bat to play.");
        _help = config.Bind(Section, "Help", HelpLevel.ALittle,
            "Real: nothing helps you, and the edge of the bat is a real edge. It goes well with the serve rule Strict. A little: saves what the "
            + "headset gets wrong. A lot: saves most near misses. Your friend sees what you chose. Counts from the next game on.");
        _bestOf = config.Bind(Section, "BestOf", Games.Three, "How many games a match has at most.");
        _serveRules = config.Bind(Section, "ServeRules", ServeRules.Normal,
            "How exact a serve has to be. Easy: the first bad serve of each point is played again.");
        _changeEnds = config.Bind(Section, "ChangeEnds", true, "Change ends after each game, as in a real match.");
        _redSide = config.Bind(Section, "RedSide", BatKind.AllRound,
            "The rubber on the red side of your bat. Spinny is fast and grips more. Slow is calmer: it counts your swing at 70 %, "
            + "but not with Real. Long pimples and anti send spin back turned round, and sound duller. Counts from the next game on.");
        _blackSide = config.Bind(Section, "BlackSide", BatKind.AllRound, "The rubber on the black side of your bat, with the same choice.");
        KeepOldBat(config);
        _ballColour = config.Bind(Section, "BallColour", BallColour.White, "The colour of the ball.");
        _stepWithStick = config.Bind(Section, "StepWithStick", true, "Small steps with the stick of your free hand, for small rooms.");
        _vibration = config.Bind(Section, "Vibration", 1f, new ConfigDescription(
            "How strongly the bat vibrates.", new AcceptableValueRange<float>(0f, 1.5f)));
        TableEyes.Bind(config); // This and the next one are for the pool as well.
        PlayingHand.Bind(config);
    }

    /// <summary>Up to 0.7.0 one choice was for both sides. Whoever had made it keeps it.</summary>
    private static void KeepOldBat(ConfigFile config)
    {
        ConfigEntry<BatKind> both = config.Bind(Section, "Bat", BatKind.AllRound);
        BatKind kind = both.Value;
        config.Remove(both.Definition); // First, or it would be written down again and win over every later choice.
        if (kind != BatKind.AllRound)
        {
            _redSide.Value = _blackSide.Value = kind;
        }
    }

    /// <summary>There is a table tennis on this PC, and it works.</summary>
    internal static bool IsOn => _table != null && _table.Value && !_isBroken;

    private static Rubbers Bat => new(_redSide.Value, _blackSide.Value);

    public static void Register()
    {
        TennisPlace.Register();
        TennisStand.Register();
        TennisLook.Register();
        TennisWire.Register();
        TennisHall.Register();
        TennisPlace.OnBatTaken = hand => HallGames.Took(HallKind.Tennis, hand);
        HallGames.SayAtTennis = Say;
        HallGames.LeaveTennis = () => Leave(null);
        HallGames.IsTennisOn = () => _isAt || Talk.IsFriendAtTable;
        HallGames.FriendsAtTennis = Talk.FriendsAtTable;
        TennisLook.Game = Game;
        TennisHub.Play = Game.Play;
        TennisHub.TakeNews = Game.TryNews;
        TennisHub.OnBroken = Broken;
        TennisWire.OnTable = HeardTable;
        TennisWire.MatchWith = MatchWith;
        RegisterLooking();
        // Only noted: this comes in the middle of reading a message.
        HandSync.PeerFound += () => _isSomebodyNew = true;
        // With Nitrox, leaving closes the game at once, and no session ends.
        Application.quitting += Closing;
    }

    private static MatchRules Rules => new()
    {
        Mode = PlayMode.Match,
        Serve = _serveRules.Value,
        BestOf = (byte)_bestOf.Value,
        ChangeEnds = _changeEnds.Value,
    };

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        double now = TennisHub.Now;
        bool isOn = IsOn;
        HallGames.TakeBat = isOn && TennisHub.IsFine ? Take : null;
        TennisPlace.IsOn = isOn || PoolTable.IsOn; // The cues hang there, too.
        TennisPlace.Tick(); // First: without a ship there is no table to stand at any more.
        if (_isAt && MustLeave(isOn, out string why))
        {
            Leave(why);
        }
        LookAround(now, isOn);
        if (_isAt)
        {
            Play(now);
        }
        CarryOut(now);
        SendAll();
        ShowTable();
        LookOn(now);
        TennisWire.Tick();
        Save(Time.unscaledTime);
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Leave(null);
        LookAway();
        Calls.Clear();
        Talk.Clear();
        Safely(ClearTable);
        TennisPlace.Reset();
        TennisWire.Reset();
        Players.Clear();
        SeenSince.Clear();
        _isSomebodyNew = _isAnnounced = false;
        _announcedShip = null;
        _sign = null;
        SaveNow();
    }

    /// <summary>
    /// Tick has failed too often and isn't called any more. Reset has forgotten who is there and what was still to be said,
    /// so the friend would have stood there with a ghost for the rest of the evening. He is told right here.
    /// </summary>
    public static void TurnedOff()
    {
        _isBroken = true;
        HallGames.TakeBat = null;
        Talk.SayGone();
        SendAll();
    }

    /// <summary>A part of it failed too often. The rest of the game goes on without a table.</summary>
    private static void Broken()
    {
        _isBroken = true;
        Leave("Something went wrong at the table. See the log.");
    }

    // ---------- Coming and going ----------

    /// <param name="hand">0 is the left one. It has the bat, unless you have changed hands the last time.</param>
    internal static void TakeBat(int hand)
    {
        SubRoot ship = TennisPlace.Ship;
        if (_isAt || !ship || !_table.Value || _isBroken || !TennisHub.IsFine || TennisStand.HasGuest)
        {
            return;
        }
        if (!XRSettings.enabled && TennisGame.AutoPlay == null)
        {
            GameMessages.Show("You need a headset to play table tennis.");
            return;
        }
        Side end = Talk.FreeEnd;
        if (end == Side.None)
        {
            GameMessages.Show("The table is taken.");
            return;
        }
        Settle();
        int plays = HandFor(hand);
        TennisHands.IsLeft = plays == 0;
        LoadFit();
        if (!TennisStand.Take(ship, end, false))
        {
            GameMessages.Show("You can't play right now. Close all windows and hold both controllers.");
            return;
        }
        LookAway(); // From here on it is my own game that is drawn and heard here.
        _isAt = true;
        Talk.Join(TennisHub.Now);
        try
        {
            BuildTable();
            TennisPanel.Build(TennisPlace.TableRoot);
            TennisSound.Build();
            HallRoom.Build(ship, HallKind.Tennis);
            ArriveAt(end);
            if (Game.Kind == GameKind.None)
            {
                KnockUp();
            }
            if (plays != hand)
            {
                Say(plays == 0 ? "Bat in your left hand, as last time" : "Bat in your right hand, as last time");
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-build", $"The table couldn't be built. {e}");
            Broken();
        }
    }

    /// <summary>The settings, where they are needed. They can be changed in the middle of a rally.</summary>
    private static void Settle()
    {
        TennisHub.Bat = Game.Kind == GameKind.None ? Bat : Game.Bat; // The one that strikes the ball, too.
        Talk.Help = _help.Value;
        Talk.IsFriendNew = Talk.HasOpponent && PeerCheck.Knows(Talk.Opponent, FirstWithRubbers);
        if (Game.Match != null)
        {
            Game.Match.IsFriendNew = Talk.IsFriendNew;
        }
        TennisHub.Vibration = _vibration.Value;
        TennisHub.MayStep = _stepWithStick.Value;
        TennisStand.Patience = !Game.IsBallDead ? float.PositiveInfinity : Game.Picture.IsBallHeld ? AwaitsServe : StandsStill;
        TennisLook.Ball = _ballColour.Value;
    }

    /// <summary>Whatever ends it at once, without a question.</summary>
    /// <param name="why">For the player. Null when they know anyway.</param>
    private static bool MustLeave(bool isOn, out string why)
    {
        why = null;
        if (!isOn || !TennisStand.IsHeld || !TennisPlace.Ship || !TennisPlace.TableRoot)
        {
            return true;
        }
        if (Talk.HasOpponent && !TennisWire.IsThere)
        {
            why = "Something went wrong with the connection of the table. See the log.";
            return true;
        }
        return false;
    }

    /// <summary>
    /// Every way out ends here: the button, a death, a lost ship, a lost server, a mistake of ours. Safe to call at any
    /// time. You and the game's buttons come first, everything else can wait.
    /// </summary>
    private static void Leave(string said)
    {
        if (!TennisStand.HasGuest) // Whoever plays pool in the hall isn't ours to throw out.
        {
            Safely(TennisStand.Give);
        }
        if (!_isAt)
        {
            return;
        }
        _isAt = false;
        Safely(PutMatchAway);
        Safely(TennisHub.Stop);
        Talk.Leave();
        Game.Stop();
        Safely(StopTuning);
        Safely(HallRoom.Clear);
        Safely(TennisPanel.Clear);
        Safely(TennisSound.Clear);
        Safely(TennisBoard.Clear);
        Safely(ClearTable); // Shown again in this frame if a friend goes on playing.
        ForgetPages();
        ForgetWatches();
        _question = null;
        if (said != null)
        {
            GameMessages.Show(said);
        }
    }

    private static void Safely(Action part)
    {
        try
        {
            part();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("tennis-leave-" + part.Method.Name, $"Something of the table tennis table couldn't be put away. {e}");
        }
    }

    // ---------- The table that everybody sees ----------

    /// <summary>It stands there while somebody has a bat, and is folded otherwise.</summary>
    private static void ShowTable()
    {
        // Never in the middle of a pool table: a friend with an older HundoBuddy may play tennis while you play pool.
        bool isAtPool = TennisStand.HasGuest && HallWatcher.Kind != HallKind.Tennis;
        bool isShown = TennisPlace.TableRoot && (_isAt || (Talk.IsFriendAtTable && !isAtPool));
        if (TennisPlace.TableRoot)
        {
            TennisLook.WantModels(); // Early, or the first match begins at the plain table.
        }
        if (isShown)
        {
            BuildTable();
        }
        if (isShown == _isTableShown)
        {
            return;
        }
        _isTableShown = isShown;
        TennisPlace.Unfold(isShown);
        if (isShown)
        {
            TennisLook.ShowTable(true);
        }
        else
        {
            Safely(ClearTable);
            TennisPlace.TurnEnds(false);
        }
    }

    private static void BuildTable()
    {
        Transform root = TennisPlace.TableRoot;
        if (_builtOn == root)
        {
            return;
        }
        Safely(ClearTable); // It may have stood in another ship.
        _builtOn = root;
        TennisLook.Build(root);
        TennisBoard.Build(root);
        _isTableShown = false;
    }

    private static void ClearTable()
    {
        _builtOn = null;
        _isTableShown = false;
        _shownCount = -1;
        TennisPlace.Unfold(false);
        TennisLook.Clear();
        TennisBoard.Clear();
    }
}
