using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FMOD;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The speaker of the ship's radio: one stream of FMOD's, the sound library the game uses.
///
/// The game's music events can't be placed in a room and don't start where they are told to: they are flat, and most pick
/// their parts by chance. So this plays the recordings themselves, straight out of the game's files. How loud and how
/// dull it is where you are is worked out by RadioRules, because FMOD knows nothing of bulkheads. FMOD only makes it come
/// from a direction. It must not change the pitch when the ship moves, or two games would drift apart.
/// </summary>
internal static class RadioSpeaker
{
    private const float SettleTime = 0.35f;                       // Seconds until a change of place is heard in full.
    private const float CheckEvery = 1f, FirstCheck = 0.5f;       // Is it still where it should be?
    private const float SilentFor = 4f;                           // Then the file is closed.
    private const float LoadTime = 10f;                           // Longer than this and it is given up.
    private const float CloseAfter = 0.1f, CloseBy = 5f;          // When a file is closed at the earliest, and at the latest.

    // Not constants, so they can be tried out while the game runs.
    private static float _direction = 0.7f, _width = 70f; // How much it comes from one side, and how wide it is, in degrees.

    /// <summary>What it is doing with the piece it was told to play.</summary>
    internal enum Doing { Nothing, Loading, Playing, Ended, Broken }

    /// <summary>A file that is done with, and the sound in it that was played, which can be the file itself.</summary>
    private struct Old
    {
        public Sound File, Sound;
        public float Since;
    }

    private static readonly List<Old> Closing = new();
    private static Sound _file, _sound; // A piece of the game's is a sound within a file.
    private static ChannelGroup _group;
    private static DSP _dull;
    private static Channel _channel;
    private static Func<float> _master;
    private static bool _hasFile, _hasSound, _hasGroup, _resolved;
    private static int _index;
    private static long _key = -1, _start;
    private static float _loud, _clear, _own, _checkAt, _loadBy, _silentSince;
    private static double _ahead; // See RadioRules.Ahead. Stays from one piece to the next, because the disk does.
    private static bool _moved;   // It was put in its place since it was last found to be right.

    public static Doing State { get; private set; }

    /// <summary>Thousandths of a second, once it is loaded. 0 before.</summary>
    public static uint Length { get; private set; }

    /// <summary>How loud you hear it now, before your own volume.</summary>
    public static float Loud => State == Doing.Playing ? _loud : 0f;

    // ---------- What it plays ----------

    /// <summary>One of the game's pieces.</summary>
    /// <param name="key">A number of its own, 0 or more.</param>
    /// <param name="start">When the radio was set. Told the same key and start again, it just goes on.</param>
    public static void Load(long key, long start, RadioFiles.Place place) => Load(key, start, place.Path, place.Offset, place.Index);

    /// <summary>One of your own files.</summary>
    public static void Load(long key, long start, RadioFiles.Own file) => Load(key, start, file.Path, 0, -1);

