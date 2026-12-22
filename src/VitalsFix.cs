using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Nitrox copies the HUD's health, oxygen, food and water bars to show above remote players, and
/// looks for them under the uGUI root. SubmersedVR moves the HUD elsewhere for VR, so that search
/// comes back empty and vitals throw. This looks in both places.
///
/// If one bar truly can't be made, a hidden stand-in takes its place, so Nitrox's own vitals code still
/// runs unchanged for the bars that do exist: you lose that one bar instead of all of them. Only if no bar
/// can be made at all are that player's vitals updates skipped.
/// </summary>
internal static class VitalsFix
{
    private static readonly (string Field, Type Bar)[] Bars =
    {
        ("healthBar", typeof(uGUI_HealthBar)),
        ("oxygenBar", typeof(uGUI_OxygenBar)),
        ("foodBar", typeof(uGUI_FoodBar)),
        ("waterBar", typeof(uGUI_WaterBar)),
    };

    // Resolved once. If this Nitrox build doesn't match, Nitrox's own vitals code runs unmodified.
    private static bool _resolved, _disabled;
    private static FieldInfo[] _fields;
    private static MethodInfo _createBar;

    // Vitals whose bars couldn't be made. Empty in normal play, so the hot-path checks cost nothing. Weak, so
    // destroyed vitals don't pile up.
    private static readonly ConditionalWeakTable<object, object> NoBars = new();
    private static bool _anyNoBars;
    private static readonly HashSet<Type> WarnedMissing = new();
    private static bool _warnedNullBar;

    private static bool Resolve(Type vitals)
    {
        if (_resolved)
        {
            return !_disabled;
        }
        _resolved = true;
        _createBar = AccessTools.Method(vitals, "CreateBar");
        _fields = new FieldInfo[Bars.Length];
        for (int i = 0; i < Bars.Length; i++)
        {
            _fields[i] = AccessTools.Field(vitals, Bars[i].Field);
        }
        if (_createBar == null || !_createBar.IsGenericMethodDefinition || Array.IndexOf(_fields, null) >= 0)
        {
            _disabled = true;
            Plugin.Log.LogWarning("This Nitrox version's player vitals code isn't what HundoBuddy expects, so its vitals fix is off.");
        }
        return !_disabled;
    }

    public static bool CreateStats_Prefix(object __instance, Canvas __0)
    {
        if (!Resolve(__instance.GetType()))
        {
            return true;
        }
        try
        {
            return CreateStats(__instance, __0);
        }
        catch (Exception e)
        {
            // Nitrox's own version then runs; if it fails too, Nitrox drops that player's vitals, not the player.
            Plugin.Log.LogWarning($"Could not set up a remote player's vitals bars; leaving it to Nitrox. {e}");
            return true;
        }
    }

    private static bool CreateStats(object __instance, Canvas __0)
    {
        NoBars.Remove(__instance);

        Component firstSource = null;
        Type firstType = null;
        for (int i = 0; i < Bars.Length; i++)
        {
            Type barType = Bars[i].Bar;
            _fields[i].SetValue(__instance, null);
            Component source = FindBar(barType);
            if (source == null)
            {
                if (WarnedMissing.Add(barType))
                {
                    Plugin.Log.LogWarning($"No {barType.Name} found; that remote player bar won't be shown.");
                }
                continue;
            }
            if (TryMakeBar(__instance, barType, source, __0, hide: false, out object bar))
            {
                _fields[i].SetValue(__instance, bar);
                if (firstSource == null)
                {
                    firstSource = source;
                    firstType = barType;
                }
            }
        }

        // Fill each missing bar with a hidden copy of one that worked, so Nitrox's code never meets a null bar.
        bool complete = true;
        for (int i = 0; i < Bars.Length; i++)
        {
            if (_fields[i].GetValue(__instance) != null)
            {
                continue;
            }
            if (firstSource != null && TryMakeBar(__instance, firstType, firstSource, __0, hide: true, out object standIn))
            {
                _fields[i].SetValue(__instance, standIn);
            }
            else
            {
                complete = false;
            }
        }
        if (!complete)
        {
            MarkNoBars(__instance);
            Plugin.Log.LogWarning("Couldn't make a remote player's vitals bars, so their vitals aren't shown.");
        }
        return false;
    }

    /// <summary>
    /// Calls Nitrox's own CreateBar. It adds the copy as the canvas's last child; a stand-in is scaled to
    /// nothing so it can never show, even when Nitrox later turns the bars on. A copy left half-made by an
    /// error is removed.
    /// </summary>
    private static bool TryMakeBar(object vitals, Type barType, Component source, Canvas canvas, bool hide, out object bar)
    {
        bar = null;
        Transform root = canvas.transform;
        int before = root.childCount;
        try
        {
            bar = _createBar.MakeGenericMethod(barType).Invoke(vitals, new object[] { source, canvas });
            if (hide && root.childCount > before)
            {
                root.GetChild(before).localScale = Vector3.zero;
            }
            return bar != null;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Could not create a {barType.Name} for a remote player: {(e as TargetInvocationException)?.InnerException ?? e}");
            if (root.childCount > before)
            {
                UnityEngine.Object.Destroy(root.GetChild(before).gameObject);
            }
            bar = null;
            return false;
        }
    }

    private static Component FindBar(Type barType)
    {
        if (uGUI.main != null)
        {
            Component found = uGUI.main.GetComponentInChildren(barType, true);
            if (found != null)
            {
                return found;
            }
        }

        // Includes inactive objects. The scene check filters out prefabs and other non-scene assets.
        foreach (UnityEngine.Object candidate in Resources.FindObjectsOfTypeAll(barType))
        {
            if (candidate is Component component && component.gameObject.scene.IsValid())
            {
                return component;
            }
        }
        return null;
    }

    private static void MarkNoBars(object vitals)
    {
        NoBars.Remove(vitals);
        NoBars.Add(vitals, null);
        _anyNoBars = true;
    }

    private static bool HasBars(object vitals) => !_anyNoBars || !NoBars.TryGetValue(vitals, out _);

    /// <summary>The vitals setters and LateUpdate dereference every bar. Skip them only for vitals with no bars.</summary>
    public static bool BarsPresent_Prefix(object __instance) => _disabled || HasBars(__instance);

    /// <summary>EnsureBars dereferences every bar, and would rebuild them in a loop. Same rule.</summary>
    public static bool EnsureBars_Prefix(object __instance) => _disabled || HasBars(__instance);

    /// <summary>
    /// Backstop: if a bar is somehow still null, Nitrox's vitals setters and LateUpdate would throw on every
    /// update. Only that specific failure is swallowed, and those vitals are then skipped by the prefixes
    /// above instead of throwing every frame. Anything else still surfaces normally.
    /// </summary>
    public static Exception SwallowNullBar_Finalizer(object __instance, Exception __exception)
    {
        if (__exception is NullReferenceException && __instance != null && Resolve(__instance.GetType()) && AnyBarNull(__instance))
        {
            MarkNoBars(__instance);
            if (!_warnedNullBar)
            {
                _warnedNullBar = true;
                Plugin.Log.LogWarning("A remote player vitals bar is missing, so vitals updates are being skipped. Further occurrences won't be logged.");
            }
            return null;
        }
        return __exception;
    }

    private static bool AnyBarNull(object vitals)
    {
        foreach (FieldInfo field in _fields)
        {
            if (field.GetValue(vitals) == null)
            {
                return true;
            }
        }
        return false;
    }
}
