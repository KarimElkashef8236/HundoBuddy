using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Everyone sees the lamp of the outside camera another player is steering.
///
/// The camera's lamp only shone in the game of whoever looked through it. So a lookout could light up the cliff ahead,
/// and the pilot saw nothing but the dark. Now each game tells the others where its lamp points, a few times a second, and
/// they hang a copy of the ship's own lamp in the same place and turn it smoothly from one message to the next.
///
/// The copy also gets the visible beam of one of the ship's floodlights, which the lamp itself doesn't have: without it
/// you'd only see where the light lands. The ship's own lamp isn't touched, because you may be using it at the same time.
/// </summary>
internal static class CameraLamp
{
    private const float LookEvery = 0.25f;

    private sealed class Lamp
    {
        public ushort Player;
        public long Ship;      // As the message says it.
        public byte State;
        public float HeardAt;
        public readonly LampTurn Turn = new();

        public SubRoot Hull;   // The ship the copy hangs from.
        public bool Failed;    // This ship has no lamp to copy.
        public GameObject Copy;
        public Light Light;
        public VFXVolumetricLight Beam;
        public float BeamFull, BeamShown;
    }

    private static readonly List<Lamp> Lamps = new();

    private static ConfigEntry<bool> _on;
    private static AccessTools.FieldRef<CyclopsExternalCams, int> _index;
    private static float _nextLook;

    // What the others were last told about your own lamp.
    private static SubRoot _myShip;
    private static long _myShipId;
    private static byte _sent;
    private static Quaternion _sentWay = Quaternion.identity;
    private static float _sentAt;

    public static void Bind(ConfigFile config) =>
        _on = config.Bind("Cyclops", "ShareCameraLamp", true,
            "See the light of the outside camera another player is steering, and let them see yours.");

    public static void Register() => PeerEvents.Listen(PeerEvents.LookoutLamp, Received);

    internal static bool Resolve()
    {
        _index ??= AccessTools.FieldRefAccess<CyclopsExternalCams, int>("cameraIndex");
        return _index != null;
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        Tell(now);
        if (Lamps.Count == 0)
        {
            return;
        }
        if (!_on.Value)
        {
            RemoveAll();
            return;
        }
        bool look = now >= _nextLook;
        if (look)
        {
            _nextLook = now + LookEvery;
        }
        for (int i = Lamps.Count - 1; i >= 0; i--)
        {
            Lamp lamp = Lamps[i];
            if (now - lamp.HeardAt > LampRules.SilentFor)
            {
                TakeDown(lamp);
                Lamps.RemoveAt(i);
                continue;
            }
            if (look)
            {
                Hang(lamp);
            }
            if (lamp.Copy)
            {
                lamp.Copy.transform.localRotation = lamp.Turn.At(now);
                ThinBeam(lamp);
            }
        }
    }

    public static void Reset()
    {
        RemoveAll();
        _myShip = null;
        _sent = 0;
    }

    private static void RemoveAll()
    {
        foreach (Lamp lamp in Lamps)
        {
            TakeDown(lamp);
        }
        Lamps.Clear();
    }

    // ---------- Your own lamp ----------

    private static void Tell(float now)
    {
        byte state = 0;
        Quaternion way = _sentWay;
        SubRoot ship = _on.Value && HandSync.AnyPeer ? CameraStand.Ship : null;
        if (ship)
        {
            Light lamp = CameraStand.Cameras.cameraLight;
            if (!ReferenceEquals(ship, _myShip) || _myShipId == 0)
            {
                _myShip = ship;
                _myShipId = ShipId.Of(ship);
            }
            if (_myShipId != 0 && lamp && lamp.enabled && Resolve())
            {
                state = LampRules.Pack(_index(CameraStand.Cameras), lamp.color.r < 0.75f);
                way = Quaternion.Inverse(ship.transform.rotation) * lamp.transform.rotation;
            }
        }
        if (LampRules.IsDue(_sent, state, LampRules.Degrees(_sentWay, way), now - _sentAt))
        {
            _sent = state;
            _sentWay = way;
            _sentAt = now;
            PeerEvents.Send(PeerEvents.LookoutLamp, state, ShipId.Pack(_myShipId, 0), way);
        }
    }

