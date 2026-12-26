using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Stroke the cuddlefish with your own hand.
///
/// In VR the text said "Play with fish", but the click did nothing: the game's little scenes with the fish take over
/// your view, so they are off in VR. Now an empty hand on the fish does it. It makes its happy sound and one of the
/// moves it makes by itself, your hand feels it purr, and friends hear and see it too. Your view stays yours.
/// And where the click would do nothing, the text shows the fish's name instead.
/// </summary>
internal static class PetTouch
{
    private const string Purr = "event:/creature/cute_fish/interact_petting";
    // From the middle of the fish to your wrist. The fish is about 0.3 m either way, and your palm is 0.1 m further on.
    private const float Reach = 0.42f, Near = 2f;
    private const float RestFor = 0.3f, PauseFor = 6f, MoveFor = 0.3f;
    private const int MaxFailures = 5;

    private static ConfigEntry<bool> _on;
    private static Func<CuteFishHandTarget, bool> _allowed;
    private static readonly Dictionary<string, FMODAsset> Sounds = new();
    private static CuteFish _touched, _moving;
    private static string _move;
    private static float _touchedSince, _nextStroke, _moveUntil;
    private static int _failures;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "StrokeTheCuddlefish", true,
        "In VR: lay an empty hand on a cuddlefish to stroke it. It makes a happy sound and a little move, and your friends see it too.");

    public static void Register()
    {
        WorldNews.Listen(WorldNews.Petted, Received);
        var allowed = AccessTools.Method(typeof(CuteFishHandTarget), "AllowedToInteract");
        if (allowed != null)
        {
            _allowed = (Func<CuteFishHandTarget, bool>)Delegate.CreateDelegate(typeof(Func<CuteFishHandTarget, bool>), allowed);
            Hooks.Add(Hooks.Game, "CuteFishHandTarget", "OnHandHover", typeof(PetTouch), postfix: nameof(Hover_Postfix));
        }
    }

    // Postfix on CuteFishHandTarget.OnHandHover. The line below it, "stay" or "follow", is right and stays.
    public static void Hover_Postfix(CuteFishHandTarget __instance)
    {
        if (_failures > MaxFailures || !GameOptions.GetVrAnimationMode())
        {
            return;
        }
        try
        {
            if (_allowed(__instance))
            {
                HandReticle.main.SetText(HandReticle.TextType.Hand, TechType.Cutefish.AsString(), true);
            }
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("pet-text", $"Couldn't change the text at a cuddlefish: {e}");
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (_move != null && now >= _moveUntil)
        {
            EndMove();
        }
        if (!Hooks.SubmersedVr || PetSync.All.Count == 0 || !_on.Value || now < _nextStroke || !MainCamera.camera)
        {
            return;
        }
        CuteFish fish = Nearby(MainCamera.camera.transform.position);
        if (!fish || !HandsFree(out bool left, out bool right) || !HandSync.LocalHands(out Transform leftHand, out Transform rightHand))
        {
            _touched = null;
            return;
        }
        Vector3 at = fish.transform.position;
        left &= (leftHand.position - at).sqrMagnitude < Reach * Reach;
        right &= (rightHand.position - at).sqrMagnitude < Reach * Reach;
        if (!left && !right)
        {
            _touched = null;
        }
        else if (!ReferenceEquals(_touched, fish))
        {
            _touched = fish;
            _touchedSince = now;
        }
        else if (now - _touchedSince >= RestFor)
        {
            _nextStroke = now + PauseFor;
            Haptics.Hand hand = left && right ? Haptics.Hand.Both : left ? Haptics.Hand.Left : Haptics.Hand.Right;
            for (int i = 0; i < 3; i++)
            {
                Haptics.Buzz(hand, 0.35f, 30f, 0.35f, i * 0.45f);
            }
            Enjoy(fish);
            if (NitroxBridge.TryGetId(fish.gameObject, out Guid id))
            {
                WorldNews.Send(WorldNews.Petted, id);
            }
        }
    }

    public static void Reset()
    {
        EndMove();
        _touched = null;
    }

    /// <summary>Something else happens with your hand on the fish, so don't take that for stroking.</summary>
    internal static void HoldOff(float seconds)
    {
        _nextStroke = Mathf.Max(_nextStroke, Time.unscaledTime + seconds);
        _touched = null;
    }

    /// <summary>A living cuddlefish within two metres, or null.</summary>
    internal static CuteFish Nearby(Vector3 me)
    {
        foreach (PetSync.Pet pet in PetSync.All)
        {
            CuteFish fish = pet.Fish;
            if (fish && (fish.transform.position - me).sqrMagnitude < Near * Near && fish.gameObject.activeInHierarchy
                && fish.liveMixin && fish.liveMixin.IsAlive())
            {
                return fish;
            }
        }
        return null;
    }

    /// <summary>Which of your hands hold nothing, while you are on your own feet or swimming.</summary>
    /// <param name="alsoSeated">Also at the helm or in a vehicle.</param>
    internal static bool HandsFree(out bool left, out bool right, bool alsoSeated = false)
    {
        left = right = false;
        Player player = Player.main;
        if (!player || !Inventory.main || WaitScreen.IsWaiting || (player.cinematicModeActive && !(alsoSeated && HelmControls.Steering()))
            || (!alsoSeated && (player.isPiloting || player.currentMountedVehicle)))
        {
            return false;
        }
        PDA pda = player.GetPDA();
        left = !(pda && pda.isInUse) && !HandDesk.Busy(0) && !HelmWheel.IsHolding(true) && !ShipHands.IsHolding(true);
        right = Inventory.main.GetHeld() == null && !HandDesk.Busy(1) && !HelmWheel.IsHolding(false) && !ShipHands.IsHolding(false);
        return left || right;
    }

    private static void Received(ushort sender, int flags, Guid id, long extra)
    {
        GameObject body = NitroxBridge.FindObject(id);
        if (body && body.TryGetComponent(out CuteFish fish))
        {
            Enjoy(fish);
        }
    }

    private static void Enjoy(CuteFish fish)
    {
        string[] moves = fish.playAnimation.animationParams;
        // A short push starts the move, as the game does it when the fish is happy to see you.
        Play(fish, Purr, moves != null && moves.Length > 0 ? moves.GetRandom() : null, MoveFor);
    }

    /// <summary>The fish makes a sound and a move, only in this game.</summary>
    /// <param name="move">What the game calls it, or null for none.</param>
    /// <param name="seconds">How long to ask for it. Some moves stop as soon as nobody asks for them any more.</param>
    internal static void Play(CuteFish fish, string sound, string move, float seconds)
    {
        if (!Sounds.TryGetValue(sound, out FMODAsset asset))
        {
            Sounds[sound] = asset = GameSounds.Exists(sound) ? GameSounds.Asset(sound) : null;
        }
        if (asset)
        {
            Utils.PlayFMODAsset(asset, fish.transform);
        }
        EndMove();
        if (move != null && fish.GetAnimator())
        {
            _move = move;
            _moving = fish;
            _moveUntil = Time.unscaledTime + seconds;
            SafeAnimator.SetBool(fish.GetAnimator(), _move, true);
        }
    }

    private static void EndMove()
    {
        if (_move != null && _moving && _moving.GetAnimator())
        {
            SafeAnimator.SetBool(_moving.GetAnimator(), _move, false);
        }
        _move = null;
        _moving = null;
    }
}
