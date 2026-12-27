using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using TMPro;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Your own bunk. Every bed in the Cyclops has a small name plate at its head. Touch or click a free one, and the bunk is
/// yours: when you join aboard that ship, and when you wake up after dying, you stand beside it.
///
/// Lying down has nothing to do with it, so nobody takes a bunk by accident, and you can sleep in any bed. Everyone has
/// one bunk at most. A wide bed has room for two, with a plate for each.
///
/// Nitrox knows nothing of this, so each game keeps a list on its own PC (see HomeMemory), under the ids of the beds.
/// Each player only ever says which bunk is their own, when they choose one and to everyone they meet. A friend without
/// HundoBuddy just sees beds.
/// </summary>
internal static class OwnBunk
{
    private sealed class Plate
    {
        public Bed Bed;
        public Constructable Built;
        public Guid Id; // Of the bunk. See BunkRules.Key.
        public Guid BedId;
        public int Side;
        public Vector3 Place; // In the ship's axes.
        public WallPanel Panel;
        public TextMeshProUGUI Text;
        public string Written;
        public ModelThing Frame; // Null until it is ready.
        public GameObject LampOn, LampOff;
        public Light Shine; // What falls on the pillow.
        public bool Taken, OwnerIsHere;
        public BunkRules.Claim Claim; // Whose it is, when it is taken.
        public float AskedUntil, NextLook;
    }

    private const byte NoBunk = 1, SecondSide = 2; // Flags of a message.
    private const float LookEvery = 2f, WriteEvery = 0.25f, TellAfter = 2f, AskFor = 4f; // Seconds.
    private const float MostWater = 0.2f;     // Of a ship, from 0 to 1. The number is the game's.
    private const float EyesAboveBed = 1.56f; // Metres. A bed's own zero is on the floor.

    // Metres. From how far away the plates are kept up to date, and from how near you can touch one.
    private static float _reads = 6f, _touches = 1.6f;

    /// <summary>In the bed's axes: above the head end, facing the foot, and leaning back a little.</summary>
    private static Vector3 _plateAt = new(0f, 0.96f, -1.2f);
    private static float _plateLeans = 0.35f, _besideMiddle = 0.52f;
    private const float Width = 1250f, Height = 330f; // Units of 0.4 mm.

    /// <summary>A weak and warm light, only for the pillow. It has no shadows, so it must not reach much further.</summary>
    private static float _lampReach = 1.6f, _lampAngle = 62f, _lampBright = 1.4f;
    private static Color _lampColor = new(1f, 0.8f, 0.55f);

    /// <summary>The frame around the plate, on its foot, with a reading lamp (art/models/bunkplate.py).</summary>
    internal const string Model = "bunkplate";

    private static readonly List<Plate> Plates = new();
    private static readonly List<ushort> Roster = new();
    private static readonly HashSet<string> Here = new();
    private static readonly Collider[] InTheWay = new Collider[32];

    private static ConfigEntry<bool> _on;
    private static SubRoot _ship;
    private static string _me;
    private static float _lookAt, _tellAt = float.PositiveInfinity;

