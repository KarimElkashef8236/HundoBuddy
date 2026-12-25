using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your friend's torch is on when they have it on.
///
/// Two things went wrong with it. The torch in the avatar's hand drained its own battery here, a copy whose charge
/// Nitrox doesn't keep up to date, and went dark once that was empty, while your friend's still shone. The copy now
/// leaves its battery alone: your friend's game says when the light goes off. And when Nitrox brings news about a
/// torch, it noted "on" or "off" without touching the lamp, so a torch that was off when you joined shone anyway.
///
/// A light stick thrown out of the bag lies where it was thrown. For the others it used to lie hundreds of metres away:
/// the game files a placed stick with the things of the whole world, and a thrown one with the patch of sea it is in.
/// Nitrox took it for a placed one, and sent where it was inside that patch as if that were a place in the world.
/// </summary>
internal static class TorchFixes
{
    private const int MaxFailures = 5;
    private static int _failures;
    private static AccessTools.FieldRef<LargeWorldEntity, LargeWorldEntity.CellLevel> _madeAs;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "ToggleLights", "UpdateLightEnergy", typeof(TorchFixes), prefix: nameof(Energy_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Spawning.Metadata.Processor.FlashlightMetadataProcessor", "ProcessMetadata",
            typeof(TorchFixes), postfix: nameof(TorchNews_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Items", "Dropped", typeof(TorchFixes),
            prefix: nameof(Dropped_Prefix), finalizer: nameof(Dropped_Finalizer));
    }

    // Prefix on ToggleLights.UpdateLightEnergy, which runs every frame for every lamp that can be switched.
    public static bool Energy_Prefix(ToggleLights __instance) => !FriendTools.Holds(__instance);

    // Postfix on FlashlightMetadataProcessor.ProcessMetadata(GameObject, FlashlightMetadata).
    public static void TorchNews_Postfix(GameObject __0)
    {
        if (_failures > MaxFailures || !__0)
        {
            return;
        }
        try
        {
            if (__0.TryGetComponent(out ToggleLights lights) && lights.lightsParent)
            {
                lights.lightsParent.SetActive(lights.lightsActive);
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    // Around Items.Dropped(GameObject, TechType?), which goes by what the thing was made as. Only while it does, the thing
    // counts as made for where it is now. Then Nitrox sends its place in the world, like that of anything else you drop.
    public static void Dropped_Prefix(GameObject __0, out LargeWorldEntity __state)
    {
        __state = null;
        if (_failures > MaxFailures || !__0 || !__0.TryGetComponent(out LargeWorldEntity entity))
        {
            return;
        }
        try
        {
            _madeAs ??= AccessTools.FieldRefAccess<LargeWorldEntity, LargeWorldEntity.CellLevel>("initialCellLevel");
            if (NeedsItsPlace(_madeAs(entity), entity.cellLevel))
            {
                _madeAs(entity) = entity.cellLevel;
                __state = entity;
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    public static Exception Dropped_Finalizer(LargeWorldEntity __state, Exception __exception)
    {
        if (__state)
        {
            _madeAs(__state) = LargeWorldEntity.CellLevel.Global;
        }
        return __exception;
    }

    internal static bool NeedsItsPlace(LargeWorldEntity.CellLevel madeAs, LargeWorldEntity.CellLevel now) =>
        madeAs == LargeWorldEntity.CellLevel.Global && now != LargeWorldEntity.CellLevel.Global;

    private static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("torch-fixes", $"Couldn't set a friend's light: {e}");
    }
}
