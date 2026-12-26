using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Says what a wall locker or an aquarium aboard is doing, or what it still needs, where the game says "Empty" when you
/// point at one. Without that, nobody could find out that a locker can be a machine.
/// </summary>
internal static class LockerHints
{
    private const float RefreshEvery = 0.5f;

    private static readonly ShipSystems.Faults Trouble = new("locker-hints", "Couldn't say what a locker aboard is doing");

    private static StorageContainer _pointedAt;
    private static string _text;
    private static float _refreshAt;
    private static int _told;

    public static void Register() =>
        Hooks.Add(Hooks.Game, "StorageContainer", "OnHandHover", typeof(LockerHints), postfix: nameof(OnHandHover_Postfix));

    // Postfix on StorageContainer.OnHandHover(GUIHand hand), every frame while you point at any locker or storage.
    public static void OnHandHover_Postfix(StorageContainer __instance)
    {
        if (!ReferenceEquals(__instance, _pointedAt) || Time.unscaledTime >= _refreshAt)
        {
            _pointedAt = __instance;
            _refreshAt = Time.unscaledTime + RefreshEvery;
            _text = null;
            try
            {
                _text = Trouble.Off ? null : Describe(__instance);
            }
            catch (Exception e)
            {
                Trouble.Note(e);
            }
        }
        if (_text != null && __instance.enabled)
        {
            HandReticle.main.SetTextRaw(HandReticle.TextType.HandSubscript, _text);
        }
    }

    public static void Reset()
    {
        _pointedAt = null;
        _text = null;
        _told = 0;
    }

    /// <summary>
    /// Something went into an empty wall locker. If it is a part of a machine, everyone aboard gets a line about it. Once
    /// per machine and session, because most lockers are for keeping things.
    /// </summary>
    public static void FirstPart(ShipKeeper.Ship ship, ShipKeeper.Box box)
    {
        if (!Player.main || Player.main.currentSub != ship.Root)
        {
            return;
        }
        string text = ShipMachines.Describe(ship, box, out int kinds);
        if (text != null && (kinds & ~_told) != 0)
        {
            _told |= kinds;
            GameMessages.Show($"This wall locker can be a machine. {text.Replace("\n", ". ")}.");
        }
    }

    private static string Describe(StorageContainer storage)
    {
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (ReferenceEquals(box.Storage, storage))
                {
                    return box.Sign ? ShipMachines.Describe(ship, box, out _) : EggTank.Describe(box, FishTank.Describe(box));
                }
            }
        }
        return null;
    }
}
