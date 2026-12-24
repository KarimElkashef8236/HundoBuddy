using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>What Nitrox knows about another player's vitals and colour, read by reflection.</summary>
internal static class FriendInfo
{
    private static bool _resolved, _ok;
    private static PropertyInfo _player, _oxygen, _capacity, _health, _settings, _color, _r, _g, _b;

    internal static bool Resolve()
    {
        if (_resolved)
        {
            return _ok;
        }
        _resolved = true;
        Type stats = Hooks.FindType("Nitrox.Model.Subnautica", "Nitrox.Model.Subnautica.Packets.PlayerStats");
        _player = stats?.GetProperty("PlayerId");
        _oxygen = stats?.GetProperty("Oxygen");
        _capacity = stats?.GetProperty("MaxOxygen");
        _health = stats?.GetProperty("Health");
        _settings = Hooks.FindType(Hooks.Client, "NitroxClient.GameLogic.RemotePlayer")?.GetProperty("PlayerSettings");
        _color = _settings?.PropertyType.GetProperty("PlayerColor");
        _r = _color?.PropertyType.GetProperty("R");
        _g = _color?.PropertyType.GetProperty("G");
        _b = _color?.PropertyType.GetProperty("B");
        _ok = _player != null && _oxygen != null && _capacity != null && _health != null && _r != null && _g != null && _b != null;
        if (!_ok)
        {
            Plugin.Log.LogWarning("This Nitrox version keeps other players' vitals or colours somewhere else, so warnings about them are off.");
        }
        return _ok;
    }

    public static bool ReadStats(object packet, out ushort player, out float oxygen, out float capacity, out float health)
    {
        player = 0;
        oxygen = capacity = health = 0f;
        if (packet == null || !Resolve())
        {
            return false;
        }
        player = (ushort)_player.GetValue(packet);
        oxygen = (float)_oxygen.GetValue(packet);
        capacity = (float)_capacity.GetValue(packet);
        health = (float)_health.GetValue(packet);
        return true;
    }

    /// <summary>The colour the player picked in Nitrox.</summary>
    public static bool TryColor(object remote, out Color color)
    {
        color = Color.white;
        if (remote == null || !Resolve() || !(_settings.GetValue(remote) is object settings))
        {
            return false;
        }
        object value = _color.GetValue(settings);
        color = new Color((float)_r.GetValue(value), (float)_g.GetValue(value), (float)_b.GetValue(value));
        return true;
    }
}
