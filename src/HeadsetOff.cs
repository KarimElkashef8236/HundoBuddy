using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// You took the headset off. Your avatar would just stand there, and your friend would go on talking to it. So their game
/// shows a cup over your head, and says when something happens to you that you can't see. When you are back, one line
/// tells you what you missed.
///
/// It also says once, to both of you, when a battery is nearly empty. See HeadsetWatch for how it knows all this.
/// </summary>
internal static class HeadsetOff
{
    /// <summary>Says how busy the headset is. See HeadsetSense.Look.</summary>
    internal delegate bool HeadsetReader(out int level, out bool connected);

    private const float LookEvery = 0.1f, AskEvery = 0.5f, BatteryEvery = 30f;
    private const float SayEvery = 5f, Silence = 16f; // Seconds. Whoever comes later hears it that way as well.
    private const float DangerEvery = 1f, NotAgainFor = 20f;
    private const float AirAt = 45f;     // Seconds of air. Earlier than the usual warning: you have to be fetched first.
    private const float HitAt = 5f;      // Health lost at once.
    private const float ReadyFor = 1.5f; // Seconds until you can read again.
    private const float RememberFor = 20f; // Seconds away. For less there is nothing to tell.

    private sealed class Friend
    {
        public string Name;
        public GameObject Body;
        public Component Around; // The ship, the base or the lifepod that he is in, or null.
        public float HeardAt;
        public readonly HeadsetSign Sign = new();
    }

    private static readonly Dictionary<ushort, Friend> Friends = new();
    private static readonly List<ushort> Gone = new();
    private static readonly BatteryWatch[] Batteries = { new(), new(), new() };

    private static ConfigEntry<bool> _on, _battery;
    private static HeadsetWatch _watch = new();
    private static HeadsetReader _read = HeadsetSense.Look; // Can be exchanged, to try this out without a headset.
    private static int _level = HeadsetWatch.Unknown;
    private static bool _connected = true, _known;
    private static float _nextLook, _nextAsk, _nextBattery, _nextSay, _nextDanger;

    // While you are away.
    private static float _since, _health, _healthBefore, _airSaid, _hurtSaid, _tellAt = float.PositiveInfinity;
    private static string _toTell;
    private static bool _died;
    private static SubRoot _ship;
    private static Vector3 _shipWas;

