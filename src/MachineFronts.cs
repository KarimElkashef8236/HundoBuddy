using System.Collections.Generic;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// What a wall locker looks like while it works as a machine (see ShipMachines): a round window with embers and a flue for
/// the burner, and a tube of water with a scale, a filter and a tap for the water maker.
///
/// They are only looks. They hang on the locker's door, so they swing with it, and there is nothing to bump into. Label,
/// colour buttons and handle stay free. Every game reads from the label how far the machine is, so it doesn't matter which
/// one runs it. When the machine stops, its front goes.
/// </summary>
internal static class MachineFronts
{
    private const string Door = "model/submarine_locker_02/submarine_locker_02_door";
    private const float Near = 14f; // Metres. Further off nothing moves.

    // Not constants, so they can be tried out while the game runs.
    private static float _fire = 2.2f, _flows = 0.5f; // How bright the coals are, and how fast the water gets where it should be.

    private sealed class Front
    {
        public MachineKind Kind;
        public ModelThing Thing;
        public Transform Water;
        public Material Coals;
        public float Full;          // How high the water stands in a full tube.
        public float Level, Shown;  // In the machine's own measure, and what the tube shows, from 0 to 1.
        public int Seen;
    }

    private static readonly int GlowStrength = Shader.PropertyToID("_GlowStrength"), GlowStrengthNight = Shader.PropertyToID("_GlowStrengthNight");
    private static readonly Dictionary<StorageContainer, Front> Fronts = new();
    private static readonly List<StorageContainer> Gone = new();
    private static int _look;

    public static void Tick()
    {
        if (_look != ShipKeeper.Looks)
        {
            _look = ShipKeeper.Looks;
            LookAround();
        }
        Camera eyes = Fronts.Count > 0 ? MainCamera.camera : null;
        if (!eyes)
        {
            return;
        }
        Vector3 from = eyes.transform.position;
        foreach (KeyValuePair<StorageContainer, Front> pair in Fronts)
        {
            if (pair.Key && pair.Value.Thing.Root && (pair.Key.transform.position - from).sqrMagnitude < Near * Near)
            {
                Move(pair.Value);
            }
        }
    }

    /// <summary>About once a second: which lockers are machines, and how far they are.</summary>
    private static void LookAround()
    {
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (box.Sign && box.Storage && ShipMachines.IsMachine(box, out MachineKind kind, out float level))
                {
                    See(box.Storage, kind, level);
                }
            }
        }
        foreach (KeyValuePair<StorageContainer, Front> pair in Fronts)
        {
            if (!pair.Key || !pair.Value.Thing.Root || pair.Value.Seen != _look)
            {
                Gone.Add(pair.Key);
            }
        }
        foreach (StorageContainer locker in Gone)
        {
            Remove(Fronts[locker]);
            Fronts.Remove(locker);
        }
        Gone.Clear();
    }

    private static void See(StorageContainer locker, MachineKind kind, float level)
    {
        Fronts.TryGetValue(locker, out Front front);
        if (front != null && (front.Kind != kind || !front.Thing.Root))
        {
            Remove(front);
            Fronts.Remove(locker);
            front = null;
        }
        if (front == null)
        {
            Figures.Want();
            front = Figures.AreReady ? Make(locker.transform, kind) : null;
            if (front == null)
            {
                return;
            }
            front.Shown = MachineRules.Filled(level);
            Fronts.Add(locker, front);
        }
        front.Level = level;
        front.Seen = _look;
    }

    private static Front Make(Transform locker, MachineKind kind)
    {
        Transform door = locker.Find(Door);
        if (!door)
        {
            Plugin.LogOnce("machine-front", "This wall locker's door has another name than HundoBuddy expects, so machines have no front.");
            return null;
        }
        var made = new Front { Kind = kind, Thing = ModelStock.Make(Figures.Model, door, kind == MachineKind.Burner ? "Burner" : "Water").LitByPlace() };
        made.Thing.Root.localPosition = LockerDoor.FrontPlace;
        made.Thing.Root.localRotation = LockerDoor.FrontTurn;
        if (kind == MachineKind.Water)
        {
            made.Water = made.Thing.Find("Level");
            made.Full = made.Water.localScale.y;
        }
        else
        {
            Renderer coals = made.Thing.Find("Embers").GetComponent<Renderer>();
            made.Coals = new Material(coals.sharedMaterial) { hideFlags = HideFlags.HideAndDontSave };
            coals.sharedMaterial = made.Coals;
        }
        Move(made);
        return made;
    }

    private static void Move(Front front)
    {
        if (front.Water)
        {
            front.Shown = Mathf.MoveTowards(front.Shown, MachineRules.Filled(front.Level), _flows * Time.deltaTime);
            front.Water.localScale = new Vector3(1f, Mathf.Max(0.004f, front.Shown * front.Full), 1f);
        }
        else if (front.Coals)
        {
            float glow = _fire * MachineRules.Glow(front.Level, Time.time);
            front.Coals.SetFloat(GlowStrength, glow);
            front.Coals.SetFloat(GlowStrengthNight, glow);
        }
    }

    private static void Remove(Front front)
    {
        front.Thing.Remove();
        if (front.Coals)
        {
            Object.Destroy(front.Coals);
        }
    }

    public static void Reset()
    {
        foreach (Front front in Fronts.Values)
        {
            Remove(front);
        }
        Fronts.Clear();
        Gone.Clear();
    }
}

/// <summary>The door of the game's small wall locker, as measured on it.</summary>
internal static class LockerDoor
{
    /// <summary>The shut door in the locker's own axes. Its face looks to +z and is this far from the middle.</summary>
    public static readonly Vector3 Place = new(0.3691f, -0.0032f, 0.3311f);
    public static readonly Quaternion Turn = new(-0.7071068f, 0f, 0f, 0.7071068f);
    public const float Face = 0.3428f;

    /// <summary>Where a front belongs in the axes of the door, however far that stands open.</summary>
    public static Quaternion FrontTurn => new(-Turn.x, -Turn.y, -Turn.z, Turn.w);

    public static Vector3 FrontPlace => FrontTurn * (new Vector3(0f, 0f, Face) - Place);
}