    private static HomeMemory.Shelf Shelf => HomeMemory.Mine.Bunks;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "OwnBunk", true,
            "Beds in the Cyclops have a name plate. Touch or click it to make the bunk yours. You then join beside it when you left aboard that ship, and wake up there after dying.");

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.Bunk, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter; // Only noted: a message is being read just then.
    }

    // ---------- The plates ----------

    public static void Tick()
    {
        bool on = _on.Value && ShipHome.InSession;
        float now = Time.unscaledTime;
        if (on && now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            Tell();
        }
        SubRoot ship = on ? ShipLife.Aboard() : null;
        if (!ReferenceEquals(ship, _ship))
        {
            RemovePlates();
            _ship = ship;
        }
        if (!ship || !ShipLife.EyesIn(ship, out Vector3 eyes))
        {
            return;
        }
        if (now >= _lookAt)
        {
            _lookAt = now + LookEvery;
            LookAround(ship);
        }
        // Not while you lie in one of them, or are on your way in or out.
        Player player = Player.main;
        bool free = player.GetMode() == Player.Mode.Normal && !player.cinematicModeActive;
        for (int i = Plates.Count - 1; i >= 0; i--)
        {
            Plate plate = Plates[i];
            if (!plate.Panel.Exists || !plate.Bed || !plate.Built.constructed)
            {
                Remove(plate);
                Plates.RemoveAt(i);
                continue;
            }
            if (plate.Frame == null && ModelStock.IsReady(Model))
            {
                Dress(plate, ship);
            }
            bool isHidden = TennisHall.Hides(plate.Bed.gameObject); // The plate isn't a part of its bed.
            Show(plate.Panel.Root, !isHidden);
            Show(plate.Frame?.Root, !isHidden);
            float far = (plate.Place - eyes).magnitude;
            if (far < _reads && now >= plate.NextLook)
            {
                Write(plate, now);
            }
            plate.Panel.Tick(now, !isHidden && free && far < _touches);
        }
    }

    private static void Show(Transform part, bool isShown)
    {
        if (part && part.gameObject.activeSelf != isShown)
        {
            part.gameObject.SetActive(isShown);
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        RemovePlates();
        _ship = null;
        _me = null;
        _tellAt = float.PositiveInfinity;
        Here.Clear();
    }

    private static void RemovePlates()
    {
        foreach (Plate plate in Plates)
        {
            Remove(plate);
        }
        Plates.Clear();
        _lookAt = 0f;
    }

    private static void Remove(Plate plate)
    {
        plate.Panel.Remove();
        plate.Frame?.Remove();
    }

    /// <summary>The model stands upright on the headboard, and is already made for a plate that leans.</summary>
    private static void Dress(Plate plate, SubRoot ship)
    {
        plate.Frame = ModelStock.Make(Model, ship.transform).LitByPlace();
        plate.Frame.Root.localPosition = plate.Place;
        plate.Frame.Root.rotation = plate.Bed.transform.rotation * new Quaternion(0f, 1f, 0f, 0f); // It is read from the foot.
        plate.LampOn = plate.Frame.Find("LampOn").gameObject;
        plate.LampOff = plate.Frame.Find("LampOff").gameObject;
        plate.Shine = plate.Frame.Find("Shines").gameObject.AddComponent<Light>();
        plate.Shine.enabled = false;
        plate.Shine.type = LightType.Spot;
        plate.Shine.range = _lampReach;
        plate.Shine.spotAngle = _lampAngle;
        plate.Shine.intensity = _lampBright;
        plate.Shine.color = _lampColor;
        plate.Shine.shadows = LightShadows.None;
        Light(plate);
    }

    /// <summary>The lamp is on over your own bunk.</summary>
    private static void Light(Plate plate)
    {
        if (plate.Frame == null)
        {
            return;
        }
        bool on = plate.Taken && plate.Claim.IsMine;
        plate.Shine.enabled = BunkRules.Shines(on, !DayNightCycle.main || DayNightCycle.main.IsDay());
        if (plate.LampOn.activeSelf != on || plate.LampOff.activeSelf == on)
        {
            plate.LampOn.SetActive(on);
            plate.LampOff.SetActive(!on);
        }
    }

    /// <summary>Every two seconds: new beds, and who is in the session.</summary>
    private static void LookAround(SubRoot ship)
    {
        ModelStock.Want(Model);
        _me ??= NitroxBridge.MyName();
        NitroxBridge.RemotePlayerIds(Roster);
        Here.Clear();
        foreach (ushort id in Roster)
        {
            Here.Add(Named(id));
        }
        LookIn(ship, ship.transform);
        Transform modules = ship.GetModulesRoot();
        if (modules && modules != ship.transform)
        {
            LookIn(ship, modules);
        }
    }

    private static void LookIn(SubRoot ship, Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            if (!parent.GetChild(i).TryGetComponent(out Bed bed) || Plates.Exists(plate => plate.Bed == bed)
                || !bed.TryGetComponent(out Constructable built) || !built.constructed
                || !NitroxBridge.TryGetId(bed.gameObject, out Guid id))
            {
                continue;
            }
            bool wide = built.techType is TechType.Bed1 or TechType.Bed2;
            for (int side = 0; side < (wide ? 2 : 1); side++)
            {
                Plates.Add(Make(ship, bed, built, id, side, wide));
            }
        }
    }

    private static Plate Make(SubRoot ship, Bed bed, Constructable built, Guid bedId, int side, bool wide)
    {
        Transform hull = ship.transform, frame = bed.transform;
        Vector3 at = _plateAt + new Vector3(wide ? side == 0 ? -_besideMiddle : _besideMiddle : 0f, 0f, 0f);
        var plate = new Plate
        {
            Bed = bed,
            Built = built,
            Id = BunkRules.Key(bedId, side),
            BedId = bedId,
            Side = side,
            Place = hull.InverseTransformPoint(frame.TransformPoint(at)),
            Panel = new WallPanel("HundoBuddyBunk"),
        };
        Quaternion turn = Quaternion.Inverse(hull.rotation) * frame.rotation * Quaternion.LookRotation(new Vector3(0f, -_plateLeans, -1f), Vector3.up);
        plate.Panel.Open(ship, plate.Place, turn, Width, Height);
        WallButton button = plate.Panel.Button(new HelmPadLayout.Spot(0f, 0f, Width - 40f, Height - 40f), () => Hint(plate), () => Press(plate));
        plate.Text = WallPanel.Text(button.Plate.Copy.transform, new HelmPadLayout.Spot(0f, 0f, Width - 100f, Height - 70f), 130f, TextAlignmentOptions.Center);
        return plate;
    }

    private static void Look(Plate plate)
    {
        plate.Taken = TryGet(plate.Id, out plate.Claim);
        plate.OwnerIsHere = plate.Taken && !plate.Claim.IsMine && Here.Contains(plate.Claim.Owner);
    }

    private static void Write(Plate plate, float now)
    {
        plate.NextLook = now + WriteEvery;
        Look(plate);
        Light(plate);
        bool mine = plate.Taken && plate.Claim.IsMine;
        string owner = plate.Taken ? ChatText.Literal(mine ? _me ?? "" : plate.Claim.Owner) : null;
        string text = BunkRules.Plate(owner, mine, plate.OwnerIsHere, now < plate.AskedUntil);
        if (text != plate.Written)
        {
            plate.Written = text;
            plate.Text.text = text;
        }
    }

    // Asked every frame while you point at it.
    private static string Hint(Plate plate) =>
        !plate.Taken ? "Make this your bunk" : plate.Claim.IsMine ? "Give up your bunk" : plate.OwnerIsHere ? null : "Take over this bunk";

    private static void Press(Plate plate)
    {
        float now = Time.unscaledTime;
        plate.NextLook = 0f;
        Look(plate);
        if (plate.OwnerIsHere)
        {
            RefusedPress.Buzz();
            return;
        }
        if (plate.Taken && now >= plate.AskedUntil)
        {
            plate.AskedUntil = now + AskFor;
            return;
        }
        plate.AskedUntil = 0f;
        ForgetAllOf("");
        if (!plate.Taken || !plate.Claim.IsMine)
        {
            // Later than the one it replaces, also when the server went back to an older save.
            float since = Mathf.Max(DayNightCycle.main.timePassedAsFloat, plate.Taken ? plate.Claim.Since + 1f : 0f);
            Shelf.Put(plate.Id, BunkRules.Write(since, ""));
            GameMessages.Show("This is your bunk now. You wake up beside it after dying, and join there when you left aboard this ship.");
        }
        HomeMemory.Changed();
        Tell();
    }

    // ---------- Whose is whose ----------

    private static bool TryGet(Guid bunk, out BunkRules.Claim claim) => BunkRules.TryRead(Shelf.Get(bunk), out claim);

    /// <summary>Everyone has one bunk in a world. Other worlds' beds are on the same list, and stay there.</summary>
    /// <param name="owner">Empty for your own.</param>
    private static void ForgetAllOf(string owner)
    {
        for (int i = Shelf.Count - 1; i >= 0; i--)
        {
            Guid bunk = Shelf.IdAt(i);
            if (TryGet(bunk, out BunkRules.Claim claim) && claim.Owner == owner && TryFindBed(bunk, out _, out _, out _))
            {
                Shelf.Remove(bunk);
                HomeMemory.Changed();
            }
        }
    }

    private static bool TryFindBed(Guid bunk, out Bed bed, out Guid bedId, out int side)
    {
        for (side = 0; side < 2; side++)
        {
            bedId = BunkRules.Key(bunk, side);
            GameObject thing = NitroxBridge.FindObject(bedId);
            if (thing && thing.TryGetComponent(out bed))
            {
                return true;
            }
        }
        bed = null;
        bedId = default;
        return false;
    }

    /// <summary>Your bunk in this world, if you have one and it still stands in a ship.</summary>
    private static bool TryFindMine(out Bed bed, out Guid bedId, out int side, out float since, out SubRoot ship)
    {
        for (int i = 0; i < Shelf.Count; i++)
        {
            Guid bunk = Shelf.IdAt(i);
            if (TryGet(bunk, out BunkRules.Claim claim) && claim.IsMine && TryFindBed(bunk, out bed, out bedId, out side))
            {
                since = claim.Since;
                ship = bed.GetComponentInParent<SubRoot>();
                if (ship && ship.isCyclops && !ship.subDestroyed && bed.TryGetComponent(out Constructable built) && built.constructed)
                {
                    return true;
                }
            }
        }
        bed = null;
        bedId = default;
        side = 0;
        since = 0f;
        ship = null;
        return false;
    }

    private static string Named(ushort id) => WallBook.PlayerName(NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id));

    /// <summary>Says which bunk is yours, or that you have none.</summary>
    private static void Tell()
    {
        bool have = TryFindMine(out _, out Guid bed, out int side, out float since, out _);
        ItemId.Pack(bed, since, out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.Bunk, (byte)((have ? 0 : NoBunk) | (side == 1 ? SecondSide : 0)), position, rotation);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        string name = Named(sender);
        if (!_on.Value || name.Length == 0)
        {
            return;
        }
        if ((data & NoBunk) != 0)
        {
            ForgetAllOf(name);
            return;
        }
        if (!ItemId.Unpack(position, rotation, out Guid bed, out float since) || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        Guid bunk = BunkRules.Key(bed, (data & SecondSide) != 0 ? 1 : 0);
        bool wasMine = TryGet(bunk, out BunkRules.Claim claim) && claim.IsMine;
        if (wasMine && !BunkRules.Wins(since, sender, claim.Since, me))
        {
            _tellAt = Time.unscaledTime + 0.5f; // They don't know yet that it is yours.
            return;
        }
        ForgetAllOf(name);
        Shelf.Put(bunk, BunkRules.Write(since, name));
        HomeMemory.Changed();
        if (wasMine)
        {
            GameMessages.Show($"{ChatText.Literal(name)} has your bunk now. Choose another one at its name plate.",
                logged: "Another player has your bunk now.");
        }
    }

    // ---------- Joining and waking up ----------

    /// <summary>
    /// Before the game looks for the place where you wake up: the ship with your bunk is home. Not one with so much water
    /// in it that the game would refuse, because then you would be in the lifepod, and not where you were last.
    /// </summary>
    public static void WakeInItsShip()
    {
        try
        {
            if (_on.Value && TryFindMine(out _, out _, out _, out _, out SubRoot ship) && ShipHome.IsLivingShip(ship)
                && ship.GetLeakAmount() <= MostWater)
            {
                WakeAboard.WakeIn(ship);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("bunk-ship", $"Couldn't find the ship with your bunk, so you wake up where you were last. {e}");
        }
    }

    /// <summary>Where you stand beside your bunk, in the ship's axes. False when it isn't in this ship, or is walled in.</summary>
    public static bool Beside(SubRoot ship, out Vector3 place)
    {
        place = default;
        try
        {
            if (!_on.Value || !TryFindMine(out Bed bed, out _, out int side, out _, out SubRoot home) || !ReferenceEquals(home, ship))
            {
                return false;
            }
            Physics.SyncTransforms(); // While you join, everything aboard was only just put in its place.
            Vector3 left = End(bed, bed.leftStandUpCinematicController, -1.2f), right = End(bed, bed.rightStandUpCinematicController, 1.2f);
            return IsFree(ship, bed, side == 0 ? left : right, out place) || IsFree(ship, bed, side == 0 ? right : left, out place)
                || IsFree(ship, bed, new Vector3(0f, 0f, 1.95f), out place);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("bunk-beside", $"Couldn't find the place beside your bunk, so you are put where HundoBuddy puts you without one. {e}");
            return false;
        }
    }

    /// <summary>Where the game lets you stand up on this side, in the bed's axes.</summary>
    private static Vector3 End(Bed bed, PlayerCinematicController standUp, float otherwise) =>
        standUp && standUp.endTransform ? bed.transform.InverseTransformPoint(standUp.endTransform.position) : new Vector3(otherwise, 0f, 0f);

    private static bool IsFree(SubRoot ship, Bed bed, Vector3 beside, out Vector3 place)
    {
        beside.y = EyesAboveBed;
        Vector3 eyes = bed.transform.TransformPoint(beside), up = ship.transform.up;
        place = ship.transform.InverseTransformPoint(eyes);
        if (!ShipPlaces.IsOnDeck(place))
        {
            return false;
        }
        const float Wide = 0.24f;
        int hits = Physics.OverlapCapsuleNonAlloc(eyes, eyes - up * (EyesAboveBed - Wide - 0.15f), Wide, InTheWay, ~0, QueryTriggerInteraction.Ignore);
        bool free = true;
        for (int i = 0; i < hits && free; i++)
        {
            // Players are moved out of each other's way, and you are one yourself.
            free = InTheWay[i].gameObject.layer == LayerID.Player || InTheWay[i].GetComponentInParent<Player>();
        }
        Array.Clear(InTheWay, 0, hits);
        return free;
    }
}
