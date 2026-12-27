using System;
using System.Reflection;
using System.Runtime.InteropServices;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using HarmonyLib;

namespace HundoBuddy.Art;

/// <summary>
/// The place in the game's own mixer for the sounds that HundoBuddy brings along. The game's volumes and its pause count
/// for them there.
///
/// It is the group of the game's own clicks. The one above it, for everything that falls silent in the pause menu, was
/// used first: that one follows the volume for all, but not the one for effects, so the table tennis could still be heard
/// with that at 0. Measured with the game's own sound files: nothing is filtered here, and its clock runs like the others.
///
/// A group only exists while the game needs it, unless it is locked, and it can be locked only once. So everybody asks
/// here, and nobody unlocks it.
/// </summary>
internal static class EffectsGroup
{
    private const string Clicks = "bus:/master/SFX_for_pause/interface_no_pda_pause";

    private static Func<float> _everything, _effects;
    private static ChannelGroup _group;
    private static bool _isOutside;

    /// <summary>How loud the game's settings make a sound that had to go around them. 1 when the group does that.</summary>
    public static float Loudness => _isOutside && _everything != null && _effects != null ? _everything() * _effects() : 1f;

    /// <summary>Its clock, in samples of the mixer. False when it isn't there: then it is looked for again.</summary>
    public static bool TryClock(out ulong clock)
    {
        if (_group.getDSPClock(out clock, out _) == RESULT.OK)
        {
            return true;
        }
        Find(); // It was made anew.
        return false;
    }

    private static void Find()
    {
        try
        {
            Bus bus = RuntimeManager.GetBus(Clicks);
            if (bus.lockChannelGroup() is RESULT.OK or RESULT.ERR_ALREADY_LOCKED)
            {
                RuntimeManager.StudioSystem.flushCommands();
                if (bus.getChannelGroup(out _group) == RESULT.OK && _group.hasHandle())
                {
                    _isOutside = false;
                    return;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("effects-group", $"The game's own mixer isn't as expected. HundoBuddy's sounds go around it. {e.Message}");
        }
        Resolve();
        _isOutside = true;
        Check(RuntimeManager.CoreSystem.getMasterChannelGroup(out _group));
    }

    /// <summary>The game's two volumes, for the case that its mixer has changed. The class isn't public.</summary>
    internal static bool Resolve()
    {
        Type settings = AccessTools.TypeByName("SoundSystem");
        _everything ??= Get(settings, "GetMasterVolume");
        _effects ??= Get(settings, "GetAmbientVolume");
        return _everything != null && _effects != null;
    }

    private static Func<float> Get(Type settings, string name)
    {
        MethodInfo method = settings?.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        return method == null ? null : (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), method, false);
    }

    /// <summary>Gives samples to FMOD, which keeps a copy. They are placed from your head, not in the world.</summary>
    /// <param name="samples">One ear, 16 bits.</param>
    /// <param name="near">Metres. Up to here it isn't quieter.</param>
    public static Sound Hand(FMOD.System system, byte[] samples, int rate, float near, float far, bool loops = false)
    {
        var about = new CREATESOUNDEXINFO
        {
            cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)samples.Length, numchannels = 1,
            defaultfrequency = rate, format = SOUND_FORMAT.PCM16,
        };
        Check(system.createSound(samples, MODE.OPENMEMORY | MODE.OPENRAW | MODE.CREATESAMPLE | MODE._3D | MODE._3D_HEADRELATIVE
            | MODE._3D_INVERSETAPEREDROLLOFF | (loops ? MODE.LOOP_NORMAL : MODE.LOOP_OFF), ref about, out Sound sound));
        Check(sound.set3DMinMaxDistance(near, far));
        return sound;
    }

    /// <summary>
    /// Begins a sound, still paused, so that it can be given its place first. False when it can't, or when nobody would
    /// hear it: with the volume at 0 a sound stands still at its beginning, and all that had gathered came out in one bang
    /// when the volume was turned up again.
    /// </summary>
    public static bool TryBegin(Sound sound, out Channel channel)
    {
        channel = default;
        if (!_group.hasHandle() || _group.getAudibility(out float heard) != RESULT.OK)
        {
            Find();
            Check(_group.getAudibility(out heard));
        }
        return heard * Loudness > 0f && RuntimeManager.CoreSystem.playSound(sound, _group, true, out channel) == RESULT.OK;
    }

    /// <summary>From numbers between -1 and 1 to 16 bits.</summary>
    public static byte[] Packed(float[] samples)
    {
        var packed = new byte[2 * samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Round(short.MaxValue * Math.Max(-1f, Math.Min(1f, samples[i])));
            packed[2 * i] = (byte)value;
            packed[2 * i + 1] = (byte)(value >> 8);
        }
        return packed;
    }

    public static void Check(RESULT result)
    {
        if (result != RESULT.OK)
        {
            throw new InvalidOperationException($"FMOD says {result}.");
        }
    }
}
