using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HundoBuddy.Art;

/// <summary>The surroundings of a room as they come out of the file: made in Blender, packed by art/kit/sky.py. Pure.</summary>
internal sealed class HallSky
{
    private const int HeadAt = 4 + 4 + 12 + 27 * 4 + 4;

    /// <summary>Pixels along one edge of the sharpest picture. Each further one is half as large and twice as blurred.</summary>
    public int Edge { get; private set; }

    /// <summary>The colour of the light that is painted onto things.</summary>
    public Vector3 Tint { get; private set; }

    /// <summary>The light that comes from each side, in the nine numbers a colour that the game's shader takes.</summary>
    public Vector3[] Sides { get; private set; }

    /// <summary>For each size the six sides: +x, -x, +y, -y, +z, -z.</summary>
    public Color[][][] Pictures { get; private set; }

    /// <summary>Lets the pictures go once the graphics card has them.</summary>
    public void Drop() => Pictures = null;

    public static HallSky Read(byte[] data)
    {
        if (data == null || data.Length < HeadAt || Encoding.ASCII.GetString(data, 0, 4) != "HBS1")
        {
            throw new InvalidDataException("Not a light of HundoBuddy.");
        }
        float At(int i) => BitConverter.ToSingle(data, 8 + i * 4);
        var sky = new HallSky { Edge = BitConverter.ToInt32(data, 4), Tint = new Vector3(At(0), At(1), At(2)), Sides = new Vector3[9] };
        for (int i = 0; i < 9; i++)
        {
            sky.Sides[i] = new Vector3(At(3 + i * 3), At(4 + i * 3), At(5 + i * 3));
        }
        if (sky.Edge < 1 || sky.Edge > 512 || (sky.Edge & (sky.Edge - 1)) != 0)
        {
            throw new InvalidDataException("A light of HundoBuddy has a strange size.");
        }
        int pixels = 0, sizes = 0;
        for (int edge = sky.Edge; edge > 0; edge >>= 1, sizes++)
        {
            pixels += 6 * edge * edge;
        }
        var raw = new byte[pixels * 4];
        using (var unpack = new DeflateStream(new MemoryStream(data, HeadAt, data.Length - HeadAt), CompressionMode.Decompress))
        {
            for (int have = 0, got; have < raw.Length; have += got)
            {
                got = unpack.Read(raw, have, raw.Length - have);
                if (got == 0)
                {
                    throw new InvalidDataException("A light of HundoBuddy ends too early.");
                }
            }
        }
        sky.Pictures = new Color[sizes][][];
        int at = 0;
        for (int size = 0, edge = sky.Edge; size < sizes; size++, edge >>= 1)
        {
            sky.Pictures[size] = new Color[6][];
            for (int side = 0; side < 6; side++)
            {
                Color[] made = sky.Pictures[size][side] = new Color[edge * edge];
                for (int i = 0; i < made.Length; i++, at++)
                {
                    // Red, green and blue share the size in the fourth byte, so that a lamp can be a thousand times brighter than a wall.
                    float scale = (float)Math.Pow(2, raw[at + 3 * pixels] - 136);
                    made[i] = new Color(raw[at] * scale, raw[at + pixels] * scale, raw[at + 2 * pixels] * scale, 1f);
                }
            }
        }
        return sky;
    }
}

/// <summary>
/// Lights that will be needed soon, read and unpacked on another thread: the largest ones take two pictures' time. Whoever
/// comes too early reads the light himself, or waits for the rest of it when that has begun. Pure.
/// </summary>
internal sealed class HallSkies
{
    /// <summary>Those that come with the plugin.</summary>
    public static readonly HallSkies Ours = new(name => HallSky.Read(ModelStock.Load("light-" + name)));

    private readonly Func<string, HallSky> _read;
    private readonly Dictionary<string, (Lazy<HallSky> Sky, Task Reading)> _wanted = new(); // Empty: it has been taken.

    public HallSkies(Func<string, HallSky> read) => _read = read;

    /// <summary>Asking again costs nothing, also when it has been taken since.</summary>
    public void Want(string name)
    {
        if (!_wanted.ContainsKey(name))
        {
            var sky = new Lazy<HallSky>(() => _read(name)); // Whoever asks first reads it, and nobody reads it twice.
            _wanted.Add(name, (sky, Task.Run(() => sky.Value)));
        }
    }

    /// <summary>Whether nobody has to wait for it any more. True as well when it couldn't be read: Take says why.</summary>
    public bool IsRead(string name)
    {
        Want(name);
        return _wanted[name].Reading?.IsCompleted ?? true;
    }

    /// <summary>The light, for whoever makes something lasting of it. It isn't kept here. Throws when it can't be read.</summary>
    public HallSky Take(string name)
    {
        _wanted.TryGetValue(name, out var wanted);
        _wanted[name] = default;
        if (wanted.Sky != null)
        {
            try
            {
                return wanted.Sky.Value;
            }
            catch (Exception)
            {
                // Once more, here. If it still doesn't work, it is told as ever.
            }
        }
        return _read(name);
    }
}

