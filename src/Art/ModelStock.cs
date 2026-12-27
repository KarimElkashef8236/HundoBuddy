using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace HundoBuddy.Art;

/// <summary>
/// The models that come with HundoBuddy, ready to be put into the world.
///
/// Reading one and packing its pictures takes a second or so, which happens on another thread. The game's own thread only
/// hands over what is finished, one piece a frame. So ask for a model early (<see cref="Want"/>) and look now and then
/// whether it is there (<see cref="IsReady"/>).
/// </summary>
internal static class ModelStock
{
    private const string LightMark = ".l", OpenMark = ".o"; // Pictures of light, and of how open a place is, by the end of their name.

    private enum Stage { Waiting, Unpacking, Unpacked, Ready, Failed }

    /// <summary>What one look needs of the graphics card.</summary>
    private sealed class PictureSet
    {
        public PackedPicture Scattered, Mirrored, Relief, Glow;
        public readonly LookPictures Made = new();
    }

    private sealed class Entry
    {
        public string Name;
        public volatile Stage Stage;
        public ModelFile File;
        public readonly TaskCompletionSource<ModelFile> Read = new();
        public Exception Problem;
        public Dictionary<string, PictureSet> Sets;
        public Dictionary<string, PackedPicture> Lights;
        public readonly Dictionary<string, Texture2D> LightTextures = new();
        public Mesh[] Meshes;
        public Material[] Looks; // In the ship. Made when they are asked for.
        public readonly Dictionary<string, Material[]> HallLooks = new(); // For each light and order. Null where nobody needed one yet.
        public Queue<Action> Left; // What still has to be handed over.
    }

    private static readonly Dictionary<string, Entry> Entries = new();
    private static readonly Queue<Entry> ToUnpack = new();
    private static bool _isWorking;

    /// <summary>Has a model made ready. Asking again costs nothing.</summary>
    public static void Want(string name) => EntryOf(name);

    public static bool IsReady(string name) => EntryOf(name).Stage == Stage.Ready;

    /// <summary>Whether it will never be there, so that something simpler has to do.</summary>
    public static bool HasFailed(string name) => EntryOf(name).Stage == Stage.Failed;

    /// <summary>Puts a model into the world. Null while it isn't ready.</summary>
    /// <param name="part">Only this part of it and what hangs on it. Null: all.</param>
    public static ModelThing Make(string name, Transform parent, string part = null)
    {
        Entry entry = EntryOf(name);
        if (entry.Stage != Stage.Ready)
        {
            return null;
        }
        entry.Looks ??= Array.ConvertAll(entry.File.Looks, look => ModelLooks.Make(look, PicturesOf(entry, look, null)));
        return new ModelThing(entry.File, entry.Meshes, entry.Looks, parent, part);
    }

