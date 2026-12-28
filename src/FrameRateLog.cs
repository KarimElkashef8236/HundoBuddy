using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// One line in the log for each minute in the world: how fast the pictures came, and what they cost. Until now nobody could
/// say afterwards why an evening wasn't smooth.
///
/// What it measures also decides about the size of the picture (see QuestProfileScale) and about the hint for the headset.
/// Only in VR: on a monitor there is no rate that has to be held.
/// </summary>
internal static class FrameRateLog
{
    private const float LookEvery = 0.1f, HalfMinute = 30f, Minute = 60f; // Seconds.

    private static readonly HookGuard Guard = new("measuring the frame rate");
    private static readonly FrameRateMeter Half = new(320), Whole = new(640);

    private static float _nextLook;
    private static bool _isMeasuring;
    private static uint _droppedAt, _dropped;
    private static int _collectedAt, _cellsAt;

    /// <summary>Called every frame, after the picture's settings were looked after.</summary>
    public static void Tick()
    {
        if (!Guard.On || !XRSettings.enabled)
        {
            return;
        }
        try
        {
            if (!Player.main || WaitScreen.IsWaiting || HeadsetOff.IsAway || QuestProfile.IsMenuOpen())
            {
                _isMeasuring = false; // Then pictures are late for other reasons.
                return;
            }
            Measure();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Clear()
    {
        Half.Clear();
        Whole.Clear();
        _dropped = 0;
        _isMeasuring = false;
        FrameRateHint.Clear();
    }

    /// <summary>What was measured with the other size says nothing about this one.</summary>
    public static void SizeChanged() => Half.Clear();

    private static void Measure()
    {
        if (!_isMeasuring)
        {
            // The time since the last picture isn't one of the world's.
            _isMeasuring = true;
            _droppedAt = FrameRateSense.CountDropped();
            if (Whole.Seconds <= 0f)
            {
                Begin();
            }
            return;
        }
        Half.Frame(Time.unscaledDeltaTime);
        Whole.Frame(Time.unscaledDeltaTime);
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + LookEvery;
            if (FrameRateSense.Look(out FrameTimes times))
            {
                Half.Times(times);
                Whole.Times(times);
            }
            uint dropped = FrameRateSense.CountDropped();
            _dropped += dropped > _droppedAt ? dropped - _droppedAt : 0;
            _droppedAt = dropped;
        }
        if (Half.Seconds >= HalfMinute)
        {
            QuestProfile.HalfMinute(Half.Gpu, Asked() > 0f ? 1000f / Asked() : 0f);
            Half.Clear();
        }
        if (Whole.Seconds >= Minute)
        {
            float scale = XRSettings.eyeTextureResolutionScale;
            Plugin.Log.LogInfo(Line(Whole, Asked(), _dropped, scale, FrameRatePlace.Word(),
                GC.CollectionCount(0) - _collectedAt, QuietCells.Count - _cellsAt));
            FrameRateHint.See(Whole.Rate, Asked(), Whole.Gpu, Whole.Cpu, QuestProfile.Spare());
            Whole.Clear();
            Begin();
        }
    }

    private static void Begin()
    {
        _dropped = 0;
        _collectedAt = GC.CollectionCount(0);
        _cellsAt = QuietCells.Count;
    }

    /// <summary>How many pictures a second the headset asks for, or 0 when it doesn't say.</summary>
    private static float Asked() => XRDevice.refreshRate is >= 30f and <= 500f ? XRDevice.refreshRate : 0f;

    internal static string Line(FrameRateMeter meter, float asked, uint dropped, float scale, string where, int collections, int cells) =>
        string.Format(CultureInfo.InvariantCulture,
            "Pictures: {0:0} of {1:0} a second, graphics card {2:0.0} ms, game {3:0.0} ms, {4} dropped, longest {5:0} ms, size {6:0.00}, {7}. "
            + "Memory cleaned {8} times, {9} pieces of sea put away while loading.",
            meter.Rate, asked, meter.Gpu, meter.Cpu, dropped, meter.Longest * 1000f, scale, where, collections, cells);
}