/// <summary>
/// The light of the games room. The ship around it is hidden and its light is the wrong one, so everything in the room
/// gets its own: what shiny things mirror, how much comes from which side, and how far the lamps are up. Light that
/// doesn't move is painted onto the walls and tables in Blender; this only gives it its colour.
/// </summary>
internal sealed class HallLight
{
    private static readonly int Around = Shader.PropertyToID("_SpecCubeIBL"), Exposure = Shader.PropertyToID("_ExposureIBL"), ExposurePainted = Shader.PropertyToID("_ExposureLM");
    private static readonly int Open = Shader.PropertyToID("_UniformOcclusion"), TurnedBack = Shader.PropertyToID("_InvSkyMatrix");
    private static readonly int Low = Shader.PropertyToID("_SkyMin"), High = Shader.PropertyToID("_SkyMax"), SunLight = Shader.PropertyToID("_LightColor0");
    private static readonly int ByDay = Shader.PropertyToID("_AffectedByDayNightCycle"), Outdoors = Shader.PropertyToID("_Outdoors"), PowerLoss = Shader.PropertyToID("_UwePowerLoss");
    private static readonly int LocalLight = Shader.PropertyToID("_UweLocalLightScalar");
    private static readonly int[] SideNames = Array.ConvertAll(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, i => Shader.PropertyToID("_SH" + i));
    private static readonly Dictionary<string, HallLight> Known = new();

    /// <summary>The shader's name for the turn of the light, for one renderer's own value.</summary>
    public static readonly int Turned = Shader.PropertyToID("_SkyMatrix");

    private readonly List<Material> _things = new();
    private readonly HallSky _sky;
    private readonly Cubemap _around;
    private readonly Action<Material> _expose, _aim; // Kept, because the ship turns in nearly every picture.
    private Quaternion _turn = Quaternion.identity;
    private float _level = 1f;

    private HallLight(string name, HallSky sky)
    {
        Name = name;
        _sky = sky;
        _expose = Expose;
        _aim = Aim;
        _around = new Cubemap(sky.Edge, TextureFormat.RGBAHalf, true)
        {
            name = "HundoBuddy light " + name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
        };
        for (int size = 0; size < sky.Pictures.Length; size++)
        {
            for (int side = 0; side < 6; side++)
            {
                _around.SetPixels(sky.Pictures[size][side], CubemapFace.PositiveX + side, size);
            }
        }
        _around.Apply(false, true);
        sky.Drop();
    }

    public string Name { get; }

    /// <summary>
    /// The pictures of painted light that go with it. "pool-dark" is what shiny things mirror where the walls of the games room
    /// are missing; the lamps are the same, and so is what they paint: "pool".
    /// </summary>
    public string Painted => PaintedBy(Name);

    internal static string PaintedBy(string name)
    {
        int end = name.IndexOf('-');
        return end < 0 ? name : name.Substring(0, end);
    }

    /// <summary>Has a light read on another thread, so that <see cref="Of"/> only has to hand it to the graphics card.</summary>
    public static void Want(string name) => HallSkies.Ours.Want(name);

    /// <summary>Whether <see cref="Of"/> has nothing to wait for any more. Asks for the light when nobody has.</summary>
    public static bool IsRead(string name) => HallSkies.Ours.IsRead(name);

    /// <summary>
    /// The light of that name, made when it is asked for the first time. That takes a few hundredths of a second, unless it
    /// was wanted before.
    /// </summary>
    public static HallLight Of(string name)
    {
        if (!Known.TryGetValue(name, out HallLight light) || !light._around)
        {
            light = new HallLight(name, HallSkies.Ours.Take(name));
            Known[name] = light;
        }
        return light;
    }

    /// <summary>How far the lamps are up: 0 dark, 1 all the way.</summary>
    public float Level
    {
        get => _level;
        set
        {
            if (!Mathf.Approximately(_level, value))
            {
                _level = value;
                ForAll(_expose);
            }
        }
    }

    /// <summary>How the room stands in the world. Every frame: the ship takes it along, and reflections are looked up in the world's directions.</summary>
    public void Turn(Quaternion room)
    {
        if (Quaternion.Dot(_turn, room) < 0.9999999f && Quaternion.Dot(_turn, room) > -0.9999999f)
        {
            _turn = room;
            ForAll(_aim);
        }
    }

