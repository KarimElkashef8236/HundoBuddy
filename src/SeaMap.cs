using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The game's small sonar map at the bow as a real sea map, and marks on it for the driver.
///
/// The game's map shows creatures that can go for the ship up to 100 metres away, over an empty disc, and its red ball is
/// drawn at another scale than the blips. But at full speed they hear the ship at 150 metres. So the map only showed them
/// when it was too late, and the ball said nothing. Now all of it has one scale (see SeaMapRules), blips reach 160 metres,
/// and the ground around the ship is under them: what is inside the ball can hear you.
///
/// This file looks after the blips of the one ship you are aboard. The ground, the names, the pointing and the marks each
/// have a file of their own, and each turns itself off when it fails without taking the others along.
/// </summary>
internal static class SeaMap
{
    /// <summary>One thing on the map.</summary>
    internal sealed class Blip
    {
        public CyclopsHUDSonarPing Ping;
        public GameObject Thing;
        public AttackCyclops Attack; // Only a creature has one. Players and decoys don't.
        public string Name;
        public float GameScanSize;   // The game's own, to put back.
        public float Distance;       // Metres from the ship.
        public int Metres;           // The same for a text.
        public float RedUntil;
        public bool Hunting, HuntingNoticed;

        public bool IsCreature => Attack;

        /// <summary>On the map right now. The game takes a dead creature's blip away before it forgets the creature.</summary>
        public bool Shown => Ping && Thing;
    }

    /// <summary>
    /// A part of the map that also has work to do once everything has moved for this frame. If that fails, it counts as a
    /// failure of the part, so that it is turned off as a whole.
    /// </summary>
    private sealed class Part
    {
        private readonly Feature _feature;
        private readonly Action _tick, _late;
        private Exception _failed;
        private bool _ticked;

        public Part(string name, Action tick, Action late, Action reset)
        {
            _feature = new Feature(name, TickOrFail, reset);
            _tick = tick;
            _late = late;
        }

        public void Tick() => _feature.Tick();

        public void Reset()
        {
            _ticked = false;
            _failed = null;
            _feature.Reset();
        }

        private void TickOrFail()
        {
            if (_failed != null)
            {
                Exception failed = _failed;
                _failed = null;
                throw new InvalidOperationException("It failed at the end of the last frame.", failed);
            }
            _tick();
            _ticked = true;
        }

        public void Late()
        {
            if (!_ticked || _late == null)
            {
                return; // Turned off, or nothing to do.
            }
            _ticked = false;
            try
            {
                _late();
            }
            catch (Exception e)
            {
                _failed = e;
            }
        }
    }

    private const float LookEvery = 0.25f;

    private static readonly Part[] Parts =
    {
        new("SeaMapBlips", TickBlips, null, Leave),
        new("SeaMapAnger", SeaMapAnger.Tick, null, SeaMapAnger.Reset),
        new("SeaMapTerrain", SeaMapTerrain.Tick, SeaMapTerrain.Late, SeaMapTerrain.Reset),
        new("SeaMapMarks", SeaMapMarks.Tick, SeaMapMarks.Late, SeaMapMarks.Reset),
        new("SeaMapPointing", SeaMapPointing.Tick, SeaMapPointing.Late, SeaMapPointing.Reset),
        new("SeaMapNames", SeaMapNames.Tick, SeaMapNames.Late, SeaMapNames.Reset),
    };

    private static readonly HookGuard Guard = new("the sea map's blips");

    private static ConfigEntry<bool> _enabled;
    private static AccessTools.FieldRef<CyclopsSonarDisplay, List<CyclopsSonarDisplay.EntityPing>> _entries;
    private static CyclopsSonarCreatureDetector _detector;
    private static Transform _smallShip;
    private static Vector3 _gameShipSize;
    private static float _gameReach, _nextLook;
    private static bool _rescaled, _lateScheduled;

    // Can be changed while the game runs, to try things out.
    private static float _scale = SeaMapRules.TrueScale;

    /// <summary>Metres on the map for one metre of sea.</summary>
    internal static float Scale => _scale;

    internal static bool Enabled => _enabled.Value;