    private static void Load(long key, long start, string path, uint offset, int index)
    {
        if (key == _key && start == _start)
        {
            return;
        }
        Stop();
        _key = key;
        _start = start;
        _index = index;
        State = Doing.Loading;
        _loadBy = Time.unscaledTime + LoadTime;
        var more = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), fileoffset = offset };
        // Not blocking: FMOD opens the file on its own thread. The game has the same file open, which it doesn't mind.
        MODE mode = MODE.CREATESTREAM | MODE._3D | MODE._3D_LINEARROLLOFF | MODE.NONBLOCKING | MODE.LOOP_OFF;
        if (index >= 0)
        {
            more.initialsubsound = index;
        }
        else
        {
            mode |= MODE.ACCURATETIME; // Or the place in an mp3 file is only a guess.
        }
        if (!Good(RuntimeManager.CoreSystem.createSound(path, mode, ref more, out _file)))
        {
            State = Doing.Broken;
            return;
        }
        _hasFile = true;
    }

    /// <summary>Called every frame.</summary>
    /// <param name="wanted">Where in the piece it has to be, in seconds. Below 0 it hasn't begun yet.</param>
    /// <param name="from">Where the speaker is, in the world.</param>
    /// <param name="loud">0 to 1, how loud it is here.</param>
    /// <param name="clear">The highest frequency that gets here.</param>
    /// <param name="own">Your own volume, 0 to 1.</param>
    public static void Tick(double wanted, Vector3 from, float loud, float clear, float own)
    {
        float now = Time.unscaledTime;
        if (State == Doing.Loading)
        {
            Open(wanted, now);
        }
        if (State != Doing.Playing)
        {
            return;
        }
        // An alarm or a door: the change is quick, but never a click. The frequency goes in octaves, as ears do.
        float share = 1f - Mathf.Exp(-Time.unscaledDeltaTime / SettleTime);
        _loud = Mathf.Lerp(_loud, loud, share);
        _clear = Mathf.Exp(Mathf.Lerp(Mathf.Log(_clear), Mathf.Log(Mathf.Clamp(clear, 100f, RadioRules.Clear)), share));
        if (_channel.isPlaying(out bool plays) != RESULT.OK || !plays)
        {
            State = Doing.Ended;
            return;
        }
        VECTOR place = from.ToFMODVector(), still = default;
        _channel.set3DAttributes(ref place, ref still);
        _own = own * own; // So that each step sounds like the same step.
        _channel.setVolume(_loud * _own * Master());
        _dull.setParameterFloat((int)DSP_LOWPASS_SIMPLE.CUTOFF, _clear);
        if (now >= _checkAt)
        {
            _checkAt = now + CheckEvery;
            if (_channel.getPosition(out uint heard, TIMEUNIT.MS) != RESULT.OK || !RadioRules.IsOff(wanted, heard * 0.001))
            {
                _moved = false;
                return;
            }
            // The game stood still, the clock was put right, or it took too long to get to the right place.
            _ahead = _moved ? RadioRules.Ahead(_ahead, wanted - heard * 0.001) : _ahead;
            _moved = true;
            _channel.setPosition(Place(wanted + _ahead), TIMEUNIT.MS);
        }
    }

    /// <summary>Nobody hears it: too far away, or the ship has no power. After a few seconds the file is closed.</summary>
    public static void Silence()
    {
        if (State == Doing.Nothing)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (_silentSince <= 0f)
        {
            _silentSince = now;
        }
        if (State == Doing.Playing)
        {
            _loud = Mathf.Lerp(_loud, 0f, 1f - Mathf.Exp(-Time.unscaledDeltaTime / SettleTime));
            _channel.setVolume(_loud * _own * Master());
        }
        if (now - _silentSince > SilentFor)
        {
            Stop();
        }
    }

    /// <summary>Somebody hears it again.</summary>
    public static void Wake() => _silentSince = 0f;

    private static void Open(double wanted, float now)
    {
        if (!Ready(_file, out bool failed))
        {
            State = failed || now > _loadBy ? Doing.Broken : State;
            return;
        }
        if (!_hasSound)
        {
            _sound = _file;
            if (_index >= 0 && !Good(_file.getSubSound(_index, out _sound)))
            {
                State = Doing.Broken;
                return;
            }
            _hasSound = true;
        }
        if (!Ready(_sound, out failed))
        {
            State = failed || now > _loadBy ? Doing.Broken : State;
            return;
        }
        if (wanted < 0)
        {
            return; // Everything is ready. It begins in a moment, for everybody at once.
        }
        FMOD.System system = RuntimeManager.CoreSystem;
        if (!Good(_sound.getLength(out uint length, TIMEUNIT.MS)))
        {
            State = Doing.Broken;
            return;
        }
        Length = length;
        if (wanted * 1000 >= length)
        {
            State = Doing.Ended; // You come too late for this one.
            return;
        }
        if (!MakeGroup(system) || !Good(system.playSound(_sound, _group, true, out _channel)))
        {
            State = Doing.Broken;
            return;
        }
        _channel.set3DMinMaxDistance(1000f, 10000f); // Never quieter by itself.
        _channel.set3DLevel(_direction);
        _channel.set3DSpread(_width);
        _channel.set3DDopplerLevel(0f);
        _channel.setVolume(0f);
        _channel.setPriority(10); // A crowd of fish doesn't push it out.
        _loud = 0f;
        _clear = RadioRules.Clear;
        _moved = wanted > 0.12;
        _channel.setPosition(Place(_moved ? wanted + _ahead : wanted), TIMEUNIT.MS);
        _channel.setPaused(false);
        _checkAt = now + FirstCheck;
        State = Doing.Playing;
    }

    private static uint Place(double wanted) => (uint)Math.Min(Math.Max(0, wanted * 1000), Math.Max(0, Length - 50.0));

    private static bool Ready(Sound sound, out bool failed)
    {
        RESULT result = sound.getOpenState(out OPENSTATE state, out _, out _, out _);
        failed = state == OPENSTATE.ERROR || (result != RESULT.OK && result != RESULT.ERR_NOTREADY);
        return !failed && state is OPENSTATE.READY or OPENSTATE.PLAYING;
    }

    /// <summary>A place of its own in FMOD's mixer, next to the game's sounds, with a filter that makes it dull.</summary>
    private static bool MakeGroup(FMOD.System system)
    {
        if (_hasGroup && _group.getVolume(out _) == RESULT.OK) // Not after the sound device was changed.
        {
            return true;
        }
        if (!Good(system.createChannelGroup("HundoBuddy radio", out _group))
            || !Good(system.createDSPByType(DSP_TYPE.LOWPASS_SIMPLE, out _dull)) || !Good(_group.addDSP(CHANNELCONTROL_DSP_INDEX.TAIL, _dull)))
        {
            return false;
        }
        return _hasGroup = true;
    }

    /// <summary>The game's main volume. This stream doesn't go through the game's mixer, which would see to that.</summary>
    private static float Master()
    {
        if (!_resolved)
        {
            _resolved = true;
            ResolveMaster();
        }
        return _master?.Invoke() ?? 1f;
    }

    internal static bool ResolveMaster()
    {
        var get = AccessTools.Method(AccessTools.TypeByName("SoundSystem"), "GetMasterVolume");
        _master = get?.ReturnType == typeof(float) ? (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), get) : null;
        return _master != null;
    }

    /// <summary>
    /// Closes the files that are done with. Called every frame. FMOD makes the whole game wait, some 15 milliseconds, when it
    /// is told to close a file that is still being opened or was stopped only just now. In a headset you see that. A moment
    /// later it takes no time at all.
    /// </summary>
    public static void CloseOld()
    {
        for (int i = Closing.Count - 1; i >= 0; i--)
        {
            float waited = Time.unscaledTime - Closing[i].Since;
            if (waited > CloseBy || (waited > CloseAfter && !IsAtWork(Closing[i].File) && !IsAtWork(Closing[i].Sound)))
            {
                Closing[i].File.release(); // And with it the sound in it.
                Closing.RemoveAt(i);
            }
        }
    }

    /// <summary>Whether FMOD still reads this file. One that was stopped goes on saying that it plays, so that isn't asked.</summary>
    private static bool IsAtWork(Sound sound) =>
        sound.getOpenState(out OPENSTATE state, out _, out _, out _) is RESULT.OK or RESULT.ERR_NOTREADY
        && state is OPENSTATE.LOADING or OPENSTATE.CONNECTING or OPENSTATE.BUFFERING or OPENSTATE.SEEKING or OPENSTATE.SETPOSITION;

    /// <summary>Stops, and has the file closed as soon as that is possible without a wait.</summary>
    public static void Stop()
    {
        if (State == Doing.Playing)
        {
            _channel.stop();
        }
        if (_hasFile)
        {
            Closing.Add(new Old { File = _file, Sound = _hasSound ? _sound : _file, Since = Time.unscaledTime });
        }
        _hasFile = _hasSound = false;
        _key = -1;
        _silentSince = 0f;
        Length = 0;
        State = Doing.Nothing;
    }

    private static bool Good(RESULT result)
    {
        if (result != RESULT.OK)
        {
            Plugin.LogOnce("radio-" + result, $"FMOD can't play something on the ship's radio: {result}.");
        }
        return result == RESULT.OK;
    }
}
