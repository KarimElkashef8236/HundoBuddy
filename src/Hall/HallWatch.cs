using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy.Halls;

/// <summary>
/// What stops any game in the hall: the ship is in danger, the headset is off, a window of the game is open. The same
/// watchers for both games, so that a guest is never slower at letting you go than the tennis is.
/// </summary>
internal sealed class HallWatch
{
    private const float AlarmEvery = 0.5f, OpenFor = 0.3f; // Seconds.

    private readonly AlarmWatch _alarm = new();
    private readonly HeadRest _head = new();
    private double _nextAlarm, _openSince = -1;
    private int _headsetLevel = HeadsetWatch.InUse;
    private CyclopsHelmHUDManager _helm;
    private SubRoot _helmOf;

    /// <summary>What to write on the board, "Fire on board!", or null. Then the hall has to go at once.</summary>
    public string Alarm => Words(_alarm.Need);

    public ShipNeed Need => _alarm.Need;

    /// <summary>It has just begun or ended, or has become another one.</summary>
    public bool HasAlarmChanged { get; private set; }

    /// <summary>The last <see cref="Look"/> was one of those that look at the ship.</summary>
    public bool HasSeenShip { get; private set; }

    public bool IsHeadsetOff => _head.IsOff;

    /// <summary>The game has had its buttons back for more than a moment.</summary>
    public bool IsWindowOpen { get; private set; }

    /// <summary>The hall may be there now.</summary>
    public bool MayShowHall => !IsWindowOpen && _alarm.Need == ShipNeed.None;

    /// <summary>Once a frame while somebody plays. Looks at the ship twice a second.</summary>
    public void Look(SubRoot ship, double now)
    {
        WatchShip(ship, now);
        WatchHead();
        WatchWindows(TennisStand.IsLocked, now);
    }

    /// <summary>
    /// The hull's own warnings: the game sets them for a friend's report, too, so both of you stop.
    /// </summary>
    private void WatchShip(SubRoot ship, double now)
    {
        HasSeenShip = now >= _nextAlarm;
        HasAlarmChanged = false;
        if (HasSeenShip)
        {
            _nextAlarm = now + AlarmEvery;
            HasAlarmChanged = _alarm.See(now, NeedOf(ship));
        }
    }

    internal static string Words(ShipNeed need) => need switch
    {
        ShipNeed.Sinking => "The ship is sinking!",
        ShipNeed.Attack => "Something attacks the ship!",
        ShipNeed.Fire => "Fire on board!",
        ShipNeed.NoAir => "No power, so no air!",
        ShipNeed.Leak => "Water comes in!",
        _ => null,
    };

    private ShipNeed NeedOf(SubRoot ship)
    {
        if (_helmOf != ship)
        {
            _helmOf = ship;
            _helm = ship.GetComponentInChildren<CyclopsHelmHUDManager>(true);
        }
        if (ship.subDestroyed)
        {
            return ShipNeed.Sinking;
        }
        if (_helm && _helm.creatureAttackWarning)
        {
            return ShipNeed.Attack;
        }
        if (ship.fireSuppressionState || (_helm && _helm.fireWarning))
        {
            return ShipNeed.Fire;
        }
        Player me = Player.main; // The ship doesn't warn of this: the power is used up, and he suffocates over his game.
        return me && me.IsInSub() && !me.CanBreathe() ? ShipNeed.NoAir : ship.IsLeaking() ? ShipNeed.Leak : ShipNeed.None;
    }

    private void WatchHead()
    {
        if (!XRSettings.enabled || !MainCamera.camera)
        {
            return;
        }
        Transform head = MainCamera.camera.transform; // Its place within its parent is where the headset is in the room.
        if (Time.frameCount % 32 == 0)
        {
            _headsetLevel = HeadsetSense.Look(out int level, out bool isConnected) && isConnected ? level : HeadsetWatch.InUse;
        }
        _head.See(Time.unscaledTime, _headsetLevel, head.localPosition, head.localRotation);
    }

    /// <summary>
    /// The game has its buttons back: its menu is open, or another window of it. A moment of that is nothing, as when the
    /// picture stutters.
    /// </summary>
    internal void WatchWindows(bool isLocked, double now)
    {
        if (isLocked)
        {
            _openSince = -1;
        }
        else if (_openSince < 0)
        {
            _openSince = now;
        }
        IsWindowOpen = _openSince >= 0 && now - _openSince > OpenFor;
    }

    public void Clear()
    {
        _alarm.Clear();
        _head.Clear();
        _openSince = -1;
        _headsetLevel = HeadsetWatch.InUse;
        _helm = null;
        _helmOf = null;
        HasAlarmChanged = HasSeenShip = IsWindowOpen = false;
    }
}
