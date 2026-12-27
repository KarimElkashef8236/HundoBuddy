using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Look here": hold X with nothing in your right hand to aim a beam, and let go to leave a marker there that both
/// players see. Without this, the only way to show a friend something is to describe it.
///
/// A marker is a pin in the world plus one of the game's own signal icons, which adds the distance and an arrow when
/// it is out of view. SubmersedVR draws those icons on the display in front of your eyes and hides them with the rest
/// of it, which is why there is a pin as well. Its tip is at the place, and its face turns to you. Below a ceiling or an
/// overhang it hangs. Until its shape has been read a dot takes its place.
///
/// In a Cyclops you can point out of its windows, also from the helm. A marker on the ship itself sails along with it.
/// From the seat of a Seamoth or Prawn Suit you point past its own parts.
///
/// Nitrox watches the game's signal icons to save their colours. It warns about any it doesn't know, except those
/// named like the game's own signals, and sends colours that are set the normal way. So the name below matters, and
/// the colour is only given to the icon on screen.
/// </summary>
internal static class Markers
{
    internal const string IgnoredByNitrox = "xSignal(Clone)";
    private const float CheckEvery = 0.5f;
    private const float BeamWidth = 0.004f;

    private sealed class Marker
    {
        public GameObject Root;
        public Transform Dot;
        public Material Material;
        public PingInstance Icon;
        public Color Color;
        public Vector3 Faces;
        public bool IconColored, EndsOnArrival, IsPin, Hangs;
        public float EndsAt;
    }

    // Can be changed while the game runs, to try things out.
    private static float _mostLean = 0.87f;  // How far a pin leans to eyes far above or below, as an angle.
    private static float _forward = 0.12f;   // How far it stands before its place, for a height of 1. Or a wall would cut it in half.

    private static readonly Dictionary<ushort, Marker> Placed = new(); // One per player: a new one replaces the last.
    private static readonly List<ushort> Ended = new();
    private static readonly List<ushort> Friends = new();
    private static readonly HoldToPlace Button = new();
    private static float _nextCheck;

    /// <summary>What a beam and a pin meet: everything solid that isn't a player.</summary>
    private static int Solid => ~((1 << LayerID.Trigger) | (1 << LayerID.OnlyVehicle) | (1 << LayerID.Player));

    // The beam while aiming. Made once, then shown and hidden.
    private static GameObject _beam;
    private static LineRenderer _line;
    private static Transform _beamDot;
    private static Material _beamMaterial;

    public static void Tick()
    {
        if (Plugin.LookHereMarkers.Value && Player.main)
        {
            Figures.Want();
        }
        if (Hooks.SubmersedVr)
        {
            TickAiming();
        }
        if (Placed.Count > 0)
        {
            TickPlaced();
        }
    }

    // ---------- Aiming ----------

    private static void TickAiming()
    {
        bool held = Plugin.LookHereMarkers.Value && Player.main && HandSync.AnyPeer && PointerInput.Held();
        HoldToPlace.Step step = Button.Update(Time.unscaledTime, held, CanPoint());
        if (step == HoldToPlace.Step.Idle)
        {
            HideBeam();
            return;
        }
        Transform aim = PointerInput.Aim();
        Vector3 from = aim.position, at = Target(from, aim.forward, out Collider thing);
        if (step == HoldToPlace.Step.Aiming)
        {
            ShowBeam(from, at);
            return;
        }
        HideBeam();
        PlaceForAll(at, thing);
    }

    /// <summary>Marks what somebody else is looking at, on a picture of what they see. False when it is too far from you.</summary>
    /// <param name="from">Their eyes.</param>
    /// <param name="theirs">The vehicle they sit in, or null.</param>
    internal static bool Point(Vector3 from, Vector3 direction, Transform theirs)
    {
        Vector3 at = Target(from, direction, out Collider thing, false, theirs);
        return Vector3.Distance(Player.main.transform.position, at) < MarkerRules.MaxFromSender && PlaceForAll(at, thing);
    }

