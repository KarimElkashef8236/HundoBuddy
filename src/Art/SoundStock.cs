using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FMOD;
using FMODUnity;
using UnityEngine;

namespace HundoBuddy.Art;

/// <summary>
/// The recorded sounds that come with HundoBuddy: levers, switches, knobs, clamps, a bell. Each has a few versions, and
/// no two in a row are quite alike.
///
/// They are unpacked on another thread when the game starts and handed to FMOD, a few in each frame, once there is a
/// player. They go where the game's own clicks go, so its volumes and its pause count for them. Only you hear them: what a
/// friend should hear, too, their game has to play itself.
///
/// The game tells FMOD only once a frame where your head is, and things in a ship at full speed would trail behind. So a
/// sound is placed from your head, and stays at its place in the ship until it is over.
/// </summary>
internal static class SoundStock
{
    // What there is. The names are those in art/kit/sounds.py.
    public const string Detent = "detent", Stop = "stop", Bell = "bell";      // Of a heavy lever: a notch, its end, and the order.
    public const string SwitchOn = "switch on", SwitchOff = "switch off", Button = "button", Knob = "knob";
    public const string Clamp = "clamp";                                      // Steel on steel, large. Heard from afar.
    public const string CueIn = "cue in", CueOut = "cue out", Chalk = "chalk"; // At the rack of the pool table.
    public const string Shutter = "shutter", Tick = "tick", Thump = "thump", Refuse = "refuse"; // At the terminals of the lockers.
    internal const string Leather = "leather", Tube = "tube";                 // Parts for PoolBank.

    private sealed class Kind
    {
        public Sound[] Versions;
        public int Last = -1;
    }

    private struct Playing
    {
        public Channel Channel;
        public Transform Rides;
        public Vector3 Place;
        public bool IsRiding;
    }

    private const int Most = 16, EachFrame = 3;

    // Not constants, so they can be tried out while the game runs.
    private static float _loud = 1f, _wanders = 0.025f, _swells = 0.10f; // Pitch and loudness, a little different each time.
    private static float _far = 25f;                                     // Times as far as it is near, and quieter no more.

    private static readonly HookGuard Guard = new("HundoBuddy's own sounds");
    private static readonly Dictionary<string, Kind> Kinds = new();
    private static readonly Playing[] Now = new Playing[Most];
    private static readonly System.Random Chance = new();

    // Only one of them is ever made, whoever asks first. The game's thread and the one that makes the sounds of the pool can
    // ask at the same moment, and then the file was unpacked twice.
    private static readonly Lazy<Task<SoundFile>> File = new(() => Task.Run(SoundFile.Load));

    private static int _handed, _count;
    private static bool _isReady, _hasFailed;

    public static bool IsReady => _isReady;

    /// <summary>What is in the file, for whoever makes sounds of their own from it. Only wait for it on another thread.</summary>
    internal static Task<SoundFile> Reading() => File.Value;

