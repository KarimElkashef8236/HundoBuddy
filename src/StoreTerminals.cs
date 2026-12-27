using System;
using BepInEx.Configuration;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Where did we put the titanium?" Three terminals for all the lockers of the Cyclops: on the lower deck, on the bridge and
/// in the room behind it. They are all the same. Each shows everything the lockers hold, and can take it out and put it away.
///
/// This hangs them on their walls and wakes the one you stand at. What it says is in StorePage, the hands in its alcove are
/// in AlcoveHands, and what really moves the things is StoreNet. Only you see them. A friend with HundoBuddy has their own.
/// </summary>
internal static class StoreTerminals
{
    // Seconds between two looks at whether something was built there, and from how near you can touch a screen, in metres.
    private static float _looksEvery = 0.7f, _touches = 1.6f;

    private static readonly string[] Names = { "on the lower deck", "on the bridge", "in the room behind the bridge" };
    private static readonly StoreTerminal[] Terminals = new StoreTerminal[TerminalRules.Places.Length];
    private static readonly int[] At = new int[TerminalRules.Places.Length]; // Which of its places each has, or -1.
    private static readonly float[] Away = new float[TerminalRules.Places.Length];
    private static readonly Func<int, bool> IsFree = place => IsFreeAt(TerminalRules.Places[_looking][place]);

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship;
    private static int _live = -1, _looking, _looked, _version;
    private static bool _failed;
    private static float _lookAt;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "LockerList", true,
            "Show terminals for the Cyclops's lockers on three of its walls, with a list of everything in them. Touch or click a thing to take it out, "
            + "to put it away, or to light up the lockers that hold it for 15 seconds. Wall lockers whose label begins with Private or Mail are left out.");

    public static void Register() => AlcoveHands.Register();

    /// <summary>For the lab: the terminal with this number, or null when it hangs nowhere, and which of its places it has.</summary>
    internal static StoreTerminal Get(int number, out int place)
    {
        place = _ship ? At[number] : -1;
        return Terminals[number];
    }

    /// <summary>The number of the one you stand at, or -1.</summary>
    internal static int Live => _live;

    public static void Tick()
    {
        SubRoot ship = _on.Value ? StoreNet.Ship : null;
        if (!ReferenceEquals(ship, _ship))
        {
            Reset();
            _ship = ship;
        }
        if (!ship || _failed || !ShipLife.EyesIn(ship, out Vector3 eyes))
        {
            return;
        }
        ModelStock.Want(StoreTerminal.Model);
        if (!ModelStock.IsReady(StoreTerminal.Model) && !ModelStock.HasFailed(StoreTerminal.Model))
        {
            return;
        }
        float now = Time.unscaledTime, seconds = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        LookAtWalls(now);
        FindLive(eyes);
        StoreTerminal live = _live < 0 ? null : Terminals[_live];
        bool isNear = live != null && Away[_live] < _touches;
        StorePage.Tick(ship, live, isNear, now, seconds);
        AlcoveHands.Tick(isNear ? live : null, now);
        Show(live, now, seconds);
    }

    /// <summary>You left the ship, or the session ended.</summary>
    public static void Reset()
    {
        AlcoveHands.Reset();
        StorePage.Reset();
        for (int i = 0; i < Terminals.Length; i++)
        {
            Terminals[i]?.Remove();
            Terminals[i] = null;
            At[i] = -1;
        }
        _ship = null;
        _live = _version = -1;
        _looking = _looked = 0;
        _failed = false;
        _lookAt = 0f;
    }

    // ---------- Where they hang ----------

    /// <summary>One terminal after the other, so that it is never much at once. At first one in each frame.</summary>
    private static void LookAtWalls(float now)
    {
        if (now < _lookAt)
        {
            return;
        }
        int i = _looking;
        int place = TerminalRules.ChoosePlace(TerminalRules.Places[i].Length, At[i], Terminals[i] != null, IsFree);
        if (place < 0 && (At[i] >= 0 || _looked < Terminals.Length))
        {
            Plugin.LogOnce("store-terminal-" + i, $"The Cyclops's terminal {Names[i]} has no room on its wall, because something is built there. The others work.");
        }
        if (place != At[i] || (place >= 0 && Terminals[i] == null))
        {
            Terminals[i]?.Remove();
            Terminals[i] = null;
            At[i] = place;
            if (place >= 0)
            {
                _failed = true; // Until you come back aboard. Only when building it throws.
                Terminals[i] = new StoreTerminal(_ship, TerminalRules.Places[i][place]);
                Terminals[i].Write(StoreNet.Fill);
                _failed = false;
            }
        }
        _looked = Math.Min(_looked + 1, Terminals.Length);
        _looking = (i + 1) % Terminals.Length;
        _lookAt = _looked < Terminals.Length ? now : now + _looksEvery;
    }

    private static bool IsFreeAt(TerminalPlace place) =>
        FreeWall.IsFree(_ship, place.InShip(TerminalRules.HalfMiddle), TerminalRules.Half, place.Turn);

    // ---------- Which one is awake ----------

    private static void FindLive(Vector3 eyes)
    {
        for (int i = 0; i < Terminals.Length; i++)
        {
            StoreTerminal terminal = Terminals[i];
            // From behind there is nothing to read.
            Away[i] = terminal == null || terminal.Place.FromHere(eyes).z > 0f ? float.MaxValue : (eyes - terminal.Place.Middle).magnitude;
            terminal?.Show(TerminalRules.IsInSight(eyes, terminal.Place.Middle));
        }
        _live = TerminalRules.Live(_live, Away);
    }

    private static void Show(StoreTerminal live, float now, float seconds)
    {
        bool isNew = _version != StoreNet.Version;
        _version = StoreNet.Version;
        Color ring = TerminalRules.Ring(StoreNet.Fill, StoreNet.Current != null, now);
        TechType chosen = live != null && ReferenceEquals(StorePage.Host, live) ? StorePage.Chosen : TechType.None;
        bool isExpecting = AlcoveHands.IsExpecting;
        TechType wanted = isExpecting || chosen == TechType.None || StoreNet.Count(chosen) == 0 ? TechType.None : chosen;
        foreach (StoreTerminal terminal in Terminals)
        {
            if (terminal == null)
            {
                continue;
            }
            if (isNew)
            {
                terminal.Write(StoreNet.Fill);
            }
            if (!terminal.IsShown)
            {
                continue;
            }
            bool isLive = ReferenceEquals(terminal, live);
            terminal.Tick(now, seconds, StorePage.On(terminal), isLive ? StorePage.Pushed(now) : 0f, ring);
            terminal.Alcove?.Tick(wanted, isLive && isExpecting, isLive, seconds);
        }
    }
}
