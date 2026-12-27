using System;
using UnityEngine;

namespace HundoBuddy.Tube;

/// <summary>What was copied last on this PC, for "Paste a link". Only read when that is pressed.</summary>
internal static class TubeClipboard
{
    /// <summary>For TubeSet.Paste. Never null, and empty when it isn't text or can't be read.</summary>
    public static string Text
    {
        get
        {
            try
            {
                return GUIUtility.systemCopyBuffer ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}

/// <summary>
/// The picture of YouTube's player as a texture for the screens aboard: whole, with nothing on it or cut out of it. Call
/// Tick every frame. It has its smaller copies, so it doesn't crawl from across the room.
/// </summary>
internal sealed class TubePicture : IDisposable
{
    private readonly TubeSet _set;
    private readonly TubePictureUse _use; // Kept, so that no frame makes garbage.
    private Texture2D _texture;

    /// <summary>Null until there is one. Another one when the size changes, so ask every frame. It is wider than high, 854 by 480.</summary>
    public Texture2D Texture => _texture;

    /// <summary>Counts the pictures.</summary>
    public int Pictures { get; private set; }

    public TubePicture(TubeSet set)
    {
        _set = set;
        _use = Use;
    }

    /// <param name="looks">A screen with it is in view.</param>
    /// <param name="metres">From your eyes to the nearest one.</param>
    public void Tick(bool looks, float metres)
    {
        _set.Player.PictureEvery = TubeRules.PictureEvery(_set.Moves, looks, metres);
        _set.Player.TakePicture(_use);
    }

    private void Use(IntPtr pixels, int count, int width, int height)
    {
        if (!_texture || _texture.width != width || _texture.height != height)
        {
            Dispose();
            _texture = new Texture2D(width, height, TextureFormat.BGRA32, true, false)
            {
                name = "HundoBuddy YouTube", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                hideFlags = HideFlags.HideAndDontSave,
            };
        }
        _texture.LoadRawTextureData(pixels, count);
        _texture.Apply(false);
        Pictures++;
    }

    public void Dispose()
    {
        if (_texture)
        {
            UnityEngine.Object.Destroy(_texture);
            _texture = null;
        }
    }
}
