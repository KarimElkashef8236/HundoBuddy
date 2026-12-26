using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The two moons in a headset.
///
/// The game draws its big moon at an endless distance, the same for both eyes, but 41 degrees across: 80 times as wide as
/// ours. On a monitor that is a backdrop. In a headset it hangs in front of your face, as a disc with a hard edge, because
/// the glow the game has for it is worked out only once, while loading, for a time of day at which it is zero.
///
/// The sky, the stars, the water and its mirror picture all get the moon's numbers from one method, every frame. After it
/// we send a smaller size and the glow that belongs to the hour. Where the moons stand isn't touched, so eclipses come
/// when they always did, and a friend sees the moon in the same direction.
/// </summary>
internal static class NightSky
{
    private const string Section = "Sky";

    private static readonly int Radius = Shader.PropertyToID("_PlanetRadius");
    private static readonly int SmallSize = Shader.PropertyToID("_MoonSize");
    private static readonly int SmallPicture = Shader.PropertyToID("_MoonSampler");
    private static readonly int BigInner = Shader.PropertyToID("_PlanetInnerCorona"), BigOuter = Shader.PropertyToID("_PlanetOuterCorona");
    private static readonly int SmallInner = Shader.PropertyToID("_MoonInnerCorona"), SmallOuter = Shader.PropertyToID("_MoonOuterCorona");

    private static readonly HookGuard Guard = new("the moon in the headset");
    private static readonly Dictionary<Material, Before> Changed = new();

    private static ConfigEntry<bool> _on;
    private static ConfigEntry<float> _size, _smallSize, _glow;
    private static Texture2D _picture; // The game's small moon, with smaller copies of itself so that it doesn't shimmer.
    private static bool _noPicture;

    /// <summary>What the game had sent to a material. The big moon's size is missing, because it sends that every frame.</summary>
    private sealed class Before
    {
        public float SmallSize;
        public Texture SmallPicture;
        public Vector4 BigInner, BigOuter, SmallInner, SmallOuter;
    }

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind(Section, "BetterMoon", true,
            "In VR, make the moons look far away: smaller, and with a soft glow at night. Off: as the game draws them.");
        _size = config.Bind(Section, "MoonSize", 18f, new ConfigDescription(
            "How wide the big moon is, in degrees. The game's own is 41. A fist at arm's length is about 10.",
            new AcceptableValueRange<float>(MoonShape.Least, MoonShape.Most)));
        _smallSize = config.Bind(Section, "SmallMoonSize", 5f, new ConfigDescription(
            "How wide the small white moon is, in degrees. The game's own is 11.5.",
            new AcceptableValueRange<float>(2f, 11.5f)));
        _glow = config.Bind(Section, "MoonGlow", 0.6f, new ConfigDescription(
            "How bright the glow around the moons is. 0: none.",
            new AcceptableValueRange<float>(0f, 1f)));
    }

    public static void Register()
    {
        Hooks.Add("Assembly-CSharp", "uSkyManager", "SetVaryingMaterialProperties", typeof(NightSky), postfix: nameof(Sent));
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        PutAllBack();
        if (_picture)
        {
            UnityEngine.Object.Destroy(_picture);
        }
        _picture = null;
        _noPicture = false;
    }

    // The game has just sent everything about the sky that changes to this material.
    private static void Sent(uSkyManager __instance, Material mat)
    {
        if (!Guard.On || !mat)
        {
            return;
        }
        try
        {
            // During the start of the rocket the moon is a real ball that the game flies past.
            if (_on.Value && XRSettings.enabled && !__instance.rocketTrajectoryHelper && __instance.spaceTransition <= 0f)
            {
                Send(__instance, mat);
            }
            else if (Changed.Count > 0)
            {
                PutBack(mat);
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
            if (!Guard.On)
            {
                PutAllBack();
            }
        }
    }

    private static void Send(uSkyManager sky, Material mat)
    {
        if (!Changed.ContainsKey(mat))
        {
            Changed.Add(mat, new Before
            {
                SmallSize = mat.GetFloat(SmallSize), SmallPicture = mat.GetTexture(SmallPicture),
                BigInner = mat.GetVector(BigInner), BigOuter = mat.GetVector(BigOuter),
                SmallInner = mat.GetVector(SmallInner), SmallOuter = mat.GetVector(SmallOuter),
            });
        }
        float bright = sky.NightTime * _glow.Value;
        // The game's own formulas, uSkyManager.getPlanetInnerCorona and the three after it.
        float outer = !sky.LinearSpace ? 8f : sky.SkyboxHDR ? 16f : 12f;

        float full = MoonShape.Across(sky.planetRadius, sky.planetDistance);
        float across = Mathf.Min(_size.Value, full);
        float tight = MoonShape.Tighter(full, across);
        mat.SetFloat(Radius, MoonShape.Radius(across, sky.planetDistance));
        mat.SetVector(BigInner, MoonShape.Glow(sky.planetInnerCorona, bright, 400f * tight));
        mat.SetVector(BigOuter, MoonShape.Glow(sky.planetOuterCorona, bright * 0.25f, outer * tight));

        Texture2D picture = Picture(sky.MoonTexture);
        full = MoonShape.SmallAcross(sky.MoonSize);
        across = picture ? Mathf.Min(_smallSize.Value, full) : full;
        tight = MoonShape.Tighter(full, across);
        mat.SetFloat(SmallSize, MoonShape.SmallSize(across));
        if (picture)
        {
            mat.SetTexture(SmallPicture, picture);
        }
        mat.SetVector(SmallInner, MoonShape.Glow(sky.MoonInnerCorona, bright, 400f * tight));
        mat.SetVector(SmallOuter, MoonShape.Glow(sky.MoonOuterCorona, bright * 0.25f, outer * tight));
    }

    private static void PutBack(Material mat)
    {
        if (Changed.TryGetValue(mat, out Before before))
        {
            Changed.Remove(mat);
            Write(mat, before);
        }
    }

    private static void PutAllBack()
    {
        foreach (KeyValuePair<Material, Before> one in Changed)
        {
            if (one.Key) // The game destroys some of them with the world.
            {
                Write(one.Key, one.Value);
            }
        }
        Changed.Clear();
    }

    private static void Write(Material mat, Before before)
    {
        mat.SetFloat(SmallSize, before.SmallSize);
        mat.SetTexture(SmallPicture, before.SmallPicture);
        mat.SetVector(BigInner, before.BigInner);
        mat.SetVector(BigOuter, before.BigOuter);
        mat.SetVector(SmallInner, before.SmallInner);
        mat.SetVector(SmallOuter, before.SmallOuter);
    }

    // The game's picture has no smaller copies of itself, so drawn smaller it would shimmer with every move of the head.
    private static Texture2D Picture(Texture2D source)
    {
        if (_picture || _noPicture || !source)
        {
            return _picture;
        }
        _noPicture = true; // Until it worked, so that a failure happens once.
        int width = source.width, height = source.height;
        RenderTexture active = RenderTexture.active;
        RenderTexture copy = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var picture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: true)
        {
            name = "HundoBuddy small moon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave,
        };
        try
        {
            Graphics.Blit(source, copy);
            RenderTexture.active = copy;
            picture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
        }
        finally
        {
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(copy);
        }
        picture.Apply(updateMipmaps: true);
        for (int level = 0; level < picture.mipmapCount; level++)
        {
            Color32[] pixels = picture.GetPixels32(level);
            MoonShape.ClearEdge(pixels, Mathf.Max(1, width >> level));
            picture.SetPixels32(pixels, level);
        }
        picture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        _noPicture = false;
        return _picture = picture;
    }
}

