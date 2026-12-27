using System;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace HundoBuddy.Art;

/// <summary>The pictures of one look, on the graphics card.</summary>
internal sealed class LookPictures
{
    public Texture2D Scattered, Mirrored, Relief, Glow, Light;
}

/// <summary>
/// Sets up the game's own shader for a look, so that our things take the light of the place like everything else.
///
/// The game holds two copies of it. The one that is found by its name lacks glass, holes and painted light, and Unity
/// takes the nearest it has without a word. So the whole one is asked for, which the ship's own things use as well.
/// </summary>
internal static class ModelLooks
{
    private const string Whole = "Assets/Marmoset/Shader/Uber/MarmosetUber.shader", Poor = "MarmosetUBER";
    private const float LongestWait = 20f; // Seconds.

    private static readonly int SpecTex = Shader.PropertyToID("_SpecTex"), BumpMap = Shader.PropertyToID("_BumpMap"), Illum = Shader.PropertyToID("_Illum");
    private static readonly int SpecInt = Shader.PropertyToID("_SpecInt"), Shininess = Shader.PropertyToID("_Shininess"), Fresnel = Shader.PropertyToID("_Fresnel");
    private static readonly int SpecColor = Shader.PropertyToID("_SpecColor"), GlowColor = Shader.PropertyToID("_GlowColor");
    private static readonly int GlowStrength = Shader.PropertyToID("_GlowStrength"), GlowStrengthNight = Shader.PropertyToID("_GlowStrengthNight");
    private static readonly int Lightmap = Shader.PropertyToID("_Lightmap"), LightmapStrength = Shader.PropertyToID("_LightmapStrength");

    // How it fits the game's things, tried out in the ship. The hall has its own bright lamps to mirror.
    private static float _mirror = 1.5f, _mirrorInHall = 1f;

    private static AsyncOperationHandle<Shader> _asked;
    private static float _askedAt = -1f;
    private static Shader _shader;

    /// <summary>Whether looks can be made. Asks for the shader the first time. Only on the game's own thread.</summary>
    public static bool IsReady
    {
        get
        {
            if (_shader)
            {
                return true;
            }
            try
            {
                if (_askedAt < 0f)
                {
                    _askedAt = Time.realtimeSinceStartup;
                    _asked = AddressablesUtility.LoadAsync<Shader>(Whole);
                }
                if (!_asked.IsDone && Time.realtimeSinceStartup - _askedAt < LongestWait)
                {
                    return false;
                }
                _shader = _asked.IsDone ? _asked.Result : null;
            }
            catch (Exception ex)
            {
                Plugin.LogOnce("whole shader", $"The game's shader can't be loaded whole: {ex.Message}");
            }
            if (!_shader)
            {
                _shader = Shader.Find(Poor);
                Plugin.LogOnce("whole shader", "The game's shader wasn't found whole. Glass and painted light will look simpler.");
            }
            return true;
        }
    }

    /// <param name="hall">The light of the games room. Null: something in the ship, a vehicle or the sea.</param>
    /// <param name="order">In the hall: when it is drawn. From 2500 on it comes after the game's fog, which would swallow it.</param>
    public static Material Make(ModelFile.Look look, LookPictures pictures, HallLight hall = null, int order = 0)
    {
        if (look.Kind == LookKind.Shade || (look.Kind == LookKind.Finished && hall == null) || look.Kind == LookKind.Shines || !_shader)
        {
            return MakeSimple(look, pictures, order);
        }
        var made = new Material(_shader)
        {
            name = "HundoBuddy " + look.Name, hideFlags = HideFlags.HideAndDontSave, color = look.Color, mainTexture = pictures?.Scattered,
        };
        made.SetFloat(Shininess, look.Sharpest);
        made.SetFloat(Fresnel, look.Rim);
        made.SetFloat(SpecInt, (hall != null ? _mirrorInHall : _mirror) * look.Shine);
        made.SetColor(SpecColor, Color.white);
        if (pictures?.Mirrored)
        {
            made.EnableKeyword("MARMO_SPECMAP");
            made.SetTexture(SpecTex, pictures.Mirrored);
        }
        if (pictures?.Relief)
        {
            made.SetTexture(BumpMap, pictures.Relief);
        }
        if (pictures?.Glow)
        {
            made.EnableKeyword("MARMO_EMISSION");
            made.SetTexture(Illum, pictures.Glow);
            made.SetColor(GlowColor, Color.white);
            made.SetFloat(GlowStrength, look.Glow);
            made.SetFloat(GlowStrengthNight, look.Glow);
        }
        if (look.HasHoles)
        {
            made.EnableKeyword("MARMO_ALPHA_CLIP");
            made.SetFloat("_EnableCutOff", 1f);
            made.SetFloat("_Cutoff", 0.5f);
        }
        if (look.Kind == LookKind.Glass)
        {
            Glass(made);
        }
        if (hall != null)
        {
            bool isPainted = pictures?.Light;
            if (isPainted)
            {
                made.EnableKeyword("MARMO_SPECMAP"); // There is no painted light without it.
                made.EnableKeyword("UWE_LIGHTMAP");
                made.SetTexture(Lightmap, pictures.Light);
                made.SetFloat(LightmapStrength, 1f);
            }
            made.renderQueue = look.Kind == LookKind.Glass ? order + 5 : order;
            hall.Light(made, isPainted || look.Kind == LookKind.Finished);
        }
        return made;
    }

    // Everything that the game's panes have set up differently from solid things.
    private static void Glass(Material made)
    {
        made.EnableKeyword("MARMO_SPECMAP");
        made.EnableKeyword("WBOIT");
        made.SetFloat("_EnableSimpleGlass", 1f);
        made.SetFloat("_ZWrite", 0f);
        made.SetFloat("_SrcBlend", 1f);
        made.SetFloat("_DstBlend", 1f);
        made.SetFloat("_SrcBlend2", 0f);
        made.SetFloat("_DstBlend2", 10f);
        made.SetFloat("_AddSrcBlend", 1f);
        made.SetFloat("_AddDstBlend", 1f);
        made.SetFloat("_AddSrcBlend2", 0f);
        made.SetFloat("_AddDstBlend2", 10f);
        made.renderQueue = 3101;
    }

    private static Material MakeSimple(ModelFile.Look look, LookPictures pictures, int order)
    {
        bool isShade = look.Kind == LookKind.Shade;
        Material plain = isShade ? new Material(Graphic.defaultGraphicMaterial) { color = look.Color } : Markers.SolidMaterial(look.Color);
        plain.name = "HundoBuddy " + look.Name;
        plain.hideFlags = HideFlags.HideAndDontSave;
        if (pictures?.Scattered)
        {
            plain.mainTexture = pictures.Scattered;
        }
        if (isShade)
        {
            plain.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual); // Displays leave that to their canvas.
        }
        if (order > 0)
        {
            plain.renderQueue = order + (isShade ? 1 : 2);
        }
        return plain;
    }
}