    /// <summary>Whether you took the headset off.</summary>
    internal static bool IsAway { get; private set; }

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Together", "HeadsetOff", true,
            "When somebody takes the VR headset off, a cup and \"be right back\" show over their head, and the others hear when they are in danger.");
        _battery = config.Bind("Together", "LowBattery", true,
            "Tells you and your friend once when the battery of your headset or a controller is below 15 percent, if SteamVR knows it.");
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.HeadsetOff, Received);
        Art.ModelStock.Want(HeadsetSign.Model);
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (Hooks.SubmersedVr && XRSettings.enabled && Player.main && MainCamera.camera && !WaitScreen.IsWaiting)
        {
            Watch(now);
            if (_battery.Value && now >= _nextBattery)
            {
                _nextBattery = now + BatteryEvery;
                if (NitroxBridge.InSession(out _))
                {
                    CheckBatteries();
                }
            }
        }
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            GameMessages.Show(_toTell);
        }
        ShowSigns(now);
    }

    public static void Reset()
    {
        foreach (Friend friend in Friends.Values)
        {
            friend.Sign.Remove();
        }
        Friends.Clear();
        IsAway = false;
        _watch = new HeadsetWatch();
        _tellAt = float.PositiveInfinity;
        _ship = null;
    }

    // ---------- You ----------

    private static void Watch(float now)
    {
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        if (now >= _nextAsk)
        {
            _nextAsk = now + AskEvery;
            _known = _read(out _level, out _connected) && NitroxBridge.InSession(out _);
        }
        if (!_known)
        {
            return;
        }
        Transform head = MainCamera.camera.transform; // Its place within its parent is where the headset is in the room.
        if (_watch.See(now, _level, _connected, head.localPosition, head.localRotation))
        {
            if (_watch.IsOff)
            {
                GoAway(now);
            }
            else
            {
                ComeBack(now);
            }
        }
        if (!IsAway)
        {
            return;
        }
        if (now >= _nextSay)
        {
            _nextSay = now + SayEvery;
            Say(HeadsetNews.Away, 0f, 0f);
        }
        if (now >= _nextDanger)
        {
            _nextDanger = now + DangerEvery;
            LookForDanger(now);
        }
    }

    private static void GoAway(float now)
    {
        IsAway = true;
        _died = false;
        _since = now;
        _nextSay = _nextDanger = 0f;
        _airSaid = _hurtSaid = float.NegativeInfinity;
        _health = _healthBefore = Player.main.liveMixin.health;
        _ship = Player.main.currentSub && !Player.main.currentSub.isBase ? Player.main.currentSub : null;
        _shipWas = _ship ? _ship.transform.position : Vector3.zero;
        _tellAt = float.PositiveInfinity;
        Plugin.Log.LogInfo($"The headset is off (SteamVR says {_level}).");
    }

    private static void ComeBack(float now)
    {
        IsAway = false;
        Say(HeadsetNews.Back, 0f, 0f);
        Player me = Player.main;
        if (now - _since < RememberFor || !_on.Value)
        {
            return;
        }
        int air = me.CanBreathe() ? -1 : (int)me.GetOxygenAvailable();
        float moved = _ship && me.currentSub == _ship ? Vector3.Distance(_ship.transform.position, _shipWas) : 0f;
        _toTell = HeadsetWords.WhileAway(now - _since, _died, _health - me.liveMixin.health, air, moved);
        _tellAt = now + ReadyFor;
    }

    private static void LookForDanger(float now)
    {
        Player me = Player.main;
        float health = me.liveMixin.health;
        _died |= !me.IsAlive();
        if (!me.IsAlive() || Blackout.IsOut)
        {
            _healthBefore = health; // The others know already.
            return;
        }
        if (_healthBefore - health >= HitAt && now - _hurtSaid > NotAgainFor)
        {
            _hurtSaid = now;
            Say(HeadsetNews.Danger, (int)AwayDanger.Hurt, 100f * health / Mathf.Max(1f, me.liveMixin.maxHealth));
        }
        _healthBefore = health;
        float air = me.GetOxygenAvailable();
        if (!me.CanBreathe() && air < Mathf.Min(AirAt, 0.7f * me.GetOxygenCapacity()) && now - _airSaid > NotAgainFor)
        {
            _airSaid = now;
            Say(HeadsetNews.Danger, (int)AwayDanger.LittleAir, air);
        }
    }

    private static void CheckBatteries()
    {
        for (int which = 0; which < Batteries.Length; which++)
        {
            float charge = HeadsetSense.Battery(which, out bool charging);
            if (Batteries[which].See(charge, charging))
            {
                GameMessages.Show(HeadsetWords.MyBattery(which, charge));
                Say(HeadsetNews.Battery, which, charge);
            }
        }
    }

    // Switched off, it is only noticed, for an open microphone. Nobody is told, but coming back is said in any case, in case
    // the setting was changed in between.
    private static void Say(HeadsetNews what, float first, float second)
    {
        if (_on.Value || what == HeadsetNews.Back)
        {
            PeerEvents.Send(PeerEvents.HeadsetOff, (byte)what, new Vector3(first, second, 0f), Quaternion.identity);
        }
    }

    // ---------- Your friends ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!Player.main || WaitScreen.IsWaiting)
        {
            return;
        }
        object remote = NitroxBridge.FindRemote(sender);
        string name = NitroxBridge.NameOf(remote, sender);
        switch ((HeadsetNews)data)
        {
            case HeadsetNews.Away when _on.Value:
                if (!Friends.TryGetValue(sender, out Friend friend))
                {
                    Friends[sender] = friend = new Friend { Name = name };
                    GameMessages.Show($"{name} took the headset off.", logged: "A friend took the headset off.");
                }
                friend.Body = NitroxBridge.BodyOf(remote);
                friend.Around = AroundOf(remote, friend.Body);
                friend.HeardAt = Time.unscaledTime;
                break;
            case HeadsetNews.Back when Friends.ContainsKey(sender):
                Forget(sender);
                GameMessages.Show($"{name} is back.", logged: "A friend is back.");
                break;
            case HeadsetNews.Danger when _on.Value && NitroxBridge.BodyOf(remote) is GameObject body && body:
                Warn(name, position, Vector3.Distance(body.transform.position, Player.main.transform.position));
                break;
            case HeadsetNews.Battery when _battery.Value && HeadsetWords.IsThing(Mathf.RoundToInt(position.x)):
                GameMessages.Show(HeadsetWords.TheirBattery(name, Mathf.RoundToInt(position.x), position.y),
                    logged: "A friend's battery is nearly empty.");
                break;
        }
    }

    private static Component AroundOf(object remote, GameObject body)
    {
        SubRoot ship = NitroxBridge.SubRootOf(remote);
        return ship || !body ? ship : body.GetComponentInParent<EscapePod>();
    }

    private static void Warn(string name, Vector3 what, float distance)
    {
        AwayDanger danger = Mathf.RoundToInt(what.x) == (int)AwayDanger.LittleAir ? AwayDanger.LittleAir : AwayDanger.Hurt;
        GameMessages.ShowUrgent(HeadsetWords.Danger(name, danger, Mathf.Clamp(Mathf.RoundToInt(what.y), 0, 999), distance));
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 50f, 0.7f);
        Haptics.Buzz(Haptics.Hand.Both, 0.15f, 50f, 0.7f, 0.3f);
    }

    private static void ShowSigns(float now)
    {
        if (Friends.Count == 0)
        {
            return;
        }
        Camera eyes = MainCamera.camera;
        foreach (KeyValuePair<ushort, Friend> one in Friends)
        {
            Friend friend = one.Value;
            if (now - friend.HeardAt > Silence || !friend.Body || !_on.Value)
            {
                Gone.Add(one.Key);
            }
            else if (eyes)
            {
                friend.Sign.Show(friend.Body.transform, eyes.transform, friend.Around);
            }
        }
        foreach (ushort id in Gone)
        {
            Forget(id);
        }
        Gone.Clear();
    }

    private static void Forget(ushort id)
    {
        if (Friends.TryGetValue(id, out Friend friend))
        {
            friend.Sign.Remove();
            Friends.Remove(id);
        }
    }
}