    /// <summary>Call it once a frame.</summary>
    public static void Update()
    {
        if (_hasFailed || !Guard.On)
        {
            return;
        }
        try
        {
            if (!_isReady)
            {
                HandOver();
            }
            else if (_count > 0)
            {
                Follow();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>One more, that isn't in the file but was worked out in code. False as long as it is too early for that.</summary>
    /// <param name="packed">From EffectsGroup.Packed, with SoundMaking.Rate.</param>
    /// <param name="near">Metres. Up to here it isn't quieter.</param>
    public static bool Add(string name, byte[] packed, float near)
    {
        if (!_isReady || !Guard.On)
        {
            return false;
        }
        if (!Kinds.ContainsKey(name))
        {
            Sound sound = EffectsGroup.Hand(RuntimeManager.CoreSystem, packed, SoundMaking.Rate, near, near * _far);
            Kinds.Add(name, new Kind { Versions = new[] { sound } });
        }
        return true;
    }

    // A few in each frame. All of them at once would be a picture lost.
    private static void HandOver()
    {
        Task<SoundFile> reading = Reading();
        if (!reading.IsCompleted || !Player.main)
        {
            return;
        }
        try
        {
            SoundFile file = reading.Result;
            int at = 0, done = 0;
            foreach (SoundFile.Kind from in file.Kinds)
            {
                for (int i = 0; i < from.Versions.Length; i++, at++)
                {
                    if (at < _handed)
                    {
                        continue;
                    }
                    if (done++ == EachFrame)
                    {
                        return;
                    }
                    if (!Kinds.TryGetValue(from.Name, out Kind kind))
                    {
                        Kinds.Add(from.Name, kind = new Kind { Versions = new Sound[from.Versions.Length] });
                    }
                    byte[] packed = EffectsGroup.Packed(from.Versions[i]);
                    kind.Versions[i] = EffectsGroup.Hand(RuntimeManager.CoreSystem, packed, SoundFile.Rate, from.Near, from.Near * _far);
                    _handed++;
                }
            }
            _isReady = true;
        }
        catch (Exception e)
        {
            _hasFailed = true;
            Plugin.LogOnce("sound-stock", $"HundoBuddy's own sounds can't be played, so levers and switches are silent. {e}");
        }
    }

    /// <summary>Plays one of them at a place in the world. Silent until they are ready, a few seconds after the start.</summary>
    /// <param name="loudness">1 is how it was meant.</param>
    /// <param name="rides">What the place moves along with. Null: the ship or the vehicle that you are in.</param>
    public static void Play(string name, Vector3 place, float loudness = 1f, Transform rides = null)
    {
        if (!_isReady || !Guard.On || !Kinds.TryGetValue(name, out Kind kind))
        {
            return;
        }
        try
        {
            kind.Last = Another(kind.Last, kind.Versions.Length, Chance.NextDouble());
            float pitch = name == Bell ? 1f : Around(_wanders); // Rung twice, it has to be the same bell.
            Channel channel = Start(kind.Versions[kind.Last], place, loudness * _loud * Around(_swells), pitch);
            if (channel.hasHandle() && _count < Most)
            {
                rides = rides ? rides : YourShip();
                Vector3 there = rides ? rides.InverseTransformPoint(place) : place;
                Now[_count++] = new Playing { Channel = channel, Rides = rides, IsRiding = rides, Place = there };
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Any version but the last one.</summary>
    /// <param name="chance">0 to 1.</param>
    internal static int Another(int last, int count, double chance)
    {
        if (count < 2 || last < 0)
        {
            return Math.Min(count - 1, (int)(chance * count));
        }
        int other = Math.Min(count - 2, (int)(chance * (count - 1)));
        return other >= last ? other + 1 : other;
    }

    private static float Around(float share) => 1f + share * (float)(2.0 * Chance.NextDouble() - 1.0);

    private static Transform YourShip()
    {
        Player player = Player.main;
        Vehicle vehicle = player ? player.GetVehicle() : null;
        return vehicle ? vehicle.transform : player && player.currentSub ? player.currentSub.transform : null;
    }

    private static Channel Start(Sound sound, Vector3 place, float loudness, float pitch)
    {
        if (!EffectsGroup.TryBegin(sound, out Channel channel))
        {
            return default;
        }
        Put(channel, place);
        channel.set3DDopplerLevel(0f);
        channel.setPriority(20); // Only 32 sounds are played at once. A crowd of fish doesn't push it out.
        channel.setVolume(loudness * EffectsGroup.Loudness);
        channel.setPitch(pitch);
        channel.setPaused(false);
        return channel;
    }

    private static void Put(Channel channel, Vector3 place)
    {
        Camera camera = MainCamera.camera;
        VECTOR from = (camera ? camera.transform.InverseTransformPoint(place) : Vector3.forward).ToFMODVector(), still = default;
        channel.set3DAttributes(ref from, ref still);
    }

    // The bell goes on for a second or two. In that time you turn your head, and the ship moves on.
    private static void Follow()
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            Playing one = Now[i];
            if (one.Channel.isPlaying(out bool isOn) != RESULT.OK || !isOn)
            {
                Now[i] = Now[--_count];
                Now[_count] = default;
            }
            else if (one.Rides || !one.IsRiding)
            {
                Put(one.Channel, one.Rides ? one.Rides.TransformPoint(one.Place) : one.Place);
            }
        }
    }
}
