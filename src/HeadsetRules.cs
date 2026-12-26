using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether the headset is off your head, judged by two things that both can be wrong.
///
/// SteamVR says how busy the headset is, going by its movement and, where there is one, the sensor at your forehead. It
/// takes its time, and streaming programs may leave the sensor out or always say "in use". The other thing is how still
/// the headset lies: a head is never still to a millimetre for seconds, not even when you hold your breath, and a table
/// always is. The less SteamVR says, the longer it has to lie still.
///
/// No game objects, so it can be tested on its own.
/// </summary>
internal sealed class HeadsetWatch
{
    /// <summary>What SteamVR says, with its own numbers.</summary>
    internal const int Unknown = -1, Idle = 0, InUse = 1, JustNotInUse = 2, Standby = 3;

    // Not constants, so they can be tried out while the game runs.
    internal static float After = 5f;           // Seconds until your friend hears about it.
    internal static float StillIfUnknown = 10f; // Seconds it has to lie still when SteamVR can't tell,
    internal static float StillIfInUse = 20f;   // and when it insists that you are wearing it.
    private static float _wobble = 0.0008f;     // Metres.
    private static float _turn = 0.0013f;       // Half the angle: 0.15 degrees.

    private const float Pause = 0.35f;          // Seconds without movement, and it isn't "moving" any more.
    private const float MovedALot = 0.05f;      // Metres. Only a real head gets this far.
    private const float BackAfter = 1f, BackAnyway = 3f; // Seconds of movement.

    private Vector3 _place, _first;
    private Quaternion _way;
    private float _movedAt, _movesSince, _levelSince, _lostSince = float.PositiveInfinity;
    private int _level = int.MinValue;
    private bool _started, _wasWorn;

    public bool IsOff { get; private set; }

    /// <summary>Called several times a second with where the headset is in the room.</summary>
    /// <returns>Whether that has changed something.</returns>
    public bool See(float now, int level, bool connected, Vector3 place, Quaternion way)
    {
        if (!_started)
        {
            _started = true;
            _place = _first = place;
            _way = way;
            _movedAt = _movesSince = now;
        }
        if (level != _level)
        {
            _levelSince = level == InUse || _level == InUse || _level == int.MinValue ? now : _levelSince;
            _level = level;
        }
        _lostSince = connected ? float.PositiveInfinity : Mathf.Min(_lostSince, now);
        if (Moved(place, way))
        {
            _movesSince = now - _movedAt > Pause ? now : _movesSince;
            _movedAt = now;
            _place = place;
            _way = way;
            _wasWorn |= (place - _first).sqrMagnitude > MovedALot * MovedALot;
        }
        bool off = IsOff ? !IsBack(now, connected) : _wasWorn && IsTakenOff(now);
        bool changed = off != IsOff;
        IsOff = off;
        return changed;
    }

    private bool Moved(Vector3 place, Quaternion way)
    {
        if ((place - _place).sqrMagnitude > _wobble * _wobble)
        {
            return true;
        }
        float same = way.x * _way.x + way.y * _way.y + way.z * _way.z + way.w * _way.w < 0f ? -1f : 1f; // Both signs mean the same turn.
        var difference = new Vector4(way.x - same * _way.x, way.y - same * _way.y, way.z - same * _way.z, way.w - same * _way.w);
        return difference.sqrMagnitude > _turn * _turn;
    }

    private bool IsTakenOff(float now)
    {
        float still = now - _movedAt;
        if (now - _lostSince >= After)
        {
            return true; // Switched off, or out of reach.
        }
        return _level switch
        {
            Unknown => still >= StillIfUnknown,
            InUse => still >= StillIfInUse,
            _ => now - _levelSince >= After && still >= After,
        };
    }

    private bool IsBack(float now, bool connected)
    {
        if (!connected || now - _movedAt > Pause)
        {
            return false;
        }
        return now - _movesSince >= (_level is InUse or Unknown ? BackAfter : BackAnyway);
    }
}

/// <summary>
/// When to say that a battery is nearly empty: once, and only for a number that can be true. Some headsets always say 0,
/// or the same number for ever.
/// </summary>
internal sealed class BatteryWatch
{
    internal const float Low = 0.15f, Fine = 0.3f;

    private float _last = -1f;
    private bool _isReal, _said, _wasLow;

    /// <param name="charge">From 0 to 1, or negative when SteamVR doesn't know.</param>
    /// <returns>Whether to say something now.</returns>
    public bool See(float charge, bool charging)
    {
        if (!(charge > 0f && charge <= 1f))
        {
            _wasLow = false;
            return false;
        }
        _isReal |= charge >= Low || (_last > 0f && charge != _last);
        _last = charge;
        if (charge > Fine)
        {
            _said = false;
        }
        bool low = charge < Low && !charging && _isReal;
        bool say = low && _wasLow && !_said; // Twice in a row, as a single reading can be a slip.
        _wasLow = low;
        _said |= say;
        return say;
    }
}

/// <summary>What the games tell each other about it: the one byte of the event.</summary>
internal enum HeadsetNews : byte
{
    Away = 1,    // Sent every few seconds for as long as it lasts.
    Back = 2,
    Danger = 3,
    Battery = 4,
}

/// <summary>What happened to somebody who isn't looking.</summary>
internal enum AwayDanger
{
    LittleAir = 1,
    Hurt = 2,
}

/// <summary>The words for all this.</summary>
internal static class HeadsetWords
{
    private static readonly string[] Things = { "headset", "left controller", "right controller" };

    internal static bool IsThing(int which) => which >= 0 && which < Things.Length;

    internal static string MyBattery(int which, float charge) => $"The battery of your {Things[which]} is at {Percent(charge)} percent.";

    internal static string TheirBattery(string name, int which, float charge) =>
        $"{name}: the battery of the {Things[which]} is at {Percent(charge)} percent.";

    private static int Percent(float charge) => Mathf.Clamp(Mathf.RoundToInt(charge * 100f), 1, 100);

    /// <param name="value">Seconds of air, or percent of health.</param>
    internal static string Danger(string name, AwayDanger danger, int value, float distance)
    {
        string what = danger == AwayDanger.LittleAir ? $"has only {value} seconds of air left" : $"is being hurt, {value} percent health left";
        return $"{name} took the headset off and {what}, {Math.Round(distance)} m away.";
    }

    /// <summary>One line for whoever puts the headset on again.</summary>
    /// <param name="air">Seconds that are left, or negative when there is nothing to say about it.</param>
    internal static string WhileAway(float seconds, bool died, float lostHealth, int air, float shipMoved)
    {
        var parts = new List<string>();
        if (died)
        {
            parts.Add("you died");
        }
        else if (lostHealth >= 1f)
        {
            parts.Add($"you lost {Math.Ceiling(lostHealth)} health");
        }
        if (air >= 0)
        {
            parts.Add($"you have {air} seconds of air left");
        }
        if (shipMoved >= 20f)
        {
            parts.Add($"the ship went {Math.Round(shipMoved)} m");
        }
        string what = parts.Count > 0 ? SleepTogether.Joined(parts) : "nothing happened to you";
        return $"Welcome back. You were away for {Time(seconds)}, and {what}.";
    }

    internal static string Time(float seconds)
    {
        int minutes = (int)(seconds / 60f);
        return minutes < 1 ? $"{Math.Max(1, (int)seconds)} seconds" : minutes == 1 ? "a minute" : $"{minutes} minutes";
    }
}
