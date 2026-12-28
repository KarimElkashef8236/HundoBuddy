using System;
using System.Collections.Generic;
using HundoBuddy.Art;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy.Halls;

/// <summary>A game of a friend at which one can look. Each conductor says it for his own.</summary>
internal struct SeenHall
{
    /// <summary>Whom one sees, by his number in Nitrox.</summary>
    public ushort Player;

    /// <summary>What everything of the game hangs on.</summary>
    public Transform Table;

    /// <summary>What the game needs, from the middle of the table to both sides.</summary>
    public Vector2 Half;

    /// <summary>What he has around him. Null: his HundoBuddy doesn't say it.</summary>
    public Surroundings? Room;

    /// <summary>There is a free place at the table, and his HundoBuddy knows "Play me".</summary>
    public bool CanStepIn;
}

/// <summary>
/// Looking on from inside the hall: "Watch" at the games wall puts you beside the table, in the room that whoever plays has
/// around him. You have both hands free, walk with the left stick and turn with the right one, and are as tall as always,
/// whether you sit or stand. On the panel beside you is "Play me".
///
/// What there is to be seen is drawn by the conductors of the two games, the same as for somebody who only stands in the
/// ship. This is about you alone: where you stand, the room, the panel and the ways out. Every one of them goes through
/// Leave, which gives everything back.
/// </summary>
internal sealed class HallWatcher : IHallGuest
{
    /// <summary>The buttons that only this panel has. A guest's begin at 100.</summary>
    internal enum Button : byte { PlayMe = 100, OtherSide, TakeBack }

    private const double PanelEvery = 0.1, GoneFor = 2.0, FarFor = 1.0; // Seconds.
    private const float FadeIn = 0.5f, FadeOut = 0.3f;
    private const float TableTop = 0.76f, LowestPanel = -0.05f;         // Metres over the floor, and over that.
    private const float Beside = 40f, TooFar = 1.5f;                    // Degrees to the right, metres.
    private const float TurnFrom = 0.7f, TurnAgain = 0.4f, TurnBy = 30f;

    private static readonly HookGuard Guard = new("looking on from inside the hall");
    private static readonly HallWatcher Me = new();
    private static readonly HallWatch Danger = new();
    private static readonly List<ushort> Players = new();
    private static readonly List<Vector2> Others = new();
    private static readonly Transform[] Tips = new Transform[2], Middles = new Transform[2];
    private static readonly Vector3 Nowhere = new(0f, 100f, 0f); // Both controllers are lost. No button is up there.
    private static readonly PanelButton[] Free = { (PanelButton)Button.PlayMe, (PanelButton)Button.OtherSide, PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave },
        Taken = { (PanelButton)Button.OtherSide, PanelButton.StandHere, PanelButton.GameMenu, PanelButton.Leave },
        Asking = { (PanelButton)Button.TakeBack, PanelButton.GameMenu, PanelButton.Leave }, BackOnly = { PanelButton.Back };

    private static HallKind _kind;
    private static SeenHall _seen;
    private static SubRoot _ship;
    private static Transform _home; // The middle of the table top in the ship's axes, whichever table stands there.
    private static WatchPlan _plan;
    private static bool _isBroken, _isHallShown, _isTurned, _isTrigger;
    private static double _goneSince, _farSince, _nextPanel, _saidUntil;
    private static string _said, _titleShown, _title, _titleName;
    private static PanelButton[] _buttonsShown;
    private static Vector3 _press;
    private static readonly Vector3[] Points = { Nowhere, Nowhere }; // The fingertips of both hands. The press is one of them.
    private static int _pressedBy;
    private static readonly Action<int> PressesWith = hand =>
    {
        _press = Points[hand];
        _pressedBy = hand;
    };

    /// <summary>The game at which I look from inside the hall. None: I am not there.</summary>
    public static HallKind Kind => _kind;

    // ---------- Coming and going ----------

