using System;
using System.Diagnostics;
using System.Threading.Tasks;
using FMOD;
using FMODUnity;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Plays them, on the moment and from their place: ordered ahead, because the PC needs some time to make a sound. The
/// same way as TennisSound, and as silent as the game when it is paused.
/// </summary>
internal static class PoolSpeaker
{
    private const int EachFrame = 4; // Handed to FMOD. All of them at once would be a picture lost.

    // Not constants, so they can be tried out while the game runs. How loud our own sounds are, in the order of PoolKnocks.
    private static readonly float[] Own = { 0.45f, 0.60f, 1.0f, 0.95f, 0.30f };
    private static float _all = 1.0f, _roll = 1.0f, _wanders = 0.03f;
    private static float _near = 1.6f, _far = 20f; // Metres. Up to the first nothing gets quieter, so that the far end is heard, too.

    private static readonly HookGuard Guard = new("the sounds at the pool table");
    private static readonly MixerClock Clock = new();
    private static readonly System.Random Chance = new();
    private static readonly VECTOR Still = default;

    private static Sound[] _sounds = { };
    private static Task<byte[][]> _knocks;
    private static bool _isWanted, _isBuilt, _isFailed;
    private static int _handed, _rate = 48000;
    private static double _mixerTakes = 0.064;

    // The strike that may come: ordered already, and taken back when the hand stops.
    private static Channel _strike;
    private static StrikeOrder _order;
    private static Channel _rolling;
    private static bool _isRolling;

    // Unity's clock is a float. After some hours it only knows whole milliseconds.
    private static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

    /// <summary>Has the sounds made on another thread, when somebody comes near the wall.</summary>
    public static void Want()
    {
        PoolBank.Want();
        _knocks ??= Task.Run(PoolKnocks.MakeAll);
        _isWanted = true;
    }

    // A few in each frame, as soon as they are made.
    private static void Load()
    {
        if (!_isWanted || _isBuilt || _isFailed || !_knocks.IsCompleted || !PoolBank.IsReady && PoolBank.Failure == null)
        {
            return;
        }
        try
        {
            if (PoolBank.Failure != null)
            {
                throw PoolBank.Failure;
            }
            FMOD.System system = RuntimeManager.CoreSystem;
            if (_handed == 0)
            {
                _sounds = new Sound[PoolBank.Count + PoolKnocks.Count];
            }
            for (int i = 0; i < EachFrame && _handed < _sounds.Length; i++, _handed++)
            {
                bool isOwn = _handed >= PoolBank.Count;
                _sounds[_handed] = EffectsGroup.Hand(system, isOwn ? _knocks.Result[_handed - PoolBank.Count] : PoolBank.Packed(_handed),
                    PoolBank.Rate, _near, _far,
                    !isOwn && PoolBank.Loops(_handed));
            }
            if (_handed < _sounds.Length)
            {
                return;
            }
            if (system.getSoftwareFormat(out int rate, out _, out _) == RESULT.OK && rate > 0
                && system.getDSPBufferSize(out uint block, out int blocks) == RESULT.OK)
            {
                _rate = rate;
                _mixerTakes = (double)block * Math.Max(1, blocks - 1) / rate;
            }
            _isBuilt = true;
        }
        catch (Exception e)
        {
            Clear();
            _isFailed = true;
            Plugin.LogOnce("pool-sound", $"The sounds of the pool table can't be made, so it is silent. {e}");
        }
    }

    private static bool MayPlay => _isBuilt && Guard.On && PoolLook.Root && PoolLook.Table != null;

