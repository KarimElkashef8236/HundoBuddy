using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>When it is news that someone sits at the helm. Pure code, for testing.</summary>
internal sealed class HelmWatch
{
    private const float Quiet = 60f;

    private readonly Dictionary<ushort, bool> _seated = new();
    private readonly Dictionary<ushort, float> _told = new();

    /// <summary>True when they sat down just now, and it wasn't said in the last minute.</summary>
    /// <param name="near">You stand next to it and see it yourself.</param>
    public bool SatDown(ushort player, bool atHelm, bool near, float now)
    {
        // Someone who already sat there when you came aboard is no news.
        bool news = atHelm && _seated.TryGetValue(player, out bool seated) && !seated && !near
                    && !(_told.TryGetValue(player, out float told) && now - told < Quiet);
        _seated[player] = atHelm;
        if (news)
        {
            _told[player] = now;
        }
        return news;
    }

    /// <summary>You went ashore or to another ship. What was said there still counts.</summary>
    public void Forget() => _seated.Clear();
}

/// <summary>
/// A short note when another player takes the helm of the ship you are on, so it is no surprise that it starts to move.
/// It reads what Nitrox shows of them, so they don't need HundoBuddy.
/// </summary>
internal static class HelmNews
{
    private const float LookEvery = 0.5f;
    private const float Near = 6f;

    private static ConfigEntry<bool> _enabled;
    private static HelmWatch _watch = new();
    private static readonly List<ushort> Friends = new();
    private static SubRoot _ship;
    private static float _nextLook;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "SayWhoHasTheHelm", true,
            "Show a short note when another player sits down at the helm while you are elsewhere on the ship, at most once a minute.");
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < _nextLook)
        {
            return;
        }
        _nextLook = now + LookEvery;
        SubRoot ship = _enabled.Value && Player.main ? Player.main.currentSub : null;
        if (ship != _ship)
        {
            _ship = ship;
            _watch.Forget();
        }
        if (!ship || !ship.isCyclops || !NitroxBridge.InSession(out _))
        {
            return;
        }
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            PilotingChair helm = NitroxBridge.HelmOf(friend);
            bool seated = helm && helm.subRoot == ship;
            bool near = seated && Vector3.Distance(helm.transform.position, Player.main.transform.position) < Near;
            if (_watch.SatDown(id, seated, near, now))
            {
                GameMessages.Show($"{NitroxBridge.NameOf(friend, id)} has the helm.", "Another player has the helm.");
            }
        }
    }

    public static void Reset()
    {
        _ship = null;
        _watch = new HelmWatch();
    }
}
