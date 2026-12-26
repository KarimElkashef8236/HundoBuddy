using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HundoBuddy.Tennis;

/// <summary>
/// Everything that one part of the tennis has made: objects, meshes, materials, textures. Unity never throws these away
/// by itself, so they are remembered here and dropped together.
/// </summary>
internal sealed class TennisMade
{
    private const string PlainShader = "Hidden/Internal-Colored";

    private readonly List<Object> _things = new();

    public T Keep<T>(T thing) where T : Object
    {
        thing.hideFlags = HideFlags.HideAndDontSave;
        _things.Add(thing);
        return thing;
    }

    /// <summary>An object of the ship, so it also goes when the ship goes.</summary>
    public GameObject Thing(string name, Transform parent)
    {
        var thing = new GameObject("HundoBuddyTennis" + name);
        thing.transform.SetParent(parent, false);
        _things.Add(thing);
        return thing;
    }

    public void Drop()
    {
        foreach (Object thing in _things)
        {
            if (thing)
            {
                Object.Destroy(thing);
            }
        }
        _things.Clear();
    }

    /// <summary>
    /// Unity's plain look: the colours of the corners, times one colour, and no light of the ship. The game keeps it for
    /// showing where things collide. It also exists for other things, so only ever a copy is changed.
    /// </summary>
    /// <param name="order">When it is drawn. From 2500 on it comes after the game's fog, which would swallow it.</param>
    /// <param name="hides">Whether it covers what is drawn after it and lies behind it.</param>
    public Material Plain(int order, bool hides)
    {
        Shader shader = ShaderManager.preloadedShaders ? ShaderManager.preloadedShaders.DebugDisplaySolid : null;
        if (!shader || shader.name != PlainShader)
        {
            throw new InvalidOperationException("Unity's plain look wasn't found.");
        }
        Material made = Keep(new Material(shader) { renderQueue = order });
        made.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        made.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        made.SetInt("_ZWrite", hides ? 1 : 0);
        made.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        made.SetInt("_Cull", (int)CullMode.Back);
        made.SetFloat("_ZBias", 0f);
        return made;
    }

    /// <summary>The look of the game's flat displays, which only takes a texture. It never hides what is behind it.</summary>
    public Material Textured(int order, Texture2D texture)
    {
        Material made = Keep(new Material(Graphic.defaultGraphicMaterial) { renderQueue = order, mainTexture = texture });
        made.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual); // Displays leave that to their canvas.
        return made;
    }

    public Texture2D Texture(string name, int width, int height, Color32[] pixels, TextureWrapMode wrap)
    {
        Texture2D texture = Keep(new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            name = name, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 8,
        });
        texture.SetPixels32(pixels);
        texture.Apply(true, true); // With all the smaller sizes, and without a second copy in memory.
        return texture;
    }
}

/// <summary>One thing that is drawn. It only tells Unity what has changed.</summary>
internal sealed class TennisPiece
{
    private static readonly int Tint = Shader.PropertyToID("_Color");

    private readonly GameObject _thing;
    private readonly Transform _place;
    private readonly MeshFilter _filter;
    private readonly Material _material;
    private bool _isShown = true;
    private Color _color = Color.white;

    public TennisPiece(TennisMade made, string name, Transform parent, Mesh mesh, Material material)
    {
        _thing = made.Thing(name, parent);
        _place = _thing.transform;
        _filter = _thing.AddComponent<MeshFilter>();
        _filter.sharedMesh = mesh;
        _material = material;
        GlideMapGround.Plain(_thing.AddComponent<MeshRenderer>(), material);
        _material.SetColor(Tint, _color);
    }

    public void Show(bool isShown)
    {
        if (_isShown != isShown && _thing)
        {
            _isShown = isShown;
            _thing.SetActive(isShown);
        }
    }

    public void Put(Vector3 at, Quaternion turn)
    {
        _place.localPosition = at;
        _place.localRotation = turn;
    }

    public void Size(float size) => _place.localScale = new Vector3(size, 1f, size);

    public void Paint(Color color)
    {
        if (_color != color)
        {
            _color = color;
            _material.SetColor(Tint, color);
        }
    }

    public void Take(Mesh mesh)
    {
        if (!ReferenceEquals(_filter.sharedMesh, mesh))
        {
            _filter.sharedMesh = mesh;
        }
    }
}