    // ---------- The others' lamps ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        int at = Lamps.FindIndex(known => known.Player == sender);
        if (!_on.Value || !LampRules.IsOn(data) || !LampRules.TryUnit(rotation, out Quaternion way)
            || !ShipId.Unpack(position, out long ship, out _))
        {
            if (at >= 0)
            {
                TakeDown(Lamps[at]);
                Lamps.RemoveAt(at);
            }
            return;
        }
        float now = Time.unscaledTime;
        Lamp lamp;
        if (at < 0)
        {
            lamp = new Lamp { Player = sender };
            Lamps.Add(lamp);
        }
        else
        {
            lamp = Lamps[at];
        }
        bool moved = lamp.Ship != ship || LampRules.Index(lamp.State) != LampRules.Index(data);
        lamp.Ship = ship;
        lamp.State = data;
        lamp.HeardAt = now;
        if (moved || at < 0)
        {
            lamp.Turn.Jump(way); // Another camera. The beam shouldn't sweep over from the last one.
            TakeDown(lamp);
            Hang(lamp);
        }
        else
        {
            lamp.Turn.Aim(way, now);
        }
        if (lamp.Light)
        {
            lamp.Light.color = LampRules.IsHalf(data) ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white; // The game's own two.
        }
    }

    /// <summary>
    /// Makes sure the lamp hangs from the ship that player is in, and from none when it isn't there any more. It asks
    /// Nitrox for the ship, so it can't be one of the hidden copies of a Cyclops, nor a ship the player has left.
    /// </summary>
    private static void Hang(Lamp lamp)
    {
        SubRoot ship = NitroxBridge.SubRootOf(NitroxBridge.FindRemote(lamp.Player));
        if (!ship || !ship.isCyclops || ship.subDestroyed)
        {
            TakeDown(lamp);
            return;
        }
        if (ReferenceEquals(ship, lamp.Hull) && (lamp.Copy || lamp.Failed))
        {
            return;
        }
        TakeDown(lamp);
        if (ShipId.Of(ship) == lamp.Ship)
        {
            lamp.Hull = ship;
            lamp.Failed = !Build(lamp, ship);
        }
    }

    private static bool Build(Lamp lamp, SubRoot ship)
    {
        CyclopsExternalCams cameras = ship.GetComponentInChildren<CyclopsExternalCams>(true);
        int index = LampRules.Index(lamp.State);
        Transform place = cameras && index < cameras.externalCamPositions.Length ? cameras.externalCamPositions[index] : null;
        if (!place || !cameras.cameraLight)
        {
            Plugin.LogOnce("camera-lamp", "This Cyclops's outside cameras aren't as expected, so you can't see the lamp another player is steering.");
            return false;
        }
        lamp.Copy = new GameObject("HundoBuddyLookoutLamp");
        lamp.Copy.SetActive(false); // Nothing in the copies may run before they are finished.
        Transform holder = lamp.Copy.transform;
        holder.SetParent(ship.transform, false);
        holder.localPosition = ship.transform.InverseTransformPoint(place.position);
        holder.localRotation = lamp.Turn.At(Time.unscaledTime);
        lamp.Light = UnityEngine.Object.Instantiate(cameras.cameraLight, holder);
        Straighten(lamp.Light.transform);
        lamp.Light.color = LampRules.IsHalf(lamp.State) ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white;
        lamp.Light.enabled = true;
        lamp.Light.gameObject.SetActive(true);
        AddBeam(lamp, ship);
        lamp.Copy.SetActive(true);
        return true;
    }

    /// <summary>The visible beam in the water, from a floodlight. Without one there still is the light.</summary>
    private static void AddBeam(Lamp lamp, SubRoot ship)
    {
        VFXVolumetricLight[] floodlights = ship.dimFloodlightsOnEnter;
        VFXVolumetricLight real = floodlights is { Length: > 0 } ? floodlights[0] : null;
        if (!real || !real.volumGO || real.angle <= 0)
        {
            return;
        }
        VFXVolumetricLight beam = UnityEngine.Object.Instantiate(real, lamp.Copy.transform);
        Straighten(beam.transform);
        RegistredLightSource lure = beam.GetComponent<RegistredLightSource>();
        if (lure)
        {
            UnityEngine.Object.DestroyImmediate(lure); // Or creatures would come to it in this game only.
        }
        Light own = beam.GetComponent<Light>();
        if (own)
        {
            own.enabled = false;
        }
        beam.lightSource = lamp.Light; // It takes its colour from there.
        beam.volumGO.transform.localScale = LampRules.BeamScale(lamp.Light.range, lamp.Light.spotAngle, beam.angle);
        beam.gameObject.SetActive(true); // It is off while the ship's floodlights are.
        lamp.Beam = beam;
        lamp.BeamFull = lamp.BeamShown = beam.intensity;
    }

    private static void Straighten(Transform part)
    {
        part.localPosition = Vector3.zero;
        part.localRotation = Quaternion.identity;
    }

    /// <summary>
    /// From inside the beam there is only haze in front of everything. For the floodlights the game therefore hides the
    /// beams from everyone aboard. The camera above the ship often shines past the helm's window, where the beam is worth
    /// seeing, so this one only fades while your own eyes are in it, or right at the lamp: somebody at the same camera
    /// looks out from there.
    /// </summary>
    private static void ThinBeam(Lamp lamp)
    {
        if (!lamp.Beam)
        {
            return;
        }
        float strength = lamp.BeamFull;
        if (Player.main && Player.main.currentSub && MainCamera.camera)
        {
            Vector3 eyes = lamp.Copy.transform.InverseTransformPoint(MainCamera.camera.transform.position);
            strength *= LampRules.SeenFrom(eyes, lamp.Light.spotAngle * 0.5f);
        }
        if (Mathf.Abs(strength - lamp.BeamShown) > 0.01f || (strength != lamp.BeamShown && (strength == 0f || strength == lamp.BeamFull)))
        {
            lamp.BeamShown = strength;
            lamp.Beam.intensity = strength;
            lamp.Beam.InitMaterialBlock();
        }
    }

    private static void TakeDown(Lamp lamp)
    {
        if (lamp.Copy)
        {
            UnityEngine.Object.Destroy(lamp.Copy);
        }
        lamp.Copy = null;
        lamp.Light = null;
        lamp.Beam = null;
        lamp.Hull = null;
        lamp.Failed = false;
    }
}

