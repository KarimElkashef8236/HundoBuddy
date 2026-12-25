using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Brings the tool in a friend's hand to life.
///
/// Nitrox puts the tool there, but a tool only does something for the player who holds it. The heat blade stayed cold,
/// a burning flare dark, the builder had no beams, and what the propulsion cannon carried floated along by itself.
///
/// Whatever can be seen from the tool alone is done as soon as it appears in the hand. For the rest the friend's
/// HundoBuddy says what they are doing, see ToolNews. Only what you see and hear: nothing here builds or moves things.
/// </summary>
internal static class FriendTools
{
    private sealed class Friend
    {
        public ushort Id;
        public Transform Hand;
        public PlayerTool Tool;
        public HeldLook Look;
        public int Frames; // How long the tool has been in the hand.
        public ToolNews.Work Work;
        public Guid ThingId;
        public GameObject Thing;
    }

    private const float LookEvery = 1f;
    private const int ReadyAfter = 3; // A tool's own setup has to run first. It would turn everything off again.

    private static readonly List<Friend> Friends = new();
    private static readonly List<ushort> Ids = new();
    private static float _nextLook;

    public static void Tick()
    {
        if (!NitroxBridge.InSession(out _))
        {
            Reset();
            return;
        }
        if (Time.unscaledTime >= _nextLook)
        {
            LookAround();
        }
        foreach (Friend friend in Friends)
        {
            Follow(friend);
        }
    }

    public static void Reset()
    {
        foreach (Friend friend in Friends)
        {
            friend.Look?.End();
        }
        Friends.Clear();
        _nextLook = 0f;
    }

