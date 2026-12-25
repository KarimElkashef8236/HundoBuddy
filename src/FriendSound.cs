using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Plays the sound of a tool in a friend's hand.
///
/// Nitrox sends the sounds on its own list. Most tools aren't on it, so a friend repaired, scanned and built in
/// silence. Those sounds are part of the tool, which is in the avatar's hand anyway, so they only have to be played.
///
/// The game made some of them for the player's own ears: they sound the same everywhere. So how loud they are is set
/// here, from how far away the friend is.
/// </summary>
internal static class FriendSound
{
    internal const float Near = 2f, Far = 20f;

    /// <summary>Called every frame for as long as it should sound.</summary>
    public static void Loop(FMOD_CustomEmitter sound)
    {
        if (!sound || !sound.asset)
        {
            return;
        }
        if (!ToolsTogether.ToolSounds.Value)
        {
            sound.Stop(); // Some tools start it by themselves.
            return;
        }
        if (!sound.playing)
        {
            sound.followParent = true;
            sound.Play();
        }
        sound.GetEventInstance().setVolume(Loudness(FromYou(sound.transform.position)));
    }

    public static void Stop(FMOD_CustomEmitter sound)
    {
        if (sound)
        {
            sound.Stop();
        }
    }

    /// <summary>An emitter of our own on the tool, for a tool whose sound isn't one that can move with it.</summary>
    public static FMOD_CustomEmitter Make(FMODAsset asset, Transform tool)
    {
        var holder = new GameObject("HundoBuddy tool sound");
        holder.transform.SetParent(tool, false);
        FMOD_CustomEmitter sound = holder.AddComponent<FMOD_CustomLoopingEmitter>();
        sound.SetAsset(asset); // Now, because Nitrox asks for it as soon as the emitter wakes up.
        return sound;
    }

    public static void Once(FMODAsset asset, Vector3 place, float volume = 1f)
    {
        float heard = asset && ToolsTogether.ToolSounds.Value ? volume * Loudness(FromYou(place)) : 0f;
        if (heard > 0.01f)
        {
            FMODUWE.PlayOneShot(asset, place, heard);
        }
    }

    /// <summary>Full when they are next to you, and nothing from twenty metres.</summary>
    internal static float Loudness(float distance)
    {
        float left = Mathf.Clamp01((Far - distance) / (Far - Near));
        return left * left;
    }

    private static float FromYou(Vector3 place)
    {
        Camera camera = MainCamera.camera;
        return camera ? (camera.transform.position - place).magnitude : Far;
    }
}
