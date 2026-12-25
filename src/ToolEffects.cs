using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Whether the tool in your hand is throwing sparks, spraying, shining its beam or burning right now: the repair tool,
/// the laser cutter, the scanner, the fire extinguisher and a flare. One extra bit with the hands tells friends, and
/// RemoteToolEffects shows it to them.
/// </summary>
internal static class ToolEffects
{
    private const int MaxFailures = 5;
    private static bool _resolved;
    private static AccessTools.FieldRef<Welder, bool> _welding;
    private static AccessTools.FieldRef<LaserCutter, bool> _cutting;
    private static AccessTools.FieldRef<FireExtinguisher, bool> _spraying;
    private static int _failures;

    /// <summary>Whether this version of the game has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _welding = AccessTools.FieldRefAccess<Welder, bool>("fxIsPlaying");
                _cutting = AccessTools.FieldRefAccess<LaserCutter, bool>("fxIsPlaying");
                _spraying = AccessTools.FieldRefAccess<FireExtinguisher, bool>("usedThisFrame");
            }
            catch (Exception e)
            {
                _welding = null;
                _cutting = null;
                _spraying = null;
                Plugin.Log.LogWarning($"Couldn't find out when your tools make sparks, so friends won't see them: {e.Message}");
            }
        }
        return _welding != null && _cutting != null && _spraying != null;
    }

    public static bool AreOn()
    {
        if (_failures > MaxFailures || !Resolve())
        {
            return false;
        }
        try
        {
            Inventory inventory = Inventory.main;
            PlayerTool held = inventory ? inventory.GetHeldTool() : null;
            return held switch
            {
                Welder welder => _welding(welder),
                LaserCutter cutter => _cutting(cutter),
                ScannerTool scanner => scanner.scanBeam && scanner.scanBeam.activeSelf,
                FireExtinguisher extinguisher => _spraying(extinguisher) && extinguisher.fuel > 0f,
                Flare flare => flare.flareActiveState,
                _ => false,
            };
        }
        catch (Exception e)
        {
            _failures++;
            Plugin.LogOnce("tool-effects", $"Couldn't check whether your tool is making sparks: {e}");
            return false;
        }
    }
}

/// <summary>
/// Shows the sparks, foam or beam of the tool in a friend's hand while they use it, and plays its sound.
///
/// Nitrox puts the tool in the avatar's hand, but each game only runs the effects of the tool its own player holds,
/// so a friend repairing something appeared to just point the tool at it. This plays the tool's own effects on the
/// copy in the avatar's hand. Only what you see and hear: the work itself still happens in the friend's game.
///
/// The laser cutter's sound is one that Nitrox sends itself, so it isn't played here. A flare only has to be lit, and
/// then burns by itself, see FlareLook.
///
/// The fire extinguisher turns itself off again every frame when it isn't in your own hand. So while a friend sprays,
/// its own check has to wait. That check also reads your buttons and your depth, which have nothing to do with theirs.
/// </summary>
internal sealed class RemoteToolEffects
{
    private const int MaxFailures = 5;
    private const int Air = 0, Water = 1; // The order of the repair tool's and the laser cutter's effects.
    private const int Foam = 0;           // The fire extinguisher's.
    private static readonly int IsUnderwater = Animator.StringToHash("is_underwater");
    private static readonly List<FireExtinguisher> Spraying = new();
    private static int _failures;

    private readonly Transform _hand;
    private readonly Animator _animator;
    private PlayerTool _playing;
    private FMOD_CustomEmitter _weldSound;

    private RemoteToolEffects(Transform hand, Animator animator)
    {
        _hand = hand;
        _animator = animator;
    }

    /// <summary>Null when this avatar has no place for a tool.</summary>
    /// <param name="view">The avatar's player_view.</param>
    /// <param name="rightHand">Its right hand bone. Nitrox puts tools on attach1, right below it.</param>
    public static RemoteToolEffects Create(GameObject view, Transform rightHand)
    {
        Transform attach = rightHand.Find("attach1");
        Animator animator = view.GetComponent<Animator>();
        return attach && animator ? new RemoteToolEffects(attach, animator) : null;
    }

    public static void Register() =>
        Hooks.Add(Hooks.Game, "FireExtinguisher", "Update", typeof(RemoteToolEffects), prefix: nameof(Extinguisher_Prefix));

    // Prefix on FireExtinguisher.Update.
    public static bool Extinguisher_Prefix(FireExtinguisher __instance) => Spraying.Count == 0 || !Spraying.Contains(__instance);