    /// <summary>"Watch" was pressed on the wall.</summary>
    public static void Come(HallKind kind)
    {
        SubRoot ship = TennisPlace.Ship;
        if (_kind != HallKind.None || TennisStand.IsHeld || !ship)
        {
            return;
        }
        if (!XRSettings.enabled && HallHands.Instead == null)
        {
            GameMessages.Show("Walk to the table in the middle of the ship. You see them play there.");
            return;
        }
        if (_isBroken || !HallGames.TrySee(kind, out _seen))
        {
            GameMessages.Show("There is nothing to watch right now.");
            return;
        }
        try
        {
            HallRoom.Follow(_seen.Room);
            HallRoom.Build(ship, kind);
            _home = new GameObject("HundoBuddy looks on").transform;
            _home.SetParent(TennisHall.Place, false);
            _home.localPosition = new Vector3(HallRoom.MiddleX, HallRoom.Floor + TableTop, HallRoom.MiddleZ);
            _plan = new WatchPlan(_home, _seen.Half);
            _plan.Choose(OthersIn(ship));
            if (!TennisHall.Place || !HallStand.Take(ship, _plan, Me))
            {
                PutAway();
                GameMessages.Show("You can't watch right now. Close all windows and hold both controllers.");
                return;
            }
            _kind = kind;
            _ship = ship;
            _goneSince = _farSince = -1;
            _nextPanel = _saidUntil = 0;
            _titleShown = _titleName = null;
            _isTurned = _isTrigger = _isHallShown = false;
            HallPanel.Build(_home, Words, (_, _) => false);
            FindFingers();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hall-watch", $"You can't watch from the hall. {e}");
            Me.Broken();
        }
    }

    /// <summary>Where the others stand, so that I am not put into one of them.</summary>
    private static List<Vector2> OthersIn(SubRoot ship)
    {
        Players.Clear();
        Others.Clear();
        if (NitroxBridge.InSession(out _))
        {
            NitroxBridge.RemotePlayerIds(Players);
        }
        foreach (ushort player in Players)
        {
            object remote = NitroxBridge.FindRemote(player);
            GameObject body = NitroxBridge.SubRootOf(remote) == ship ? NitroxBridge.BodyOf(remote) : null;
            if (body)
            {
                Others.Add(HallSums.Ground(ship.transform.InverseTransformPoint(body.transform.position)));
            }
        }
        return Others;
    }

    /// <summary>Out of the hall, with everything back as it was. Safe to call at any time.</summary>
    /// <param name="said">One line for the player, or null.</param>
    public static void Leave(string said)
    {
        if (_kind == HallKind.None)
        {
            return;
        }
        _kind = HallKind.None;
        HallGames.Asks.TakeBack(TennisHub.Now);
        if (ReferenceEquals(TennisStand.Guest, Me))
        {
            Safely(HallStand.Give); // I and the game's buttons come first.
        }
        Safely(PutAway);
        if (said != null)
        {
            GameMessages.Show(said);
        }
    }

    private static void PutAway()
    {
        HallRoom.Follow(null);
        HallPanel.Clear();
        HallRoom.Clear();
        Danger.Clear();
        if (_home)
        {
            UnityEngine.Object.Destroy(_home.gameObject);
        }
        _home = null;
        _plan = null;
        _ship = null;
        _seen = default;
    }

    private static void Safely(Action part)
    {
        try
        {
            part();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("watch-leave-" + part.Method.Name, $"Something of the hall couldn't be put away. {e}");
        }
    }

    /// <summary>It has failed too often. One still sees the game from the ship.</summary>
    public void Broken()
    {
        _isBroken = true;
        Leave("Something went wrong in the hall. See the log.");
        Safely(PutAway); // Also when it never got as far as being there.
    }

    // ---------- Every frame ----------

    public static void Tick(double now)
    {
        if (_kind == HallKind.None)
        {
            return;
        }
        try
        {
            Stay(now);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            if (!Guard.On)
            {
                Me.Broken();
            }
        }
    }

    private static void Stay(double now)
    {
        if (!HallStand.IsHeld || !ReferenceEquals(TennisStand.Guest, Me) || !_ship || TennisPlace.Ship != _ship || !_home)
        {
            Leave(null); // He has died, the ship is lost, the session has ended.
            return;
        }
        if (!StillPlays(now))
        {
            Leave("The game is over for now.");
            return;
        }
        Danger.Look(_ship, now);
        HallRoom.Follow(_seen.Room);
        ShowHall(Danger.MayShowHall);
        Move();
        Panel(now);
        if (_kind != HallKind.None)
        {
            HallRoom.Tick();
        }
    }

    /// <summary>They still play this game, or have gone over to the other one, and I with them. A short gap is nothing.</summary>
    private static bool StillPlays(double now)
    {
        HallKind other = _kind == HallKind.Pool ? HallKind.Tennis : HallKind.Pool;
        if (HallGames.TrySee(_kind, out SeenHall seen))
        {
            _seen = seen;
        }
        else if (HallGames.TrySee(other, out seen))
        {
            _seen = seen;
            _kind = other;
            _isHallShown = false; // The room makes way for the other table.
            HallGames.Asks.TakeBack(now);
            HallRoom.Build(_ship, other);
        }
        else
        {
            _goneSince = _goneSince < 0 ? now : _goneSince;
            return now - _goneSince < GoneFor;
        }
        _goneSince = -1;
        _plan.Half = _seen.Half;
        return true;
    }

