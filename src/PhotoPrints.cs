using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace HundoBuddy;

/// <summary>
/// Small copies of the pictures on the wall: making one, keeping it on this PC, and showing it.
///
/// A copy is made from the pixels alone, so nothing of the screenshot's file goes along: no name, no date, no place.
///
/// Everything slow happens on another thread, one thing at a time: packing, unpacking, and every access to the disk.
/// The game's own thread only hands pixels to and from the graphics card. Reading them back is asked for and picked up
/// a few frames later, because waiting for it would hold up the picture in the headset.
/// </summary>
internal static class PhotoPrints
{
    /// <summary>A frame is 1.3 m wide. From 1.5 m away a wider copy would hardly look any sharper in a headset.</summary>
    internal const int LongestSide = 1024;

    internal const int MostBytes = 300 * 1024;
    private const int GoodBytes = 200 * 1024;

    /// <summary>What the pictures may take up on the disk, and how many can hang in view at once.</summary>
    internal const long MostFolderBytes = 16L * 1024 * 1024;
    internal const int MostShown = 24;

    private const float GiveUpAfter = 30f;
    private static readonly int[] Qualities = { 75, 60, 45, 30 };

    /// <summary>Asks the game for one of your screenshots and takes a small copy of it.</summary>
    private sealed class Copy : IScreenshotClient
    {
        public string File;
        public Action<string> Done;
        public float Since;
        public byte[] Pixels;
        public int Width, Height;
        public bool BlueFirst, Failed, Packing;

        // The game calls this in the middle of its own loading, so nothing may get out of here.
        void IScreenshotClient.OnDone(string fileName, Texture2D texture)
        {
            ScreenshotManager.RemoveRequest(fileName, this);
            try
            {
                if (texture)
                {
                    Shrink(this, texture);
                }
                else
                {
                    Failed = true;
                }
            }
            catch (Exception e)
            {
                Failed = true;
                Plugin.LogOnce("photo-copy", $"Couldn't make a copy of a picture: {PeerMail.Safe(e)}");
            }
        }

        void IScreenshotClient.OnRemoved(string fileName) => Failed = true;

        void IScreenshotClient.OnProgress(string fileName, float progress)
        {
        }
    }

    private static readonly Dictionary<string, Texture2D> Textures = new();
    private static readonly List<string> Unused = new();
    private static JpegReader _reader = new();
    private static HashSet<string> _stored; // Null until the folder was looked at.
    private static Copy _copy;
    private static bool _busy;
    private static volatile Action _finished;
    private static int _session;

    private static string Folder => Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-pictures");

    // ---------- One thing at a time, on another thread ----------

    /// <summary>Whether the other thread has nothing to do. Ask before each of the calls below that need it.</summary>
    public static bool IsFree => !_busy;

