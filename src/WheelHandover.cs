using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Take the wheel!" Somebody aboard closes a hand on the wheel while a friend steers, taps them on the shoulder or clicks
/// the taken seat. The pilot feels it and reads one line. When they let go of the wheel or get up, the other one sits down.
///
/// Nitrox gives the ship to whoever sits at the helm and to nobody else, and keeps moving it from the last pilot's game
/// until then. So the pilot's own game gets them up, and only then the other one clicks the seat, as if by hand. Everything
/// about the ship's movement stays Nitrox's. The ship itself goes on through the cruise control: the old pilot's game keeps
/// it going, and hands over the speed, heading and depth (see ShipCruise).
///
/// Every message can be lost and every player can drop out in between, so each side also looks at what Nitrox shows of the
/// other one, and gives up by itself after a few seconds. Nobody is moved who didn't agree.
/// </summary>
internal static class WheelHandover
{
    private enum Step { None, Asked, Heard, SitsDown, Seated }

    private const float LookEvery = 0.25f, AskAgain = 2f;
    private const float WatchesFor = 5.5f; // Seconds in which the other one should be sitting.
    private const float LockWatch = 8f;

    private static float _reach = 2.5f; // Metres from your eyes to the seat.

    private static readonly HookGuard Guard = new("asking for the wheel");
    private static readonly HandContact[] Taps = { new(), new() };
    private static readonly FingerCurls Fingers = new();
    private static readonly List<ushort> Friends = new();
    private static readonly WheelGiving Giving = new();

    private static ConfigEntry<bool> _enabled;
    private static float _nextLook;

    // The one who asks.
    private static PilotingChair _chair; // Where a friend steers the ship you are on, or null.
    private static ushort _pilot;
    private static Step _step;
    private static SubRoot _ship;
    private static PilotingChair _seat;
    private static int _number;
    private static float _since, _nextClick, _nextTry, _nextAsk;
    private static Course _course;
    private static bool _sails; // The ship already goes on by itself here, the way the pilot had it.
    private static object _lock;
    private static float _lockUntil;

    // The pilot who is asked.
    private static bool _asked;
    private static SubRoot _mine;
    private static ushort _asker;
    private static int _theirNumber;
    private static float _askedAt;

    // The pilot who gave it away.
    private static SubRoot _given;
    private static float _givenAt;
    private static bool _wentBefore;

    /// <summary>Makes the setting. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config) =>
        _enabled = config.Bind("Cyclops", "TakeTheWheel", true,
            "Ask a friend for the Cyclops's wheel: close your hand on it while they steer, tap them on the shoulder, or click the seat. "
            + "They let go of the wheel or get up, and you sit down in their place while the ship sails on.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.WheelAsk, Received);
        Hooks.Add(Hooks.Game, "PilotingChair", "OnHandClick", typeof(WheelHandover), prefix: nameof(OnHandClick_Prefix));
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("a friend's wheel", new FriendsWheel());
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        bool look = now >= _nextLook;
        if (look)
        {
            _nextLook = now + LookEvery;
            FindPilot();
            WatchLock(now);
        }
        TapOnTheShoulder(now);
        if (_step != Step.None)
        {
            WaitForIt(now, look);
        }
        if (_asked)
        {
            Decide(now, look);
        }
        if (_given is object && look)
        {
            WatchSeat(now);
        }
    }

    /// <summary>Called when a multiplayer session ends.</summary>
    public static void Reset()
    {
        _step = Step.None;
        _chair = _seat = null;
        _ship = _mine = _given = null;
        _asked = false;
        _lock = null;
        _nextAsk = 0f;
    }