    /// <summary>Puts a model into the games room, where it is lit by the room's own lamps. Null while it isn't ready.</summary>
    /// <param name="order">When it is drawn, from 2500 on.</param>
    public static ModelThing MakeInHall(string name, Transform parent, HallLight light, int order, string part = null)
    {
        Entry entry = EntryOf(name);
        if (entry.Stage != Stage.Ready)
        {
            return null;
        }
        ModelThing thing = new(entry.File, entry.Meshes, HallLooksOf(entry, light, order, ModelThing.LooksOf(entry.File, part)), parent, part);
        foreach (Renderer renderer in thing.Renderers)
        {
            // No lamp, shadow or probe of the ship.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        return thing;
    }

    /// <summary>The looks of some pieces of a model in the games room, for whoever puts their shapes together. They are kept
    /// here and shared by all. Null while it isn't ready.</summary>
    /// <param name="wanted">As numbers of the file. They come back in this order.</param>
    public static Material[] LooksInHall(string name, HallLight light, int order, int[] wanted)
    {
        Entry entry = EntryOf(name);
        if (entry.Stage != Stage.Ready)
        {
            return null;
        }
        Material[] looks = HallLooksOf(entry, light, order, wanted);
        return Array.ConvertAll(wanted, look => looks[look]);
    }

    // Only those that are wanted: the pool tables have 83 looks in their file, and each table needs 13 of them.
    private static Material[] HallLooksOf(Entry entry, HallLight light, int order, int[] wanted)
    {
        string key = light.Name + order;
        if (!entry.HallLooks.TryGetValue(key, out Material[] looks))
        {
            entry.HallLooks.Add(key, looks = new Material[entry.File.Looks.Length]);
        }
        foreach (int at in wanted)
        {
            if (!looks[at])
            {
                ModelFile.Look look = entry.File.Looks[at];
                looks[at] = ModelLooks.Make(look, PicturesOf(entry, look, light), light, order);
            }
        }
        return looks;
    }

    /// <summary>A look of a model in the games room, for shapes that are drawn in another way. Null while it isn't ready.</summary>
    public static Material LookInHall(string name, string look, HallLight light, int order)
    {
        Entry entry = EntryOf(name);
        int at = entry.Stage == Stage.Ready ? Array.FindIndex(entry.File.Looks, one => one.Name == look) : -1;
        return at < 0 ? null : ModelLooks.Make(entry.File.Looks[at], PicturesOf(entry, entry.File.Looks[at], light), light, order);
    }

    /// <summary>What was read of a model, for somebody who needs the points of a shape. Null while it isn't ready.</summary>
    public static ModelFile FileOf(string name)
    {
        Entry entry = EntryOf(name);
        return entry.Stage == Stage.Ready ? entry.File : null;
    }

    /// <summary>The same for work on another thread, long before the pictures are ready. Nobody has to read it twice. It fails
    /// when the file can't be read.</summary>
    public static Task<ModelFile> FileSoon(string name) => EntryOf(name).Read.Task;

    /// <summary>A shape of a model by the name of its part. Null while it isn't ready.</summary>
    public static Mesh ShapeOf(string name, string part)
    {
        Entry entry = EntryOf(name);
        ModelFile.Node node = entry.Stage == Stage.Ready ? Array.Find(entry.File.Nodes, one => one.Name == part) : null;
        return node != null && node.Shape >= 0 ? entry.Meshes[node.Shape] : null;
    }

    private static LookPictures PicturesOf(Entry entry, ModelFile.Look look, HallLight light)
    {
        LookPictures made = entry.Sets.TryGetValue(KeyOf(look), out PictureSet set) ? set.Made : new LookPictures();
        if (light == null || look.Light.Length == 0 || !entry.LightTextures.TryGetValue(look.Light.Replace("*", light.Painted), out Texture2D falls))
        {
            return made;
        }
        return new LookPictures { Scattered = made.Scattered, Mirrored = made.Mirrored, Relief = made.Relief, Glow = made.Glow, Light = falls };
    }

    // Two looks may use the same pictures and still mirror them differently.
    private static string KeyOf(ModelFile.Look look) => $"{look.Set}/{look.Kind}/{look.Hollows}/{look.Mirrors}/{look.Sharpest}";

    /// <summary>One small piece of work on the game's own thread. Call it once a frame.</summary>
    public static void Update()
    {
        foreach (Entry entry in Entries.Values)
        {
            if (entry.Stage != Stage.Unpacked)
            {
                continue;
            }
            try
            {
                if (entry.Problem != null)
                {
                    throw entry.Problem;
                }
                entry.Left ??= Plan(entry);
                if (entry.Left.Count > 0)
                {
                    entry.Left.Dequeue()();
                    return;
                }
                if (!ModelLooks.IsReady)
                {
                    return;
                }
                entry.Stage = Stage.Ready;
                entry.Left = null;
                return;
            }
            catch (Exception ex)
            {
                entry.Stage = Stage.Failed;
                entry.Left = null;
                Plugin.Log.LogWarning($"The model {entry.Name} can't be shown: {ex.Message}");
                return;
            }
        }
    }

    private static Entry EntryOf(string name)
    {
        if (Entries.TryGetValue(name, out Entry entry))
        {
            return entry;
        }
        entry = new Entry { Name = name };
        Entries.Add(name, entry);
        lock (ToUnpack)
        {
            ToUnpack.Enqueue(entry);
            if (!_isWorking)
            {
                _isWorking = true;
                new Thread(Work) { IsBackground = true, Name = "HundoBuddy models", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
            }
        }
        return entry;
    }

    // ---------- On the other thread ----------

    private static void Work()
    {
        var pictures = new ModelPictures();
        while (true)
        {
            Entry entry;
            lock (ToUnpack)
            {
                if (ToUnpack.Count == 0)
                {
                    _isWorking = false; // The memory goes, too. There is seldom more than one round of this.
                    return;
                }
                entry = ToUnpack.Dequeue();
            }
            try
            {
                entry.File = ModelFile.Read(Load(entry.Name));
                entry.Read.SetResult(entry.File);
                entry.Sets = Unpack(entry.File, pictures);
                entry.Lights = new Dictionary<string, PackedPicture>();
                foreach (ModelFile.Picture picture in entry.File.Pictures.Where(picture => picture.Name.EndsWith(LightMark)))
                {
                    string name = picture.Name.Substring(0, picture.Name.Length - LightMark.Length);
                    string all = name.Substring(0, name.LastIndexOf('-') + 1); // Without the word for the mood.
                    entry.Lights.Add(name, pictures.Light(pictures.Unpack(entry.File, picture.Name), pictures.Unpack(entry.File, all + OpenMark) ?? pictures.Unpack(entry.File, name + OpenMark)));
                }
            }
            catch (Exception ex)
            {
                entry.Problem = ex; // Told on the game's thread, where it is safe to.
                entry.Read.TrySetException(ex); // Unless it was one of the pictures.
            }
            entry.Stage = Stage.Unpacked;
        }
    }

    internal static byte[] Load(string name)
    {
        using Stream stream = typeof(ModelStock).Assembly.GetManifestResourceStream("HundoBuddy." + name + ".hba");
        if (stream == null)
        {
            throw new FileNotFoundException("it isn't part of this HundoBuddy.");
        }
        var data = new byte[stream.Length];
        for (int have = 0, got; have < data.Length; have += got)
        {
            got = stream.Read(data, have, data.Length - have);
            if (got == 0)
            {
                throw new EndOfStreamException("it ends too early.");
            }
        }
        return data;
    }

    private static Dictionary<string, PictureSet> Unpack(ModelFile file, ModelPictures pictures)
    {
        var sets = new Dictionary<string, PictureSet>();
        foreach (ModelFile.Look look in file.Looks)
        {
            if (look.Set.Length == 0 || sets.ContainsKey(KeyOf(look)))
            {
                continue;
            }
            var set = new PictureSet();
            ModelPictures.Pixels colour = pictures.Unpack(file, look.Set + ".c"), data = pictures.Unpack(file, look.Set + ".d");
            if (colour != null && look.Kind == LookKind.Finished)
            {
                set.Scattered = pictures.AsItIs(colour);
            }
            else if (colour != null && look.Kind == LookKind.Shade)
            {
                set.Scattered = pictures.Shade(colour);
            }
            else if (colour != null)
            {
                set.Mirrored = data != null ? pictures.Mirrored(colour, data, look.Hollows, look.Mirrors, look.Sharpest) : null; // First: the next line changes the colours.
                set.Scattered = pictures.Scattered(colour, data, look.Hollows);
            }
            if (pictures.Unpack(file, look.Set + ".n") is { } relief)
            {
                set.Relief = pictures.Relief(relief);
            }
            if (pictures.Unpack(file, look.Set + ".g") is { } glow)
            {
                set.Glow = pictures.AsItIs(glow);
            }
            sets.Add(KeyOf(look), set);
        }
        return sets;
    }

    // ---------- On the game's own thread ----------

    private static Queue<Action> Plan(Entry entry)
    {
        var left = new Queue<Action>();
        foreach (KeyValuePair<string, PictureSet> pair in entry.Sets)
        {
            PictureSet set = pair.Value;
            string name = "HundoBuddy " + entry.Name + " " + pair.Key;
            Add(set.Scattered, made => set.Made.Scattered = made);
            Add(set.Mirrored, made => set.Made.Mirrored = made);
            Add(set.Relief, made => set.Made.Relief = made);
            Add(set.Glow, made => set.Made.Glow = made);

            void Add(PackedPicture picture, Action<Texture2D> keep)
            {
                if (picture != null)
                {
                    left.Enqueue(() => keep(HandOver(picture, name)));
                }
            }
        }
        entry.Meshes = new Mesh[entry.File.Shapes.Length];
        for (int i = 0; i < entry.Meshes.Length; i++)
        {
            int which = i;
            left.Enqueue(() => entry.Meshes[which] = ToMesh(entry.File.Shapes[which]));
        }
        foreach (KeyValuePair<string, PackedPicture> pair in entry.Lights)
        {
            left.Enqueue(() => entry.LightTextures[pair.Key] = HandOver(pair.Value, "HundoBuddy light on " + entry.Name));
        }
        return left;
    }

    private static Texture2D HandOver(PackedPicture picture, string name)
    {
        GraphicsFormat format = picture.IsWhole ? GraphicsFormat.R8G8B8A8_SRGB : picture.Kind switch
        {
            BlockPacker.Kind.Colour => picture.IsScreenColour ? GraphicsFormat.RGBA_DXT1_SRGB : GraphicsFormat.RGBA_DXT1_UNorm,
            BlockPacker.Kind.ColourAndAlpha => picture.IsScreenColour ? GraphicsFormat.RGBA_DXT5_SRGB : GraphicsFormat.RGBA_DXT5_UNorm,
            _ => GraphicsFormat.RG_BC5_UNorm,
        };
        var texture = new Texture2D(picture.Width, picture.Height, format, TextureCreationFlags.MipChain)
        {
            name = name, hideFlags = HideFlags.HideAndDontSave, // Or the game clears it away with the next world.
            wrapMode = picture.IsWhole ? TextureWrapMode.Clamp : TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8,
        };
        texture.LoadRawTextureData(picture.Bytes);
        texture.Apply(false, true);
        picture.Bytes = null;
        return texture;
    }

    private static Mesh ToMesh(ModelFile.Shape shape)
    {
        var mesh = new Mesh { name = "HundoBuddy " + shape.Name, hideFlags = HideFlags.HideAndDontSave };
        mesh.indexFormat = shape.Places.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.vertices = shape.Places;
        mesh.normals = shape.Normals;
        mesh.tangents = shape.Tangents;
        mesh.uv = shape.Uvs;
        if (shape.LightUvs != null)
        {
            mesh.uv2 = shape.LightUvs;
        }
        if (shape.Tints != null)
        {
            mesh.colors32 = shape.Tints;
        }
        mesh.subMeshCount = shape.Parts.Length;
        for (int i = 0; i < shape.Parts.Length; i++)
        {
            mesh.SetTriangles(shape.Parts[i], i, false);
        }
        mesh.bounds = new Bounds(shape.Low + shape.Size * 0.5f, shape.Size);
        mesh.UploadMeshData(true);
        return mesh;
    }
}
