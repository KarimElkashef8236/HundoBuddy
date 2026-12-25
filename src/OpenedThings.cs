using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Supply crates and databoxes stay open, for everyone.
///
/// Nitrox doesn't share that somebody opened one, and doesn't save it. So your friend saw a closed crate and found it
/// empty. It also closed again for yourself after you swam away and came back, and a databox paid its 2 titanium anew
/// each time you opened it.
///
/// Now whoever opens one says so, and everyone remembers it on their own PC and tells a friend who joins later. When
/// the game puts the crate there again it starts open. If the server went back to an older save, nothing is lost: what
/// lies in an open crate can still be taken, and the game itself closes a databox whose blueprint you don't know.
/// </summary>
internal static class OpenedThings
{
    private const int MaxFailures = 5;

    private static MethodInfo _toggleCrate, _boxUsed;
    private static AccessTools.FieldRef<SupplyCrate, Sealed> _crateSeal;
    private static bool _opening; // On a friend's word or from memory, so nobody needs to be told.
    private static int _failures;

    public static void Register()
    {
        WorldNews.Listen(WorldNews.Opened, Received);
        _toggleCrate = AccessTools.Method(typeof(SupplyCrate), "ToggleOpenState");
        _boxUsed = AccessTools.Method(typeof(BlueprintHandTarget), "OnTargetUsed");
        FieldInfo seal = AccessTools.Field(typeof(SupplyCrate), "sealedComp");
        if (_toggleCrate == null || _boxUsed == null || seal == null)
        {
            Plugin.Log.LogWarning("Opened crates and databoxes can't be shared in this version of the game.");
            _failures = MaxFailures + 1;
            return;
        }
        _crateSeal = AccessTools.FieldRefAccess<SupplyCrate, Sealed>(seal);
        Hooks.Add(Hooks.Game, "SupplyCrate", "Start", typeof(OpenedThings), prefix: nameof(CrateStart_Prefix));
        Hooks.Add(Hooks.Game, "SupplyCrate", "ToggleOpenState", typeof(OpenedThings), prefix: nameof(Toggle_Prefix), postfix: nameof(Toggle_Postfix));
        Hooks.Add(Hooks.Game, "BlueprintHandTarget", "Start", typeof(OpenedThings), prefix: nameof(BoxStart_Prefix), finalizer: nameof(BoxStart_Finalizer));
        Hooks.Add(Hooks.Game, "BlueprintHandTarget", "OnTargetUsed", typeof(OpenedThings), postfix: nameof(BoxUsed_Postfix));
    }

    // ---------- Crates ----------

    // Prefix on SupplyCrate.Start, which shows the lid open when the crate says it is.
    public static void CrateStart_Prefix(SupplyCrate __instance) => Try(() =>
    {
        if (!__instance.open && IsRemembered(__instance.gameObject) && !IsSealed(__instance))
        {
            __instance.open = true;
        }
    });

    // Prefix on SupplyCrate.ToggleOpenState. The game only calls it to open a crate. But when two cut the same crate,
    // or a friend's word came first, it would shut the open lid.
    public static bool Toggle_Prefix(SupplyCrate __instance) => !__instance.open;

    public static void Toggle_Postfix(SupplyCrate __instance, bool __runOriginal)
    {
        if (__runOriginal && __instance.open && !_opening)
        {
            Try(() =>
            {
                if (NitroxBridge.TryGetId(__instance.gameObject, out Guid id))
                {
                    Remember(id);
                    WorldNews.Send(WorldNews.Opened, id);
                }
            });
        }
    }

    /// <summary>
    /// A sealed crate was cut open in another game. Nitrox only says that the seal is gone, and the lid stayed shut.
    /// </summary>
    public static void SealGone(SupplyCrate crate) => Try(() =>
    {
        if (crate.open)
        {
            return;
        }
        if (_crateSeal(crate) == null)
        {
            crate.open = true; // Only just put there. Its Start shows it open.
        }
        else
        {
            _toggleCrate.Invoke(crate, null);
        }
    });

    private static bool IsSealed(SupplyCrate crate) => crate.TryGetComponent(out Sealed seal) && seal.IsSealed();

    // ---------- Databoxes ----------

    // Around BlueprintHandTarget.Start, which shows the box used, if you know its blueprint.
    public static void BoxStart_Prefix(BlueprintHandTarget __instance)
    {
        _opening = true;
        Try(() =>
        {
            if (!__instance.used && IsRemembered(__instance.gameObject))
            {
                __instance.used = true;
            }
        });
    }

    public static void BoxStart_Finalizer() => _opening = false;

    // Postfix on BlueprintHandTarget.OnTargetUsed. It runs when you have the blueprint, and when a used box is put there.
    // A box that was remembered can be opened anew after the server went back to an older save. Friends hear that too.
    public static void BoxUsed_Postfix(BlueprintHandTarget __instance) => Try(() =>
    {
        if (!_opening && NitroxBridge.TryGetId(__instance.gameObject, out Guid id))
        {
            Remember(id);
            WorldNews.Send(WorldNews.Opened, id);
        }
    });

    /// <summary>
    /// Whether a friend's word should show it used now. Not when you don't know its blueprint: then the server went back
    /// to an older save, and you need the box. In play the blueprint always arrives before the word.
    /// </summary>
    internal static bool IsDone(BlueprintHandTarget box) => !box.used && KnownTech.Contains(box.unlockTechType);

    private static void ShowUsed(BlueprintHandTarget box)
    {
        box.used = true;
        if (!string.IsNullOrEmpty(box.animParam) && box.animator)
        {
            box.animator.SetBool(box.animParam, true);
        }
        _boxUsed.Invoke(box, null);
    }

    // ---------- Both ----------

    private static void Received(ushort sender, int flags, Guid id, long extra)
    {
        Remember(id);
        GameObject thing = _failures > MaxFailures ? null : NitroxBridge.FindObject(id);
        if (!thing)
        {
            return;
        }
        _opening = true;
        try
        {
            // With a seal still on it, Nitrox's news that it is gone comes next. See SealGone.
            if (thing.TryGetComponent(out SupplyCrate crate) && !crate.open && !IsSealed(crate))
            {
                _toggleCrate.Invoke(crate, null);
            }
            else if (thing.TryGetComponent(out BlueprintHandTarget box) && IsDone(box))
            {
                ShowUsed(box);
            }
        }
        finally
        {
            _opening = false;
        }
    }

    private static bool IsRemembered(GameObject thing) =>
        NitroxBridge.TryGetId(thing, out Guid id) && HomeMemory.Mine.Opened.Get(id) != null;

    private static void Remember(Guid id)
    {
        if (HomeMemory.Mine.Opened.Get(id) == null)
        {
            HomeMemory.Mine.Opened.Put(id, "");
            HomeMemory.Changed();
        }
    }

    private static void Try(Action action)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            action();
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("opened-things", $"Couldn't share an opened crate or databox: {e}");
        }
    }
}
