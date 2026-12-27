using System;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The light for the modelled table and for what stands around it. Whoever plays has that of the hall, which changes with
/// the surroundings. Whoever only looks on from the ship sees everything in the ship's.
///
/// None of it goes dark with the lamps when the games room comes or goes: that may happen while a ball is in the air. The
/// table is lit in the dark hall, and stays so until the lamps are up around it.
/// </summary>
internal static class CourtLight
{
    // Not constants, so they can be tried out while the game runs. Shares of the full light, for frames and stand. Only a
    // little less in the dark hall and in a rally: both are darker than the floor behind them wherever they are, so the
    // less light they get, the more they stand out.
    private static float _inTheDark = 0.9f, _inRally = 0.8f;

    private static HallLight _ships;
    private static bool _isAsked;

    /// <summary>Whose light it is.</summary>
    public static Surroundings Around => TennisHall.Place ? HallRoom.Around : Surroundings.Cyclops;

    /// <summary>
    /// The games room really stands around the table, with its ceiling and its carpet. In an alarm the ship is back at once,
    /// while the light stays that of the room.
    /// </summary>
    public static bool IsInRoom => TennisHall.Place && HallRoom.IsShown && HallRoom.Around == Surroundings.GamesRoom;

    /// <summary>
    /// There is a ceiling that rods can hang on: that of the games room, or the ship's. The dark hall hides the ship's, and
    /// its own black one comes down as low as the upper edge of the boards.
    /// </summary>
    public static bool HasCeiling => IsInRoom || !TennisHall.IsFull;

    /// <summary>
    /// Null when there is none. Ask in every picture, and when it is another one than before, make all looks anew: the hall
    /// looks after its own light, and here is looked after the one for somebody who only looks on.
    /// </summary>
    /// <param name="ship">What the table hangs on.</param>
    public static HallLight Now(Transform ship)
    {
        if (TennisHall.Place)
        {
            return HallRoom.Light;
        }
        if (!_isAsked)
        {
            _isAsked = true;
            try
            {
                _ships = HallLight.Of(HallRoom.LightFor(HallKind.Tennis, Surroundings.Cyclops));
            }
            catch (Exception e)
            {
                Plugin.LogOnce("court-light", $"The light for the tennis table can't be used, so it looks simpler. {e.Message}");
            }
        }
        if (_ships != null && ship)
        {
            _ships.Level = 1f;
            _ships.Turn(ship.rotation * StandSums.Turn(90f)); // As the hall does it for whoever plays.
        }
        return _ships;
    }

    /// <summary>How much of the light frames and stand get. The table always has all of it.</summary>
    public static float Share => ShareOf(Around, HallRoom.Level, TennisPanel.Seen);

    /// <param name="lamps">How far those of the games room are up. While they are down, it is as in the dark hall.</param>
    /// <param name="seen">How well the panel can be seen: 1, and in a rally TennisPanel.DimTo.</param>
    internal static float ShareOf(Surroundings around, float lamps, float seen)
    {
        float bright = around == Surroundings.Cyclops ? 1f : around == Surroundings.DarkHall ? 0f : lamps;
        return Mathf.Lerp(_inTheDark, 1f, bright) * Mathf.Lerp(1f, _inRally, Mathf.InverseLerp(1f, TennisPanel.DimTo, seen));
    }
}

/// <summary>The light on things that get a share of their own. It only tells Unity what has changed.</summary>
internal sealed class CourtShade
{
    private float _share = -1f;

    /// <summary>The things are new.</summary>
    public void Forget() => _share = -1f;

    public void Lay(Renderer[] things, float share)
    {
        if (_share == share)
        {
            return;
        }
        _share = share;
        foreach (Renderer thing in things)
        {
            HallLight.Give(thing, share);
        }
    }
}

/// <summary>Calls somebody right before every picture, when everything else has been moved. Only while its object is on.</summary>
internal sealed class EachPicture : MonoBehaviour
{
    public Action Do;

    private void LateUpdate() => Do?.Invoke();
}
