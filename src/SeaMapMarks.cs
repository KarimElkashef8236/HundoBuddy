using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Marks on creatures: one touch at the sonar map, and everyone aboard sees where that creature really is.
///
/// A mark is a ring around the creature's blip on the map, and one of the game's own signal icons on the creature itself,
/// with its name, the distance and an arrow when it is out of view. The others also get a line that says where to look,
/// because SubmersedVR hides those icons together with the display in front of your eyes. The icon isn't fixed to the
/// creature but follows it, so it can't be saved or lost with it. For its name and colour see Markers.
///
/// The message names the creature and the ship, not a place, because both are a little elsewhere in the other game. A mark
/// that can't be shown yet waits: its creature may not have loaded there, or that player may just be outside. So whoever
/// joins or comes aboard later sees it too. With two ships near one creature, each ship has its own mark on it.
/// </summary>
internal static class SeaMapMarks
{
    internal sealed class Mark
    {
        public Guid Id;            // The creature's. Empty when Nitrox doesn't share it.
        public GameObject Creature;
        public SubRoot Ship;       // Null until you are aboard the ship that the message was about.
        public byte[] ShipStart;   // The start of that ship's id.
        public ushort From;        // Who sent it.
        public bool Mine, Quiet;   // Quiet: no line of text about it, or not again.
        public float EndsAt, RedUntil;
        public AttackCyclops Attack;
        public LiveMixin Life;

        // Only while it is shown.
        public GameObject Tag;
        public PingInstance Icon;
        public Transform Ring;
        public Material Paint;
        public Color Color, IconColor;
    }

    // What a message says. From Repeat on: a mark from before, with as many seconds left as the number is above it.
    internal const byte Remove = 0, Place = 1, Repeat = 2;
    private const int Most = 3; // Shown at once.
    private const float LastsFor = 120f, GoneBeyond = 200f; // Seconds, and metres from the ship.
    private const float PressEvery = 0.5f, LookEvery = 0.5f, TellAfter = 2f;
    private const float SameLineEvery = 10f;                // Seconds between two lines about the same creature.
    private const float RingRadius = 0.04f, RingWidth = 0.003f;
    private const int RingPoints = 24;
    private const string Click = "event:/sub/cyclops/interface_select"; // Nitrox doesn't pass this one on.

    private static readonly Color Orange = new(1f, 0.55f, 0.1f), Red = new(1f, 0.15f, 0.1f);
    internal static readonly List<Mark> Marks = new();                  // The oldest first.
    private static readonly Dictionary<Guid, float> LastLines = new();

    private static ConfigEntry<bool> _enabled;
    private static FMODAsset _click;
    private static float _nextPress, _nextLook, _tellAt = float.PositiveInfinity;

    internal static bool Enabled => _enabled.Value;

