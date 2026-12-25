using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The torch of a Seaglide belongs to whoever holds it.
///
/// A friend's game holds a copy of your Seaglide in your avatar's hand. That copy switches its torch off when it first
/// appears, and may switch it when its battery changes. Nitrox tells everyone about every switch, no matter whose copy
/// it was, so your real torch went off. Now a copy's switching stays in its own game. When a friend without HundoBuddy
/// still sends one, your torch ignores it, and their copy is told what is right.
///
/// The other way round, a copy that has just appeared turned its torch off after the friend's message that it is on.
/// So what a friend's game says is remembered, and checked again a few times a second.
/// </summary>
internal static class TorchOwner
{
    private const float AnswerAfter = 0.3f; // Whatever comes in until then gets one answer.
    private const int MaxFailures = 5;

    private static readonly Dictionary<Guid, bool> Said = new();
    private static AccessTools.FieldRef<PlayerTool, Player> _user;
    private static AccessTools.FieldRef<ToggleLights, ToggleLights.OnLightsToggled> _listeners;
    private static float _answerAt = float.PositiveInfinity;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _user = AccessTools.FieldRefAccess<PlayerTool, Player>("usingPlayer");
            _listeners = AccessTools.FieldRefAccess<ToggleLights, ToggleLights.OnLightsToggled>("lightsCallback");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"A friend's Seaglide may still switch yours in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Patcher, "NitroxPatcher.Patches.Dynamic.Seaglide_onLightsToggled_Patch", "Postfix", typeof(TorchOwner),
            prefix: nameof(Share_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.ToggleLightsProcessor", "Process", typeof(TorchOwner),
            prefix: nameof(Received_Prefix));
    }

    // Prefix on Nitrox's own Seaglide_onLightsToggled_Patch.Postfix(Seaglide, bool), which tells everyone. The game's
    // method underneath does nothing, so there is nothing else to stop.
    public static bool Share_Prefix(Seaglide __0)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            return IsMine(__0) && HasStarted(__0);
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    // Prefix on Nitrox's ToggleLightsProcessor.Process(packet): somebody's game says that a torch was switched.
    public static bool Received_Prefix(object __0)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (!NitroxBridge.ReadTorch(__0, out Guid item, out bool on))
            {
                return true;
            }
            Seaglide mine = GlideTogether.Held();
            if (mine && NitroxBridge.TryItemId(mine.gameObject, out Guid held) && held == item)
            {
                if (on != mine.toggleLights.lightsActive)
                {
                    _answerAt = Time.unscaledTime + AnswerAfter;
                }
                return false;
            }
            Said[item] = on;
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return true;
    }

    /// <summary>Called every frame with the Seaglide in your own hand, if any.</summary>
    public static void Tick(Seaglide mine, float now)
    {
        if (now >= _answerAt)
        {
            _answerAt = float.PositiveInfinity;
            Tell(mine);
        }
    }

    /// <summary>Tells everyone whether your torch is on.</summary>
    public static void Tell(Seaglide mine)
    {
        if (mine && _listeners != null && HasStarted(mine))
        {
            NitroxBridge.SendTorch(mine.gameObject, mine.toggleLights.lightsActive);
        }
    }

    /// <summary>Makes the torch in a friend's hand what their game said. Without the click: they didn't switch it now.</summary>
    public static void Follow(Seaglide theirs)
    {
        ToggleLights torch = theirs.toggleLights;
        if (Said.Count > 0 && NitroxBridge.TryItemId(theirs.gameObject, out Guid item) && Said.TryGetValue(item, out bool on)
            && (torch.lightsActive != on || torch.lightsParent.activeSelf != on))
        {
            torch.lightsActive = on;
            torch.lightsParent.SetActive(on);
        }
    }

    // While you draw it, the game puts it in your hand first and says who uses it a moment later.
    private static bool IsMine(Seaglide glide) =>
        _user(glide) || (Inventory.main && Inventory.main.toolSocket && glide.transform.parent == Inventory.main.toolSocket);

    // A new Seaglide says its torch is on until its Start has run, which switches it off and only then listens.
    private static bool HasStarted(Seaglide glide) => _listeners(glide.toggleLights) != null;

    public static void Reset()
    {
        Said.Clear();
        _answerAt = float.PositiveInfinity;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("glide-torch", $"Couldn't check whose Seaglide a torch belongs to: {e}");
    }
}