    /// <summary>Whether this is part of what a friend has in their hand.</summary>
    public static bool Holds(Component part)
    {
        foreach (Friend friend in Friends)
        {
            if (friend.Tool && part.transform.IsChildOf(friend.Tool.transform))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the beams of this builder are drawn here, because a friend is using it.</summary>
    public static bool IsBuilding(BuilderTool tool)
    {
        foreach (Friend friend in Friends)
        {
            if (friend.Look is BuilderLook look && look.Draws(tool))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A friend started or stopped working on something.</summary>
    public static void Works(ushort sender, ToolNews.Work work, Guid thing)
    {
        if (Find(sender) is Friend friend)
        {
            friend.Work = work;
            friend.ThingId = thing;
            friend.Thing = work == ToolNews.Work.Nothing ? null : NitroxBridge.FindObject(thing);
        }
    }

    /// <summary>The flare in a friend's hand burns. Called every frame, also before the look of the flare is there.</summary>
    public static void Lights(Flare flare)
    {
        if (flare.hasBeenThrown)
        {
            return; // Lit already. The game calls it thrown from then on.
        }
        foreach (Friend friend in Friends)
        {
            if (friend.Look is FlareLook look && friend.Tool == flare)
            {
                look.Light();
            }
        }
    }

    public static void Shoots(ushort sender, ToolNews.Shot shot, float strength)
    {
        PlayerTool tool = Find(sender)?.Tool;
        if (!tool)
        {
            return;
        }
        switch (tool)
        {
            case PropulsionCannonWeapon weapon when shot == ToolNews.Shot.Propulsion:
                Fire(weapon.propulsionCannon.fxControl, 0);
                FriendSound.Once(weapon.propulsionCannon.shootSound, tool.transform.position);
                break;
            case RepulsionCannon cannon when shot == ToolNews.Shot.Repulsion:
                if (ToolsTogether.ToolBeams.Value)
                {
                    cannon.fxControl.Play();
                    Utils.PlayOneShotPS(cannon.bubblesFX, cannon.muzzle.position, cannon.muzzle.rotation);
                }
                FriendSound.Once(cannon.shootSound, tool.transform.position);
                break;
            case StasisRifle rifle when shot == ToolNews.Shot.Stasis:
                Fire(rifle.fxControl, 1);
                FriendSound.Once(rifle.fireSound, tool.transform.position, strength);
                break;
        }
    }

    private static void Fire(VFXController effects, int which)
    {
        if (effects && ToolsTogether.ToolBeams.Value)
        {
            effects.Play(which);
        }
    }

    private static Friend Find(ushort id)
    {
        foreach (Friend friend in Friends)
        {
            if (friend.Id == id)
            {
                return friend;
            }
        }
        if (NitroxBridge.FindRemote(id) == null)
        {
            return null;
        }
        var newcomer = new Friend { Id = id };
        Friends.Add(newcomer);
        _nextLook = 0f;
        return newcomer;
    }

    private static void LookAround()
    {
        _nextLook = Time.unscaledTime + LookEvery;
        NitroxBridge.RemotePlayerIds(Ids);
        for (int i = Friends.Count - 1; i >= 0; i--)
        {
            if (!Ids.Contains(Friends[i].Id))
            {
                Friends[i].Look?.End();
                Friends.RemoveAt(i);
            }
        }
        foreach (ushort id in Ids)
        {
            Friend friend = Find(id);
            if (friend == null)
            {
                continue;
            }
            if (!friend.Hand)
            {
                friend.Hand = NitroxBridge.HandOf(NitroxBridge.FindRemote(id));
            }
            if (friend.Work != ToolNews.Work.Nothing && !friend.Thing)
            {
                friend.Thing = NitroxBridge.FindObject(friend.ThingId); // It can be further away than what is loaded here.
            }
        }
    }

    private static void Follow(Friend friend)
    {
        PlayerTool tool = InHand(friend);
        if (!ReferenceEquals(tool, friend.Tool))
        {
            HeldLook before = friend.Look;
            friend.Look = null;
            friend.Tool = tool;
            friend.Frames = 0;
            before?.End();
        }
        if (tool is null || ++friend.Frames < ReadyAfter)
        {
            return;
        }
        if (friend.Frames == ReadyAfter)
        {
            friend.Look = HeldLook.For(tool);
        }
        HeldLook look = friend.Look;
        look?.Keep(friend.Work == look.Shows && friend.Thing ? friend.Thing : null);
    }

    private static PlayerTool InHand(Friend friend)
    {
        if (!friend.Hand)
        {
            return null;
        }
        if (friend.Tool && IsIn(friend.Hand, friend.Tool))
        {
            return friend.Tool;
        }
        for (int i = 0; i < friend.Hand.childCount; i++)
        {
            if (friend.Hand.GetChild(i).TryGetComponent(out PlayerTool tool) && IsIn(friend.Hand, tool))
            {
                return tool;
            }
        }
        return null;
    }

    private static bool IsIn(Transform hand, PlayerTool tool) => tool.transform.parent == hand && tool.gameObject.activeSelf;
}

/// <summary>How one kind of tool looks in a friend's hand, for as long as it is there.</summary>
internal abstract class HeldLook
{
    /// <summary>Null when Nitrox already shows all there is to see.</summary>
    public static HeldLook For(PlayerTool tool) => tool switch
    {
        PropulsionCannonWeapon weapon when weapon.propulsionCannon => new CannonLook(weapon.propulsionCannon),
        BuilderTool builder => new BuilderLook(builder),
        HeatBlade blade when blade.fxControl => new BladeLook(blade),
        Flare flare when FlareLook.Resolve() => new FlareLook(flare),
        _ => null,
    };

    /// <summary>The kind of work this look can show.</summary>
    public virtual ToolNews.Work Shows => ToolNews.Work.Nothing;

    /// <summary>Called every frame.</summary>
    /// <param name="thing">What the friend is working on, or null.</param>
    public virtual void Keep(GameObject thing)
    {
    }

    /// <summary>The tool left the hand. It can be put away, thrown, or gone altogether.</summary>
    public abstract void End();
}

/// <summary>A heat blade that glows.</summary>
internal sealed class BladeLook : HeldLook
{
    private readonly HeatBlade _blade;

    public BladeLook(HeatBlade blade)
    {
        _blade = blade;
        _blade.fxControl.Play();
    }

    public override void End()
    {
        if (_blade)
        {
            _blade.fxControl.StopAndDestroy(0f);
        }
    }
}

/// <summary>
/// A flare that burns. One that was thrown before does so as soon as it is taken in hand, and a new one from when the
/// friend lights it. In VR they can keep it in the hand like that for as long as they like, see ToolThrow.
/// </summary>
internal sealed class FlareLook : HeldLook
{
    private const int Burning = 1; // Of the flare's effects.

    private static bool _resolved;
    private static Action<Flare, bool> _setActive;
    private static AccessTools.FieldRef<Flare, bool> _fxIsPlaying;

    private readonly Flare _flare;

    public FlareLook(Flare flare)
    {
        _flare = flare;
        if (flare.hasBeenThrown)
        {
            Light();
        }
    }

    /// <summary>What the game does for your own, in Flare.OnDraw.</summary>
    public void Light()
    {
        _setActive(_flare, true);
        if (_flare.fxControl && !_fxIsPlaying(_flare))
        {
            _flare.fxControl.Play(Burning);
            _fxIsPlaying(_flare) = true;
        }
    }

    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _fxIsPlaying = AccessTools.FieldRefAccess<Flare, bool>("fxIsPlaying");
                _setActive = AccessTools.MethodDelegate<Action<Flare, bool>>(AccessTools.Method(typeof(Flare), "SetFlareActiveState"));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"A burning flare in a friend's hand stays dark in this version of the game: {e.Message}");
            }
        }
        return _setActive != null && _fxIsPlaying != null;
    }

    public override void Keep(GameObject thing)
    {
        if (_flare.flareActiveState && _flare.energyLeft > 0f)
        {
            FriendSound.Loop(_flare.loopingSound);
        }
    }

    public override void End()
    {
        // Put away. A thrown one is gone, and another one lies in the sea. Its flames went out as it was put away.
        if (_flare && !_flare.gameObject.activeInHierarchy)
        {
            FriendSound.Stop(_flare.loopingSound);
            _setActive(_flare, false);
        }
    }
}
