using System;
using System.Diagnostics;
using System.Threading.Tasks;
using FMOD;
using FMODUnity;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// What one hears at the table. The game has no such sounds, so they are made in code (TennisNotes) and handed to FMOD
/// directly. They go where the game's own clicks go (EffectsGroup), so its volumes and its pause count for them, too.
///
/// FMOD begins a sound only at the start of a block of 21 ms and brings it out about 64 ms later. A bounce is known 120 ms
/// ahead, so it is given its exact place in the mixer's time and is heard when the ball is seen to touch the table.
/// Sounds are placed from your head, not in the world: the game tells FMOD only once a frame where your head is, and in a
/// ship at full speed they would trail behind.
/// </summary>
internal static class TennisSound
{
    private const int EachFrame = 8; // Handed to FMOD. All of them at once would be a picture lost.

    // Not constants, so they can be tried out while the game runs.
    private static float _bat = 1.15f, _table = 0.92f, _net = 0.8f, _floor = 0.62f, _notes = 0.34f, _blade = 0.7f, _wanders = 0.03f;
    private static float _near = 1.6f, _far = 20f; // Metres. Up to the first nothing gets quieter, so that the far end is heard, too.

    private static readonly HookGuard Guard = new("the sounds at the tennis table");
    private static readonly Sound[] Sounds = new Sound[TennisNotes.Count];
    private static readonly MixerClock Clock = new();
    private static readonly System.Random Chance = new();

    // Working them out takes a few milliseconds, which would be a picture lost. So it is done beside the game, once.
    private static Task<byte[][]> _making;
    private static bool _isWanted, _isBuilt;
    private static int _handed;
    private static int _rate = 48000;
    private static double _mixerTakes = 0.064;

    private static readonly SoundsAhead<Channel> Ahead = new();

    // Unity's clock is a float. After some hours it only knows whole milliseconds.
    private static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

    /// <summary>Your own side, for the notes after a point: up when it is yours. None: always up.</summary>
    public static Side Me { get; set; }

    /// <summary>What your friend strikes the ball with. Your own bat is TennisHub.Bat.</summary>
    public static Rubbers FriendBat { get; set; }

    public static void Build()
    {
        _isWanted = true;
        _making ??= Task.Run(TennisNotes.MakeAll);
        Load();
    }

    /// <summary>Hands the sounds to FMOD as soon as they are there.</summary>
    private static void Load()
    {
        if (!_isWanted || _isBuilt || !_making.IsCompleted)
        {
            return;
        }
        try
        {
            byte[][] notes = _making.Result;
            FMOD.System system = RuntimeManager.CoreSystem;
            for (int i = 0; i < EachFrame && _handed < Sounds.Length; i++, _handed++)
            {
                Sounds[_handed] = EffectsGroup.Hand(system, notes[_handed], TennisNotes.Rate, _near, _far, loops: _handed == RollNote);
            }
            if (_handed < Sounds.Length)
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
            Plugin.LogOnce("tennis-sound", $"The sounds of the table tennis can't be made, so it is silent. {e}");
        }
    }

