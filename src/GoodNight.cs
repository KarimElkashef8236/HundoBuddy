using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Good night: a way to end an evening together.
///
/// Rest both open hands on the wheel for three seconds while nobody steers, and your friends aboard are asked. They do
/// the same, or press the button. After you have all slept in the ship's beds, everyone is asked too, which is also the
/// way without a headset. Once all have said yes, the ship stops, the lights go down, and everyone reads what the
/// evening was like. Nobody is made to leave.
///
/// Everyone says only for themselves that they are ready, again and again while they are. When all are, the game with the
/// lowest player number says good night to all, so that it begins for everyone or for nobody.
/// </summary>
internal static class GoodNight
{
    // What a message is about. The numbers before are WelcomeAboard's.
    internal const byte FirstStage = 2;
    private const byte Ready = 2, NotYet = 3, Night = 4;

    private enum Answer { None, Yes, No }

    // Seconds, and metres from the middle of the wheel.
    private static float _holdFor = 3f, _waits = 60f, _asks = 25f, _lasts = 120f, _afterSleep = 5f, _palmReach = 0.4f;
    private static readonly ModVersion First = new(0, 7, 0); // An older one never answers, so it isn't waited for.
    private const float RepeatEvery = 3f, HeardFor = 9f, LookEvery = 0.25f, PulseEvery = 0.6f;

    private static readonly WallPanel Panel = new("HundoBuddyGoodNight");
    private static readonly Dictionary<ushort, float> ReadyAt = new();
    private static readonly List<ushort> Crew = new(); // The friends aboard this ship who can say good night.

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship;
    private static Answer _answer; // Pressed on the panel. Dealt with in the next frame, because the panel is still busy then.
    private static bool _ready, _isNight, _pageWaits, _friendSteers, _palmsDone;
    private static float _readyUntil, _panelUntil, _nextWord, _nextLook, _palmsSince = -1f, _nextPulse, _quietUntil;
    private static float _sleptAt = float.PositiveInfinity, _nightAt = float.NegativeInfinity;
    private static ushort? _askedBy;

