using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HundoBuddy;

/// <summary>
/// Spray a friend with the fire extinguisher, and they have foam on them.
///
/// Your game only finds out whom your jet hits and tells theirs. Theirs decides, because it knows how they are: nobody is
/// foamed while their air is low, while they are badly hurt, or while the ship around them burns or leaks. If it is all
/// right, foam lands at the edge of their view (see FoamView) and their game tells everybody, so that you see it on their
/// avatar (see FoamBody). As long as that answer keeps coming, the jet costs no foam from your bottle.
/// </summary>
internal static class FoamFight
{
    // What a Foam message says. Never change a number: older versions know them.
    private const byte Hit = 0, Foamed = 1, Wiped = 2;

    private const float LookEvery = 0.1f, TellEvery = 0.25f, FreeFor = 0.9f; // Seconds.
    private const float WipedEvery = 0.5f;

    private static readonly HookGuard Guard = new("spraying a friend");
    private static readonly List<ushort> Friends = new();
    private static readonly Dictionary<ushort, FoamBody> Bodies = new();
    private static readonly Dictionary<ushort, float> FoamedAt = new();
    private static ushort? _target; // Whom your jet hits right now.
    private static float _nextLook, _nextHit, _nextCheck, _nextWiped, _nextLight, _light = 1f;
    private static bool _explained;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "FireExtinguisher", "UseExtinguisher", typeof(FoamFight), prefix: nameof(Spray_Prefix));
        PeerEvents.Listen(PeerEvents.Foam, Received);
    }

    // ---------- You spray ----------

    // Prefix on FireExtinguisher.UseExtinguisher(float douseAmount, float expendAmount), which runs every frame while it
    // sprays. A fire in the way is still put out.
    public static void Spray_Prefix(FireExtinguisher __instance, ref float __1)
    {
        if (!Guard.On || !Playtime.SprayFriends.Value || !HandSync.AnyPeer)
        {
            return;
        }
        try
        {
            float now = Time.unscaledTime;
            if (now >= _nextLook)
            {
                _nextLook = now + LookEvery;
                _target = Aim(__instance);
            }
            if (_target is not ushort friend)
            {
                return;
            }
            if (now >= _nextHit)
            {
                _nextHit = now + TellEvery;
                PeerEvents.Send(PeerEvents.Foam, Hit, new Vector3(friend, 0f, 0f), Quaternion.identity);
            }
            if (FoamedAt.TryGetValue(friend, out float at) && now - at < FreeFor)
            {
                __1 = 0f;
            }
        }
        catch (Exception e)
        {
            _target = null;
            Guard.Failed(e);
        }
    }

    /// <summary>The nearest friend in the jet, or null.</summary>
    private static ushort? Aim(FireExtinguisher bottle)
    {
        Camera camera = MainCamera.camera;
        if (!camera || !bottle.fxControl || !Inventory.main || Inventory.main.GetHeldTool() != bottle)
        {
            return null;
        }
        // In VR the jet goes where your hand points. On a monitor it goes to the middle of the screen.
        Transform nozzle = XRSettings.enabled ? bottle.fxControl.transform : camera.transform;
        Vector3 from = nozzle.position, way = nozzle.forward;
        ushort? best = null;
        float nearest = float.MaxValue;
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            object friend = NitroxBridge.FindRemote(id);
            GameObject model = NitroxBridge.ModelOf(friend);
            if (!model || !model.activeInHierarchy || NitroxBridge.SubRootOf(friend) != Player.main.currentSub)
            {
                continue; // Not there to be seen, or there is a hull between you.
            }
            Vector3 eyes = model.transform.TransformPoint(HandSync.AvatarEyes), chest = eyes - model.transform.up * 0.4f;
            float distance = (eyes - from).sqrMagnitude;
            if (distance < nearest && (FoamRules.Hits(from, way, eyes) || FoamRules.Hits(from, way, chest))
                && IsClear(from, eyes, NitroxBridge.BodyOf(friend)))
            {
                nearest = distance;
                best = id;
            }
        }
        return best;
    }

    /// <summary>Whether nothing is between the nozzle and their face, apart from their own mask and what they hold.</summary>
    private static bool IsClear(Vector3 from, Vector3 eyes, GameObject body)
    {
        int solid = ~((1 << LayerID.Player) | (1 << LayerID.Useable) | (1 << LayerID.Trigger));
        return !Physics.Linecast(from, eyes, out RaycastHit wall, solid, QueryTriggerInteraction.Ignore)
               || (body && wall.collider.transform.IsChildOf(body.transform)) || (wall.point - eyes).sqrMagnitude < 0.09f;
    }

    // ---------- Somebody is foamed ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!NitroxBridge.InSession(out ushort me) || !Playtime.SprayFriends.Value)
        {
            return;
        }
        float now = Time.unscaledTime;
        object friend = NitroxBridge.FindRemote(sender);
        switch (data)
        {
            case Hit when Mathf.RoundToInt(position.x) == me && MayBeFoamed():
                FoamView.Add(SideOf(NitroxBridge.BodyOf(friend)));
                PeerEvents.Send(PeerEvents.Foam, Foamed, Vector3.zero, Quaternion.identity);
                Explain(friend, sender);
                break;
            case Foamed:
                FoamedAt[sender] = now;
                GameObject model = NitroxBridge.ModelOf(friend);
                if (model)
                {
                    if (!Bodies.TryGetValue(sender, out FoamBody body))
                    {
                        Bodies[sender] = body = new FoamBody();
                    }
                    body.Add(model, now);
                }
                break;
            case Wiped when Bodies.TryGetValue(sender, out FoamBody face):
                face.Wipe(now);
                break;
        }
    }

    private static bool MayBeFoamed()
    {
        Player player = Player.main;
        return player && player.IsAlive() && !player.cinematicModeActive && !WaitScreen.IsWaiting && !player.currentMountedVehicle
            && FoamRules.MayBeFoamed(player.GetOxygenAvailable(), player.GetOxygenCapacity(), player.liveMixin.GetHealthFraction(),
                ShipTrouble.In(player.currentSub));
    }

    /// <summary>On which side of your view somebody stands: -1 left, 1 right.</summary>
    private static float SideOf(GameObject body)
    {
        Camera camera = MainCamera.camera;
        return body && camera
            ? camera.transform.InverseTransformDirection((body.transform.position - camera.transform.position).normalized).x : 0f;
    }

    private static void Explain(object friend, ushort id)
    {
        if (_explained)
        {
            return;
        }
        _explained = true;
        string how = XRSettings.enabled ? "Wave a hand in front of your face to wipe it off." : "It slides off by itself.";
        GameMessages.Show($"{NitroxBridge.NameOf(friend, id)} is spraying you with foam. {how}",
            logged: "A friend is spraying you with foam. " + how);
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (FoamView.Count > 0)
        {
            if (now >= _nextCheck)
            {
                _nextCheck = now + 0.25f;
                if (!Playtime.SprayFriends.Value || !MayBeFoamed())
                {
                    FoamView.Clear();
                }
            }
            if (FoamView.Tick() && now >= _nextWiped)
            {
                _nextWiped = now + WipedEvery;
                PeerEvents.Send(PeerEvents.Foam, Wiped, Vector3.zero, Quaternion.identity);
            }
        }
        foreach (FoamBody body in Bodies.Values)
        {
            if (body.Count > 0)
            {
                if (now >= _nextLight)
                {
                    _nextLight = now + 0.5f;
                    _light = FoamMesh.LightHere();
                }
                body.Tick(now, _light);
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        FoamView.Clear();
        foreach (FoamBody body in Bodies.Values)
        {
            body.Remove();
        }
        Bodies.Clear();
        FoamedAt.Clear();
        _target = null;
        _explained = false;
    }
}
