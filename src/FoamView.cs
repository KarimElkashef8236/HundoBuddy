using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Foam at the edge of your own view, never over the middle. It hangs in front of the camera at a real distance, so both
/// eyes see it in the same place, and your hand goes in front of it when you wave it away.
/// </summary>
internal static class FoamView
{
    private const int Most = 10;
    private const float Leaves = 1f, WipeTime = 0.18f; // Seconds it takes to fade.

    private sealed class Splash
    {
        public MeshRenderer Look;
        public bool On;
        public float Angle, Far, Age, Lasts, Leaves, Size;
        public Vector3 Way;      // From your eyes.
        public bool Wiped;
    }

    private static readonly Splash[] Splashes = new Splash[Most];
    private static readonly Vector3[] Palms = new Vector3[2];
    private static readonly float[] Speeds = new float[2];
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static MaterialPropertyBlock _tint;
    private static GameObject _root;
    private static float _light = 1f, _nextLight;
    private static int _handsSeen;

    /// <summary>How many splashes are on your view now.</summary>
    public static int Count { get; private set; }

    /// <summary>One more splash. When there are many already, the oldest makes room.</summary>
    /// <param name="aside">Which side it comes from: -1 left, 1 right.</param>
    public static void Add(float aside)
    {
        Camera camera = MainCamera.camera;
        if (!camera)
        {
            return;
        }
        if (!_root)
        {
            Make(camera.transform);
        }
        Splash splash = Splashes[0];
        foreach (Splash other in Splashes)
        {
            if (!other.On)
            {
                splash = other;
                break;
            }
            if (other.Age > splash.Age)
            {
                splash = other;
            }
        }
        splash.On = true;
        splash.Wiped = false;
        splash.Age = 0f;
        splash.Angle = FoamRules.Angle(aside, Random.value);
        splash.Far = FoamRules.Nearest + FoamRules.Spread * Random.value;
        splash.Lasts = Random.Range(FoamRules.Shortest, FoamRules.Longest);
        splash.Leaves = Leaves;
        splash.Size = Random.Range(FoamRules.Smallest, FoamRules.Biggest);
        splash.Look.transform.localScale = Vector3.zero; // Until Tick has put it in its place.
        splash.Look.enabled = true;
        if (Count == 0)
        {
            _nextLight = 0f;
            _handsSeen = 0;
        }
        Count++;
    }

    private static void Make(Transform eyes)
    {
        _root = new GameObject("HundoBuddy foam");
        _root.transform.SetParent(eyes, false);
        _tint ??= new MaterialPropertyBlock();
        Count = 0;
        for (int i = 0; i < Most; i++)
        {
            Splashes[i] = new Splash { Look = FoamMesh.Piece("Splash", FoamMesh.Splash(i), FoamMesh.Clear, _root.transform) };
            Splashes[i].Look.enabled = false;
        }
    }

    /// <summary>Called every frame. Returns whether your hand has just wiped some of it off.</summary>
    public static bool Tick()
    {
        if (Count == 0)
        {
            return false;
        }
        Camera camera = MainCamera.camera;
        if (!_root || !camera)
        {
            Count = 0; // The camera is gone, and the foam with it.
            return false;
        }
        if (_root.transform.parent != camera.transform)
        {
            _root.transform.SetParent(camera.transform, false);
        }
        if (Time.unscaledTime >= _nextLight)
        {
            _nextLight = Time.unscaledTime + 0.5f;
            _light = FoamMesh.LightHere();
        }
        bool wiped = Wave(camera.transform);
        float dt = Time.deltaTime;
        float edgeY = XRSettings.enabled ? FoamRules.VrEdge : Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float edgeX = XRSettings.enabled ? FoamRules.VrEdge : edgeY * camera.aspect;
        Count = 0;
        foreach (Splash splash in Splashes)
        {
            if (splash.On)
            {
                Move(splash, dt, edgeX, edgeY);
                Count += splash.On ? 1 : 0;
            }
        }
        return wiped;
    }

    private static void Move(Splash splash, float dt, float edgeX, float edgeY)
    {
        splash.Age += dt;
        float shown = FoamRules.Shown(splash.Age, splash.Lasts, splash.Leaves);
        if (shown <= 0f && splash.Age > 0.05f)
        {
            splash.On = splash.Look.enabled = false;
            return;
        }
        FoamRules.Slide(ref splash.Angle, ref splash.Far, splash.Age, dt);
        splash.Way = FoamRules.Way(splash.Angle, splash.Far, edgeX, edgeY);
        Transform place = splash.Look.transform;
        place.localPosition = splash.Way.normalized * FoamRules.Distance;
        place.localRotation = Quaternion.LookRotation(splash.Way);
        place.localScale = Vector3.one * (splash.Size * FoamRules.Size(splash.Age));
        _tint.SetColor(ColorId, new Color(_light, _light, _light, shown));
        splash.Look.SetPropertyBlock(_tint);
    }

    /// <summary>In VR, a hand that waves in front of your face takes the foam near it off.</summary>
    private static bool Wave(Transform eyes)
    {
        bool wiped = false;
        for (int hand = 0; hand < 2; hand++)
        {
            int seen = 1 << hand;
            if (!HelmWheelHands.TryWrist(hand, out Vector3 wrist, out Quaternion turn))
            {
                _handsSeen &= ~seen;
                continue;
            }
            Vector3 palm = eyes.InverseTransformPoint(wrist + turn * HelmWheelHands.Palm(hand));
            float speed = Time.deltaTime > 0f ? (palm - Palms[hand]).magnitude / Time.deltaTime : 0f;
            Palms[hand] = palm;
            if ((_handsSeen & seen) == 0 || speed > FoamRules.FastestHand) // It was lost and found again somewhere else.
            {
                _handsSeen |= seen;
                Speeds[hand] = 0f;
                continue;
            }
            Speeds[hand] = Mathf.Lerp(speed, Speeds[hand], Mathf.Exp(-Time.deltaTime / 0.04f)); // A twitch isn't a wave.
            if (!FoamRules.Waves(palm, Speeds[hand]))
            {
                continue;
            }
            foreach (Splash splash in Splashes)
            {
                if (splash.On && !splash.Wiped && splash.Age > 0f && FoamRules.Wipes(palm, splash.Way))
                {
                    splash.Wiped = wiped = true;
                    splash.Leaves = WipeTime;
                    splash.Lasts = Mathf.Min(splash.Lasts, splash.Age + WipeTime);
                    Haptics.Buzz(hand == 0 ? Haptics.Hand.Left : Haptics.Hand.Right, 0.03f, 90f, 0.35f);
                }
            }
        }
        return wiped;
    }

    /// <summary>Off with all of it: something serious happens.</summary>
    public static void Clear()
    {
        if (Count == 0)
        {
            return;
        }
        Count = 0;
        foreach (Splash splash in Splashes)
        {
            splash.On = false;
            if (splash.Look)
            {
                splash.Look.enabled = false;
            }
        }
    }
}
