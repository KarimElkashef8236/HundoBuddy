using System;
using System.Reflection;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's hull groans when you go deep, the same groan at the same place in the hull for everyone aboard.
/// When it does is decided in CreakClock.
///
/// The sounds are the game's own, of a hull that takes pressure damage. They can only be heard within 20 metres, and the
/// ship is longer than that. So a groan from further away is played nearer to you, in the direction it comes from.
/// </summary>
internal static class ShipCreaks
{
    private const float LookEvery = 1f;
    private const float Farthest = 9f, Close = 6f;
    private const float NeverWithin = 3f;

    /// <summary>For a creak, a groan and a heavy groan: the sound to use, then what to use if the game doesn't have it.</summary>
    internal static readonly string[][] Sounds =
    {
        new[]
        {
            "event:/sub/cyclops/pressure_damage_light", "event:/sub/base/pressure_damage_light",
            "event:/sub/base/pressure_damage_medium", "event:/sub/cyclops/impact_solid_soft",
        },
        new[]
        {
            "event:/sub/cyclops/pressure_damage_medium", "event:/sub/base/pressure_damage_medium",
            "event:/sub/cyclops/pressure_damage_light", "event:/sub/cyclops/impact_solid_soft",
        },
        // The base's heavy one comes first: the ship's own is much louder than all the others.
        new[]
        {
            "event:/sub/base/pressure_damage_heavy", "event:/sub/cyclops/pressure_damage_heavy",
            "event:/sub/cyclops/pressure_damage_medium", "event:/sub/cyclops/impact_solid_medium",
        },
    };

    /// <summary>Places in the hull, in the ship's axes. Both games must have the same list, so only ever add to it.</summary>
    internal static readonly Vector3[] Spots =
    {
        new(-2.8f, 1.6f, -22f), new(2.8f, 1.6f, -22f), new(0f, 2.9f, -17f), new(-3.2f, 1.4f, -12f),
        new(3.2f, 1.4f, -12f), new(0f, 2.9f, -7f), new(-3.4f, 1.2f, -3f), new(3.4f, 1.2f, -3f),
        new(-2.6f, 1.6f, 5f), new(2.6f, 1.6f, 5f), new(0f, 2.6f, 9f), new(-2.4f, 1.4f, 14f),
        new(2.4f, 1.4f, 14f), new(-2.8f, -4f, -14f), new(2.8f, -4f, -3f), new(0f, -2.2f, 7f),
    };

    private static readonly System.Random Dice = new();
    private static readonly CreakClock Clock = new();
    private static readonly FMODAsset[] Assets = new FMODAsset[Sounds.Length];

    private static SubRoot _ship;
    private static CrushDamage _hull;
    private static FMOD_CustomEmitter _emitter;
    private static float _lookedAt, _depth, _playedAt;
    private static bool _nobodyElse; // Your clock ran out, so no other game decides for this ship.

    public static void Register() => PeerEvents.Listen(PeerEvents.Creak, Received);

    public static void Tick()
    {
        SubRoot ship = ShipLife.HullCreaks.Value ? ShipLife.Aboard() : null;
        if (ship != _ship)
        {
            Board(ship);
        }
        if (!ship || !_hull || Time.time < _lookedAt + LookEvery)
        {
            return;
        }
        float passed = Time.time - _lookedAt;
        float depth = _hull.GetDepth();
        float sinking = (depth - _depth) / passed;
        _lookedAt = Time.time;
        _depth = depth;
        if (sinking > 30f)
        {
            return; // Nothing sinks like that: the ship was put somewhere else.
        }
        bool crushing = depth > _hull.crushDepth && _hull.GetCanTakeCrushDamage();
        if (!Clock.Tick(Mathf.Min(passed, 2f * LookEvery), depth, _hull.crushDepth, sinking, crushing))
        {
            return;
        }
        int level = CreakClock.Level(depth / Mathf.Max(_hull.crushDepth, 1f), Clock.DivingFast, (float)Dice.NextDouble());
        int spot = Dice.Next(Spots.Length);
        _nobodyElse = true;
        Clock.Restart(false, (float)Dice.NextDouble());
        long id = ShipId.Of(ship);
        if (id != 0)
        {
            PeerEvents.Send(PeerEvents.Creak, Pack(spot, level), ShipId.Pack(id, 0), Quaternion.identity);
        }
        Play(spot, level);
    }

