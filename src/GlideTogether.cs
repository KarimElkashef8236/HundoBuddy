using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A friend's Seaglide: its motor, trail and torch, and holding on to be pulled along. Also how your own is driven in VR:
/// the trigger is in GlideThrottle, the way it goes in GlideSteer, and how it lies in your hand in GlideHold.
///
/// This part looks after your own Seaglide for the others: it says when your motor runs and your map is on, and tells
/// somebody new what is in your hand. Nitrox only says that at the moment you draw it, and the server doesn't keep it,
/// so whoever joined later saw your hand empty until you drew something else.
/// </summary>
internal static class GlideTogether
{
    private const float TellEvery = 0.2f;    // Seconds between two messages at least.
    private const float AfterHello = 2f;     // Their game answers a little before it has everything in place.
    private const float AfterArrival = 3f;
    private const float ExplainAfter = 1f;   // Seconds in your hand, so not while you only look through your tools.

    public static ConfigEntry<bool> HearFriends, FeelMotor, HoldOn;

    private static AccessTools.FieldRef<Seaglide, bool> _runs;
    private static AccessTools.FieldRef<VehicleInterface_MapController, MiniWorld> _map;
    private static Seaglide _held;
    private static Pickupable _heldItem;
    private static VehicleInterface_MapController _heldMap;
    private static byte _told;
    private static float _nextTell, _introduceAt = float.PositiveInfinity, _heldFor;
    private static bool _explained;

    public static void Bind(ConfigFile config)
    {
        HearFriends = config.Bind("Seaglide", "HearFriends", true,
            "Hear the motor of a friend's Seaglide when they come near. It gets louder the closer they are.");
        FeelMotor = config.Bind("Seaglide", "FeelMotor", true,
            "In VR, feel the Seaglide's motor softly in your hand while it speeds up. It fades out when you keep going. Two short ticks every ten seconds mean the battery is nearly empty.");
        GlideSteer.Bind(config);
        HoldOn = config.Bind("Seaglide", "HoldOnToFriends", true,
            "In VR, hold on to a friend with a Seaglide, and it pulls you along. Open your hand to let go.");
    }

    public static void Register()
    {
        try
        {
            _runs = AccessTools.FieldRefAccess<Seaglide, bool>("activeState");
            _map = AccessTools.FieldRefAccess<VehicleInterface_MapController, MiniWorld>("miniWorld");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Friends only see your Seaglide's motor running when you are fast, in this version of the game: {e.Message}");
        }
        TorchOwner.Register();
        GlideFriends.Register();
        GlideTow.Register();
        if (Hooks.SubmersedVr)
        {
            GlideThrottle.Register();
            GlideSteer.Register();
        }
        HandSync.PeerFound += () => _introduceAt = Time.unscaledTime + AfterHello;
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (GlideFriends.Tick(now))
        {
            _introduceAt = now + AfterArrival;
        }
        Seaglide mine = Held();
        if (Hooks.SubmersedVr)
        {
            GlideHold.Tick(mine);
            GlideSteer.Tick(mine, now);
            Explain(mine);
        }
        TorchOwner.Tick(mine, now);
        GlideFeel.Tick(mine, mine && _runs != null && _runs(mine), now);
        GlideTow.Tick(now);
        if (now >= _introduceAt)
        {
            _introduceAt = float.PositiveInfinity;
            Introduce(mine, now);
        }
        byte state = State(mine);
        if (state != _told && now >= _nextTell)
        {
            TellMotor(state, now);
        }
    }

    /// <summary>What its buttons do, the first time you hold it in a session. Not for ever: by then you know.</summary>
    private static void Explain(Seaglide mine)
    {
        _heldFor = mine ? _heldFor + Time.deltaTime : 0f;
        if (_explained || _heldFor < ExplainAfter)
        {
            return;
        }
        _explained = true;
        if (HandHint.Count("glide-first", 6))
        {
            GameMessages.Show($"Right trigger: go, where you {(GlideSteer.ByHand ? "point it" : "look")}. A: light. Hold A: map.");
        }
    }

    /// <summary>Whether the motor of the Seaglide in your hand runs.</summary>
    internal static bool MotorRuns
    {
        get
        {
            Seaglide mine = Held();
            return mine && _runs != null && _runs(mine);
        }
    }

    /// <summary>The Seaglide in your own hand, or null.</summary>
    internal static Seaglide Held()
    {
        Pickupable item = Inventory.main ? Inventory.main.GetHeld() : null;
        if (!ReferenceEquals(item, _heldItem))
        {
            _heldItem = item;
            _held = item ? item.GetComponent<Seaglide>() : null;
            _heldMap = _held ? _held.GetComponent<VehicleInterface_MapController>() : null;
        }
        return _held ? _held : null;
    }

    private static byte State(Seaglide mine)
    {
        if (!mine || _runs == null || _map == null)
        {
            return 0;
        }
        MiniWorld map = _heldMap ? _map(_heldMap) : null;
        return (byte)((_runs(mine) ? GlideFriends.MotorRuns : 0) | (GlideMap.IsOpen(map) ? GlideFriends.MapIsOn : 0));
    }

    private static void TellMotor(byte state, float now)
    {
        _told = state;
        _nextTell = now + TellEvery;
        if (_runs != null && _map != null) // Otherwise their game goes by how fast you are.
        {
            PeerEvents.Send(PeerEvents.GlideMotor, state, Vector3.zero, Quaternion.identity);
        }
    }

    /// <summary>For somebody who has just joined: what is in your hand, and how it is switched.</summary>
    private static void Introduce(Seaglide mine, float now)
    {
        Pickupable item = Inventory.main ? Inventory.main.GetHeld() : null;
        if (item && item.gameObject.activeInHierarchy)
        {
            NitroxBridge.SendHeld(item);
            TorchOwner.Tell(mine);
        }
        TellMotor(State(mine), now);
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        GlideFriends.Reset();
        TorchOwner.Reset();
        GlideFeel.Reset();
        GlideTow.Reset();
        GlideThrottle.Reset();
        GlideSteer.Reset();
        _explained = false;
        _told = 0;
        _introduceAt = float.PositiveInfinity;
    }
}