    /// <summary>From now on this look stands in this light.</summary>
    /// <param name="isPainted">The light that falls on it is in its pictures already.</param>
    public void Light(Material look, bool isPainted)
    {
        look.SetTexture(Around, _around);
        for (int i = 0; i < 9; i++)
        {
            Vector3 side = !isPainted ? _sky.Sides[i] : i == 0 ? _sky.Tint : Vector3.zero;
            look.SetVector(SideNames[i], side);
        }
        look.SetVector(ExposurePainted, new Vector4(0f, 0f, 1f, 1f)); // Zero in the first two: the painted light counts in full.
        look.SetVector(Open, Vector4.one);
        look.SetVector(Low, Vector4.one * -10000f); // Mirrored as if it were far away. The true box would show where it was painted from.
        look.SetVector(High, Vector4.one * 10000f);
        look.SetVector(SunLight, Vector4.zero);
        look.SetFloat(ByDay, 0f);
        look.SetFloat(Outdoors, 0f);
        look.SetFloat(PowerLoss, 0f);
        look.SetFloat(LocalLight, 1f);
        Expose(look);
        Aim(look);
        _things.Add(look);
    }

    /// <summary>A look without pictures for shapes that are made in code. Drop it with <see cref="Forget"/>.</summary>
    /// <param name="mirrors">0.04 for plastic, 0.25 with <paramref name="rim"/> 0.55 for lacquer and pool balls.</param>
    /// <param name="gloss">0 chalk, 1 polished.</param>
    public Material Plain(Color colour, float mirrors, float gloss, int order, float rim = 0.2f, float sharpest = 8f)
    {
        var look = new ModelFile.Look { Name = "plain", Color = colour, Shine = 1f, Bumps = 1f, Mirrors = mirrors, Rim = rim, Sharpest = sharpest };
        Material made = ModelLooks.Make(look, new LookPictures { Mirrored = OnePixel(mirrors, gloss) }, this, order);
        return made;
    }

    public void Forget(Material look)
    {
        _things.Remove(look);
        Object.Destroy(look);
    }

    private static readonly Dictionary<int, Texture2D> OnePixels = new();

    private static Texture2D OnePixel(float mirrors, float gloss)
    {
        var colour = new Color(mirrors, mirrors, mirrors).gamma;
        colour.a = gloss;
        Color32 raw = colour;
        int key = raw.r | (raw.a << 8);
        if (!OnePixels.TryGetValue(key, out Texture2D made) || !made)
        {
            made = new Texture2D(1, 1, TextureFormat.RGBA32, false, false) { name = "HundoBuddy shine", hideFlags = HideFlags.HideAndDontSave };
            made.SetPixel(0, 0, colour);
            made.Apply(false, true);
            OnePixels[key] = made;
        }
        return made;
    }

    /// <summary>
    /// The turn of the light for one thing that isn't in the middle of the room. Everything it mirrors was pictured from the
    /// middle. Skewed like this, whatever hangs at the height of the lamps is mirrored in its true place, and the light comes
    /// from there, too. So the glints wander over a ball while it rolls. Give it to the renderer as <see cref="Turned"/>.
    /// </summary>
    /// <param name="fromMiddle">Where it is, from the place the light was pictured at, along the room's own axes.</param>
    /// <param name="toLamps">How high the lamps hang over that place.</param>
    public Matrix4x4 TurnAt(Vector3 fromMiddle, float toLamps) => Matrix4x4.Rotate(_turn) * Skew(fromMiddle, toLamps);

    /// <summary>The shader turns directions with the rows of the matrix, so the skew stands in it on its side.</summary>
    internal static Matrix4x4 Skew(Vector3 fromMiddle, float toLamps)
    {
        Matrix4x4 skew = Matrix4x4.identity;
        float high = Mathf.Max(0.1f, toLamps - fromMiddle.y);
        skew.m10 = fromMiddle.x / high;
        skew.m12 = fromMiddle.z / high;
        return skew;
    }

    private static MaterialPropertyBlock _own;

    /// <summary>From now on one thing gets as much of its light as said here, however far the lamps are up.</summary>
    /// <param name="level">As <see cref="Level"/>, which doesn't count for it any more.</param>
    public static void Give(Renderer thing, float level)
    {
        _own ??= new MaterialPropertyBlock();
        _own.SetVector(Exposure, new Vector4(1f, 1f, 1f, level));
        thing.SetPropertyBlock(_own);
    }

    /// <summary>The same for a thing with other values of its own: a part of this light, as far as the lamps are up.</summary>
    public void Dim(MaterialPropertyBlock own, float share) => own.SetVector(Exposure, new Vector4(1f, 1f, 1f, _level * share));

    private void Expose(Material look) => look.SetVector(Exposure, new Vector4(1f, 1f, 1f, _level));

    private void Aim(Material look)
    {
        look.SetMatrix(Turned, Matrix4x4.Rotate(_turn));
        look.SetMatrix(TurnedBack, Matrix4x4.Rotate(Quaternion.Inverse(_turn)));
    }

    private void ForAll(Action<Material> change)
    {
        for (int i = _things.Count - 1; i >= 0; i--)
        {
            if (_things[i])
            {
                change(_things[i]);
            }
            else
            {
                _things.RemoveAt(i);
            }
        }
    }
}