    /// <summary>
    /// Runs a job on another thread. What the job returns runs on the game's own thread, in the next Tick, unless the
    /// session is over by then.
    /// </summary>
    private static void Work(Func<Action> job, Action failed = null)
    {
        _busy = true;
        int session = _session;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Action then;
            try
            {
                then = job();
            }
            catch (Exception e)
            {
                string why = PeerMail.Safe(e);
                then = () =>
                {
                    Plugin.LogOnce("photo-work", $"Something went wrong with a picture in a frame: {why}");
                    failed?.Invoke();
                };
            }
            _finished = () =>
            {
                if (session == _session)
                {
                    then();
                }
            };
        });
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        Action finished = _finished;
        if (finished != null)
        {
            _finished = null;
            _busy = false;
            finished();
        }
        if (_copy == null)
        {
            return;
        }
        if (_copy.Pixels != null && IsFree)
        {
            Develop(_copy);
        }
        else if (_copy.Failed || (!_copy.Packing && Time.unscaledTime - _copy.Since > GiveUpAfter))
        {
            End(_copy, null);
        }
    }

    public static void Reset()
    {
        _session++;
        if (_copy != null)
        {
            ScreenshotManager.RemoveRequest(_copy.File, _copy);
            _copy = null;
        }
        foreach (Texture2D texture in Textures.Values)
        {
            UnityEngine.Object.Destroy(texture);
        }
        Textures.Clear();
        _stored = null;
        _reader = new JpegReader(); // Gives its memory back. A job that is still running keeps the old one.
    }

    // ---------- Making one ----------

    public static bool IsMaking => _copy != null;

    /// <summary>
    /// Makes a copy of one of your screenshots and keeps it. done gets the copy's name, or null when it didn't work.
    /// Only while IsMaking is false.
    /// </summary>
    public static void Make(string file, Action<string> done)
    {
        _copy = new Copy { File = file, Done = done, Since = Time.unscaledTime };
        ScreenshotManager.AddRequest(file, _copy);
    }

    private static void End(Copy copy, string name)
    {
        if (_copy != copy)
        {
            return;
        }
        _copy = null;
        ScreenshotManager.RemoveRequest(copy.File, copy);
        copy.Done(name);
    }

    // Halves it as often as needed. In one go, thin lines would break up into dots.
    private static void Shrink(Copy copy, Texture2D texture)
    {
        Fit(texture.width, texture.height, out copy.Width, out copy.Height);
        RenderTexture before = RenderTexture.active, small = null;
        int width = texture.width, height = texture.height;
        try
        {
            do
            {
                width = Math.Max(copy.Width, width / 2);
                height = Math.Max(copy.Height, height / 2);
                RenderTexture next = RenderTexture.GetTemporary(width, height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(small ? (Texture)small : texture, next);
                if (small)
                {
                    RenderTexture.ReleaseTemporary(small);
                }
                small = next;
            }
            while (width > copy.Width || height > copy.Height);
        }
        finally
        {
            RenderTexture.active = before;
        }
        GraphicsFormat format = small.graphicsFormat;
        copy.BlueFirst = format == GraphicsFormat.B8G8R8A8_SRGB || format == GraphicsFormat.B8G8R8A8_UNorm;
        bool redFirst = format == GraphicsFormat.R8G8B8A8_SRGB || format == GraphicsFormat.R8G8B8A8_UNorm;
        if (!SystemInfo.supportsAsyncGPUReadback || (!copy.BlueFirst && !redFirst))
        {
            RenderTexture.ReleaseTemporary(small);
            copy.Failed = true;
            Plugin.LogOnce("photo-format",
                $"This graphics card can't hand a picture back ({format}), so your friend doesn't see your pictures.");
            return;
        }
        AsyncGPUReadback.Request(small, 0, request =>
        {
            RenderTexture.ReleaseTemporary(small);
            if (request.hasError)
            {
                copy.Failed = true;
            }
            else
            {
                copy.Pixels = request.GetData<byte>().ToArray();
            }
        });
    }

    private static void Develop(Copy copy)
    {
        byte[] pixels = copy.Pixels;
        copy.Pixels = null;
        copy.Packing = true;
        string folder = Folder;
        JpegReader reader = _reader;
        Work(() =>
        {
            byte[] packed = Pack(pixels, copy.Width, copy.Height, copy.BlueFirst), jpeg = null;
            uint width = (uint)copy.Width, height = (uint)copy.Height;
            foreach (int quality in Qualities)
            {
                jpeg = ImageConversion.EncodeArrayToJPG(packed, GraphicsFormat.R8G8B8_SRGB, width, height, width * 3, quality);
                if (jpeg != null && jpeg.Length <= GoodBytes)
                {
                    break;
                }
            }
            // Read back the way a friend's game will, so that nothing is hung up that they then turn down.
            string name = jpeg != null && jpeg.Length <= MostBytes && reader.Read(jpeg, LongestSide) ? NameOf(jpeg) : null;
            if (name == null || !Save(folder, name, jpeg))
            {
                return () => End(copy, null);
            }
            return () =>
            {
                _stored?.Add(name);
                End(copy, name);
            };
        }, failed: () => End(copy, null));
    }

    /// <summary>
    /// The size of the copy: the same shape, no side above LongestSide, and both a multiple of four, so that no row has to
    /// be padded.
    /// </summary>
    internal static void Fit(int width, int height, out int w, out int h)
    {
        float scale = Math.Min(1f, (float)LongestSide / Math.Max(width, height));
        w = Math.Max(4, (int)(width * scale + 0.5f) / 4 * 4);
        h = Math.Max(4, (int)(height * scale + 0.5f) / 4 * 4);
    }

    /// <summary>Leaves out the fourth byte of each pixel, and puts red first.</summary>
    internal static byte[] Pack(byte[] pixels, int width, int height, bool blueFirst)
    {
        int count = width * height, red = blueFirst ? 2 : 0;
        if (pixels.Length < count * 4)
        {
            throw new InvalidDataException();
        }
        var packed = new byte[count * 3];
        for (int i = 0, from = 0, to = 0; i < count; i++, from += 4, to += 3)
        {
            packed[to] = pixels[from + red];
            packed[to + 1] = pixels[from + 1];
            packed[to + 2] = pixels[from + 2 - red];
        }
        return packed;
    }

    // ---------- Showing one ----------

    /// <summary>The picture, ready to be shown, or null when it wasn't loaded.</summary>
    public static Texture2D Get(string name) => Textures.TryGetValue(name, out Texture2D texture) ? texture : null;

    public static bool CanLoad => IsFree && Textures.Count < MostShown;

    /// <summary>Loads a stored picture. Only while CanLoad is true. Get has it a moment later.</summary>
    public static void Load(string name)
    {
        string folder = Folder;
        JpegReader reader = _reader;
        Work(() =>
        {
            byte[] jpeg = Open(folder, name);
            if (jpeg == null || !reader.Read(jpeg, LongestSide))
            {
                File.Delete(PathOf(folder, name)); // Damaged. Now it can be asked for again.
                return () => _stored?.Remove(name);
            }
            return () => Textures[name] = Print(reader);
        }, failed: () => _stored?.Remove(name)); // Or it would be tried again every second, and the others never.
    }

    // The bytes are ready for the graphics card, with all the smaller sizes, so this only copies them.
    private static Texture2D Print(JpegReader reader)
    {
        var texture = new Texture2D(reader.Width, reader.Height, TextureFormat.RGBA32, true)
        {
            name = "HundoBuddyPicture", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
        };
        texture.LoadRawTextureData(reader.Pixels);
        texture.Apply(false, true);
        return texture;
    }

    /// <summary>Lets go of the pictures that aren't in this list.</summary>
    public static void Keep(HashSet<string> shown)
    {
        Unused.Clear();
        foreach (string name in Textures.Keys)
        {
            if (!shown.Contains(name))
            {
                Unused.Add(name);
            }
        }
        foreach (string name in Unused)
        {
            UnityEngine.Object.Destroy(Textures[name]);
            Textures.Remove(name);
        }
    }

    // ---------- To and from a friend ----------

    /// <summary>Reads a stored picture as text for a mail. done isn't called when it can't be read. Only while IsFree.</summary>
    public static void ReadForMail(string name, Action<string> done)
    {
        string folder = Folder;
        Work(() =>
        {
            byte[] jpeg = Open(folder, name);
            if (jpeg == null)
            {
                return () => _stored?.Remove(name);
            }
            string text = Convert.ToBase64String(jpeg);
            return () => done(text);
        });
    }

    /// <summary>
    /// Keeps a picture that came by mail, if it is one of the wanted ones and really a picture. Its name comes from what
    /// is in it, never from the sender. stored is called when it was kept. Only while IsFree.
    /// </summary>
    public static void Accept(string text, HashSet<string> wanted, Action stored)
    {
        string folder = Folder;
        JpegReader reader = _reader;
        Work(() =>
        {
            byte[] jpeg = FromMail(text);
            string name = jpeg == null ? null : NameOf(jpeg);
            if (name != null && !wanted.Contains(name))
            {
                return () => { }; // For a third player, or it was taken down in the meantime.
            }
            if (name == null || !reader.Read(jpeg, LongestSide) || !Save(folder, name, jpeg))
            {
                return () => Plugin.LogOnce("photo-refused",
                    "A picture from another player wasn't used: it is damaged, too large, or there are too many.");
            }
            return () =>
            {
                _stored?.Add(name);
                stored();
            };
        });
    }

    /// <summary>The bytes of a picture from a mail, or null when it is too large or no text of that kind.</summary>
    internal static byte[] FromMail(string text)
    {
        if (text.Length == 0 || text.Length > (MostBytes + 2) / 3 * 4)
        {
            return null;
        }
        try
        {
            byte[] jpeg = Convert.FromBase64String(text);
            return jpeg.Length <= MostBytes ? jpeg : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // ---------- The folder ----------

    /// <summary>Whether the folder was looked at in this session.</summary>
    public static bool IsReady => _stored != null;

    public static bool IsStored(string name) => _stored != null && _stored.Contains(name);

    /// <summary>Looks what is there, and deletes the pictures that hang nowhere any more. Only while IsFree.</summary>
    public static void Tidy(HashSet<string> hanging)
    {
        string folder = Folder;
        Work(() =>
        {
            HashSet<string> left = Tidy(folder, hanging);
            return () => _stored = left;
        }, failed: () => _stored ??= new HashSet<string>());
    }

    /// <summary>Only touches files that are named as Save names them. Returns the names of those that are left.</summary>
    internal static HashSet<string> Tidy(string folder, HashSet<string> hanging)
    {
        var left = new HashSet<string>();
        if (!Directory.Exists(folder))
        {
            return left;
        }
        foreach (string path in Directory.GetFiles(folder))
        {
            string file = Path.GetFileName(path);
            string name = file.Length > WallBook.NameLength ? file.Substring(0, WallBook.NameLength) : "";
            bool half = file == name + Extension + Fresh;
            if (!WallBook.IsPicture(name) || (file != name + Extension && !half))
            {
                continue;
            }
            if (half || !hanging.Contains(name))
            {
                File.Delete(path);
            }
            else
            {
                left.Add(name);
            }
        }
        return left;
    }

    private const string Extension = ".jpg", Fresh = ".new";

    private static string PathOf(string folder, string name)
    {
        if (!WallBook.IsPicture(name))
        {
            throw new ArgumentException("Not a picture's name.");
        }
        return Path.Combine(folder, name + Extension);
    }

    /// <summary>What the picture is called: the first 8 bytes of the SHA-256 sum of its file.</summary>
    internal static string NameOf(byte[] jpeg)
    {
        using SHA256 sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(jpeg), 0, WallBook.NameLength / 2).Replace("-", "").ToLowerInvariant();
    }

    /// <summary>The stored picture. Null when it isn't there, or isn't the one it was when it was stored.</summary>
    internal static byte[] Open(string folder, string name)
    {
        var file = new FileInfo(PathOf(folder, name));
        if (!file.Exists || file.Length > MostBytes)
        {
            return null;
        }
        byte[] jpeg = File.ReadAllBytes(file.FullName);
        return NameOf(jpeg) == name ? jpeg : null;
    }

    /// <summary>Writes a second file first and then renames it, so there is never half a picture. False when there is no room.</summary>
    internal static bool Save(string folder, string name, byte[] jpeg)
    {
        string path = PathOf(folder, name), fresh = path + Fresh;
        Directory.CreateDirectory(folder);
        if (Open(folder, name) != null)
        {
            return true;
        }
        File.Delete(path);
        FileInfo[] files = new DirectoryInfo(folder).GetFiles();
        long bytes = jpeg.Length;
        foreach (FileInfo file in files)
        {
            bytes += file.Length;
        }
        if (files.Length >= WallBook.Most || bytes > MostFolderBytes)
        {
            return false;
        }
        File.WriteAllBytes(fresh, jpeg);
        File.Move(fresh, path);
        return true;
    }
}
