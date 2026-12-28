using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Seaglide in a friend's hand.
///
/// Nitrox puts a copy of it in the avatar's hand, and that copy runs the same code as your own. Most of that code waits
/// for "the player using it", which a copy never has, so a friend raced past in silence, with a still propeller and
/// without bubbles. The rest doesn't wait: the copy used up its battery for the torch in your game too, and told
/// everyone so, and its map glow followed your own A button.
///
/// So a copy gets its answers from here. The friend's game says when the motor runs and whether their map is on. A
/// friend without HundoBuddy, or with an older one, doesn't say, but whoever holds a Seaglide only swims fast with it.
/// </summary>
internal static class GlideFriends
{
    /// <summary>What a game says about the Seaglide its player holds, in the one byte of the event.</summary>
    internal const byte MotorRuns = 1, MapIsOn = 2;

    private const string ChestPath = "export_skeleton/head_rig/neck/chest";
    private const string HandPath = ChestPath + "/clav_R/clav_R_aim/shoulder_R/elbow_R/hand_R/attach1"; // Where Nitrox puts tools.
    private const float LookEvery = 0.25f;
    private const int GlowingPart = 1; // Which material of the housing glows with the map.
    private const int MaxFailures = 5;

    // How a friend's motor sounds. The game made that sound for the player's own ears: it is equally loud everywhere and
    // comes from no direction. Not constants, so they can be tried out while the game runs.
    private static float _loudest = 0.6f, _heardFrom = 40f, _throughAHull = 0.35f, _toTheSide = 0.7f;

    internal sealed class Friend
    {
        public ushort Id;
        public object Remote;
        public GameObject Body, Model;
        public Transform Hand, Chest;
        public Transform Hips, LeftAnkle, RightAnkle; // Null when this avatar has other bones.
        public RemoteMotionSmoother Smoother;
        public Animator View;
        public Seaglide Glide;        // The last one seen in that hand.
        public EngineRpmSFXManager Motor;
        public bool Swims;            // Outside, and not in a vehicle.
        public bool IsHere;
        public readonly MotorGuess Guess = new();

        /// <summary>Whether they hold a Seaglide right now.</summary>
        public bool Holds => Glide && Hand && Glide.transform.parent == Hand && Glide.gameObject.activeInHierarchy;
    }

    private static readonly List<Friend> Friends = new();
    private static readonly List<ushort> Ids = new();
    private static readonly Dictionary<ushort, byte> Said = new();
    private static Action<Seaglide, bool> _showTrail;
    private static float _nextLook;
    private static int _failures;

