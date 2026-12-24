using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Look here": hold X with nothing in your right hand to aim a beam, and let go to leave a marker there that both
/// players see. Without this, the only way to show a friend something is to describe it.
///
/// A marker is a dot in the world plus one of the game's own signal icons, which adds the distance and an arrow when
/// it is out of view. SubmersedVR draws those icons on the display in front of your eyes and hides them with the rest
/// of it, which is why there is a dot as well.
///
/// Nitrox watches the game's signal icons to save their colours. It warns about any it doesn't know, except those
/// named like the game's own signals, and sends colours that are set the normal way. So the name below matters, and
/// the colour is only given to the icon on screen.
/// </summary>
internal static class Markers
{
    private const string IgnoredByNitrox = "xSignal(Clone)";
    private const float CheckEvery = 0.5f;
    private const float BeamWidth = 0.004f;

    private sealed class Marker
    {
        public GameObject Root;
        public Transform Dot;
        public Material Material;
        public PingInstance Icon;
        public Color Color;
        public bool IconColored, EndsOnArrival;
        public float EndsAt;
    }

    private static readonly Dictionary<ushort, Marker> Placed = new(); // One per player: a new one replaces the last.
    private static readonly List<ushort> Ended = new();
    private static readonly List<ushort> Friends = new();
    private static readonly HoldToPlace Button = new();
    private static float _nextCheck;

    // The beam while aiming. Made once, then shown and hidden.
    private static GameObject _beam;
    private static LineRenderer _line;
    private static Transform _beamDot;
    private static Material _beamMaterial;

    public static void Tick()
    {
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
        Vector3 from = aim.position, at = Target(from, aim.forward);
        if (step == HoldToPlace.Step.Aiming)
        {
            ShowBeam(from, at);
            return;
        }
        HideBeam();
        if (PeerEvents.Send(PeerEvents.Marker, 0, at, Quaternion.identity) && NitroxBridge.InSession(out ushort me))
        {
            Place(me, at, "Look here", Color.cyan);
            Haptics.Buzz(Haptics.Hand.Right, 0.04f, 60f, 0.4f);
        }
    }

    /// <summary>
    /// Free to point: on foot or swimming, nothing in the right hand, no menu, and someone there to see it. Not inside
    /// a Cyclops, because the marker would stay behind when it moves.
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
               && !(pda && pda.isInUse)
               && AvatarInputHandler.main.IsEnabled()
               && player.IsFreeToInteract() && !player.isPiloting && !player.currentMountedVehicle
               && !(player.currentSub && player.currentSub.isCyclops);
    }

    /// <summary>The first solid thing along the pointer that isn't a player.</summary>
    private static Vector3 Target(Vector3 from, Vector3 direction)
    {
        int solid = ~((1 << LayerID.Trigger) | (1 << LayerID.OnlyVehicle) | (1 << LayerID.Player));
        Transform me = Player.main.transform;
        float start = 0f;
        for (int i = 0; i < 4 && start < MarkerRules.Reach; i++)
        {
            if (!Physics.Raycast(from + direction * start, direction, out RaycastHit hit, MarkerRules.Reach - start, solid, QueryTriggerInteraction.Ignore))
            {
                break;
            }
            if (!hit.collider.transform.IsChildOf(me))
            {
                return hit.point;
            }
            start += hit.distance + 0.02f;
        }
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
        if (!FriendInfo.TryColor(remote, out Color color))
        {
            color = Color.yellow;
        }
        Place(sender, at, $"{NitroxBridge.NameOf(remote, sender)}: look here", color);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f);
        Haptics.Buzz(Haptics.Hand.Both, 0.05f, 60f, 0.3f, delay: 0.15f);
    }

    private static void Place(ushort player, Vector3 at, string label, Color color)
    {
        Remove(player);
        var marker = new Marker { Color = color, Material = SolidMaterial(color), EndsOnArrival = MarkerRules.EndsOnArrival(NearestPlayer(at)) };
        marker.EndsAt = Time.unscaledTime + MarkerRules.Lifetime(marker.EndsOnArrival);
        marker.Root = new GameObject(IgnoredByNitrox);
        Placed[player] = marker; // Before the rest, so it is cleaned up even if that fails.
        marker.Root.SetActive(false); // The icon registers itself once it is active, and has to be complete by then.
        marker.Root.transform.position = at;
        marker.Dot = MakeDot(marker.Root.transform, marker.Material);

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
            if (eyes && marker.Dot)
            {
                marker.Dot.localScale = Vector3.one * MarkerRules.DotSize(Vector3.Distance(eyes.transform.position, marker.Dot.position));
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

    private static Transform MakeDot(Transform parent, Material material)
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
    private static Material SolidMaterial(Color color)
    {
        var material = new Material(ShaderManager.preloadedShaders.DebugDisplaySolid);
        material.SetColor(ShaderPropertyID._Color, color);
        return material;
    }
}
