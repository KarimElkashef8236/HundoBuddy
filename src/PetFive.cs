using System;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A high five with the cuddlefish: clap your palm against it, and it gives you its fin.
///
/// The game has that as one of its little scenes, which take over your view and are off in VR. Its move and its sound
/// are there all the same. A hand that rests on the fish strokes it (see PetTouch). One that comes fast is a high five.
/// </summary>
internal static class PetFive
{
    private const string Clap = "event:/creature/cute_fish/interact_hifive";
    private const float LastsFor = 2.6f, NextAfter = 4f, Sample = 0.04f;

    // From the middle of the fish to your palm, in metres, and how fast the hand has to be, in metres a second.
    private static float _reach = 0.34f, _fast = 0.9f;

    private static readonly ShipSystems.Faults Trouble = new("pet-five", "Couldn't give a cuddlefish a high five");
    private static readonly Vector3[] Was = new Vector3[2];
    private static Vector3 _fishWas;

    private static ConfigEntry<bool> _on;
    private static float _wasAt, _next;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "HighFiveTheCuddlefish", true,
        "In VR: clap an empty hand against a cuddlefish and it gives you a high five with its fin. Your friends see it too.");

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || Trouble.Off || PetSync.All.Count == 0 || !_on.Value || Time.unscaledTime < _next
            || !MainCamera.camera || !ShipHome.InSession)
        {
            return;
        }
        try
        {
            Look(MainCamera.camera.transform.position, Time.unscaledTime);
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    private static void Look(Vector3 eyes, float now)
    {
        float passed = now - _wasAt;
        if (passed < Sample)
        {
            return;
        }
        CuteFish fish = PetTouch.Nearby(eyes);
        if (!fish || !PetTouch.HandsFree(out bool left, out bool right) || !PetHands.Palms(out Vector3 leftPalm, out Vector3 rightPalm))
        {
            _wasAt = 0f;
            return;
        }
        // Seen from your head, so that neither your own swimming nor the ship's counts.
        Vector3 leftNow = leftPalm - eyes, rightNow = rightPalm - eyes, at = fish.transform.position - eyes;
        bool leftClaps = left && IsClap(Was[0], leftNow, _fishWas, at, passed);
        bool rightClaps = right && IsClap(Was[1], rightNow, _fishWas, at, passed);
        Was[0] = leftNow;
        Was[1] = rightNow;
        _fishWas = at;
        _wasAt = now;
        if (!leftClaps && !rightClaps)
        {
            return;
        }
        _next = now + NextAfter;
        Haptics.Buzz(leftClaps && rightClaps ? Haptics.Hand.Both : leftClaps ? Haptics.Hand.Left : Haptics.Hand.Right, 0.08f, 130f, 1f);
        PetTouch.HoldOff(LastsFor + 1f);
        Show(fish);
        if (NitroxBridge.TryGetId(fish.gameObject, out Guid id))
        {
            ShipPet.Send(ShipPet.Five, id);
        }
    }

    /// <summary>Whether the hand came to the fish fast enough. After a pause there is nothing to compare with.</summary>
    internal static bool IsClap(Vector3 before, Vector3 now, Vector3 fishBefore, Vector3 fish, float passed)
    {
        Vector3 way = now - before;
        // It has to come nearer, too. A hand that keeps up with a fish swimming by, to stroke it, is fast as well.
        if ((before - fishBefore).magnitude - (now - fish).magnitude < _fast * 0.5f * passed)
        {
            return false;
        }
        return passed < 0.15f && (now - fish).sqrMagnitude < _reach * _reach && way.sqrMagnitude > _fast * _fast * passed * passed
               && Vector3.Dot(way, fish - before) > 0f;
    }

    /// <summary>A friend gave one a high five.</summary>
    public static void Heard(Guid id)
    {
        GameObject body = NitroxBridge.FindObject(id);
        if (body && body.TryGetComponent(out CuteFish fish))
        {
            Show(fish);
        }
    }

    private static void Show(CuteFish fish) => PetTouch.Play(fish, Clap, "lowfive", LastsFor);
}