    public static void Bind(ConfigFile config)
    {
        _enabled = config.Bind("Cyclops", "MarkCreatures", true,
            "Mark a creature on the sonar map by touching or clicking it, so everyone aboard sees where it is. "
            + "Turning this off also hides marks from others.");
    }

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.SeaMark, Received);
        CameraStand.MarkInView = FromCamera;
        // Somebody new doesn't know what you have marked. Their game needs a moment to learn who is there.
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
    }

    // ---------- Your own ----------

    internal static bool IsMarked(GameObject creature) => Of(creature) != null;

    /// <summary>The mark on a creature for the ship you are aboard, or null.</summary>
    private static Mark Of(GameObject creature)
    {
        foreach (Mark mark in Marks)
        {
            if (ReferenceEquals(mark.Creature, creature) && ReferenceEquals(mark.Ship, SeaMap.Ship))
            {
                return mark;
            }
        }
        return null;
    }

    private static Mark Of(Guid id, SubRoot ship) =>
        id == Guid.Empty ? null : Marks.Find(m => m.Id == id && IsAbout(m, ship));

    /// <summary>The same by what a message says: the creature's id and the start of the ship's.</summary>
    internal static Mark Of(Guid id, byte[] shipStart) =>
        id == Guid.Empty ? null : Marks.Find(m => m.Id == id && m.ShipStart.SequenceEqual(shipStart));

    /// <summary>Marks a creature near the ship you are aboard, or takes its mark away, for everyone.</summary>
    /// <param name="at">Where the click sounds from.</param>
    /// <param name="hand">The hand that feels it.</param>
    internal static void Toggle(GameObject creature, Vector3 at, Haptics.Hand hand)
    {
        float now = Time.unscaledTime;
        if (now < _nextPress || !SeaMap.Ship)
        {
            return;
        }
        _nextPress = now + PressEvery;
        _click = _click ? _click : GameSounds.Asset(Click);
        FMODUWE.PlayOneShot(_click, at);
        Haptics.Buzz(hand, 0.05f, 120f, 0.6f);

        NitroxBridge.Systems.TryGetGuid(creature, out Guid id);
        Mark mark = Of(creature) ?? Of(id, SeaMap.Ship); // A friend's may have come in just now.
        if (mark != null)
        {
            Send(mark, Remove);
            Marks.Remove(mark);
            Hide(mark);
            return;
        }
        NitroxBridge.Systems.TryGetGuid(SeaMap.Ship.gameObject, out Guid ship);
        mark = new Mark { Id = id, Ship = SeaMap.Ship, ShipStart = ShipBites.StartOf(ship), Mine = true, EndsAt = now + LastsFor };
        Marks.Add(mark);
        Know(mark, creature);
        Show(mark);
        Send(mark, Place);
        _nextLook = 0f; // One of the others may be too many now.
    }

    /// <summary>The same for whoever looks through an outside camera: the creature in the middle of the picture.</summary>
    private static void FromCamera(SubRoot ship, Ray view)
    {
        if (!_enabled.Value || !ship || ship != SeaMap.Ship)
        {
            return;
        }
        SeaMap.Blip best = null;
        float least = float.PositiveInfinity;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (!blip.IsCreature || !blip.Shown)
            {
                continue;
            }
            float beside = SeaMapRules.Beside(view.origin, view.direction, blip.Thing.transform.position);
            if (beside < least)
            {
                least = beside;
                best = blip;
            }
        }
        if (best != null)
        {
            Toggle(best.Thing, view.origin, Haptics.Hand.Left);
        }
        else if (Time.unscaledTime >= _nextPress)
        {
            _nextPress = Time.unscaledTime + PressEvery;
            GameMessages.Show("Nothing to mark there. Put a creature that could attack the ship in the middle of the picture.");
        }
    }

    private static void Send(Mark mark, byte what)
    {
        if (mark.Id != Guid.Empty && mark.Ship && NitroxBridge.Systems.TryGetGuid(mark.Ship.gameObject, out Guid ship))
        {
            ShipBites.PackIds(mark.Id, ship, out Vector3 position, out Quaternion rotation);
            PeerEvents.Send(PeerEvents.SeaMark, what, position, rotation);
        }
    }

    // ---------- Those of others ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_enabled.Value || !ShipBites.UnpackIds(position, rotation, out Guid id, out byte[] shipStart))
        {
            return;
        }
        Mark known = Of(id, shipStart);
        if (data == Remove)
        {
            if (known != null)
            {
                Marks.Remove(known);
                Hide(known);
            }
            return;
        }
        float endsAt = Time.unscaledTime + SecondsLeft(data);
        if (known != null)
        {
            if (data == Place)
            {
                known.EndsAt = endsAt;
            }
            return;
        }
        Marks.Add(new Mark { Id = id, ShipStart = shipStart, From = sender, Quiet = data >= Repeat, EndsAt = endsAt });
        _nextLook = 0f;
    }

    /// <summary>What to send about a mark from before, so that it ends for whoever joins now when it ends for you.</summary>
    internal static byte RepeatWith(float secondsLeft) =>
        (byte)(Repeat + Mathf.Clamp(Mathf.CeilToInt(secondsLeft), 0, (int)LastsFor));

    internal static float SecondsLeft(byte data) => data < Repeat ? LastsFor : Mathf.Min(data - Repeat, LastsFor);

    /// <summary>"Sam: Reaper Leviathan, 2 o'clock, 80 m, below".</summary>
    private static void Tell(Mark mark, float now)
    {
        bool quiet = mark.Mine || mark.Quiet;
        mark.Quiet = true; // Once is enough, also when you go out and come back.
        if (quiet || (LastLines.TryGetValue(mark.Id, out float last) && now - last < SameLineEvery))
        {
            return;
        }
        LastLines[mark.Id] = now;
        Vector3 aboard = mark.Ship.transform.InverseTransformPoint(mark.Creature.transform.position);
        string where = $"{SeaMap.NameOf(mark.Creature)}, {SeaMapRules.Direction(aboard)}";
        string friend = NitroxBridge.NameOf(NitroxBridge.FindRemote(mark.From), mark.From);
        GameMessages.Show($"{friend}: {where}", logged: "A friend marked: " + where);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f, delay: 0.15f);
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        if (!_enabled.Value)
        {
            Clear();
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            foreach (Mark mark in Marks)
            {
                if (mark.Mine && mark.EndsAt > now)
                {
                    Send(mark, RepeatWith(mark.EndsAt - now));
                }
            }
        }
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            int shown = 0;
            for (int i = Marks.Count - 1; i >= 0; i--) // The newest first, so that the oldest is the one too many.
            {
                if (now > Marks[i].EndsAt || !Look(Marks[i], now) || (Marks[i].Tag && ++shown > Most))
                {
                    Hide(Marks[i]);
                    Marks.RemoveAt(i);
                }
            }
        }
        foreach (Mark mark in Marks)
        {
            // The game gives a new icon its own colour first, once it is ready.
            if (mark.Icon && mark.Icon.Initialized && mark.IconColor != mark.Color)
            {
                mark.IconColor = mark.Color;
                PingManager.onColor?.Invoke(mark.Icon.Id, mark.Color);
            }
        }
    }

    /// <summary>Shows a mark as soon as it can be, and takes it down while you are elsewhere. False when it is over.</summary>
    private static bool Look(Mark mark, float now)
    {
        SubRoot ship = SeaMap.Ship;
        if (!ship || !IsAbout(mark, ship))
        {
            Hide(mark);
            return true;
        }
        if (!mark.Creature)
        {
            if (mark.Creature is not null)
            {
                return false; // It was here, and is gone.
            }
            GameObject creature = NitroxBridge.Systems.Find(mark.Id);
            if (!creature)
            {
                return true; // Not loaded here yet.
            }
            Know(mark, creature);
        }
        if ((mark.Life && !mark.Life.IsAlive())
            || Vector3.Distance(mark.Creature.transform.position, ship.transform.position) > GoneBeyond)
        {
            return false;
        }
        if (!mark.Tag)
        {
            Show(mark);
            Tell(mark, now);
        }
        if (mark.Attack && mark.Attack.IsAggressiveTowardsCyclops(ship.gameObject))
        {
            mark.RedUntil = now + SeaMapRules.RedFor;
        }
        Color color = now < mark.RedUntil ? Red : Orange;
        if (color != mark.Color)
        {
            mark.Color = color;
            mark.Paint.SetColor(ShaderPropertyID._Color, color);
        }
        return true;
    }

    private static void Know(Mark mark, GameObject creature)
    {
        mark.Creature = creature;
        mark.Attack = creature.GetComponent<AttackCyclops>();
        mark.Life = creature.GetComponent<LiveMixin>();
    }

    /// <summary>Whether a mark was made aboard this ship. Remembered once it is known.</summary>
    private static bool IsAbout(Mark mark, SubRoot ship)
    {
        if (mark.Ship is null && NitroxBridge.Systems.TryGetGuid(ship.gameObject, out Guid id)
            && ShipBites.StartsWith(id, mark.ShipStart))
        {
            mark.Ship = ship;
        }
        return mark.Ship == ship;
    }

    /// <summary>After everything has moved: the icon is on its creature, and the ring around its blip.</summary>
    public static void Late()
    {
        Camera eyes = MainCamera.camera;
        foreach (Mark mark in Marks)
        {
            if (!mark.Tag || !mark.Creature)
            {
                continue;
            }
            mark.Tag.transform.position = mark.Creature.transform.position;
            if (!mark.Ring)
            {
                continue;
            }
            Transform top = eyes ? BlipOf(mark.Creature) : null;
            if (mark.Ring.gameObject.activeSelf != (bool)top)
            {
                mark.Ring.gameObject.SetActive(top);
            }
            if (top)
            {
                mark.Ring.SetPositionAndRotation(top.position, Quaternion.LookRotation(top.position - eyes.transform.position, Vector3.up));
            }
        }
    }

    /// <summary>The arrow of a creature's blip, or null while the map doesn't show it.</summary>
    private static Transform BlipOf(GameObject creature)
    {
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (ReferenceEquals(blip.Thing, creature))
            {
                return blip.Shown && blip.Ping.pingTop.gameObject.activeInHierarchy ? blip.Ping.pingTop : null;
            }
        }
        return null;
    }

    // ---------- Looks ----------

    private static void Show(Mark mark)
    {
        mark.Color = Orange;
        mark.Paint = Markers.SolidMaterial(Orange);

        mark.Tag = new GameObject(Markers.IgnoredByNitrox);
        mark.Tag.SetActive(false); // The icon registers itself once it is active, and has to be complete by then.
        mark.Tag.transform.position = mark.Creature.transform.position;
        PingInstance icon = mark.Icon = mark.Tag.AddComponent<PingInstance>();
        icon.origin = mark.Tag.transform;
        icon.pingType = PingType.Signal;
        icon.displayPingInManager = false; // Not in the PDA's list of beacons.
        icon.minDist = 2f;
        icon.range = 5f;
        icon.SetLabel(SeaMap.NameOf(mark.Creature));
        mark.Tag.SetActive(true);
        mark.IconColor = Color.clear;

        if (SeaMap.Display)
        {
            mark.Ring = MakeRing(SeaMap.Display.transform, mark.Paint);
        }
    }

    private static Transform MakeRing(Transform map, Material paint)
    {
        var made = new GameObject("HundoBuddyMarkRing");
        made.SetActive(false);
        made.transform.SetParent(map, false);
        LineRenderer line = made.AddComponent<LineRenderer>();
        line.sharedMaterial = paint;
        line.useWorldSpace = false;
        line.loop = true;
        line.startWidth = line.endWidth = RingWidth;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = RingPoints;
        for (int i = 0; i < RingPoints; i++)
        {
            float angle = i * Mathf.PI * 2f / RingPoints;
            line.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * RingRadius);
        }
        return made.transform;
    }

    private static void Hide(Mark mark)
    {
        if (mark.Tag) UnityEngine.Object.Destroy(mark.Tag);
        if (mark.Ring) UnityEngine.Object.Destroy(mark.Ring.gameObject);
        if (mark.Paint) UnityEngine.Object.Destroy(mark.Paint);
        mark.Tag = null;
        mark.Icon = null;
        mark.Ring = null;
        mark.Paint = null;
    }

    private static void Clear()
    {
        foreach (Mark mark in Marks)
        {
            Hide(mark);
        }
        Marks.Clear();
    }

    public static void Reset()
    {
        Clear();
        LastLines.Clear();
        _tellAt = float.PositiveInfinity;
    }
}
