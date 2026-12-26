using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The game's own sounds for picking a thing up and for using it up, somewhere in the world.</summary>
internal static class ItemSounds
{
    private static readonly Dictionary<string, FMODAsset> Known = new(); // Null for one the game doesn't have.

    public static void PickUp(TechType type, Vector3 place) => Play(TechData.GetSoundPickup(type), place, 1f);

    /// <summary>Eating, drinking or a first aid kit.</summary>
    public static void Use(TechType type, Vector3 place, float volume = 1f) => Play(TechData.GetSoundUse(type), place, volume);

    private static void Play(string path, Vector3 place, float volume)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }
        if (!Known.TryGetValue(path, out FMODAsset sound))
        {
            Known[path] = sound = GameSounds.Exists(path) ? GameSounds.Asset(path) : null;
        }
        if (sound)
        {
            FMODUWE.PlayOneShot(sound, place, volume);
        }
    }
}
