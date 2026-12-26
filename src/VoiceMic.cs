using System;
using System.Runtime.InteropServices;
using System.Threading;
using FMOD;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The microphone, through the game's own sound engine. It is only open while VoiceChat wants it to be, and what it
/// hears stays in one second of memory that is written over again and again. Nothing is ever kept.
///
/// Opening a microphone can take a tenth of a second, which would be a stutter in a headset, so that happens beside
/// the game. The sound engine allows that. Everything else is done by the game itself.
/// </summary>
internal static class VoiceMic
{
    private const float TryAgainAfter = 5f;
    private const float DeadAfter = 4f;

    private static readonly object Gate = new();
    private static volatile bool _wanted, _working, _ready, _broken;

    // Only touched inside the gate.
    private static FMOD.System _engine;
    private static Sound _sound;
    private static int _driver = -1, _channels, _length;
    private static uint _read;
    private static short[] _raw = new short[0];

    private static float _tryAgainAt, _openFor;
    private static string _part;

    /// <summary>Whether it hears you. Also true while it is being opened or closed.</summary>
    public static bool Open => _ready || _working;

    /// <summary>Samples a second. Only good while it is open.</summary>
    public static int Rate { get; private set; }

    /// <summary>What Windows calls it. May have a person's name in it, so it is never logged.</summary>
    public static string Name { get; private set; }

    /// <summary>It has been open for a while and never gave anything but zeros.</summary>
    public static bool Dead { get; private set; }

    /// <summary>There is none, or it can't be opened. It is tried again now and then.</summary>
    public static bool Missing { get; private set; }

    /// <summary>Called every frame.</summary>
    /// <param name="part">Part of the name of the one to use, or empty for the one Windows uses.</param>
    public static void Want(bool open, string part)
    {
        if (_broken)
        {
            _broken = false;
            Missing = true;
            _tryAgainAt = Time.unscaledTime + TryAgainAfter;
        }
        _part = part;
        _wanted = open && Time.unscaledTime >= _tryAgainAt;
        if (_working || _wanted == _ready)
        {
            return;
        }
        if (_wanted)
        {
            _engine = FMODUnity.RuntimeManager.CoreSystem;
            _openFor = 0f;
            Dead = false;
        }
        _working = true;
        ThreadPool.QueueUserWorkItem(_ => Change());
    }

    /// <summary>What it has heard since the last time, from -1 to 1 and with both sides mixed. Gives how many samples.</summary>
    public static int Read(float[] into)
    {
        if (!_wanted || !_ready)
        {
            return 0;
        }
        lock (Gate)
        {
            if (!_ready)
            {
                return 0;
            }
            RESULT result = _engine.getRecordPosition(_driver, out uint now);
            if (result != RESULT.OK)
            {
                _ready = false; // Pulled out. Closed and tried again in a moment.
                CloseIt();
                _broken = true;
                return 0;
            }
            int count = Math.Min((int)((now + _length - _read) % _length), into.Length);
            int each = 2 * _channels;
            if (count == 0 || _sound.@lock((uint)(_read * each), (uint)(count * each), out IntPtr one, out IntPtr two, out uint oneLong, out uint twoLong) != RESULT.OK)
            {
                return 0;
            }
            Marshal.Copy(one, _raw, 0, (int)oneLong / 2);
            if (twoLong > 0)
            {
                Marshal.Copy(two, _raw, (int)oneLong / 2, (int)twoLong / 2);
            }
            _sound.unlock(one, two, oneLong, twoLong);
            _read = (uint)((_read + count) % _length);
            bool sound = Mix(_raw, count, _channels, into);
            Missing = false;
            NoticeSilence(sound, (float)count / Rate);
            return count;
        }
    }

    /// <summary>Mixes the channels into one. False when there was nothing but zeros.</summary>
    internal static bool Mix(short[] raw, int count, int channels, float[] into)
    {
        bool sound = false;
        for (int i = 0; i < count; i++)
        {
            int sum = 0;
            for (int c = 0; c < channels; c++)
            {
                int x = raw[i * channels + c];
                sound |= x != 0;
                sum += x;
            }
            into[i] = sum / (32768f * channels);
        }
        return sound;
    }

    private static void NoticeSilence(bool sound, float seconds)
    {
        if (sound)
        {
            _openFor = float.NegativeInfinity;
            Dead = false;
        }
        else
        {
            _openFor += seconds;
            Dead = _openFor > DeadAfter;
        }
    }

    // ---------- Beside the game ----------

    private static void Change()
    {
        try
        {
            lock (Gate)
            {
                if (_wanted && !_ready)
                {
                    _ready = OpenIt();
                    _broken = !_ready;
                }
                else if (!_wanted && _ready)
                {
                    _ready = false;
                    CloseIt();
                }
            }
        }
        catch (Exception)
        {
            _ready = false;
            _broken = true;
        }
        finally
        {
            _working = false;
        }
        // Not wanted any more while it was being opened, perhaps because the session ended. Then nobody asks again.
        if (!_wanted && _ready)
        {
            _working = true;
            Change();
        }
    }

    private static bool OpenIt()
    {
        if (_engine.getRecordNumDrivers(out int all, out _) != RESULT.OK)
        {
            return false;
        }
        _driver = -1;
        for (int i = 0; i < all; i++)
        {
            if (_engine.getRecordDriverInfo(i, out string name, 256, out _, out int rate, out _, out int channels, out DRIVER_STATE state) != RESULT.OK
                || !CanUse(name, (state & DRIVER_STATE.CONNECTED) != 0, (state & DRIVER_STATE.DEFAULT) != 0, _part))
            {
                continue;
            }
            _driver = i;
            _channels = Math.Max(1, channels);
            Name = name;
            Rate = rate;
            break;
        }
        if (_driver < 0 || Rate < 8000)
        {
            return false;
        }
        _length = Rate;
        _raw = new short[_length * _channels];
        var like = new CREATESOUNDEXINFO
        {
            cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),
            numchannels = _channels,
            defaultfrequency = Rate,
            format = SOUND_FORMAT.PCM16,
            length = (uint)(_length * _channels * 2),
        };
        if (_engine.createSound(IntPtr.Zero, MODE.LOOP_NORMAL | MODE.OPENUSER | MODE._2D, ref like, out _sound) != RESULT.OK)
        {
            return false;
        }
        _read = 0;
        if (_engine.recordStart(_driver, _sound, true) == RESULT.OK)
        {
            return true;
        }
        _sound.release();
        return false;
    }

    private static void CloseIt()
    {
        _engine.recordStop(_driver);
        _sound.release();
        Array.Clear(_raw, 0, _raw.Length);
    }

    /// <summary>
    /// The engine also offers whatever your loudspeakers play as if it were a microphone. That must never be sent.
    /// </summary>
    internal static bool CanUse(string name, bool connected, bool usual, string part)
    {
        if (!connected || name.IndexOf("[loopback]", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }
        return string.IsNullOrEmpty(part) ? usual : name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