    // How it was when the evening began. Not forgotten with the session: a dropout doesn't begin a new evening.
    private const float Break = 1800f, Settles = 60f; // Seconds.
    private static Guid _logOf;
    private static float _began, _playedAt = float.NegativeInfinity, _logAt, _nextNote;
    private static int _metres, _fires;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "GoodNight", true,
            "Rest both open hands on the Cyclops's wheel for three seconds, or sleep together, to end the evening: when all of you agree, the ship stops, the lights go down and you read how it was. The game stays open.");

    // ---------- Every frame ----------

    public static void Tick()
    {
        SubRoot ship = _on.Value && ShipHome.InSession ? ShipLife.Aboard() : null;
        float now = Time.unscaledTime;
        if (ShipHome.InSession && now >= _nextNote)
        {
            _nextNote = now + 1f;
            RememberTheStart(now);
        }
        if (!ReferenceEquals(ship, _ship))
        {
            Forget();
            _ship = ship;
        }
        if (!ship)
        {
            return;
        }
        if (!Player.main.IsAlive())
        {
            if (_ready || _isNight || Panel.Exists)
            {
                Forget();
            }
            return;
        }
        Answer answer = _answer;
        _answer = Answer.None;
        if (Panel.Exists)
        {
            if (answer != Answer.None || now >= _panelUntil)
            {
                Close(answer, now);
            }
            else
            {
                Panel.Tick(now, near: true);
            }
        }
        if (_isNight)
        {
            if (_pageWaits && CanRead())
            {
                _pageWaits = false;
                ShowPage(ship, now);
            }
            else if (now >= _panelUntil)
            {
                Close(Answer.None, now);
            }
            return;
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            LookWhoIsReady(ship, now);
        }
        FollowPalms(ship, now);
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Forget();
        _ship = null;
        _quietUntil = 0f;
        _nightAt = float.NegativeInfinity;
    }

    private static void Forget()
    {
        _ready = false;
        if (_isNight && _ship)
        {
            ShipLights.ShowFor(_ship, 0, 0f);
        }
        _isNight = _pageWaits = _friendSteers = false;
        _askedBy = null;
        _answer = Answer.None;
        _palmsSince = -1f;
        _sleptAt = float.PositiveInfinity;
        ReadyAt.Clear();
        Panel.Remove();
    }

    /// <summary>Everyone was in bed, and the night has passed. Called by SleepTogether.</summary>
    public static void YouSlept() => _sleptAt = Time.unscaledTime + _afterSleep;

    // ---------- Who wants to ----------

    private static void LookWhoIsReady(SubRoot ship, float now)
    {
        NitroxBridge.RemotePlayerIds(Crew);
        _friendSteers = false;
        for (int i = Crew.Count - 1; i >= 0; i--)
        {
            object friend = NitroxBridge.FindRemote(Crew[i]);
            bool aboard = ReferenceEquals(NitroxBridge.SubRootOf(friend), ship);
            _friendSteers |= aboard && NitroxBridge.HelmOf(friend);
            if (!aboard || !PeerCheck.Knows(Crew[i], First))
            {
                Crew.RemoveAt(i);
            }
        }
        if (_ready)
        {
            if (now >= _readyUntil || Crew.Count == 0)
            {
                _ready = false;
                GameMessages.Show("Nobody said good night back. Maybe a little later.");
            }
            else if (now >= _nextWord)
            {
                Say(Ready, now);
            }
        }
        if (_ready && AllReady(Crew, ReadyAt, now) && NitroxBridge.InSession(out ushort me) && me < Lowest(Crew))
        {
            Say(Night, now);
            Begin(ship, now);
            return;
        }
        ushort? who = _ready ? null : Someone(Crew, ReadyAt, now);
        if (_askedBy != null && who == null)
        {
            _askedBy = null; // They changed their mind, or left.
            Panel.Remove();
        }
        if (Panel.Exists || _ready || now < _quietUntil || !MayAsk())
        {
            return;
        }
        if (who is ushort asks)
        {
            _askedBy = asks;
            Ask(ship, $"{ChatText.Literal(NitroxBridge.NameOf(NitroxBridge.FindRemote(asks), asks))} would like to call it a night.", now);
            Haptics.Buzz(Haptics.Hand.Both, 0.06f, 100f, 0.4f);
        }
        else if (now >= _sleptAt)
        {
            bool late = now - _sleptAt > _waits; // You were at the helm or in the PDA all the while.
            _sleptAt = float.PositiveInfinity;
            if (Crew.Count > 0 && !late)
            {
                Ask(ship, "Slept well? This would be a good moment to stop for today.", now);
            }
        }
    }

    /// <summary>Whether all of them said so a moment ago. Never when nobody else is there.</summary>
    internal static bool AllReady(List<ushort> crew, Dictionary<ushort, float> readyAt, float now) =>
        crew.Count > 0 && crew.TrueForAll(id => readyAt.TryGetValue(id, out float at) && now - at < HeardFor);

    internal static ushort? Someone(List<ushort> crew, Dictionary<ushort, float> readyAt, float now)
    {
        foreach (ushort id in crew)
        {
            if (readyAt.TryGetValue(id, out float at) && now - at < HeardFor)
            {
                return id;
            }
        }
        return null;
    }

    internal static ushort Lowest(List<ushort> crew)
    {
        ushort lowest = ushort.MaxValue;
        foreach (ushort id in crew)
        {
            lowest = Math.Min(lowest, id);
        }
        return lowest;
    }

    /// <summary>Whether you stand there with nothing in the way: no menu, PDA, bed, helm or ladder.</summary>
    private static bool MayAsk()
    {
        Player player = Player.main;
        PDA pda = player.GetPDA();
        return HelmControls.HandsFree() && player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive && !(pda && pda.isInUse);
    }

    /// <summary>False, and says so, when something is wrong with the ship.</summary>
    private static bool SayReady(float now)
    {
        if (!WelcomeAboard.IsCalm(_ship))
        {
            GameMessages.Show("Not now. The ship needs you first.");
            RefusedPress.Buzz();
            return false;
        }
        _ready = true;
        _readyUntil = now + _waits;
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 90f, 0.8f);
        Say(Ready, now);
        if (!AllReady(Crew, ReadyAt, now))
        {
            GameMessages.Show("Good night, then. Your friends aboard are asked now.");
        }
        return true;
    }

    private static void Say(byte stage, float now)
    {
        _nextWord = now + RepeatEvery;
        PeerEvents.Send(PeerEvents.Welcome, stage, ShipId.Pack(ShipId.Of(_ship), 0), Quaternion.identity);
    }

    /// <summary>Called by WelcomeAboard, which gets the messages for both.</summary>
    public static void Heard(ushort sender, byte stage, Vector3 position)
    {
        SubRoot ship = _ship;
        if (!_on.Value || !ship || !ShipId.Unpack(position, out long id, out _) || ShipId.Of(ship) != id)
        {
            return;
        }
        float now = Time.unscaledTime;
        switch (stage)
        {
            case Ready:
                if (now - _nightAt < _waits / 2f)
                {
                    if (now >= _nextWord)
                    {
                        Say(Night, now); // It has begun here, and they missed it.
                    }
                    break;
                }
                ReadyAt[sender] = now;
                if (!_ready && now < _quietUntil && now >= _nextWord)
                {
                    Say(NotYet, now); // You were asked a moment ago, and said no.
                }
                break;
            case NotYet:
                ReadyAt.Remove(sender);
                if (_ready)
                {
                    _ready = false;
                    GameMessages.Show($"{ChatText.Literal(NitroxBridge.NameOf(NitroxBridge.FindRemote(sender), sender))} would like to stay a little longer.",
                        logged: "Another player would like to stay a little longer.");
                }
                break;
            case Night when _ready:
                Begin(ship, now);
                break;
        }
    }

    // ---------- Hands on the wheel ----------

    private static void FollowPalms(SubRoot ship, float now)
    {
        if (!Hooks.SubmersedVr || !XRSettings.enabled || Crew.Count == 0 || !OnWheel(ship, now))
        {
            _palmsSince = -1f;
            _palmsDone = false;
            return;
        }
        if (_palmsDone || _ready)
        {
            _palmsDone = true; // Take them off first.
            return;
        }
        if (_palmsSince < 0f)
        {
            _palmsSince = now;
            _nextPulse = now + PulseEvery; // Whoever only passes by feels nothing.
        }
        else if (now - _palmsSince >= _holdFor)
        {
            _palmsSince = -1f;
            _palmsDone = true;
            SayReady(now);
        }
        else if (now >= _nextPulse)
        {
            _nextPulse = now + PulseEvery;
            Haptics.Buzz(Haptics.Hand.Both, 0.03f, 80f, 0.15f + 0.15f * (now - _palmsSince));
        }
    }

    /// <summary>Both your hands lie open on the wheel, and nobody is at it.</summary>
    private static bool OnWheel(SubRoot ship, float now)
    {
        // How near you are comes first, because this is asked every frame.
        if (_friendSteers || !ShipLife.EyesIn(ship, out Vector3 eyes) || (eyes - HelmWheelShape.Hub).sqrMagnitude > 2.25f || !MayAsk()
            || Inventory.main.GetHeld() != null || !HelmWheelInput.Ready())
        {
            return false;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            if (HelmWheelInput.Closed(hand) || HandDesk.Busy(hand) || !HelmWheelHands.IsTracked(hand, now)
                || !HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion way)
                || (ship.transform.InverseTransformPoint(wrist + way * HelmWheelHands.Palm(hand)) - HelmWheelShape.Hub).sqrMagnitude > _palmReach * _palmReach)
            {
                return false;
            }
        }
        return true;
    }

    // ---------- What you see ----------

    private static void Ask(SubRoot ship, string text, float now)
    {
        const float Width = 1500f, Height = 700f;
        Open(ship, Width, Height, 0.7f, now + _asks);
        WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, 130f, Width - 120f, 380f), 105f, TextAlignmentOptions.Center).text = text;
        AddButton(-355f, -215f, 660f, "Good night", Answer.Yes);
        AddButton(355f, -215f, 660f, "Not yet", Answer.No);
    }

    private static void Begin(SubRoot ship, float now)
    {
        _ready = false;
        _askedBy = null;
        _isNight = _pageWaits = true;
        _nightAt = now;
        _panelUntil = now + _lasts;
        ReadyAt.Clear();
        Panel.Remove();
        ShipCruise.Stop(ship);
        ShipLights.ShowFor(ship, MoodLook.Dimmed, _lasts);
        WelcomeAboard.Ring(now);
    }

    /// <summary>Not while a menu or the PDA is in front of you, or you look through the outside cameras.</summary>
    private static bool CanRead()
    {
        Player player = Player.main;
        PDA pda = player.GetPDA();
        return HelmControls.HandsFree() && !(pda && pda.isInUse) && (MainCamera.camera.transform.position - player.transform.position).sqrMagnitude < 4f;
    }

    private static void ShowPage(SubRoot ship, float now)
    {
        const float Width = 2100f, Height = 1650f;
        Open(ship, Width, Height, 0.95f, now + _lasts);
        WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, 690f, Width - 120f, 170f), 140f, TextAlignmentOptions.Center).text = "Good night";
        WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, 130f, Width - 160f, 900f), 72f, TextAlignmentOptions.TopLeft).text = Summary(now);
        TextMeshProUGUI leave = WallPanel.Text(Panel.Root, new HelmPadLayout.Spot(0f, -450f, Width - 160f, 200f), 66f, TextAlignmentOptions.Center);
        leave.text = EveningWords.Leave;
        leave.color = WallPanel.Faint;
        AddButton(0f, -690f, 700f, "Close", Answer.No);
    }

    /// <summary>In front of you, wherever you stand and look. From then on it stays there, like a picture on a stand.</summary>
    private static void Open(SubRoot ship, float width, float height, float metres, float until)
    {
        _panelUntil = until;
        Transform eyes = MainCamera.camera.transform;
        Vector3 ahead = Vector3.ProjectOnPlane(eyes.forward, ship.transform.up).normalized;
        if (ahead.sqrMagnitude < 0.5f)
        {
            ahead = ship.transform.forward; // You look straight up or down.
        }
        if (Physics.Raycast(eyes.position, ahead, out RaycastHit wall, metres + 0.1f, ~(1 << LayerID.Player), QueryTriggerInteraction.Ignore))
        {
            metres = Mathf.Max(0.4f, wall.distance - 0.1f);
        }
        Vector3 place = eyes.position + ahead * metres - ship.transform.up * 0.08f;
        Panel.Open(ship, ship.transform.InverseTransformPoint(place),
            Quaternion.Inverse(ship.transform.rotation) * Quaternion.LookRotation(ahead, ship.transform.up), width, height);
    }

    private static void AddButton(float x, float y, float width, string text, Answer answer)
    {
        WallButton button = Panel.Button(new HelmPadLayout.Spot(x, y, width, 190f), () => text, () => _answer = answer);
        WallPanel.Text(button.Plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, width - 40f, 170f), 100f, TextAlignmentOptions.Center).text = text;
    }

    private static void Close(Answer answer, float now)
    {
        Panel.Remove();
        if (_isNight)
        {
            _isNight = _pageWaits = false;
            ShipLights.ShowFor(_ship, 0, 0f);
            _quietUntil = now + _waits;
            return;
        }
        _askedBy = null;
        if (answer != Answer.Yes || !SayReady(now))
        {
            _quietUntil = now + _waits; // Not again at once.
            Say(NotYet, now);
        }
    }

    // ---------- The evening ----------

    private static void RememberTheStart(float now)
    {
        if (now - _playedAt > Break)
        {
            _began = now;
            _logOf = default;
        }
        _playedAt = now;
        LogBook book = ShipsLog.IsOn ? ShipsLog.BookFor(null) : null;
        if (book == null)
        {
            return;
        }
        if (book.Ship != _logOf)
        {
            _logOf = book.Ship;
            _logAt = now;
        }
        // The friends' part of the log takes a moment to arrive, and most of what it adds is from other evenings.
        if (now - _logAt < Settles)
        {
            _metres = book.Metres;
            _fires = book.Fires;
        }
    }

    private static string Summary(float now)
    {
        int minutes = (int)((now - _began) / 60f);
        LogBook book = ShipsLog.IsOn ? ShipsLog.BookFor(null) : null;
        return book == null ? EveningWords.Page(EveningWords.Sums(minutes, 0, 0), new List<LogBook.Entry>())
            : EveningWords.Page(EveningWords.Sums(minutes, book.Metres - _metres, book.Fires - _fires), EveningWords.Since(book.Shown, book.PlayedFrom));
    }
}