/// <summary>A lamp that is turned by a few messages a second and still moves evenly.</summary>
internal sealed class LampTurn
{
    private Quaternion _from = Quaternion.identity, _to = Quaternion.identity;
    private float _since;

    public void Jump(Quaternion to) => _from = _to = to;

    public void Aim(Quaternion to, float now)
    {
        _from = At(now);
        _to = to;
        _since = now;
    }

    public Quaternion At(float now) => LampRules.Between(_from, _to, (now - _since) / LampRules.TurnFor);
}

/// <summary>What the messages about a lamp say, and when they are sent. Plain sums, so they can be tested.</summary>
internal static class LampRules
{
    internal const float SilentFor = 5f; // Seconds after which a lamp nobody talks about any more goes out.
    internal const float StillThere = 1.5f, MessageGap = 0.2f, LeastTurn = 1f;
    /// <summary>Seconds to reach a new direction. A little more than between two messages, or the lamp would stop at each.</summary>
    internal const float TurnFor = 0.25f;
    private const float FadeOver = 8f; // Degrees outside the beam's edge.
    private const float AtLamp = 1f, AtLampFade = 2f; // Metres. More than a head moves, and the helm is 20 m away.

    private const byte Which = 3, On = 4, Half = 8;

    /// <summary>A lamp that is on. One that is off, or whose camera is closed, is 0.</summary>
    public static byte Pack(int index, bool half) => (byte)((index & Which) | On | (half ? Half : 0));

    public static bool IsOn(byte state) => (state & On) != 0;

    public static bool IsHalf(byte state) => (state & Half) != 0;

    public static int Index(byte state) => state & Which;

    /// <summary>
    /// Whether to tell the others now. At once when it goes on or off or moves to another camera, otherwise a few times a
    /// second while it turns. Now and then also when nothing happens: somebody may have just joined, and a lamp whose
    /// player is gone has to go out by itself.
    /// </summary>
    public static bool IsDue(byte sent, byte state, float turned, float since) =>
        sent != state || (IsOn(state) && (since >= StillThere || (since >= MessageGap && turned >= LeastTurn)));

    /// <summary>The angle between two directions, in degrees.</summary>
    public static float Degrees(Quaternion a, Quaternion b) => 2f * Mathf.Acos(Mathf.Min(1f, Mathf.Abs(Dot(a, b)))) * Mathf.Rad2Deg;

    /// <summary>Part of the way from one direction to another, the short way round.</summary>
    public static Quaternion Between(Quaternion from, Quaternion to, float part)
    {
        float t = Mathf.Clamp01(part), side = Dot(from, to) < 0f ? -t : t;
        var mixed = new Quaternion(from.x * (1f - t) + to.x * side, from.y * (1f - t) + to.y * side,
            from.z * (1f - t) + to.z * side, from.w * (1f - t) + to.w * side);
        return TryUnit(mixed, out Quaternion unit) ? unit : to;
    }

    /// <summary>A message can hold anything, and Unity needs a rotation of length 1.</summary>
    public static bool TryUnit(Quaternion any, out Quaternion unit)
    {
        float length = Mathf.Sqrt(Dot(any, any));
        bool usable = length > 0.1f && length < 10f;
        unit = usable ? new Quaternion(any.x / length, any.y / length, any.z / length, any.w / length) : new Quaternion(0f, 0f, 0f, 1f);
        return usable;
    }

    /// <summary>How to stretch a floodlight's beam, which is made for its own angle and is one metre long.</summary>
    public static Vector3 BeamScale(float range, float angle, float madeFor)
    {
        float wide = range * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(madeFor * 0.5f * Mathf.Deg2Rad);
        return new Vector3(wide, wide, range);
    }

    /// <summary>
    /// How much of the beam to show: nothing from inside it, all of it from well outside. Nothing right at the lamp either.
    /// At the same camera a head in a headset is always a little beside or behind it, and the haze would come and go with
    /// every small movement.
    /// </summary>
    /// <param name="eyes">Seen from the lamp, which shines along z.</param>
    /// <param name="halfAngle">From the middle of the beam to its edge, in degrees.</param>
    public static float SeenFrom(Vector3 eyes, float halfAngle)
    {
        float aside = Mathf.Atan2(Mathf.Sqrt(eyes.x * eyes.x + eyes.y * eyes.y), eyes.z) * Mathf.Rad2Deg;
        return Mathf.Clamp01((aside - halfAngle) / FadeOver) * Mathf.Clamp01((eyes.magnitude - AtLamp) / AtLampFade);
    }

    private static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
}