    public static void Reset() => Board(null);

    private static void Board(SubRoot ship)
    {
        _ship = ship;
        _hull = ship ? ship.GetComponent<CrushDamage>() : null;
        _nobodyElse = false;
        if (_emitter)
        {
            UnityEngine.Object.Destroy(_emitter.gameObject); // It is part of the ship you were in before.
        }
        _emitter = null;
        if (!_hull)
        {
            return;
        }
        _lookedAt = Time.time;
        _depth = _hull.GetDepth();
        Clock.Board(_depth, SomeoneElseDecides(), (float)Dice.NextDouble());
    }

    private static bool SomeoneElseDecides() => !_nobodyElse && HandSync.AnyPeer && NitroxBridge.FriendMovesShip(_ship);

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!_ship || !_hull || !ShipLife.HullCreaks.Value || !Unpack(data, out int spot, out int level)
            || !ShipId.Unpack(position, out long id, out _) || id != ShipId.Of(_ship) || Time.time < _playedAt + NeverWithin)
        {
            return;
        }
        _nobodyElse = false;
        Clock.Restart(SomeoneElseDecides(), (float)Dice.NextDouble());
        Play(spot, level);
    }

    private static void Play(int spot, int level)
    {
        _playedAt = Time.time;
        FMODAsset sound = Sound(level);
        if (!sound || !ShipLife.EyesIn(_ship, out Vector3 eyes))
        {
            return;
        }
        if (!_emitter)
        {
            // Fixed to the ship, so that the sound stays where it is in the hull while the ship moves on.
            var holder = new GameObject("HundoBuddy hull groan");
            holder.transform.SetParent(_ship.transform, false);
            _emitter = holder.AddComponent<FMOD_CustomEmitter>();
            _emitter.followParent = true;
        }
        _emitter.transform.localPosition = Nearer(eyes, Spots[spot], Farthest);
        _emitter.SetAsset(sound);
        _emitter.Play();
        if ((eyes - Spots[spot]).sqrMagnitude < Close * Close)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.6f, 28f, 0.08f + 0.04f * level);
        }
    }

    /// <summary>The place itself, or a point in its direction when it is further away than you could hear.</summary>
    internal static Vector3 Nearer(Vector3 ears, Vector3 place, float farthest)
    {
        Vector3 way = place - ears;
        float distance = way.magnitude;
        return distance <= farthest ? place : ears + way * (farthest / distance);
    }

    internal static byte Pack(int spot, int level) => (byte)(spot | (level << 4));

    internal static bool Unpack(byte data, out int spot, out int level)
    {
        spot = data & 15;
        level = data >> 4;
        return level < Sounds.Length;
    }

    // ---------- Sounds ----------

    private static FMODAsset Sound(int level)
    {
        if (Assets[level])
        {
            return Assets[level];
        }
        foreach (string path in Sounds[level])
        {
            if (GameSounds.Exists(path))
            {
                Plugin.Log.LogInfo($"The hull groans with {path}.");
                return Assets[level] = GameSounds.Asset(path);
            }
        }
        Plugin.LogOnce("creaks", "The game has none of the sounds HundoBuddy knows for a groaning hull, so it stays silent.");
        return null;
    }
}

/// <summary>Sounds the game has loaded, by name.</summary>
internal static class GameSounds
{
    private static bool _resolved;
    private static MethodInfo _describe;

    /// <summary>
    /// Whether the game has this sound now. Asked first, because playing one it doesn't have writes an error every time.
    /// The game's own lookup is private and uses types of a library HundoBuddy isn't built with, hence the reflection.
    /// </summary>
    public static bool Exists(string path)
    {
        if (!Resolve())
        {
            return true; // Can't tell. Playing it does no harm.
        }
        return _describe.Invoke(null, new object[] { path, null }).ToString() == "OK";
    }

    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            _describe = Array.Find(typeof(FMODUWE).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static),
                m => m.Name == "GetEventDescription" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(string));
        }
        return _describe != null;
    }

    public static FMODAsset Asset(string path)
    {
        var asset = ScriptableObject.CreateInstance<FMODAsset>();
        asset.hideFlags = HideFlags.HideAndDontSave; // Or the game throws it away with the next world.
        asset.path = path;
        return asset;
    }
}