    private static void ShowHall(bool isShown)
    {
        // In an alarm a room is gone in this very picture, so that you see what is wrong with your ship. The dark hall fades.
        bool isInTheWay = !isShown && Danger.Need != ShipNeed.None && HallRoom.IsShown;
        if (isShown != _isHallShown || isInTheWay)
        {
            _isHallShown = isShown;
            HallRoom.Fade(isShown, isShown ? FadeIn : isInTheWay ? 0f : FadeOut, _seen.Table);
        }
        else if (_seen.Table)
        {
            TennisHall.Keep(_seen.Table);
        }
    }

    /// <summary>The left stick walks, the right one turns, as everywhere in the ship. Before the arms are posed for this picture.</summary>
    private static void Move()
    {
        if (!HallStand.IsLocked)
        {
            _isTurned = true; // The stick may still be over from the menu.
            return;
        }
        HallHands.Read(0, out HallHands.Reading left);
        HallHands.Read(1, out HallHands.Reading right);
        _isTrigger = left.Trigger || right.Trigger;
        int turn = Turn(right.Stick, ref _isTurned);
        if (turn != 0)
        {
            HallStand.TurnBy(TurnBy * turn);
        }
        HallStand.Walk(left.Stick, Time.unscaledDeltaTime);
    }

    /// <summary>One turn for each push of the stick to the side. Up and down is something else.</summary>
    internal static int Turn(Vector2 stick, ref bool isTurned)
    {
        float aside = Math.Abs(stick.x);
        if (aside < TurnAgain)
        {
            isTurned = false;
            return 0;
        }
        if (isTurned || aside < TurnFrom || aside < Math.Abs(stick.y))
        {
            return 0;
        }
        isTurned = true;
        return stick.x > 0f ? 1 : -1;
    }

    // ---------- The panel ----------

    private static void Panel(double now)
    {
        if (now >= _nextPanel)
        {
            _nextPanel = now + PanelEvery;
            ShowPage(now);
        }
        bool isCalled = HallHands.IsCalled, hasEyes = HallStand.TryEyes(out Vector3 eyes, out Quaternion way);
        float heading = hasEyes ? StandSums.Heading(way) : 0f;
        HoldDoes does = PoolPages.Hold(false, hasEyes && HallPanel.IsFar(eyes, heading));
        HallPanel.Ring(PoolPages.Ring(does));
        if (isCalled && does == HoldDoes.GameMenu)
        {
            HallStand.OpenMenu();
        }
        else if (hasEyes && (isCalled || HallStand.IsTurning || IsLeftBehind(eyes, now)))
        {
            HallPanel.Bring(eyes, heading, isCalled && !RadioPanel.IsFaced ? 0f : Beside, LowestPanel);
        }
        if (HallPanel.TryPressed(!Danger.IsWindowOpen, Time.unscaledTime, out PanelButton button, Points, PressesWith))
        {
            _nextPanel = 0; // What it has done is shown at once.
            Press(button, now);
        }
    }

    /// <summary>I have walked away from it and stand somewhere else now.</summary>
    private static bool IsLeftBehind(Vector3 eyes, double now)
    {
        bool isFar = !RadioPanel.IsFaced && !RadioPanel.IsReached && TennisPanel.TryAt(out Vector3 panel) && (panel - eyes).sqrMagnitude > TooFar * TooFar;
        _farSince = !isFar ? -1 : _farSince < 0 ? now : _farSince;
        return isFar && now - _farSince > FarFor;
    }

    private static void ShowPage(double now)
    {
        bool isTurning = HallStand.IsTurning, isAsking = HallGames.Asks.IsAsking;
        string title = Danger.Alarm ?? (isTurning ? "Turn the way you want to look, look ahead and pull a trigger." : now < _saidUntil ? _said
            : isAsking ? "Waiting for the answer" : Title());
        PanelButton[] buttons = isTurning ? BackOnly : isAsking ? Asking : _seen.CanStepIn ? Free : Taken;
        if (title != _titleShown || !ReferenceEquals(buttons, _buttonsShown))
        {
            if (_titleShown == null && HallStand.TryEyes(out Vector3 eyes, out Quaternion way))
            {
                HallPanel.Bring(eyes, StandSums.Heading(way), Beside, LowestPanel); // Not between me and the table.
            }
            _titleShown = title;
            _buttonsShown = buttons;
            HallPanel.Show(title, buttons);
        }
        HallPanel.ShowBelow(_seen.Room == null ? PanelButton.Surroundings : PanelButton.None);
    }

