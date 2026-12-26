using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Welcome aboard: when a friend joins, the ship's bell rings twice, the light turns warm for a moment, and the Cyclops
/// says its own line, for everyone who is aboard at the same time.
///
/// Loading takes a while, so the friend's game says when it is done, and those who were there answer. They know what the
/// friend can't: whether it was only a short dropout, or whether the ship is in trouble. Then nothing happens.
/// </summary>
internal static class WelcomeAboard
{
    // What a message is about. From GoodNight.FirstStage on it is a good night.
    private const byte Here = 0, Welcome = 1;
    private const float LookEvery = 1f;

    // Seconds.
    private static float _settles = 3f, _aloneAfter = 60f, _dropout = 600f, _between = 60f;
    private static float _glows = 9f, _voiceAfter = 1.6f, _strikeEvery = 0.45f;
    private static float _bellVolume = 0.9f;

    /// <summary>The game has no bell. These come close, the best one first.</summary>
    private static readonly string[] Bells = { "event:/sub/rocket/lift_arrive", "event:/interface/ping", "event:/sub/cyclops/proximity" };
    private static readonly Vector3 Bridge = new(-0.05f, 1.6f, -23f); // In the ship's axes.

    private static readonly List<ushort> Roster = new();
    private static readonly HashSet<string> Present = new(), Seen = new();
    private static readonly Dictionary<string, float> LeftAt = new();
    private static readonly List<string> Gone = new();

    private static ConfigEntry<bool> _on;
    private static FMODAsset _bell;
    private static bool _lookedForBell, _said;
    private static float _since = -1f, _nextLook, _nextWelcome;
    private static float _endedAt = float.NegativeInfinity; // Your last session. Not forgotten when it ends.
    private static int _strikes;
    private static float _strikeAt, _voiceAt = float.PositiveInfinity;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "WelcomeAboard", true,
            "When a friend joins, the Cyclops rings a bell, lights up warmly for a moment and says welcome aboard. Not after a short dropout, and not while the ship is in trouble.");

    public static void Register() => PeerEvents.Listen(PeerEvents.Welcome, Received);

    public static void Tick()
    {
        if (!ShipHome.InSession || WaitScreen.IsWaiting)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            LookWhoIsThere(now);
        }
        if (_strikes > 0 && now >= _strikeAt)
        {
            _strikes--;
            _strikeAt = now + _strikeEvery;
            Strike();
        }
        if (now >= _voiceAt)
        {
            _voiceAt = float.PositiveInfinity;
            SubRoot ship = ShipLife.Aboard();
            // With a damaged hull it says something else, as it does when you come in through the hatch.
            VoiceNotification line = ship ? Hull(ship) < 0.8f ? ship.welcomeNotificationIssue : ship.welcomeNotification : null;
            if (line && ship.voiceNotificationManager)
            {
                ship.voiceNotificationManager.PlayVoiceNotification(line);
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        if (_since >= 0f)
        {
            _endedAt = Time.unscaledTime;
        }
        Present.Clear();
        LeftAt.Clear();
        _said = false;
        _since = -1f;
        _nextWelcome = _nextLook = 0f;
        _strikes = 0;
        _voiceAt = float.PositiveInfinity;
    }

    private static void LookWhoIsThere(float now)
    {
        if (_since < 0f)
        {
            _since = now;
            _said = now - _endedAt < _dropout; // You were only gone for a moment, or the server was.
        }
        NitroxBridge.RemotePlayerIds(Roster);
        Seen.Clear();
        foreach (ushort id in Roster)
        {
            Seen.Add(Named(id));
        }
        Gone.Clear();
        foreach (string name in Present)
        {
            if (!Seen.Contains(name))
            {
                Gone.Add(name);
            }
        }
        foreach (string name in Gone)
        {
            Present.Remove(name);
            LeftAt[name] = now;
        }
        Present.UnionWith(Seen);
        if (_said)
        {
            return;
        }
        if (HandSync.AnyPeer && now - _since > _settles)
        {
            _said = true;
            PeerEvents.Send(PeerEvents.Welcome, Here, Vector3.zero, Quaternion.identity);
        }
        else if (now - _since > _aloneAfter)
        {
            _said = true; // You were first. Whoever comes now says so.
        }
    }

    private static string Named(ushort id) => WallBook.PlayerName(NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id));

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (data >= GoodNight.FirstStage)
        {
            GoodNight.Heard(sender, data, position);
            return;
        }
        // While you are still loading there is nothing to celebrate with. Your own game says so when it is done.
        if (!_on.Value || WaitScreen.IsWaiting || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        float now = Time.unscaledTime;
        SubRoot ship = ShipLife.Aboard();
        if (data == Here)
        {
            bool dropout = LeftAt.TryGetValue(Named(sender), out float left) && now - left < _dropout;
            if (!dropout && (!ship || IsCalm(ship)))
            {
                PeerEvents.Send(PeerEvents.Welcome, Welcome, new Vector3(sender, 0f, 0f), Quaternion.identity);
                Celebrate(ship, now);
            }
        }
        else if (data == Welcome && position.x == me && ship && IsCalm(ship))
        {
            Celebrate(ship, now);
        }
    }

    /// <summary>From 0 to 1.</summary>
    private static float Hull(SubRoot ship) => ship.TryGetComponent(out LiveMixin hull) ? hull.GetHealthFraction() : 1f;

    /// <summary>Nothing is burning, leaking, breaking, attacking or hiding.</summary>
    internal static bool IsCalm(SubRoot ship) =>
        !ship.subWarning && !ship.silentRunning && !ship.IsLeaking() && Hull(ship) >= 0.25f
        && (!ship.powerRelay || ship.powerRelay.GetPowerStatus() != PowerSystem.Status.Offline)
        && (!ship.TryGetComponent(out SubFire fires) || fires.fireCount == 0);

    /// <param name="ship">The one you are in, or null when you are outside. Then you hear nothing of it.</param>
    private static void Celebrate(SubRoot ship, float now)
    {
        if (!ship || now < _nextWelcome)
        {
            return;
        }
        _nextWelcome = now + _between; // Two friends can join at once, and everyone aboard answers.
        Ring(now);
        _voiceAt = now + _voiceAfter;
        // Whoever has the evening light on all the time gets the bright one for a moment instead.
        ShipLights.ShowFor(ship, ShipLights.MoodIn(ship) == MoodLook.Evening ? 0 : MoodLook.Evening, _glows);
    }

    // ---------- The bell ----------

    /// <summary>Two strikes, for you alone. Every game rings its own.</summary>
    internal static void Ring(float now)
    {
        _strikes = 2;
        _strikeAt = now;
    }

    private static void Strike()
    {
        if (!_lookedForBell)
        {
            _lookedForBell = true;
            string path = System.Array.Find(Bells, GameSounds.Exists);
            if (path == null)
            {
                Plugin.LogOnce("ship-bell", "The game doesn't have the sounds HundoBuddy uses as the ship's bell, so it stays silent.");
            }
            else
            {
                _bell = GameSounds.Asset(path);
            }
        }
        SubRoot ship = ShipLife.Aboard();
        if (!_bell || !ship || !MainCamera.camera)
        {
            return;
        }
        // From the bridge, but near enough to be heard in the engine room.
        Vector3 ears = MainCamera.camera.transform.position, off = ship.transform.TransformPoint(Bridge) - ears;
        FMODUWE.PlayOneShot(_bell, ears + Vector3.ClampMagnitude(off, 4f), _bellVolume);
    }
}
