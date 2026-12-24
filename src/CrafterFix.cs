using System;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Lets you hear and see a friend's crafting.
///
/// A fabricator's sound and moving arms, and everything a modification station shows while it works, start when the
/// game marks the machine as working. Nitrox 1.8.1 starts a friend's craft on the machine's inner logic only, so
/// the mark is never set here and the machine stays silent and still.
///
/// This sets the mark after each crafting message, both ways. Taking it away matters as much as setting it: the
/// friend's game often says "item taken" just before the craft would finish here. That empties the machine, so it
/// never reports that it's done, and its sound would play forever.
/// </summary>
internal static class CrafterFix
{
    /// <summary>
    /// Less than this left (seconds) isn't worth starting for. Nitrox replays finished crafts as very short ones, on
    /// joining and for each item taken from a batch, and those would only give a blip of sound.
    /// </summary>
    private const double WorthStarting = 0.5;
    private const int MaxFailures = 5;

    private static Action<Crafter, bool> _setWorking;
    private static int _failures;

    // Postfix on NitroxClient...CrafterMetadataProcessor.ProcessMetadata(GameObject, CrafterMetadata).
    public static void ProcessMetadata_Postfix(GameObject __0)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            // A machine that is off or unloaded picks the right state itself when it comes back.
            GhostCrafter crafter = CrafterOf(__0);
            if (!crafter || !crafter.isActiveAndEnabled || !crafter.logic || !DayNightCycle.main)
            {
                return;
            }
            bool? working = Working(crafter.logic.inProgress, crafter.logic.timeCraftingEnd - DayNightCycle.main.timePassed);
            if (working.HasValue)
            {
                ResolveSetter();
                _setWorking(crafter, working.Value);
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("crafter", $"Couldn't show a friend's crafting: {e}");
        }
    }

    /// <summary>Finds the game's own setter for the mark, or throws with what is missing.</summary>
    internal static void ResolveSetter()
    {
        _setWorking ??= (Action<Crafter, bool>)Delegate.CreateDelegate(typeof(Action<Crafter, bool>),
            AccessTools.PropertySetter(typeof(Crafter), "state") ?? throw new MissingMemberException("Crafter.state"));
    }

    /// <summary>What to mark the machine as, or null to leave it as it is.</summary>
    internal static bool? Working(bool inProgress, double secondsLeft)
    {
        if (!inProgress)
        {
            return false;
        }
        return secondsLeft > WorthStarting ? true : (bool?)null;
    }

    private static GhostCrafter CrafterOf(GameObject target)
    {
        if (!target)
        {
            return null;
        }
        var crafter = target.GetComponentInChildren<GhostCrafter>(true);
        if (crafter)
        {
            return crafter;
        }
        // The moonpool's vehicle upgrade console keeps its logic apart from the fabricator you see.
        var console = target.GetComponent<BaseUpgradeConsole>();
        Base home = console ? console.GetComponentInParent<Base>() : null;
        var geometry = home ? home.GetModuleGeometry(console.moduleFace) as BaseUpgradeConsoleGeometry : null;
        return geometry ? geometry.fabricator : null;
    }
}