    private static string Title()
    {
        string name = HallGames.NameOf(_seen.Player);
        if (name != _titleName)
        {
            _titleName = name;
            _title = $"You watch {name}";
        }
        return _title;
    }

    /// <summary>A line of ours, for a few seconds.</summary>
    private static void Say(string line, double now)
    {
        _said = line;
        _saidUntil = now + 4;
        _nextPanel = 0;
    }

    private static string Words(PanelButton button) => (Button)button switch
    {
        Button.PlayMe => "Play me",
        Button.OtherSide => "Other side",
        Button.TakeBack => "Never mind",
        _ => null,
    };

    private static void Press(PanelButton button, double now)
    {
        if (TableEyes.Press(button, out string said, out bool isRefused))
        {
            if (isRefused)
            {
                PlayingHand.Refused(_pressedBy);
            }
            Say(said, now);
            return;
        }
        switch (button)
        {
            case PanelButton.Back:
                HallStand.StopTurning();
                return;
            case PanelButton.StandHere:
                HallStand.FaceHead();
                return;
            case PanelButton.GameMenu:
                HallStand.OpenMenu();
                return;
            case PanelButton.Surroundings:
                HallRoom.Next();
                return;
            case PanelButton.Leave:
                Leave(null);
                return;
        }
        switch ((Button)button)
        {
            case Button.PlayMe when _seen.CanStepIn:
                HallGames.Asks.Ask(_seen.Player, _kind, now);
                break;
            case Button.TakeBack:
                HallGames.Asks.TakeBack(now);
                break;
            case Button.OtherSide when HallStand.TryEyes(out Vector3 eyes, out _):
                _plan.ChooseAcross(HallSums.Ground(eyes + _home.localPosition));
                HallStand.MoveTo(_plan.Spot, _plan.Yaw, byHead: false);
                _titleShown = null; // The panel comes along.
                break;
        }
    }

    /// <summary>What has become of "Play me". With a yes I am out of here already.</summary>
    internal static void Answered(StepNews news, double now)
    {
        if (_kind != HallKind.None && news is StepNews.No or StepNews.NoAnswer)
        {
            Say(HallGames.NameOf(_seen.Player) + (news == StepNews.No ? ": not now" : " doesn't answer"), now);
        }
    }

    // ---------- What the hub asks ----------

    /// <summary>
    /// Only the fingertip: walking and turning come earlier, before the arms are posed. It is the one that is nearest to
    /// something it can press: my panel, or the radio I am at. The other hand just hangs there. The panel follows both, so
    /// that one that hangs right at it doesn't keep the other from pressing.
    /// </summary>
    public void Frame(in HallFrame frame)
    {
        if (!_home || !TennisPanel.TryAt(out _))
        {
            return;
        }
        _press = Points[0] = Points[1] = Nowhere;
        float nearest = float.MaxValue;
        for (int hand = 0; hand < 2; hand++)
        {
            HallHands.Read(hand, out HallHands.Reading reading);
            if (!reading.IsSeen || !TryTip(hand, in reading, out Vector3 tip))
            {
                continue;
            }
            Points[hand] = tip;
            float far = RadioPanel.Away(_home.TransformPoint(tip));
            if (far == float.MaxValue)
            {
                far = 1f + TennisPanel.Away(tip); // The panel follows both hands. The radio only knows this one.
            }
            if (far < nearest)
            {
                nearest = far;
                _press = tip;
            }
        }
    }

    /// <summary>The end of the first finger of my own hand as it is drawn, or where it would be on this controller.</summary>
    private static bool TryTip(int hand, in HallHands.Reading reading, out Vector3 tip)
    {
        if (Tips[hand] && Middles[hand])
        {
            Vector3 joint = Tips[hand].position;
            tip = _home.InverseTransformPoint(joint + (joint - Middles[hand].position).normalized * 0.02f);
            return true;
        }
        HallHands.Fist(hand, out _, out _, out _, out Vector3 finger);
        bool isThere = HallStand.TryToTable(out ToTable way);
        tip = isThere ? way.Point(reading.Place + reading.Way * finger) : default;
        return isThere;
    }

    private static void FindFingers()
    {
        Transform body = Player.main.armsController ? Player.main.armsController.transform : null;
        Middles[0] = FingerPad.Bone(body, "L", "point_mid");
        Tips[0] = FingerPad.Bone(body, "L", "point_mid/hand_L_point_tip");
        Middles[1] = FingerPad.Bone(body, "R", "point_mid");
        Tips[1] = FingerPad.Bone(body, "R", "point_mid/hand_R_point_tip_rig");
    }

    public Vector3 PressPoint => _press;

    public bool IsTriggerHeld => _isTrigger;

    public bool IsGripTight => false;
}
