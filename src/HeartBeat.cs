using System;
using System.Runtime.InteropServices;
using FMOD;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A slow heartbeat, heard and felt in both hands. The game has no such sound, so this one is worked out here: two soft
/// thumps, each a deep tone that dies away.
///
/// It is played past the game's own sound events, so it has to follow the volume in the options by itself.
/// </summary>
internal static class HeartBeat
{
    internal const int Rate = 22050;
    private const float Second = 0.26f; // Seconds from the first thump to the second.
    private const float Lasts = 0.62f;

    private static readonly HookGuard Guard = new("the sound of a heartbeat");

    // Not constants, so they can be tried out while the game runs.
    private static float _loud = 0.8f, _felt = 0.5f;

    private static Sound _sound;
    private static bool _made;
    private static Func<float> _volume; // From the game's options. It keeps that to itself.
    private static float _next;

    /// <summary>Called every frame while the heart should be heard.</summary>
    /// <param name="perMinute">How fast it beats.</param>
    public static void Tick(float now, float perMinute)
    {
        if (now < _next)
        {
            return;
        }
        _next = now + 60f / Mathf.Max(perMinute, 10f);
        Haptics.Buzz(Haptics.Hand.Both, 0.1f, 35f, _felt);
        Haptics.Buzz(Haptics.Hand.Both, 0.12f, 30f, 0.6f * _felt, Second);
        if (!Guard.On)
        {
            return;
        }
        try
        {
            Play();
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Reset() => _next = 0f;

    private static void Play()
    {
        FMOD.System system = RuntimeManager.CoreSystem;
        if (!_made)
        {
            _volume = AccessTools.MethodDelegate<Func<float>>(AccessTools.Method(AccessTools.TypeByName("SoundSystem"), "GetMasterVolume"));
            byte[] samples = Samples();
            var about = new CREATESOUNDEXINFO
            {
                cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),
                length = (uint)samples.Length,
                numchannels = 1,
                defaultfrequency = Rate,
                format = SOUND_FORMAT.PCM16,
            };
            Check(system.createSound(samples, MODE.OPENMEMORY | MODE.OPENRAW | MODE.CREATESAMPLE | MODE._2D | MODE.LOOP_OFF, ref about, out _sound));
            _made = true;
        }
        Check(system.getMasterChannelGroup(out ChannelGroup everything));
        Check(system.playSound(_sound, everything, true, out Channel channel));
        Check(channel.setVolume(_loud * _volume()));
        Check(channel.setPaused(false));
    }

    private static void Check(RESULT result)
    {
        if (result != RESULT.OK)
        {
            throw new InvalidOperationException($"FMOD says {result}.");
        }
    }

    /// <summary>Both thumps, as 16 bit numbers for one ear.</summary>
    internal static byte[] Samples()
    {
        var samples = new byte[2 * (int)(Lasts * Rate)];
        for (int i = 0; i < samples.Length / 2; i++)
        {
            float time = (float)i / Rate;
            var value = (short)(short.MaxValue * Mathf.Clamp(Thump(time, 48f, 0.62f) + Thump(time - Second, 58f, 0.42f), -1f, 1f));
            samples[2 * i] = (byte)value;
            samples[2 * i + 1] = (byte)(value >> 8);
        }
        return samples;
    }

    /// <summary>One thump, which begins at 0 without a click.</summary>
    private static float Thump(float time, float hertz, float loud)
    {
        if (time <= 0f)
        {
            return 0f;
        }
        float swell = Mathf.Clamp01(time / 0.012f), fade = Mathf.Exp(-time / 0.055f);
        return loud * swell * fade * Mathf.Sin(2f * Mathf.PI * hertz * time);
    }
}
