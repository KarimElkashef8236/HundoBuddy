using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Picture frames keep your picture after you join again.
///
/// The game saves which screenshot hangs in a frame, Nitrox doesn't, so every frame was empty after joining. HundoBuddy
/// remembers the file names on your PC. The screenshots themselves were always kept. PhotoWall shows your friend a copy.
/// </summary>
internal static class PictureFrames
{
    private static readonly List<PictureFrame> Empty = new();
    private static bool _restoring;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "PictureFrame", "OnEnable", typeof(PictureFrames), postfix: nameof(OnEnable_Postfix));
        Hooks.Add(Hooks.Game, "PictureFrame", "SelectImage", typeof(PictureFrames), postfix: nameof(SelectImage_Postfix));
    }

    // Postfix on PictureFrame.OnEnable: a finished frame is in the world.
    public static void OnEnable_Postfix(PictureFrame __instance)
    {
        if (string.IsNullOrEmpty(__instance.fileName) && !Empty.Contains(__instance))
        {
            Empty.Add(__instance);
        }
        PhotoWall.Appeared(__instance);
    }

    // Postfix on PictureFrame.SelectImage(image), which the gallery calls with the picture you chose.
    public static void SelectImage_Postfix(PictureFrame __instance)
    {
        try
        {
            if (!ShipHome.InSession || string.IsNullOrEmpty(__instance.fileName) || !TryGetId(__instance, out Guid id))
            {
                return;
            }
            if (HomeMemory.Mine.Pictures.Put(id, __instance.fileName))
            {
                HomeMemory.Changed();
            }
            if (!_restoring)
            {
                PhotoWall.YouHung(__instance, id, __instance.fileName);
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("picture-frame", $"Couldn't remember the picture in a frame: {e}");
        }
    }

    /// <summary>Called about once a second in a session.</summary>
    public static void Tick()
    {
        for (int i = Empty.Count - 1; i >= 0; i--)
        {
            PictureFrame frame = Empty[i];
            if (frame && !TryGetId(frame, out _))
            {
                continue; // Nitrox hasn't named it yet.
            }
            Empty.RemoveAt(i);
            if (frame)
            {
                Restore(frame);
            }
        }
    }

    public static void Reset() => Empty.Clear();

    private static void Restore(PictureFrame frame)
    {
        TryGetId(frame, out Guid id);
        string picture = HomeMemory.Mine.Pictures.Get(id);
        // Without the last check, a frame whose screenshot you deleted would ask for it again and again.
        if (picture != null && string.IsNullOrEmpty(frame.fileName) && ScreenshotManager.HasScreenshotForFile(picture))
        {
            _restoring = true;
            try
            {
                frame.SelectImage(picture);
            }
            finally
            {
                _restoring = false;
            }
        }
    }

    internal static bool TryGetId(PictureFrame frame, out Guid id)
    {
        id = default;
        var piece = frame.GetComponentInParent<Constructable>();
        return piece && NitroxBridge.TryGetId(piece.gameObject, out id);
    }
}