/// <summary>The arithmetic of the moons. Sizes are in degrees across.</summary>
internal static class MoonShape
{
    public const float Least = 8f, Most = 41f;

    /// <summary>How wide a ball of this radius looks from this distance.</summary>
    public static float Across(float radius, float distance) =>
        2f * Mathf.Asin(Mathf.Clamp01(radius / Mathf.Max(distance, 0.001f))) * Mathf.Rad2Deg;

    /// <summary>The radius a ball needs to look this wide.</summary>
    public static float Radius(float across, float distance) => distance * Mathf.Sin(across * 0.5f * Mathf.Deg2Rad);

    /// <summary>How wide the flat small moon is. Its size is that of a picture at a distance of 1.</summary>
    public static float SmallAcross(float size) => 2f * Mathf.Asin(Mathf.Clamp01(size * 0.5f)) * Mathf.Rad2Deg;

    public static float SmallSize(float across) => 2f * Mathf.Sin(across * 0.5f * Mathf.Deg2Rad);

    /// <summary>
    /// How much faster the glow has to fade around a smaller moon. The shader measures from the moon's middle, by 1 minus
    /// the cosine of the angle. With the number for the big one, a small one would sit in a bright ring.
    /// </summary>
    public static float Tighter(float full, float across) => (1f - Half(full)) / Mathf.Max(1f - Half(across), 1e-6f);

    /// <summary>The colour for the shader. The fourth number is how fast it fades, and the game keeps its divisor in the colour's alpha.</summary>
    public static Vector4 Glow(Color color, float bright, float fade) =>
        new(color.r * bright, color.g * bright, color.b * bright, fade / Mathf.Max(color.a, 0.001f));

    /// <summary>Beside the picture the shader repeats its outermost pixels across the whole sky, so they have to be empty.</summary>
    public static void ClearEdge(Color32[] pixels, int width)
    {
        int height = pixels.Length / width;
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % width, y = i / width;
            if (x == 0 || y == 0 || x == width - 1 || y == height - 1)
            {
                pixels[i] = default;
            }
        }
    }

    private static float Half(float across) => Mathf.Cos(across * 0.5f * Mathf.Deg2Rad);
}