    /// <summary>Every frame while you play. Keeps an eye on the mixer's clock.</summary>
    public static void Tick()
    {
        Load();
        if (!_isBuilt || !Guard.On)
        {
            return;
        }
        try
        {
            if (_isRolling && Now - _rolledAt > ForgetsRoll)
            {
                StopRoll(); // Nobody says any more how fast the ball rolls. It would go on for ever.
            }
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

    /// <summary>One thing that happened, or that will happen within the next 120 ms.</summary>
    /// <param name="shown">The moment that the picture of this frame shows.</param>
    public static void Play(in News news, double shown)
    {
        if (!_isBuilt || !Guard.On)
        {
            return;
        }
        try
        {
            Hear(in news, news.At - shown);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void Hear(in News news, double wait)
    {
        switch (news.Kind)
        {
            case NewsKind.MyStrokeSoon:
                Ahead.TellStroke(news.At, Bat(in news, wait));
                break;
            case NewsKind.MyStroke:
                HushAfter(news.At);
                if (!Ahead.IsHeardAlready(news.At))
                {
                    Bat(in news, wait);
                }
                break;
            case NewsKind.FriendStroke:
                HushAfter(news.At);
                Bat(in news, wait);
                break;
            case NewsKind.TableBounce:
            case NewsKind.EdgeBounce:
                int table = TennisNotes.OfTable(news.Strength, Chance.NextDouble());
                Ahead.TellTouch(news.At, Start(table, wait, in news, _table, news.Kind == NewsKind.EdgeBounce ? 1.3f : 1f));
                break;
            case NewsKind.NetTouch:
                bool isCord = news.Place.z > TennisPaint.NetHeight - 0.02;
                int net = TennisNotes.Pick(isCord ? TennisNote.Cord : TennisNote.Net, 0, Chance.NextDouble());
                Ahead.TellTouch(news.At, Start(net, wait, in news, _net * (isCord ? 0.6f : 1f), 1f));
                break;
            case NewsKind.FloorBounce:
                Ahead.TellTouch(news.At, Start(TennisNotes.OfFloor(news.Strength, Chance.NextDouble()), wait, in news, _floor, 1f));
                break;
            case NewsKind.BladeOnTable:
                Start(TennisNotes.Pick(TennisNote.Knock, 0, Chance.NextDouble()), wait, in news, _blade, 1f);
                break;
            case NewsKind.Silence when Ahead.TryTake(news.At, out Channel sound):
                sound.stop();
                break;
            case NewsKind.Silence:
                break; // A stroke has taken it back already.
            default:
                Tell(in news, wait);
                break;
        }
    }

    private static void HushAfter(double stroke)
    {
        while (Ahead.TryTakeAfter(stroke, out Channel sound))
        {
            sound.stop();
        }
    }

    private static Channel Bat(in News news, double wait)
    {
        double brush = TennisNotes.BrushOf(news.Strength, news.Turns, news.Ring, news.Brush);
        BatKind bat = (news.Kind == NewsKind.FriendStroke ? FriendBat : TennisHub.Bat).Of(!news.IsBlack);
        int sound = TennisNotes.OfBat(news.Strength, news.Ring, brush, news.IsRim, bat, Chance.NextDouble(), out float pitch, out float loud);
        return Start(sound, wait, in news, _bat * loud, pitch);
    }

    private static Channel Start(int sound, double wait, in News news, float loud, float pitch)
    {
        Vector3 from = FromHead(news.Place);
        float wander = 1f + _wanders * (float)(2.0 * Chance.NextDouble() - 1.0);
        return Start(sound, wait, from, loud * TennisNotes.Loud(news.Strength), pitch * wander);
    }

    /// <summary>A place on the court as you hear it: to the right, up and ahead of your head.</summary>
    private static Vector3 FromHead(V3 place)
    {
        Transform root = TennisPlace.TableRoot;
        Camera camera = MainCamera.camera;
        return root && camera ? camera.transform.InverseTransformPoint(root.TransformPoint(TennisAxes.ToTable(place))) : Vector3.forward;
    }

    /// <param name="wait">Seconds from the picture of this frame to the one that it belongs to.</param>
    private static Channel Start(int sound, double wait, Vector3 from, float loud, float pitch)
    {
        if (!EffectsGroup.TryBegin(Sounds[sound], out Channel channel))
        {
            return channel;
        }
        VECTOR place = from.ToFMODVector(), still = default;
        channel.set3DAttributes(ref place, ref still);
        channel.set3DDopplerLevel(0f);
        channel.setPriority(0); // Only 32 sounds are played at once. A crowd of fish doesn't push it out.
        channel.setVolume(loud * EffectsGroup.Loudness);
        channel.setPitch(pitch);
        if (Clock.IsKnown)
        {
            double start = Clock.At(Now) + wait + TennisNumbers.SoundDelay + TennisNumbers.PictureTakes - _mixerTakes;
            channel.setDelay((ulong)Math.Max(0.0, start * _rate), 0, false); // What is over already begins with the next block.
        }
        channel.setPaused(false);
        return channel;
    }

    // ---------- The ball rolls on my bat ----------

    private const double ForgetsRoll = 0.2; // Seconds.
    private static readonly int RollNote = TennisNotes.Pick(TennisNote.Roll, 0, 0.0);
    private static Channel _roll;
    private static bool _isRolling;
    private static double _rolledAt;

    /// <summary>Every picture. One sound that goes on for as long as the ball rolls, louder and higher the faster it does.</summary>
    /// <param name="speed">m/s on the rubber. 0: it doesn't.</param>
    public static void Roll(double speed, V3 ball)
    {
        if (!_isBuilt || !Guard.On)
        {
            return;
        }
        try
        {
            float loud = TennisNotes.OfRoll(speed, out float pitch);
            if (!(loud > 0f))
            {
                StopRoll();
                return;
            }
            if (!_isRolling && !EffectsGroup.TryBegin(Sounds[RollNote], out _roll))
            {
                return;
            }
            VECTOR place = FromHead(ball).ToFMODVector(), still = default;
            _roll.set3DAttributes(ref place, ref still);
            _roll.setVolume(loud * EffectsGroup.Loudness);
            _roll.setPitch(pitch);
            if (!_isRolling)
            {
                _roll.set3DDopplerLevel(0f);
                _roll.setPaused(false);
            }
            // When FMOD needed its place for something else, it begins again with the next picture.
            _isRolling = _roll.isPlaying(out bool isOn) == RESULT.OK && isOn;
            _rolledAt = Now;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static void StopRoll()
    {
        if (_isRolling)
        {
            _isRolling = false;
            _roll.stop();
        }
    }

    // ---------- Notes ----------

    // Half tones from 523 Hz, one every 0.13 s.
    private static readonly int Tone = TennisNotes.Pick(TennisNote.Tone, 0, 0.0);
    private static readonly int[] Won = { 0, 5 }, Lost = { 0, -4 }, Again = { -5 }, WonGame = { 0, 4, 7 }, LostGame = { 0, -4, -7 },
        WonMatch = { 0, 4, 7, 12 }, LostMatch = { 0, -2, -4, -7 }, Asks = { 7, 7 };

    private static void Tell(in News news, double wait)
    {
        bool isMine = Me == Side.None || news.Call.For == Me;
        switch (news.Kind)
        {
            case NewsKind.Call:
                Verdict verdict = news.Call.Verdict;
                if (verdict == Verdict.Point)
                {
                    Tune(isMine ? Won : Lost, wait);
                }
                else if (verdict is Verdict.Let or Verdict.Again or Verdict.Warning)
                {
                    Tune(Again, wait);
                }
                break;
            case NewsKind.GameEnd:
                Tune(isMine ? WonGame : LostGame, wait + 0.45);
                break;
            case NewsKind.MatchEnd:
                Tune(isMine ? WonMatch : LostMatch, wait + 0.45);
                break;
            case NewsKind.EndsChange:
            case NewsKind.FriendAsks:
                Tune(Asks, wait);
                break;
        }
    }

    private static void Tune(int[] halfTones, double wait)
    {
        for (int i = 0; i < halfTones.Length; i++)
        {
            Start(Tone, wait + 0.13 * i, Vector3.forward, _notes, TennisNotes.Higher(halfTones[i]));
        }
    }

    /// <summary>A long rally: one note for each stroke, half a tone higher after every five.</summary>
    public static void Rally(int strokes)
    {
        if (!_isBuilt || !Guard.On || strokes < TennisWords.LongRally)
        {
            return;
        }
        try
        {
            int up = Math.Min((strokes - TennisWords.LongRally) / 5, 24);
            Start(Tone, 0.0, Vector3.forward, _notes * 0.7f, TennisNotes.Higher(up));
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    public static void Clear()
    {
        _isWanted = _isBuilt = _isRolling = false; // What still rolls stops when its sound is released below.
        _handed = 0;
        Ahead.Clear();
        Clock.Forget();
        for (int i = 0; i < Sounds.Length; i++)
        {
            if (Sounds[i].hasHandle())
            {
                Sounds[i].release(); // Stops it, too, where it is still heard.
                Sounds[i].clearHandle();
            }
        }
    }
}
