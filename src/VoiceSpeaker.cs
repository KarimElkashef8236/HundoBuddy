using System;
using System.Runtime.InteropServices;
using FMOD;

namespace HundoBuddy;

/// <summary>
/// Plays one friend's voice through the game's sound engine: a second of sound that goes round and round, which
/// VoiceLine keeps writing a little ahead of.
/// </summary>
internal sealed class VoiceSpeaker
{
    private const int Length = VoiceLine.Slots * VoiceCodec.Samples;
    private const int Piece = VoiceCodec.Samples * 2; // In bytes.
    private const float RestAfter = 1f;
    private const float Quick = 12f; // How fast loudness, side and pitch follow, so that nothing jumps.

    private FMOD.System _engine;
    private Sound _sound;
    private Channel _channel;
    private DSP _filter;
    private uint _at;
    private float _quietFor;
    private bool _paused = true, _settled;
    private VoiceHeard _now;

    /// <summary>How it sounds right now.</summary>
    public VoiceHeard Now => _now;

    /// <summary>Whether the engine is playing it.</summary>
    public bool Playing => !_paused;

    /// <summary>Null when the sound engine doesn't want to.</summary>
    public static VoiceSpeaker Make(FMOD.System engine)
    {
        var made = new VoiceSpeaker { _engine = engine };
        if (made.Start())
        {
            return made;
        }
        made.Remove();
        return null;
    }

    private bool Start()
    {
        var like = new CREATESOUNDEXINFO
        {
            cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)),
            numchannels = 1,
            defaultfrequency = VoiceCodec.Rate,
            format = SOUND_FORMAT.PCM16,
            length = Length * 2,
        };
        if (_engine.createSound(IntPtr.Zero, MODE.LOOP_NORMAL | MODE.OPENUSER | MODE._2D, ref like, out _sound) != RESULT.OK
            || _engine.createDSPByType(DSP_TYPE.MULTIBAND_EQ, out _filter) != RESULT.OK)
        {
            return false;
        }
        var silence = new short[VoiceCodec.Samples];
        for (int i = 0; i < VoiceLine.Slots; i++)
        {
            Write(i, silence);
        }
        _filter.setParameterInt((int)DSP_MULTIBAND_EQ.A_FILTER, (int)DSP_MULTIBAND_EQ_FILTER_TYPE.LOWPASS_24DB);
        _filter.setParameterInt((int)DSP_MULTIBAND_EQ.B_FILTER, (int)DSP_MULTIBAND_EQ_FILTER_TYPE.HIGHPASS_24DB);
        return Channel();
    }

    // The engine may take a channel away when very many sounds play. Then this makes a new one, which goes on at the same
    // place: VoiceLine counts from there, and would else wipe every piece just before it plays.
    private bool Channel()
    {
        if (_engine.playSound(_sound, default, true, out _channel) != RESULT.OK || _channel.addDSP(CHANNELCONTROL_DSP_INDEX.TAIL, _filter) != RESULT.OK)
        {
            return false;
        }
        _channel.setPriority(0); // The last one that is taken away.
        _channel.setPosition(_at, TIMEUNIT.PCM);
        _paused = true;
        return true;
    }

    /// <summary>Called every frame.</summary>
    /// <param name="loud">Your own volume settings, together.</param>
    public void Tick(VoiceLine line, VoiceHeard heard, float loud, float seconds)
    {
        if (!_paused)
        {
            if (_channel.getPosition(out uint at, TIMEUNIT.PCM) != RESULT.OK)
            {
                Channel();
                line.Clear();
                return;
            }
            // After more than a second nobody knows how often it went round, and it doesn't matter.
            line.Played((int)((at + Length - _at) % Length));
            _at = at;
        }
        if (line.Busy)
        {
            _quietFor = 0f;
            Follow(heard, seconds);
            Set(loud);
            Pause(false);
        }
        else if ((_quietFor += seconds) > RestAfter)
        {
            Pause(true);
            _settled = false; // The next time they talk, they may be somewhere else.
        }
        for (int slot = line.NextChanged(out short[] sound); slot >= 0; slot = line.NextChanged(out sound))
        {
            Write(slot, sound);
        }
    }

    public void Remove()
    {
        if (_channel.hasHandle())
        {
            _channel.stop();
            _channel.clearHandle();
        }
        if (_filter.hasHandle())
        {
            _filter.release();
            _filter.clearHandle();
        }
        if (_sound.hasHandle())
        {
            _sound.release();
            _sound.clearHandle();
        }
    }

    private void Pause(bool paused)
    {
        if (paused != _paused && _channel.setPaused(paused) == RESULT.OK)
        {
            _paused = paused;
        }
    }

    private void Follow(VoiceHeard heard, float seconds)
    {
        if (!_settled || heard.Radio != _now.Radio)
        {
            _settled = true;
            _now = heard;
            return;
        }
        float share = 1f - (float)Math.Exp(-Quick * seconds);
        _now.Loud += (heard.Loud - _now.Loud) * share;
        _now.Side += (heard.Side - _now.Side) * share;
        _now.Highest += (heard.Highest - _now.Highest) * share;
    }

    private void Set(float loud)
    {
        _channel.setVolume(_now.Loud * loud);
        _channel.setPan(_now.Side);
        _filter.setParameterFloat((int)DSP_MULTIBAND_EQ.A_FREQUENCY, _now.Highest);
        _filter.setParameterFloat((int)DSP_MULTIBAND_EQ.B_FREQUENCY, _now.Radio ? VoiceRules.RadioLowest : VoiceRules.Lowest);
    }

    private void Write(int slot, short[] sound)
    {
        if (_sound.@lock((uint)(slot * Piece), Piece, out IntPtr one, out IntPtr two, out uint oneLong, out uint twoLong) != RESULT.OK)
        {
            return;
        }
        Marshal.Copy(sound, 0, one, (int)oneLong / 2);
        _sound.unlock(one, two, oneLong, twoLong);
    }
}
