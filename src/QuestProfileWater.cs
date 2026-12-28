using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// The water keeps one picture of what lies behind its surface, as large as the eyes' pictures were when it was made. After
/// their size has changed it would stay as it was: too coarse, or larger than it is worth. So it is thrown away, and the
/// game makes a new one of the right size with the next picture.
/// </summary>
internal static class QuestProfileWater
{
    private const int After = 2, AtLatest = 60; // Pictures.

    private static AccessTools.FieldRef<WaterSurface, Camera> _camera;
    private static AccessTools.FieldRef<WaterSurface, CommandBuffer> _orders;
    private static AccessTools.FieldRef<WaterSurface, RenderTexture> _behind;
    private static int _widthBefore, _changedAt, _renewAt;

    /// <summary>Call it just before the size of the eyes' pictures is changed.</summary>
    public static void SizeWillChange()
    {
        _widthBefore = XRSettings.eyeTextureWidth;
        _changedAt = Time.frameCount;
        _renewAt = 0;
    }

    /// <summary>Called every frame. The new size is only there a picture or two after it was asked for.</summary>
    public static void Tick()
    {
        if (_widthBefore != 0 && (XRSettings.eyeTextureWidth != _widthBefore || Time.frameCount - _changedAt > AtLatest))
        {
            _widthBefore = 0;
            _renewAt = Time.frameCount + After;
        }
        if (_renewAt != 0 && Time.frameCount >= _renewAt)
        {
            _renewAt = 0;
            Renew(WaterSurface.Get());
        }
    }

    private static void Renew(WaterSurface water)
    {
        if (!water)
        {
            return;
        }
        _camera ??= AccessTools.FieldRefAccess<WaterSurface, Camera>("sceneCaptureCamera");
        _orders ??= AccessTools.FieldRefAccess<WaterSurface, CommandBuffer>("sceneCaptureCommandBuffer");
        _behind ??= AccessTools.FieldRefAccess<WaterSurface, RenderTexture>("refractionTexture");
        Camera camera = _camera(water);
        if (!camera)
        {
            return; // The next picture makes a new one anyway.
        }
        camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, _orders(water));
        _camera(water) = null;
        RenderTexture old = _behind(water);
        _behind(water) = null;
        if (old)
        {
            old.Release();
            UnityEngine.Object.Destroy(old);
        }
    }
}
