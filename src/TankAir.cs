using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// An oxygen tank keeps its air when it changes hands, and when you come back.
///
/// Nitrox shares the tank, but not what is in it, and a tank that is made anew starts empty. It is made anew for
/// everyone else whenever you take one off, drop it or put it in a locker, and for you every time you join. So a full
/// spare tank from your friend had nothing in it, and joining again under water could leave you with 45 seconds.
///
/// Only a tank that somebody wears gains or loses air. So it is enough to say how much is left when it comes off.
/// Everyone remembers that by Nitrox's id of the tank, also for the next time they play, and fills the tank when it
/// appears. For the one on your own back a note is made now and then.
///
/// You don't always play together, so each of you can know something about a tank that the other doesn't. When you
/// meet, you tell each other all of it. Every note has the time it was made, so an old one never replaces a newer one.
/// </summary>
internal static class TankAir
{
    private const string Slot = "Tank";
    private const float LookEvery = 1f, NoteEvery = 60f;
    private const int MostAir = (1 << 16) - 1, MostTime = (1 << 24) - 1; // More than any tank holds, and half a year.
    private const int MaxFailures = 5;

    /// <summary>How much air was in a tank, and when. The latest one counts.</summary>
    internal struct Note
    {
        public int Air, At; // Seconds of air, and the game's time in seconds, which is the same for all of you.

        // Of two from the same moment the smaller one counts, so that air never comes from nowhere.
        public bool IsNewerThan(Note other) => At != other.At ? At > other.At : Air < other.Air;
    }