    /// <param name="table">Its balls: smaller ones sound higher. And whether its pockets have a gully.</param>
    /// <param name="when">When it has to be heard, on the clock of the picture.</param>
    public static void Play(in PoolHeard heard, TablePlan table, double when)
    {
        if (!MayPlay || heard.Tone == PoolTone.None)
        {
            return;
        }
        try
        {
            bool isMiscue = heard.Tone == PoolTone.Miscue;
            if ((isMiscue || heard.Tone == PoolTone.Tip) && _order.Is(when, isMiscue))
            {
                return;
            }
            Start(heard.Tone, heard.Speed, heard.Loud, table.Radius, heard.At, when);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>How much of a sound's own loudness is heard.</summary>
    /// <param name="own">Of the recipe: 0 to 1, louder for more speed. Or of one of ours.</param>
    /// <param name="wanted">What PoolHearing says, which has made some of them louder. 0: it says nothing.</param>
    internal static float Volume(float own, float wanted, double speed, bool isOwn)
    {
        double usual = PoolBank.Loud(speed);
        if (isOwn)
        {
            return (float)(own * (wanted > 0f ? wanted : usual > 0 ? usual : 1.0));
        }
        double more = wanted > 0f && usual > 0 ? wanted / usual : 1.0;
        return (float)(own * Math.Min(1.42, Math.Max(1.0, more)));
    }

    private static Channel Start(PoolTone tone, double speed, float wanted, double radius, V3 at, double when)
    {
        int own = PoolKnocks.Of(tone);
        if (own >= 0)
        {
            Vector3 from = own == PoolKnocks.Turn ? Vector3.forward : FromHead(at);
            float wander = own == PoolKnocks.Turn ? 1f : 1f + _wanders * (float)(2.0 * Chance.NextDouble() - 1.0);
            return Start(PoolBank.Count + own, from, Volume(Own[own], wanted, speed, true), wander, when);
        }
        if (NoteOf(tone) is not PoolNote note)
        {
            string name = tone switch { PoolTone.CueOut => SoundStock.CueOut, PoolTone.CueIn => SoundStock.CueIn, _ => SoundStock.Chalk };
            SoundStock.Play(name, PoolLook.Root.TransformPoint(PoolAxes.ToUnity(at)), wanted > 0f ? wanted : 1f, PoolLook.Root);
            return default;
        }
        PoolSound sound = PoolBank.Pick(note, speed, radius);
        return Start(sound.Number, FromHead(at), Volume(sound.Loud, wanted, speed, false), sound.Pitch, when);
    }

    /// <summary>Which recipe of the bank it is. Null: it is recorded, and SoundStock plays it.</summary>
    internal static PoolNote? NoteOf(PoolTone tone) => tone switch
    {
        PoolTone.Ball => PoolNote.Ball,
        PoolTone.Tip => PoolNote.Tip,
        PoolTone.Miscue => PoolNote.Miscue,
        PoolTone.Cushion => PoolNote.Cushion,
        PoolTone.Pocket => PoolNote.Pocket,
        PoolTone.Gully => PoolNote.Gully,
        PoolTone.Rack => PoolNote.Rack,
        _ => null,
    };

    private static Channel Start(int sound, Vector3 from, float loud, float pitch, double when)
    {
        if (!EffectsGroup.TryBegin(_sounds[sound], out Channel channel))
        {
            return channel;
        }
        VECTOR place = from.ToFMODVector(), still = Still;
        channel.set3DAttributes(ref place, ref still);
        channel.set3DDopplerLevel(0f);
        channel.setPriority(0); // Only 32 sounds are played at once. A crowd of fish doesn't push it out.
        channel.setVolume(loud * _all * EffectsGroup.Loudness);
        channel.setPitch(pitch);
        if (Clock.IsKnown)
        {
            double start = Clock.At(Now) + (when - Picture) + TennisNumbers.SoundDelay + TennisNumbers.PictureTakes - _mixerTakes;
            channel.setDelay((ulong)Math.Max(0.0, start * _rate), 0, false); // What is over already begins with the next block.
        }
        channel.setPaused(false);
        return channel;
    }

    /// <summary>A place at the table as you hear it: to the right, up and ahead of your head.</summary>
    private static Vector3 FromHead(V3 at)
    {
        Camera camera = MainCamera.camera;
        return camera ? camera.transform.InverseTransformPoint(PoolLook.Root.TransformPoint(PoolAxes.ToUnity(at))) : Vector3.forward;
    }

    // ---------- The strike that may come ----------

    // The moment that a picture made now will show, on the clock of the hub: the one that everybody's "when" is on.
    private static double Picture => TennisHub.Now + TennisHub.Lead;

    /// <summary>The strike that will come if the hand goes on. Said again in every picture until it happens.</summary>
    public static void Expect(double when, double speed, bool isMiscue)
    {
        if (!MayPlay)
        {
            return;
        }
        try
        {
            if (!_order.IsNew(when, isMiscue, Picture, _mixerTakes))
            {
                return;
            }
            TakeBack();
            _strike = Start(isMiscue ? PoolTone.Miscue : PoolTone.Tip, speed, 0f, PoolLook.Table.Radius, PoolLook.CueBall, when);
            _order.Give(when, isMiscue);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>He has stopped before the ball.</summary>
    public static void TakeBack()
    {
        if (_order.IsGiven)
        {
            _order = default;
            _strike.stop();
        }
    }

    // ---------- Rolling ----------

    /// <summary>The murmur of the balls that roll. Every picture, 0 when none does.</summary>
    /// <param name="speed">m/s of the fastest one.</param>
    public static void Roll(double speed, V3 at)
    {
        if (!MayPlay)
        {
            return;
        }
        try
        {
            PoolSound sound = PoolBank.Rolling(speed);
            if (sound.Loud < 0.002f)
            {
                StopRolling();
                return;
            }
            if (_isRolling && (_rolling.isPlaying(out bool isPlaying) != RESULT.OK || !isPlaying))
            {
                _isRolling = false; // Somebody louder has taken its place.
            }
            if (!_isRolling)
            {
                _isRolling = EffectsGroup.TryBegin(_sounds[sound.Number], out _rolling);
                if (!_isRolling)
                {
                    return;
                }
                _rolling.set3DDopplerLevel(0f);
                _rolling.setPriority(20);
            }
            VECTOR place = FromHead(at).ToFMODVector(), still = Still;
            _rolling.set3DAttributes(ref place, ref still);
            _rolling.setVolume(sound.Loud * _roll * _all * EffectsGroup.Loudness);
            _rolling.setPitch(sound.Pitch);
            _rolling.setPaused(false);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void StopRolling()
    {
        if (_isRolling)
        {
            _isRolling = false;
            _rolling.stop();
        }
    }

    /// <summary>Every frame. Hands the sounds to FMOD, and keeps an eye on the mixer's clock.</summary>
    public static void Tick()
    {
        Load();
        if (!_isBuilt || !Guard.On)
        {
            return;
        }
        try
        {
            if (EffectsGroup.TryClock(out ulong clock))
            {
                Clock.Feed(Now, (double)clock / _rate);
            }
            else
            {
                Clock.Forget();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Clear()
    {
        TakeBack();
        StopRolling();
        _isWanted = _isBuilt = false;
        _handed = 0;
        Clock.Forget();
        for (int i = 0; i < _sounds.Length; i++)
        {
            if (_sounds[i].hasHandle())
            {
                _sounds[i].release(); // Stops it, too, where it is still heard.
                _sounds[i].clearHandle();
            }
        }
    }
}

/// <summary>What was ordered for the strike that may come. Plain numbers, seconds.</summary>
internal struct StrikeOrder
{
    // Sooner or later by this much is still the same strike: while it comes nearer, and when it has come.
    private static double _same = 0.004, _taken = 0.08;

    private bool _isMiscue;
    private double _at;

    public bool IsGiven { get; private set; }

    /// <summary>Whether what is ordered now has to be taken back for this one.</summary>
    /// <param name="picture">Which moment this picture shows.</param>
    /// <param name="mixerTakes">With less time than this it is being mixed already, and nothing can be changed any more.</param>
    public readonly bool IsNew(double when, bool isMiscue, double picture, double mixerTakes)
    {
        if (!IsGiven || picture - _at > _taken)
        {
            return true;
        }
        bool isSame = _isMiscue == isMiscue && Math.Abs(when - _at) < _same;
        return !isSame && _at - picture >= mixerTakes - TennisNumbers.PictureTakes;
    }

    public void Give(double when, bool isMiscue)
    {
        IsGiven = true;
        _isMiscue = isMiscue;
        _at = when;
    }

    /// <summary>
    /// A strike has come. True: it was ordered, so it is heard already. If the tip slipped although nobody expected that,
    /// its sound has to be played as well.
    /// </summary>
    public bool Is(double when, bool isMiscue)
    {
        if (!IsGiven || Math.Abs(when - _at) > _taken)
        {
            return false;
        }
        IsGiven = false;
        return isMiscue == _isMiscue;
    }
}