    /// <summary>The Cyclops you are aboard, or null.</summary>
    internal static SubRoot Ship { get; private set; }

    /// <summary>That ship's sonar map. The middle of it is the ship.</summary>
    internal static CyclopsSonarDisplay Display { get; private set; }

    /// <summary>Metres from your eyes to the map.</summary>
    internal static float EyesAway { get; private set; } = float.PositiveInfinity;

    internal static List<Blip> Blips { get; } = new();

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "SeaMap", true,
            "Show the sea floor around the ship on the sonar map next to the helm, and creatures up to 160 metres away, "
            + "all to the same scale. The red ball is how far creatures can hear the ship.");
        SeaMapNames.Bind(config);
        SeaMapMarks.Bind(config);
    }

    public static void Register()
    {
        try
        {
            Resolve();
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"The Cyclops's sonar map stays as it is in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Game, "CyclopsSonarDisplay", "NewEntityOnSonar", typeof(SeaMap), postfix: nameof(NewEntity_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsSonarDisplay", "DistanceCheck", typeof(SeaMap), prefix: nameof(DistanceCheck_Prefix));
        SeaMapAnger.Register();
        SeaMapMarks.Register();
        SeaMapPointing.Register();
    }

    /// <summary>The list of blips, which the game keeps to itself.</summary>
    internal static bool Resolve()
    {
        _entries ??= AccessTools.FieldRefAccess<CyclopsSonarDisplay, List<CyclopsSonarDisplay.EntityPing>>("entitysOnSonar");
        return _entries != null;
    }

    public static void Tick()
    {
        if (_entries == null)
        {
            return;
        }
        if (!_lateScheduled)
        {
            _lateScheduled = true;
            // The ship, your head and your hands each move at their own time in a frame. This is after all of them, so
            // the map and what you do with it fit together.
            ManagedUpdate.Subscribe(ManagedUpdate.Queue.PreCanvasFirst, Late);
        }
        foreach (Part part in Parts)
        {
            part.Tick();
        }
    }

    private static void Late()
    {
        foreach (Part part in Parts)
        {
            part.Late();
        }
    }

    public static void Reset()
    {
        // Backwards: the others put their things away before the ship is forgotten.
        for (int i = Parts.Length - 1; i >= 0; i--)
        {
            Parts[i].Reset();
        }
    }

    // ---------- The blips ----------

    private static void TickBlips()
    {
        SubRoot ship = _enabled.Value || SeaMapNames.Enabled || SeaMapMarks.Enabled || SonarWave.Enabled ? ShipLife.Aboard() : null;
        // Not Unity's own comparison: to that, a ship that has just been destroyed is the same as none.
        if (!ReferenceEquals(ship, Ship))
        {
            Leave();
            Board(ship);
        }
        if (!Display)
        {
            EyesAway = float.PositiveInfinity;
            return;
        }
        Camera eyes = MainCamera.camera;
        EyesAway = eyes ? Vector3.Distance(eyes.transform.position, Display.transform.position) : float.PositiveInfinity;
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + LookEvery;
            Look();
        }
    }

    private static void Board(SubRoot ship)
    {
        Ship = ship;
        if (!ship)
        {
            return;
        }
        Display = ship.GetComponentInChildren<CyclopsSonarDisplay>(true);
        _detector = ship.GetComponentInChildren<CyclopsSonarCreatureDetector>(true);
        if (!Display || !_detector)
        {
            Plugin.LogOnce("sea-map", "This Cyclops has no sonar map as expected, so it doesn't become a sea map.");
            Display = null;
            return;
        }
        _smallShip = Display.transform.Find("CyclopsMini");
        _gameShipSize = _smallShip ? _smallShip.localScale : Vector3.one;
        _gameReach = _detector.creatureDetectionRadius;
        _nextLook = 0f;
    }

    private static void Leave()
    {
        if (_rescaled)
        {
            Rescale(false);
        }
        Blips.Clear();
        Ship = null;
        Display = null;
        _detector = null;
        _smallShip = null;
        EyesAway = float.PositiveInfinity;
    }

    private static void Look()
    {
        Match(_entries(Display));
        if (_enabled.Value || _rescaled)
        {
            Rescale(_enabled.Value);
        }
        Vector3 ship = Ship.transform.position;
        float now = Time.unscaledTime;
        foreach (Blip blip in Blips)
        {
            if (!blip.Shown)
            {
                continue;
            }
            blip.Distance = Vector3.Distance(blip.Thing.transform.position, ship);
            blip.Metres = SeaMapRules.Rounded(blip.Distance, blip.Metres);
            if (!blip.IsCreature)
            {
                continue;
            }
            if (blip.Attack.IsAggressiveTowardsCyclops(Ship.gameObject))
            {
                blip.RedUntil = now + SeaMapRules.RedFor; // As long as the blip itself stays red.
            }
            blip.Hunting = now < blip.RedUntil;
        }
    }

    /// <summary>Brings the list in line with the game's. Only looks closer at blips that are new.</summary>
    private static void Match(List<CyclopsSonarDisplay.EntityPing> entries)
    {
        for (int i = Blips.Count - 1; i >= 0; i--)
        {
            if (!Blips[i].Shown)
            {
                Blips.RemoveAt(i);
            }
        }
        foreach (CyclopsSonarDisplay.EntityPing entry in entries)
        {
            if (!entry.ping || !entry.entity || Knows(entry.ping) || !entry.ping.TryGetComponent(out CyclopsHUDSonarPing ping))
            {
                continue;
            }
            Blips.Add(new Blip
            {
                Ping = ping,
                Thing = entry.entity,
                Attack = ping.attackCyclops,
                Name = ping.attackCyclops ? NameOf(entry.entity) : null,
                GameScanSize = ping.radarScanSize,
            });
        }
    }

    private static bool Knows(GameObject ping)
    {
        foreach (Blip blip in Blips)
        {
            if (ReferenceEquals(blip.Ping.gameObject, ping))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What the game calls this creature, in the player's language.</summary>
    internal static string NameOf(GameObject creature)
    {
        TechType kind = CraftData.GetTechType(creature);
        return kind == TechType.None || !Language.main ? "Creature" : Language.main.Get(kind.AsString());
    }

    /// <summary>Gives everything on the map one scale, or puts the game's own numbers back.</summary>
    private static void Rescale(bool on)
    {
        _rescaled = on;
        if (_detector)
        {
            _detector.creatureDetectionRadius = on ? SeaMapRules.Reach : _gameReach;
        }
        if (_smallShip)
        {
            _smallShip.localScale = on ? _gameShipSize * SeaMapRules.ShipSize(_scale) : _gameShipSize;
        }
        foreach (Blip blip in Blips)
        {
            if (blip.Ping)
            {
                blip.Ping.radarScanSize = on ? SeaMapRules.ScanSize(blip.Ping.radarDisplaySize, _scale) : blip.GameScanSize;
            }
        }
    }

    // ---------- Hooks ----------

    // Postfix on CyclopsSonarDisplay.NewEntityOnSonar, so that a new blip is in the right place from its first frame.
    // Nitrox puts the players on the map through the same method.
    public static void NewEntity_Postfix(CyclopsSonarDisplay __instance)
    {
        if (!Guard.On || !Display || !ReferenceEquals(__instance, Display))
        {
            return;
        }
        try
        {
            Look();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    // Prefix on CyclopsSonarDisplay.DistanceCheck, which takes away what is more than 105 metres off. The game wouldn't put
    // it back before it has been out of reach. Does the same with the longer reach, on your own ship only.
    public static bool DistanceCheck_Prefix(CyclopsSonarDisplay __instance)
    {
        if (!Guard.On || !_rescaled || !Display || !ReferenceEquals(__instance, Display))
        {
            return true;
        }
        try
        {
            if (__instance.LOD && !__instance.LOD.IsFull())
            {
                return false;
            }
            foreach (CyclopsSonarDisplay.EntityPing entry in _entries(__instance))
            {
                if (!entry.entity
                    || SeaMapRules.TooFar((__instance.subTransform.position - entry.entity.transform.position).sqrMagnitude))
                {
                    __instance.RemoveEntityOnSonar(entry); // Changes the list, so one at a time, as the game does.
                    break;
                }
            }
            return false;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            return true;
        }
    }
}