    private static readonly Queue<Guid> Untold = new(); // Tanks that somebody new hasn't heard about yet.
    private static Oxygen _worn;
    private static Guid _wornId;
    private static float _wornAir, _nextLook, _nextNote;
    private static int _wornAt; // When the tank had that much.
    private static int _failures;
    private static bool _newcomer;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "Oxygen", "Awake", typeof(TankAir), postfix: nameof(Awake_Postfix));
        Hooks.Add(Hooks.Game, "Oxygen", "OnUnequip", typeof(TankAir), postfix: nameof(TakenOff_Postfix));
        PeerEvents.Listen(PeerEvents.TankAir, Received);
        HandSync.PeerFound += () => _newcomer = true;
    }

    public static void Tick()
    {
        TellNewcomer();
        if (Time.unscaledTime < _nextLook)
        {
            return;
        }
        _nextLook = Time.unscaledTime + LookEvery;
        LookAtYours();
        if (_wornId != default && Time.unscaledTime >= _nextNote)
        {
            _nextNote = Time.unscaledTime + NoteEvery;
            NoteYours();
        }
    }

    /// <summary>The session is over, or the game is closing.</summary>
    public static void Reset()
    {
        if (_wornId != default)
        {
            NoteYours(); // The last thing known about it. The tank itself can be gone by now.
        }
        Untold.Clear();
        _worn = null;
        _wornId = default;
        _newcomer = false;
    }

    // One tank each frame, the oldest note first, so that the newest ones also come first in the friend's memory.
    private static void TellNewcomer()
    {
        if (_newcomer)
        {
            _newcomer = false;
            Untold.Clear();
            for (int i = HomeMemory.Mine.Tanks.Count - 1; i >= 0; i--)
            {
                Untold.Enqueue(HomeMemory.Mine.Tanks.IdAt(i));
            }
        }
        if (Untold.Count > 0)
        {
            Guid id = Untold.Dequeue();
            if (Remembered(id) is Note note)
            {
                Tell(id, note);
            }
        }
    }

    private static void LookAtYours()
    {
        InventoryItem item = NitroxBridge.InSession(out _) && Inventory.main ? Inventory.main.equipment.GetItemInSlot(Slot) : null;
        Oxygen tank = item != null && item.item ? item.item.GetComponent<Oxygen>() : null;
        if (!tank)
        {
            return; // Taking it off made a note already. And while a session ends, the last one still has to be written.
        }
        if (!ReferenceEquals(tank, _worn))
        {
            _worn = tank;
            _wornId = NitroxBridge.TryGetId(tank.gameObject, out Guid id) ? id : default;
        }
        _wornAir = tank.oxygenAvailable;
        _wornAt = Now();
    }

    private static void NoteYours()
    {
        Note? before = Remembered(_wornId);
        Note note = Next(before, _wornAir, _wornAt);
        if (before?.Air != note.Air) // With a full tank aboard the ship there is nothing new to write.
        {
            Remember(_wornId, note);
        }
    }

    private static int Now() => DayNightCycle.main ? Mathf.FloorToInt(DayNightCycle.main.timePassedAsFloat) : 0;

    // Postfix on Oxygen.Awake. Nitrox gives a thing its id before it wakes up.
    public static void Awake_Postfix(Oxygen __instance)
    {
        if (_failures > MaxFailures || !Hooks.NitroxLoaded || __instance.isPlayer)
        {
            return;
        }
        try
        {
            if (NitroxBridge.TryGetId(__instance.gameObject, out Guid id) && Remembered(id) is Note note)
            {
                Fill(__instance, note);
            }
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    // Postfix on Oxygen.OnUnequip(GameObject, string), before the tank goes anywhere else.
    public static void TakenOff_Postfix(Oxygen __instance)
    {
        if (_failures > MaxFailures || !Hooks.NitroxLoaded || __instance.isPlayer)
        {
            return;
        }
        try
        {
            if (!NitroxBridge.InSession(out _) || !NitroxBridge.TryGetId(__instance.gameObject, out Guid id))
            {
                return;
            }
            if (id == _wornId)
            {
                _worn = null;
                _wornId = default;
            }
            Note note = Next(Remembered(id), __instance.oxygenAvailable, Now());
            Remember(id, note);
            Tell(id, note);
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private static void Tell(Guid id, Note note)
    {
        WorldNews.Pack(id, Pack(note), out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.TankAir, 0, position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        LookAtYours(); // Friends answer as soon as you have joined, before the first look at what is on your back.
        if (!WorldNews.TryUnpack(position, rotation, out Guid id, out long extra) || id == _wornId)
        {
            return;
        }
        Note note = Unpack(extra);
        if (Remembered(id) is Note known && !note.IsNewerThan(known))
        {
            return;
        }
        Remember(id, note);
        GameObject thing = NitroxBridge.FindObject(id);
        if (thing && thing.TryGetComponent(out Oxygen tank) && !tank.isPlayer)
        {
            Fill(tank, note);
        }
    }

    private static void Fill(Oxygen tank, Note note) => tank.oxygenAvailable = Mathf.Min(note.Air, tank.oxygenCapacity);

    // ---------- What is remembered ----------

    /// <summary>
    /// What to note about a tank now. Whole seconds, rounded down, so that air never comes from nowhere. Always later than
    /// the note before, even when the server went back to an older save.
    /// </summary>
    internal static Note Next(Note? before, float air, int now) => new()
    {
        Air = Mathf.FloorToInt(Mathf.Clamp(air, 0f, MostAir)),
        At = Mathf.Clamp(Mathf.Max(now, before == null ? 0 : before.Value.At + 1), 0, MostTime),
    };

    private static void Remember(Guid id, Note note)
    {
        if (HomeMemory.Mine.Tanks.Put(id, Write(note)))
        {
            HomeMemory.Changed();
        }
    }

    private static Note? Remembered(Guid id) => Read(HomeMemory.Mine.Tanks.Get(id), out Note note) ? note : (Note?)null;

    internal static long Pack(Note note) => note.Air + ((long)note.At << 16);

    internal static Note Unpack(long extra) => new() { Air = (int)(extra & MostAir), At = (int)(extra >> 16) & MostTime };

    internal static string Write(Note note) => string.Format(CultureInfo.InvariantCulture, "{0} {1}", note.Air, note.At);

    /// <summary>False when it isn't a note. One without a time is older than all others.</summary>
    internal static bool Read(string text, out Note note)
    {
        note = default;
        string[] parts = (text ?? "").Split(' ');
        return parts.Length <= 2 && IsNumber(parts[0], MostAir, out note.Air)
            && (parts.Length == 1 || IsNumber(parts[1], MostTime, out note.At));
    }

    private static bool IsNumber(string text, int most, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number <= most;

    private static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("tank-air", $"Couldn't look after the air in a tank: {e}");
    }
}
