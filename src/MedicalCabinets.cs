using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Medical cabinets keep their timer for someone who joins again.
///
/// Nitrox tells the others when you take a medkit, but the server doesn't remember it. So whoever joins starts every
/// cabinet afresh, and from then on the two of you see different cabinets: ready for one, empty for the other.
///
/// Now the players who are there tell a newcomer how each cabinet stands, with the message Nitrox itself uses. That
/// works for a friend without HundoBuddy too. For when nobody else was there, the times are also remembered on your PC.
/// Only times that are known to be right are passed on, never those of a game that has just started afresh itself.
/// </summary>
internal static class MedicalCabinets
{
    private const float AgainAfter = 3f;

    private sealed class Cabinet
    {
        public MedicalCabinet Box;
        public Guid Id;
        public bool Named;
        public bool Right;
        public float ReadyAt;
    }

    private static readonly FieldInfo DoorOpen = AccessTools.Field(typeof(MedicalCabinet), "doorOpen");
    private static readonly List<Cabinet> Cabinets = new();
    private static readonly List<ushort> Friends = new();
    private static readonly HashSet<ushort> Known = new();
    private static readonly Dictionary<ushort, Vector3> Arriving = new();
    private static readonly List<ushort> Gone = new();
    private static bool _joined, _alone;
    private static float _tellAgainAt = float.PositiveInfinity;
    private static volatile bool _peerFound;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "MedicalCabinet", "Start", typeof(MedicalCabinets), postfix: nameof(Start_Postfix));
        HandSync.PeerFound += () => _peerFound = true;
    }

    // Postfix on MedicalCabinet.Start, which has just set the timer afresh. Nitrox gives the cabinet its id before this.
    public static void Start_Postfix(MedicalCabinet __instance) =>
        Cabinets.Add(new Cabinet { Box = __instance, Right = _joined }); // Built just now, so everyone starts it now.

    /// <summary>Called about once a second in a session.</summary>
    public static void Tick()
    {
        NitroxBridge.RemotePlayerIds(Friends);
        if (!_joined)
        {
            _joined = true;
            _alone = Friends.Count == 0;
            Known.UnionWith(Friends);
        }
        for (int i = Cabinets.Count - 1; i >= 0; i--)
        {
            if (!Cabinets[i].Box)
            {
                Cabinets.RemoveAt(i);
            }
            else
            {
                Follow(Cabinets[i]);
            }
        }
        if (Newcomer() | _peerFound)
        {
            _peerFound = false;
            Tell();
            // A cabinet that was wrongly full there swings its door when it is emptied. The second time shuts it.
            _tellAgainAt = Time.unscaledTime + AgainAfter;
        }
        else if (Time.unscaledTime >= _tellAgainAt)
        {
            _tellAgainAt = float.PositiveInfinity;
            Tell();
        }
    }

    public static void Reset()
    {
        _joined = _alone = _peerFound = false;
        _tellAgainAt = float.PositiveInfinity;
        Cabinets.Clear();
        Known.Clear();
        Arriving.Clear();
    }

    private static void Follow(Cabinet cabinet)
    {
        MedicalCabinet box = cabinet.Box;
        if (!cabinet.Named)
        {
            if (!NitroxBridge.TryGetId(box.gameObject, out cabinet.Id))
            {
                return;
            }
            cabinet.Named = true;
            cabinet.Right |= _alone;
            float now = DayNightCycle.main.timePassedAsFloat;
            if (TryRead(HomeMemory.Mine.Cabinets.Get(cabinet.Id), now, box.medKitSpawnInterval, out float readyAt))
            {
                box.timeSpawnMedKit = readyAt;
                box.hasMedKit &= readyAt <= now;
            }
        }
        else if (box.timeSpawnMedKit == cabinet.ReadyAt)
        {
            return;
        }
        else
        {
            cabinet.Right = true; // You took the medkit, or a friend's game has just told us.
        }
        cabinet.ReadyAt = box.timeSpawnMedKit;
        if (cabinet.Right && HomeMemory.Mine.Cabinets.Put(cabinet.Id, cabinet.ReadyAt.ToString("R", CultureInfo.InvariantCulture)))
        {
            HomeMemory.Changed();
        }
    }

    /// <summary>
    /// Reads a remembered time. It is never later than a whole wait from now, in case the server went back to an older save.
    /// </summary>
    internal static bool TryRead(string remembered, float now, float wait, out float readyAt)
    {
        bool ok = float.TryParse(remembered, NumberStyles.Float, CultureInfo.InvariantCulture, out readyAt) && readyAt >= 0f;
        readyAt = Mathf.Min(readyAt, now + wait);
        return ok;
    }

    /// <summary>
    /// Whether someone has just arrived in the world. A player is in Nitrox's list while still loading, and could do
    /// nothing with a message about a cabinet yet. The first movement shows that they are in.
    /// </summary>
    private static bool Newcomer()
    {
        bool arrived = false;
        foreach (ushort id in Friends)
        {
            if (Known.Contains(id))
            {
                continue;
            }
            GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(id));
            if (!body)
            {
                continue;
            }
            Vector3 at = body.transform.localPosition; // Aboard a ship that moves, a player who loads stands still in this.
            if (!Arriving.TryGetValue(id, out Vector3 first))
            {
                Arriving[id] = at;
            }
            else if ((at - first).sqrMagnitude > 0.0001f)
            {
                Arriving.Remove(id);
                Known.Add(id);
                arrived = true;
            }
        }
        Gone.Clear();
        foreach (ushort id in Known)
        {
            if (!Friends.Contains(id))
            {
                Gone.Add(id);
            }
        }
        foreach (ushort id in Arriving.Keys)
        {
            if (!Friends.Contains(id))
            {
                Gone.Add(id);
            }
        }
        foreach (ushort id in Gone)
        {
            Known.Remove(id);
            Arriving.Remove(id);
        }
        return arrived;
    }

    private static void Tell()
    {
        foreach (Cabinet cabinet in Cabinets)
        {
            if (cabinet.Right && cabinet.Named && cabinet.Box)
            {
                bool open = DoorOpen != null && (bool)DoorOpen.GetValue(cabinet.Box);
                NitroxBridge.SendCabinet(cabinet.Id, open, cabinet.Box.hasMedKit, cabinet.Box.timeSpawnMedKit);
            }
        }
    }
}