    /// <summary>Called every frame.</summary>
    public void Follow(bool on)
    {
        if ((!on && _playing is null) || _failures > MaxFailures)
        {
            return;
        }
        try
        {
            // The tool can be put away, dropped, swapped or deleted at any moment.
            if (_playing is not null && (!on || !InHand(_playing)))
            {
                Stop();
            }
            if (on && _playing is null)
            {
                Start();
            }
            KeepOn();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private bool InHand(PlayerTool tool) => tool && tool.transform.parent == _hand && tool.gameObject.activeSelf;

    private void Start()
    {
        for (int i = 0; i < _hand.childCount; i++)
        {
            if (!_hand.GetChild(i).TryGetComponent(out PlayerTool tool) || !InHand(tool))
            {
                continue;
            }
            if (tool is Flare flare)
            {
                FriendTools.Lights(flare);
                return;
            }
            if (tool is not (Welder or LaserCutter or ScannerTool or FireExtinguisher))
            {
                continue;
            }
            _playing = tool;
            if (tool is FireExtinguisher extinguisher)
            {
                StartSpraying(extinguisher);
                return;
            }
            // Like the game, no sparks for someone who turned flashing effects off.
            VFXController sparks = SparksOf(tool);
            if (sparks && MiscSettings.flashes)
            {
                sparks.Play(_animator.GetBool(IsUnderwater) ? Water : Air);
            }
            return;
        }
    }

    private void StartSpraying(FireExtinguisher extinguisher)
    {
        Spraying.RemoveAll(gone => !gone); // An avatar can disappear while spraying.
        Spraying.Add(extinguisher);
        if (extinguisher.fxControl)
        {
            extinguisher.fxControl.Play(Foam);
        }
        if (extinguisher.soundEmitter)
        {
            extinguisher.soundEmitter.SetParameterValue("in_water", _animator.GetBool(IsUnderwater) ? 1f : 0f);
        }
    }

    // A tool's own setup turns these off once, and it can run after the first frame here.
    private void KeepOn()
    {
        MakeSound();
        if (_playing is ScannerTool scanner && scanner.scanBeam && !scanner.scanBeam.activeSelf)
        {
            scanner.scanBeam.SetActive(true);
        }
        else if (_playing is LaserCutter cutter && cutter.fxLight && MiscSettings.flashes)
        {
            // The game's own flicker.
            cutter.fxLight.enabled = true;
            cutter.fxLight.intensity = Mathf.MoveTowards(cutter.fxLight.intensity, UnityEngine.Random.Range(0f, 4f), Time.deltaTime * 25f);
        }
    }

    private void MakeSound()
    {
        switch (_playing)
        {
            case Welder welder when welder.weldSound && welder.weldSound.startLoopSound && ToolsTogether.ToolSounds.Value:
                if (!_weldSound)
                {
                    _weldSound = FriendSound.Make(welder.weldSound.startLoopSound.asset, welder.transform);
                }
                FriendSound.Loop(_weldSound);
                break;
            case ScannerTool scanner:
                FriendSound.Loop(scanner.scanSound);
                break;
            case FireExtinguisher extinguisher:
                FriendSound.Loop(extinguisher.soundEmitter);
                break;
        }
    }

    private void Stop()
    {
        PlayerTool tool = _playing;
        _playing = null;
        if (_weldSound)
        {
            UnityEngine.Object.Destroy(_weldSound.gameObject);
        }
        _weldSound = null;
        if (!tool)
        {
            return; // Deleted. Sparks remove themselves when their tool is gone.
        }
        VFXController sparks = SparksOf(tool);
        if (sparks)
        {
            sparks.StopAndDestroy(0f);
        }
        if (tool is FireExtinguisher extinguisher)
        {
            // Its own check runs again from now on, and turns the foam and the sound off.
            Spraying.Remove(extinguisher);
        }
        else if (tool is ScannerTool scanner)
        {
            FriendSound.Stop(scanner.scanSound);
            if (scanner.scanBeam)
            {
                scanner.scanBeam.SetActive(false);
            }
        }
        else if (tool is LaserCutter cutter && cutter.fxLight)
        {
            cutter.fxLight.enabled = false;
        }
    }

    private static VFXController SparksOf(PlayerTool tool) => tool switch
    {
        Welder welder => welder.fxControl,
        LaserCutter cutter => cutter.fxControl,
        _ => null,
    };

    private static void Fail(Exception e)
    {
        _failures++;
        Plugin.LogOnce("remote-tool-effects", $"Couldn't show the effects of a tool another player is using: {e}");
    }
}