    private static string Name(ushort id) => NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id);

    private static bool SitsThere(ushort id, SubRoot ship)
    {
        PilotingChair helm = NitroxBridge.HelmOf(NitroxBridge.FindRemote(id));
        return helm && helm.subRoot == ship;
    }

    private static bool Send(WheelWord word, ushort to, int number, Course course)
    {
        WheelRules.Pack(to, number, course, out Vector3 position, out Quaternion rotation);
        return PeerEvents.Send(PeerEvents.WheelAsk, (byte)word, position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        WheelRules.Unpack(position, rotation, out int who, out int number, out Course course);
        if (!NitroxBridge.InSession(out ushort me) || who != me)
        {
            return;
        }
        var word = (WheelWord)data;
        if (word == WheelWord.Ask)
        {
            BeAsked(sender, number);
        }
        else if (_step != Step.None && sender == _pilot && number == _number)
        {
            Hear(word, course);
        }
    }

    // ---------- Asking ----------

    private static void FindPilot()
    {
        _chair = null;
        SubRoot ship = _enabled.Value && HandSync.AnyPeer && _step == Step.None ? ShipLife.Aboard() : null;
        if (!ship || HelmControls.Steering())
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            PilotingChair helm = NitroxBridge.HelmOf(NitroxBridge.FindRemote(id));
            if (helm && helm.subRoot == ship && FromSeat(helm) <= _reach)
            {
                _chair = helm;
                _pilot = id;
                return;
            }
        }
    }

    private static float FromSeat(PilotingChair chair) =>
        MainCamera.camera ? Vector3.Distance(MainCamera.camera.transform.position, chair.sittingPosition.position) : float.MaxValue;

    private static bool CanAsk => _chair && _step == Step.None && Time.unscaledTime >= _nextAsk;

    private static void Ask()
    {
        _number = _number % 100000 + 1;
        if (!Send(WheelWord.Ask, _pilot, _number, default))
        {
            return;
        }
        _step = Step.Asked;
        _since = Time.unscaledTime;
        _seat = _chair;
        _ship = _chair.subRoot;
        _course = default;
        GameMessages.Show($"You asked {Name(_pilot)} for the wheel.", "You asked another player for the wheel.");
    }

    // Prefix on PilotingChair.OnHandClick(hand). Nitrox asks its server for the seat as always, which says no as long as a
    // friend sits there. So the click asks the friend as well.
    public static void OnHandClick_Prefix(PilotingChair __instance)
    {
        if (!Guard.On || !CanAsk || !ReferenceEquals(__instance, _chair))
        {
            return;
        }
        try
        {
            Ask();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void TapOnTheShoulder(float now)
    {
        if (!Hooks.SubmersedVr || !CanAsk || !HandSync.DrawnHands.TryGetValue(_pilot, out RemoteVrHands friend) || !friend
            || !PetTouch.HandsFree(out bool left, out bool right))
        {
            return;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            if (!(hand == 0 ? left : right) || !HelmWheelHands.IsTracked(hand, now)
                || !HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion turn))
            {
                continue;
            }
            Vector3 palm = wrist + turn * HelmWheelHands.Palm(hand);
            if (friend.TryShoulder(palm, out Vector3 shoulder)
                && Taps[hand].Step(now, Vector3.Distance(palm, shoulder)) == HandContact.Result.Met && IsOpen(hand))
            {
                Haptics.Buzz((Haptics.Hand)hand, 0.08f, 60f, 0.7f);
                Ask();
                return;
            }
        }
    }

    private static bool IsOpen(int hand) =>
        !FingerCapture.Read(Fingers) || (Fingers.Flags & (hand == 0 ? HandCodec.FlagLeft : HandCodec.FlagRight)) == 0
        || !HighFives.IsFist(hand == 0 ? Fingers.Left : Fingers.Right);

    // ---------- Waiting for the answer, and sitting down ----------

    private static void Hear(WheelWord word, Course course)
    {
        switch (word)
        {
            case WheelWord.Heard when _step == Step.Asked:
                _step = Step.Heard;
                break;
            case WheelWord.Given:
                _course = course;
                if (_step is Step.Asked or Step.Heard)
                {
                    SitDown();
                }
                break;
            case WheelWord.No when _step is Step.Asked or Step.Heard:
                if (SitsThere(_pilot, _ship))
                {
                    Stop($"{Name(_pilot)} keeps the wheel.", "The other player keeps the wheel.");
                }
                else
                {
                    SitDown(); // They have got up since.
                }
                break;
        }
    }

    private static void WaitForIt(float now, bool look)
    {
        if (!_seat || ShipLife.Aboard() != _ship || !Player.main.IsAlive())
        {
            Stop(null);
            return;
        }
        if (_step is Step.Asked or Step.Heard)
        {
            if (look && !SitsThere(_pilot, _ship))
            {
                SitDown(); // They got up, or are gone. Their answer may still come, or is lost.
            }
            else if (_step == Step.Asked && now - _since > WheelRules.HeardWithin)
            {
                Stop($"{Name(_pilot)}'s game doesn't know how to hand over the wheel. Ask them to get up.",
                    "The other game doesn't know how to hand over the wheel.");
            }
            else if (now - _since > WheelRules.AskerWaits)
            {
                Stop($"{Name(_pilot)} keeps the wheel.", "The other player keeps the wheel.");
            }
            return;
        }
        if (HelmControls.Steering() == _ship)
        {
            SailOn(now);
        }
        else if (_step == Step.Seated)
        {
            Stop(null); // Up again already.
        }
        else if (now - _since > WheelRules.SitsWithin)
        {
            Stop("The wheel is free: sit down at the helm.");
        }
        else
        {
            KeepGoing(now);
            if (now >= _nextClick && CanSit())
            {
                _nextClick = now + WheelRules.ClickEvery;
                _seat.OnHandClick(Player.main.guiHand);
            }
        }
    }

    private static void SitDown()
    {
        _step = Step.SitsDown;
        _since = Time.unscaledTime;
        _nextClick = _nextTry = 0f;
        _sails = false;
        _lock = null;
        if (Hooks.SubmersedVr && CanSit())
        {
            ViewFade.Dark(stay: true); // You are about to be put in the seat. It ends by itself after a second.
        }
    }

    private static bool CanSit() =>
        Player.main.GetMode() == Player.Mode.Normal && !Player.main.cinematicModeActive && HelmControls.HandsFree() && FromSeat(_seat) <= _reach;

    /// <summary>
    /// Takes over how the ship was going, as soon as Nitrox lets this game move it. On a monitor that is a second before
    /// you sit. By then the ship would have lost almost half its speed.
    /// </summary>
    private static void KeepGoing(float now)
    {
        if (!_sails && _course.Push != 0f && now >= _nextTry)
        {
            _nextTry = now + LookEvery;
            _sails = ShipCruise.TakeOver(_ship, _course);
        }
    }

    /// <summary>In the seat.</summary>
    private static void SailOn(float now)
    {
        if (_step != Step.Seated)
        {
            _step = Step.Seated;
            _since = now;
            if (Hooks.SubmersedVr)
            {
                ViewFade.Lift();
                Haptics.Buzz(Haptics.Hand.Both, 0.08f, 80f, 0.6f);
            }
            GameMessages.Show("You have the wheel.");
        }
        KeepGoing(now); // The message with the course may come after the seat was seen to be free.
        if (_sails)
        {
            ShipCruise.Settle(stop: false);
        }
        if (_sails || now - _since > 2f)
        {
            Stop(null);
        }
    }

    private static void Stop(string text, string logged = null)
    {
        if (_step == Step.SitsDown)
        {
            // Nitrox may give us the ship without the seat, even a moment from now. Then nobody else could ever sit there.
            _lock = _ship ? NitroxBridge.SharedId(_ship) : null;
            _lockUntil = Time.unscaledTime + LockWatch;
            if (_sails)
            {
                ShipCruise.Settle(stop: true);
            }
            if (Hooks.SubmersedVr)
            {
                ViewFade.Lift();
            }
        }
        _step = Step.None;
        _ship = null;
        _seat = _chair = null;
        _nextAsk = Time.unscaledTime + AskAgain;
        if (text != null)
        {
            GameMessages.Show(text, logged);
        }
    }

    private static void WatchLock(float now)
    {
        if (_lock == null)
        {
            return;
        }
        if (now > _lockUntil || HelmControls.Steering())
        {
            _lock = null;
        }
        else if (!Player.main.cinematicModeActive && NitroxBridge.HoldsFirmly(_lock))
        {
            NitroxBridge.HoldLoosely(_lock);
            _lock = null;
        }
    }

    // ---------- Being asked ----------

    private static void BeAsked(ushort sender, int number)
    {
        SubRoot ship = HelmControls.Steering();
        if (!ship && !_asked)
        {
            // You got up while the question was on its way. The ship may still go on by itself.
            _asker = sender;
            _theirNumber = number;
            _mine = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender));
            Give(seated: false, Time.unscaledTime);
            return;
        }
        if (!_enabled.Value || NitroxBridge.SubRootOf(NitroxBridge.FindRemote(sender)) != ship || (_asked && _asker != sender))
        {
            Send(WheelWord.No, sender, number, default);
            return;
        }
        _asked = true;
        _asker = sender;
        _theirNumber = number;
        _mine = ship;
        _askedAt = Time.unscaledTime;
        Giving.Ask(HelmWheel.IsHeld);
        Send(WheelWord.Heard, sender, number, default);
        string how = HelmWheel.IsHeld ? "Let go with both hands to hand it over." : "Get up to hand it over.";
        GameMessages.Show($"{Name(sender)} would like the wheel. {how}", "Another player would like the wheel. " + how);
        Haptics.Buzz(Haptics.Hand.Both, 0.1f, 80f, 0.8f);
        Haptics.Buzz(Haptics.Hand.Both, 0.1f, 80f, 0.8f, 0.2f);
    }

    private static void Decide(float now, bool look)
    {
        if (!_mine || _mine.subDestroyed || (look && NitroxBridge.SubRootOf(NitroxBridge.FindRemote(_asker)) != _mine))
        {
            Refuse(); // Nobody is there to take it.
        }
        else if (HelmControls.Steering() != _mine || !Player.main.IsAlive())
        {
            Give(seated: false, now); // You got up, or you are dead. The seat is free either way.
        }
        else if (Hooks.SubmersedVr && Giving.Step(Time.unscaledDeltaTime, HelmWheel.IsHeld, HandsAreAway(now)))
        {
            Give(seated: true, now);
        }
        else if (now - _askedAt > WheelRules.PilotDecides)
        {
            Refuse();
        }
    }

    private static void Refuse()
    {
        _asked = false;
        _mine = null;
        Send(WheelWord.No, _asker, _theirNumber, default);
    }

    private static bool HandsAreAway(float now)
    {
        Vector3 stick = GameInput.GetMoveDirection();
        return HelmControls.HandsFree() && !HelmSeat.Shifting && !LeverRules.Steers(stick.x) && !LeverRules.Steers(stick.y)
            && IsAway(0, now) && IsAway(1, now);
    }

    private static bool IsAway(int hand, float now) =>
        !HandDesk.Busy(hand) && HelmWheelHands.IsTracked(hand, now) && HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion turn)
        && WheelRules.IsAway(_mine.transform.InverseTransformPoint(wrist + turn * HelmWheelHands.Palm(hand)));

    private static void Give(bool seated, float now)
    {
        SubRoot ship = _mine;
        _asked = false;
        _mine = null;
        _wentBefore = ShipCruise.Keeps(ship);
        Course course = ShipCruise.LetGo(ship, seated);
        if (seated)
        {
            ViewFade.Dark(stay: false);
            Player.main.TryEject();
            if (HelmControls.Steering())
            {
                ShipCruise.Settle(stop: !_wentBefore);
                Send(WheelWord.No, _asker, _theirNumber, default);
                return;
            }
        }
        Send(WheelWord.Given, _asker, _theirNumber, course);
        GameMessages.Show($"{Name(_asker)} takes the wheel.", "Another player takes the wheel.");
        _given = ship;
        _givenAt = now;
    }

    private static void WatchSeat(float now)
    {
        if (!_given || SitsThere(_asker, _given))
        {
            _given = null;
        }
        else if (now - _givenAt > WatchesFor)
        {
            _given = null;
            ShipCruise.Settle(stop: !_wentBefore);
            GameMessages.Show($"{Name(_asker)} didn't sit down at the helm.", "The other player didn't sit down at the helm.");
        }
    }

    /// <summary>The wheel, while a friend steers. Closing your hand on it only asks.</summary>
    private sealed class FriendsWheel : Grab
    {
        public override int Rank => HandDesk.Control;

        public override bool Ready(Player player) => CanAsk;

        public override float Distance(int hand, HandPlace at) => WheelRules.FromRim(_chair.subRoot.transform.InverseTransformPoint(at.Palm));

        public override bool Take(int hand, HandPlace at)
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.08f, 60f, 0.7f);
            Ask();
            return false;
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }
}