    private static bool PlaceForAll(Vector3 at, Collider thing)
    {
        SubRoot ship = thing ? thing.GetComponentInParent<SubRoot>() : null;
        Transform deck = ship && ship.isCyclops ? ship.transform : null;
        // Where it is in the world always goes along, for a friend with a HundoBuddy that doesn't know about ships.
        Vector3 aboard = deck ? deck.InverseTransformPoint(at) : Vector3.zero;
        if (PeerEvents.Send(PeerEvents.Marker, deck ? MarkerRules.OnShip : (byte)0, at, new Quaternion(aboard.x, aboard.y, aboard.z, 1f))
            && NitroxBridge.InSession(out ushort me))
        {
            Place(me, at, "Look here", Color.cyan, deck);
            Haptics.Buzz(Haptics.Hand.Right, 0.04f, 60f, 0.4f);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Free to point: on foot, swimming, at the helm of a Cyclops or driving a vehicle, nothing in the right hand, no
    /// menu or camera, and someone there to see it.
    /// </summary>
    private static bool CanPoint()
    {
        Player player = Player.main;
        if (!Plugin.LookHereMarkers.Value || !HandSync.AnyPeer || !player || !Inventory.main || !AvatarInputHandler.main || WaitScreen.IsWaiting)
        {
            return false;
        }
        PDA pda = player.GetPDA();
        return Inventory.main.GetHeld() == null
               && !HandDesk.Busy(1)
               && !(pda && pda.isInUse)
               && AvatarInputHandler.main.IsEnabled()
               && !HelmSeat.Adjusting // With the same button.
               && !CameraStand.Open    // The same: there it marks a creature.
               && IsFree(player);
    }

    /// <summary>At the helm and in a vehicle the game doesn't call you free, because your hands are on the controls.</summary>
    private static bool IsFree(Player player)
    {
        Vehicle vehicle = player.currentMountedVehicle;
        if (vehicle)
        {
            return !vehicle.docked && player.GetMode() == Player.Mode.LockedPiloting && !player.cinematicModeActive;
        }
        return player.GetMode() == Player.Mode.Piloting ? player.currentSub && player.currentSub.isCyclops : player.IsFreeToInteract();
    }

    /// <summary>
    /// The first solid thing along the pointer that isn't a player. From inside a Cyclops it goes out through the
    /// windows, and is then past the ship: there is more hull right in front of the glass, which you hardly see.
    /// </summary>
    /// <param name="thing">What was hit, or null for open water.</param>
    /// <param name="mine">From your own eyes or hand. Otherwise your ship is a thing like any other.</param>
    /// <param name="theirs">The vehicle of whoever looks, or null.</param>
    private static Vector3 Target(Vector3 from, Vector3 direction, out Collider thing, bool mine = true, Transform theirs = null)
    {
        int solid = Solid;
        Transform me = Player.main.transform;
        Transform vehicle = Player.main.currentMountedVehicle ? Player.main.currentMountedVehicle.transform : null;
        Transform ship = mine && Player.main.currentSub && Player.main.currentSub.isCyclops ? Player.main.currentSub.transform : null;
        bool outside = !ship;
        float start = 0f;
        for (int i = 0; i < 12 && start < MarkerRules.Reach; i++)
        {
            if (!Physics.Raycast(from + direction * start, direction, out RaycastHit hit, MarkerRules.Reach - start, solid, QueryTriggerInteraction.Ignore))
            {
                break;
            }
            Transform part = hit.collider.transform;
            if (!part.IsChildOf(me) && !(vehicle && part.IsChildOf(vehicle)) && !(theirs && part.IsChildOf(theirs))
                && !(ship && part.IsChildOf(ship) && MarkerRules.SeesPast(part.name, ref outside)))
            {
                thing = hit.collider;
                return hit.point;
            }
            start += hit.distance + 0.02f;
        }
        thing = null;
        return from + direction * MarkerRules.NothingHit;
    }

    private static void ShowBeam(Vector3 from, Vector3 to)
    {
        if (!_beam)
        {
            _beam = new GameObject("HundoBuddyPointer");
            _beamMaterial = SolidMaterial(Color.cyan);
            _line = _beam.AddComponent<LineRenderer>();
            _line.sharedMaterial = _beamMaterial;
            _line.startWidth = _line.endWidth = BeamWidth;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beamDot = MakeDot(_beam.transform, _beamMaterial);
        }
        if (!_beam.activeSelf)
        {
            _beam.SetActive(true);
        }
        _line.SetPosition(0, from);
        _line.SetPosition(1, to);
        _beamDot.position = to;
        _beamDot.localScale = Vector3.one * MarkerRules.DotSize(Vector3.Distance(from, to));
    }

    private static void HideBeam()
    {
        if (_beam && _beam.activeSelf)
        {
            _beam.SetActive(false);
        }
    }

    // ---------- Placed markers ----------

    public static void Received(ushort sender, byte data, Vector3 at, Quaternion rotation)
    {
        object remote = NitroxBridge.FindRemote(sender);
        GameObject body = NitroxBridge.BodyOf(remote);
        if (!Plugin.LookHereMarkers.Value || !Player.main || WaitScreen.IsWaiting
            || !body || Vector3.Distance(body.transform.position, at) > MarkerRules.MaxFromSender)
        {
            return;
        }
        Transform ship = null;
        if (data == MarkerRules.OnShip)
        {
            // The ship is somewhere else by now, and never at exactly the same place in both games.
            var aboard = new Vector3(rotation.x, rotation.y, rotation.z);
            ship = ShipAt(at, aboard);
            at = ship ? ship.TransformPoint(aboard) : at;
        }
        if (!FriendInfo.TryColor(remote, out Color color))
        {
            color = Color.yellow;
        }
        Place(sender, at, $"{NitroxBridge.NameOf(remote, sender)}: look here", color, ship);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f, delay: 0.15f);
    }

    /// <summary>The Cyclops that has this spot nearest to where it was marked, or null.</summary>
    private static Transform ShipAt(Vector3 at, Vector3 aboard)
    {
        Transform found = null;
        float nearest = MarkerRules.ShipWithin;
        foreach (SubControl helm in Object.FindObjectsOfType<SubControl>())
        {
            float distance = Vector3.Distance(helm.transform.TransformPoint(aboard), at);
            if (distance < nearest)
            {
                nearest = distance;
                found = helm.transform;
            }
        }
        return found;
    }

    /// <param name="ship">The ship it sails along with, or null.</param>
    private static void Place(ushort player, Vector3 at, string label, Color color, Transform ship)
    {
        Remove(player);
        var marker = new Marker { Color = color, Material = Figures.Look(color), EndsOnArrival = MarkerRules.EndsOnArrival(NearestPlayer(at)) };
        marker.EndsAt = Time.unscaledTime + MarkerRules.Lifetime(marker.EndsOnArrival);
        marker.Root = new GameObject(IgnoredByNitrox);
        Placed[player] = marker; // Before the rest, so it is cleaned up even if that fails.
        marker.Root.SetActive(false); // The icon registers itself once it is active, and has to be complete by then.
        marker.Root.transform.SetParent(ship, false);
        marker.Root.transform.position = at;
        Camera eyes = MainCamera.camera;
        marker.Hangs = eyes && IsBelowSomething(at, eyes.transform.position);
        Shape(marker);
        if (eyes)
        {
            Turn(marker, eyes.transform.position);
        }

        PingInstance icon = marker.Icon = marker.Root.AddComponent<PingInstance>();
        icon.origin = marker.Root.transform;
        icon.pingType = PingType.Signal;
        icon.displayPingInManager = false; // Not in the PDA's list of beacons.
        icon.minDist = 2f;
        icon.range = 5f;
        icon.SetLabel(label);
        marker.Root.SetActive(true);
    }

    private static void TickPlaced()
    {
        float now = Time.unscaledTime;
        bool check = now >= _nextCheck;
        if (check)
        {
            _nextCheck = now + CheckEvery;
        }
        Camera eyes = MainCamera.camera;
        foreach (KeyValuePair<ushort, Marker> placed in Placed)
        {
            Marker marker = placed.Value;
            if (!marker.Root || now > marker.EndsAt
                || (check && marker.EndsOnArrival && MarkerRules.IsThere(NearestPlayer(marker.Root.transform.position))))
            {
                Ended.Add(placed.Key);
                continue;
            }
            if (check && !marker.IsPin && Figures.AreReady)
            {
                Shape(marker);
            }
            if (eyes && marker.Dot)
            {
                Turn(marker, eyes.transform.position);
            }
            if (!marker.IconColored && marker.Icon && marker.Icon.Initialized)
            {
                marker.IconColored = true;
                PingManager.onColor?.Invoke(marker.Icon.Id, marker.Color);
            }
        }
        foreach (ushort player in Ended)
        {
            Remove(player);
        }
        Ended.Clear();
    }

    /// <summary>Gives a marker its pin, or a dot while that isn't ready.</summary>
    private static void Shape(Marker marker)
    {
        Transform pin = Figures.Make(Figures.Pin, marker.Root.transform, marker.Material);
        if (marker.Dot && !pin)
        {
            return;
        }
        if (marker.Dot) Object.Destroy(marker.Dot.gameObject);
        marker.IsPin = pin;
        marker.Dot = pin ? pin : MakeDot(marker.Root.transform, marker.Material);
    }

    private static void Turn(Marker marker, Vector3 eyes)
    {
        Vector3 at = marker.Root.transform.position, toEyes = eyes - at;
        float far = toEyes.magnitude;
        if (!marker.IsPin)
        {
            marker.Dot.localScale = Vector3.one * MarkerRules.DotSize(far);
            return;
        }
        float height = MarkerRules.PinHeight(far);
        marker.Faces = MapRules.PinFaces(toEyes, marker.Faces, _mostLean);
        marker.Dot.localScale = Vector3.one * height;
        marker.Dot.SetPositionAndRotation(at + marker.Faces * (height * _forward),
            Quaternion.LookRotation(marker.Faces, marker.Hangs ? Vector3.down : Vector3.up)); // Upright also on a ship that leans.
    }

    /// <summary>Whether there is no room for a pin above this place, but below it. Looked at once, when it is put there.</summary>
    private static bool IsBelowSomething(Vector3 at, Vector3 eyes)
    {
        float far = Vector3.Distance(eyes, at), height = MarkerRules.PinHeight(far);
        Vector3 before = Vector3.MoveTowards(at, eyes, Mathf.Min(height * 0.3f, far * 0.5f)); // Not in the thing itself.
        return Physics.Raycast(before, Vector3.up, height, Solid, QueryTriggerInteraction.Ignore)
               && !Physics.Raycast(before, Vector3.down, height, Solid, QueryTriggerInteraction.Ignore);
    }

    /// <summary>The colour of a marker, by its icon. False for an icon that isn't one of ours.</summary>
    internal static bool TryColor(PingInstance icon, out Color color)
    {
        foreach (Marker marker in Placed.Values)
        {
            if (ReferenceEquals(marker.Icon, icon))
            {
                color = marker.Color;
                return true;
            }
        }
        color = Color.white;
        return false;
    }

    private static float NearestPlayer(Vector3 at)
    {
        float nearest = Player.main ? Vector3.Distance(Player.main.transform.position, at) : float.MaxValue;
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort friend in Friends)
        {
            GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(friend));
            if (body)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(body.transform.position, at));
            }
        }
        return nearest;
    }

    private static void Remove(ushort player)
    {
        if (!Placed.TryGetValue(player, out Marker marker))
        {
            return;
        }
        Placed.Remove(player);
        if (marker.Root) Object.Destroy(marker.Root);
        if (marker.Material) Object.Destroy(marker.Material);
    }

    public static void Reset()
    {
        foreach (Marker marker in Placed.Values)
        {
            if (marker.Root) Object.Destroy(marker.Root);
            if (marker.Material) Object.Destroy(marker.Material);
        }
        Placed.Clear();
        Ended.Clear();
        if (_beam) Object.Destroy(_beam);
        if (_beamMaterial) Object.Destroy(_beamMaterial);
        _beam = null;
    }

    // ---------- Looks ----------

    internal static Transform MakeDot(Transform parent, Material material)
    {
        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(dot.GetComponent<Collider>()); // Nothing should bump into it.
        dot.transform.SetParent(parent, false);
        var renderer = dot.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return dot.transform;
    }

    /// <summary>The plain, unlit look SubmersedVR uses for its own pointer.</summary>
    internal static Material SolidMaterial(Color color)
    {
        var material = new Material(ShaderManager.preloadedShaders.DebugDisplaySolid);
        material.SetColor(ShaderPropertyID._Color, color);
        return material;
    }
}