    public static void Register()
    {
        try
        {
            _showTrail = AccessTools.MethodDelegate<Action<Seaglide, bool>>(AccessTools.Method(typeof(Seaglide), "SetVFXActive"));
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"A friend's Seaglide stays as Nitrox shows it in this version of the game: {e.Message}");
            return;
        }
        Hooks.Add(Hooks.Game, "Seaglide", "UpdateActiveState", typeof(GlideFriends), prefix: nameof(ActiveState_Prefix));
        Hooks.Add(Hooks.Game, "Seaglide", "UpdateEnergy", typeof(GlideFriends), prefix: nameof(Energy_Prefix));
        Hooks.Add(Hooks.Game, "ToggleLights", "UpdateLightEnergy", typeof(GlideFriends), prefix: nameof(LightEnergy_Prefix));
        Hooks.Add(Hooks.Game, "VehicleInterface_MapController", "Update", typeof(GlideFriends), prefix: nameof(Map_Prefix));
        Hooks.Add(Hooks.Game, "EngineRpmSFXManager", "Update", typeof(GlideFriends), postfix: nameof(Motor_Postfix));
        PeerEvents.Listen(PeerEvents.GlideMotor, (sender, data, _, _) => Said[sender] = data);
    }

    /// <summary>The friend whose hand this Seaglide is in, or null. Also notes a new one.</summary>
    internal static Friend Of(Seaglide glide)
    {
        if (Friends.Count == 0 || !glide)
        {
            return null;
        }
        Transform hand = glide.transform.parent;
        foreach (Friend friend in Friends)
        {
            if (hand && friend.Hand == hand)
            {
                if (!ReferenceEquals(friend.Glide, glide))
                {
                    PutAway(friend);
                    friend.Glide = glide;
                    friend.Motor = glide.engineRPMManager;
                }
                return friend;
            }
        }
        return null;
    }

    internal static Friend Find(ushort id)
    {
        foreach (Friend friend in Friends)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }
        return null;
    }

    /// <summary>Everyone whose avatar is here. Don't change it.</summary>
    internal static List<Friend> All => Friends;

    /// <summary>Whether the map and the glow of this Seaglide are switched here. GlideMap leaves it alone then.</summary>
    internal static bool ShowsMapOf(Seaglide glide)
    {
        if (_showTrail == null || _failures > MaxFailures) // Not set up, or it keeps failing.
        {
            return false;
        }
        try
        {
            return Of(glide) != null;
        }
        catch (Exception e)
        {
            Failed(e);
            return false;
        }
    }

    // ---------- What the copy does ----------

    // Prefix on Seaglide.UpdateActiveState(), which decides every frame whether the motor runs. The propeller, the sound
    // and the bubbles all follow from that.
    public static bool ActiveState_Prefix(Seaglide __instance, ref bool ___activeState, Player ___usingPlayer)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            if (___usingPlayer is not null)
            {
                return !(GlideTow.Pulls && Rests(__instance, ref ___activeState));
            }
            Friend friend = Of(__instance);
            if (friend == null)
            {
                return true;
            }
            GameObject tube = __instance.screenEffectModel; // Streaks around the eyes of whoever holds it.
            if (tube && tube.activeSelf)
            {
                tube.SetActive(false);
            }
            bool runs = Runs(friend);
            if (runs != ___activeState)
            {
                ___activeState = runs;
                _showTrail(__instance, runs);
            }
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    /// <summary>Your own, while a friend's Seaglide pulls you: it stays in your hand, but its motor is off.</summary>
    private static bool Rests(Seaglide mine, ref bool runs)
    {
        if (runs)
        {
            runs = false;
            _showTrail(mine, false);
        }
        return true;
    }

    /// <summary>Whether the motor of the Seaglide in this friend's hand runs.</summary>
    internal static bool Runs(Friend friend) => friend.Holds
        && (Said.TryGetValue(friend.Id, out byte said) ? (said & MotorRuns) != 0 : friend.Guess.Runs && friend.Glide.HasEnergy());

    // Prefix on Seaglide.UpdateEnergy(). The battery is used up in the friend's own game, which shares what is left.
    public static bool Energy_Prefix(Seaglide __instance, Player ___usingPlayer) =>
        ___usingPlayer is not null || !IsFriends(__instance.toggleLights);

    // Prefix on ToggleLights.UpdateLightEnergy(), for the same reason. Seamoths have one of these too.
    public static bool LightEnergy_Prefix(ToggleLights __instance) => !IsFriends(__instance);

    private static bool IsFriends(ToggleLights torch)
    {
        if (_failures > MaxFailures)
        {
            return false;
        }
        try
        {
            foreach (Friend friend in Friends)
            {
                if (friend.Holds && ReferenceEquals(friend.Glide.toggleLights, torch))
                {
                    return true;
                }
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return false;
    }

    // Prefix on VehicleInterface_MapController.Update(), which reads your own map button for every Seaglide around you.
    // The game never loads the ground for a copy, so there is a glow to show, but no map and nothing for the dot to mark.
    public static bool Map_Prefix(VehicleInterface_MapController __instance, MiniWorld ___miniWorld,
        Renderer ___seaglideIllumRenderer, MaterialPropertyBlock ___seaglideIllumPropertyBlock)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            Friend friend = Of(__instance.seaglide);
            if (friend == null)
            {
                return true;
            }
            bool on = Said.TryGetValue(friend.Id, out byte said) && (said & MapIsOn) != 0;
            if (___miniWorld)
            {
                ___miniWorld.active = false;
                Show(___miniWorld.gameObject, false); // Or it goes on moving and drawing a map that can't be seen.
            }
            Show(__instance.playerDot, false);
            Show(__instance.lightVfx, on);
            ___seaglideIllumRenderer.GetPropertyBlock(___seaglideIllumPropertyBlock, GlowingPart);
            Color glow = ___seaglideIllumPropertyBlock.GetColor(ShaderPropertyID._GlowColor);
            ___seaglideIllumPropertyBlock.SetColor(ShaderPropertyID._GlowColor, Color.Lerp(glow, on ? Color.white : Color.black, Time.deltaTime));
            ___seaglideIllumRenderer.SetPropertyBlock(___seaglideIllumPropertyBlock, GlowingPart);
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    private static void Show(GameObject part, bool on)
    {
        if (part.activeSelf != on)
        {
            part.SetActive(on);
        }
    }

    // ---------- How it sounds ----------

    // Postfix on EngineRpmSFXManager.Update(), which starts and stops the sound. A new start begins at full volume, so
    // this has to come right after it. Seamoths and Cyclopses have one of these as well.
    public static void Motor_Postfix(EngineRpmSFXManager __instance)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            foreach (Friend friend in Friends)
            {
                if (ReferenceEquals(friend.Motor, __instance) && friend.Holds)
                {
                    Place(__instance);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Place(EngineRpmSFXManager motor)
    {
        if (!motor.engineRpmSFX.playing && !(motor.engineRevUp && motor.engineRevUp.playing))
        {
            return;
        }
        Transform ears = MainCamera.camera ? MainCamera.camera.transform : null;
        if (!ears)
        {
            return;
        }
        Vector3 way = motor.transform.position - ears.position;
        float distance = way.magnitude;
        float volume = !GlideTogether.HearFriends.Value ? 0f
            : Loudness(distance, _heardFrom) * _loudest * (Inside(Player.main) ? _throughAHull : 1f);
        float side = distance > 0.01f ? Vector3.Dot(ears.right, way) / distance * _toTheSide : 0f;
        Mix(motor, volume, side);
    }

    private static bool Inside(Player player) =>
        player && (player.currentSub || player.currentMountedVehicle || player.currentEscapePod);

    private static void Mix(EngineRpmSFXManager motor, float volume, float side)
    {
        Mix(motor.engineRpmSFX, volume, side);
        Mix(motor.engineRevUp, volume, side);
    }

    private static void Mix(FMOD_CustomEmitter sound, float volume, float side)
    {
        if (!sound)
        {
            return;
        }
        FMOD.Studio.EventInstance playing = sound.GetEventInstance();
        if (playing.hasHandle())
        {
            playing.setVolume(volume);
            if (playing.getChannelGroup(out FMOD.ChannelGroup group) == FMOD.RESULT.OK) // Not before it has really begun.
            {
                group.setPan(side);
            }
        }
    }

    /// <summary>From 1 right here to 0 where it can't be heard any more, falling quickly at first, as sound does.</summary>
    internal static float Loudness(float distance, float reach)
    {
        float left = Mathf.Clamp01(1f - distance / reach);
        return left * left;
    }

    // ---------- Who is here ----------

    /// <summary>Called every frame, and does its work a few times a second.</summary>
    /// <returns>Whether somebody new has started to move, so their game has finished loading.</returns>
    public static bool Tick(float now)
    {
        if (now < _nextLook)
        {
            return false;
        }
        bool somebodyNew = false;
        _nextLook = now + LookEvery;
        NitroxBridge.RemotePlayerIds(Ids);
        for (int i = Friends.Count - 1; i >= 0; i--)
        {
            Friend friend = Friends[i];
            if (!friend.Model || !Ids.Contains(friend.Id))
            {
                PutAway(friend);
                Friends.RemoveAt(i);
                if (!Ids.Contains(friend.Id))
                {
                    Said.Remove(friend.Id); // Whoever comes back may have come back without HundoBuddy.
                }
            }
        }
        foreach (ushort id in Ids)
        {
            Friend friend = Find(id) ?? Meet(id);
            if (friend == null)
            {
                continue;
            }
            if (friend.Glide is not null && !friend.Holds)
            {
                PutAway(friend);
            }
            friend.Swims = friend.Model.activeInHierarchy && !NitroxBridge.SubRootOf(friend.Remote)
                && !NitroxBridge.InVehicleOrChair(friend.Remote) && friend.View.GetBool("is_underwater");
            friend.Guess.See(friend.Model.transform.position, friend.Swims && friend.Glide is not null, now);
            if (friend.Glide is not null)
            {
                TorchOwner.Follow(friend.Glide);
            }
            if (!friend.IsHere && friend.Model.activeInHierarchy) // Nitrox shows an avatar from its first movement on.
            {
                friend.IsHere = somebodyNew = true;
            }
        }
        return somebodyNew;
    }

    /// <summary>Null while their avatar isn't there yet, or can't hold tools.</summary>
    private static Friend Meet(ushort id)
    {
        object remote = NitroxBridge.FindRemote(id);
        GameObject body = NitroxBridge.BodyOf(remote), model = NitroxBridge.ModelOf(remote);
        Transform hand = model ? model.transform.Find(HandPath) : null;
        Animator view = model ? model.GetComponent<Animator>() : null;
        if (!body || !hand || !view)
        {
            return null;
        }
        var friend = new Friend { Id = id, Remote = remote, Body = body, Model = model, Hand = hand, View = view };
        friend.Chest = model.transform.Find(ChestPath);
        friend.Smoother = body.GetComponent<RemoteMotionSmoother>();
        if (friend.Chest)
        {
            foreach (Transform bone in friend.Chest.GetComponentsInChildren<Transform>(true)) // The hips hang on the chest here.
            {
                switch (bone.name)
                {
                    case "hips":
                        friend.Hips = bone;
                        break;
                    case "ankle_L":
                        friend.LeftAnkle = bone;
                        break;
                    case "ankle_R":
                        friend.RightAnkle = bone;
                        break;
                }
            }
        }
        Friends.Add(friend);
        return friend;
    }

    /// <summary>Their Seaglide is out of their hand. It may be yours next, so its sound goes back to normal.</summary>
    private static void PutAway(Friend friend)
    {
        if (friend.Motor)
        {
            Mix(friend.Motor, 1f, 0f);
        }
        friend.Glide = null;
        friend.Motor = null;
        friend.Guess.Stop();
    }

    public static void Reset()
    {
        foreach (Friend friend in Friends)
        {
            PutAway(friend);
        }
        Friends.Clear();
        Said.Clear();
        _nextLook = 0f;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("glide-friends", $"Couldn't show a friend's Seaglide running: {e}");
    }
}

/// <summary>
/// Whether a Seaglide's motor runs, judged only by how fast its holder swims. Two speeds, so it doesn't flicker: nobody
/// swims as fast as the first one by coasting, and below the second one they are only drifting.
/// </summary>
internal sealed class MotorGuess
{
    internal const float Starts = 3f, Stops = 2f; // Metres per second.
    private const float Jump = 40f;               // Faster than this, they were moved.

    private Vector3 _place;
    private float _at = float.NegativeInfinity;

    public bool Runs { get; private set; }

    /// <summary>Called a few times a second with where they are.</summary>
    public void See(Vector3 place, bool canRun, float now)
    {
        float time = now - _at;
        float speed = time > 0f && time < 1f ? (place - _place).magnitude / time : 0f;
        _place = place;
        _at = now;
        Runs = canRun && speed < Jump && speed > (Runs ? Stops : Starts);
    }

    public void Stop() => Runs = false;
}
