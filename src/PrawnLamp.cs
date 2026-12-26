using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A switch for the Prawn Suit's two lamps, which the game leaves on for ever.
///
/// Neither the game nor Nitrox knows that they can be off, so HundoBuddy tells the friend itself, and whoever joins later.
/// Only suits whose lamps are off are kept in mind. A suit that was far away exists anew when you come back, with its
/// lamps on, so they are looked at once a second. After loading a save all lamps are on again.
/// </summary>
internal static class PrawnLamp
{
    private const string Lamps = "lights_parent"; // The game's own name for what both lamps hang from.
    private const float LookEvery = 1f, TellAfter = 2f;
    private const int Most = 32;

    private static readonly HashSet<Guid> Dark = new();
    private static float _lookAt, _tellAt = float.PositiveInfinity;

    /// <summary>Also without VR: a friend's suit gets dark on your screen, too.</summary>
    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.CockpitKey, Received);
        // Only noted here: it is raised while a message is being read.
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
    }

    /// <summary>What both lamps hang from. Null when this suit has none.</summary>
    public static GameObject Find(Exosuit suit)
    {
        Transform lamps = suit.transform.Find(Lamps);
        return lamps ? lamps.gameObject : null;
    }

    /// <summary>You press the button in the suit you sit in.</summary>
    public static void Switch(Exosuit suit, GameObject lamps)
    {
        bool on = !lamps.activeSelf;
        lamps.SetActive(on);
        if (NitroxBridge.InSession(out _) && NitroxBridge.TryGetId(suit.gameObject, out Guid id))
        {
            Remember(id, on);
            Tell(id, on);
        }
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            foreach (Guid id in Dark)
            {
                Tell(id, on: false);
            }
        }
        if (now < _lookAt || Dark.Count == 0)
        {
            return;
        }
        _lookAt = now + LookEvery;
        foreach (Guid id in Dark)
        {
            Show(id, on: false);
        }
    }

    public static void Reset()
    {
        Dark.Clear();
        _tellAt = float.PositiveInfinity;
    }

    private static void Remember(Guid id, bool on)
    {
        if (on)
        {
            Dark.Remove(id);
        }
        else if (Dark.Count < Most)
        {
            Dark.Add(id);
        }
    }

    private static void Tell(Guid id, bool on)
    {
        ItemId.Pack(id, 0f, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.CockpitKey, (byte)(on ? 1 : 0), position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (data <= 1 && ItemId.Unpack(position, rotation, out Guid id, out _))
        {
            Remember(id, on: data == 1);
            Show(id, on: data == 1);
        }
    }

    private static void Show(Guid id, bool on)
    {
        GameObject thing = NitroxBridge.FindObject(id);
        if (thing && thing.TryGetComponent(out Exosuit suit) && Find(suit) is GameObject lamps && lamps && lamps.activeSelf != on)
        {
            lamps.SetActive(on);
        }
    }
}
