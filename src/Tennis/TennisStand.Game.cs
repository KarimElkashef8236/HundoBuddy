using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>What the table takes away from the game while you play, and when: the buttons, the pointer, the tool wheel.</summary>
internal static partial class TennisStand
{
    // Frames without a picture of the table. Then nobody watches the menu button, so the game gets its own back; and when
    // no more pictures come at all, there is no point in standing here.
    private const int LongestSilence = 10, NoMorePictures = 300;

    private static readonly object Owner = new(); // Who has the hands, for HandDesk.

    private static Transform _rig, _uiRig;
    private static Component _pointer, _uiPointer;
    private static AccessTools.FieldRef<bool> _locked;
    private static GameObject _pointerOff, _uiPointerOff;
    private static int _takenAt, _failedMenus;

    /// <summary>
    /// The game hears nothing from the controllers in this frame, and the table does. Without VR the game keeps its
    /// buttons, and this only says that nothing is in the way of playing.
    /// </summary>
    public static bool IsLocked { get; private set; }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "WaitScreen", "Update", typeof(TennisStand), postfix: nameof(WaitScreen_Postfix), priority: Priority.Last);
        if (Hooks.SubmersedVr)
        {
            // Before PinnedMenus, which hangs menus on the rig by the same method.
            Hooks.Add(Hooks.Submersed, "SubmersedVR.VRCameraRig", "LateUpdate", typeof(TennisStand),
                postfix: nameof(Rig_Postfix), priority: Priority.First);
            Hooks.Add(Hooks.Submersed, "SubmersedVR.VRQuickSlots", "Activate", typeof(TennisStand), prefix: nameof(QuickSlots_Prefix));
            // After BoardPointing, which has the same one.
            Hooks.Add(Hooks.Game, "GUIHand", "UpdateActiveTarget", typeof(TennisStand), postfix: nameof(Target_Postfix), priority: Priority.Last);
        }
        TennisHub.Register();
    }

    /// <summary>SubmersedVR's own switch that keeps its buttons from the game while it loads. Looked up with the first bat.</summary>
    internal static bool Resolve()
    {
        if (_locked != null)
        {
            return true;
        }
        FieldInfo locked = Hooks.FindType(Hooks.Submersed, "SubmersedVR.SteamVrGameInput")
            ?.GetField("InputLocked", AccessTools.all);
        if (locked == null || locked.FieldType != typeof(bool) || !locked.IsStatic)
        {
            Plugin.LogOnce("tennis-lock", "This SubmersedVR version can't keep its buttons from the game the way HundoBuddy "
                + "expects, so you can't play table tennis.");
            return false;
        }
        _locked = AccessTools.StaticFieldRefAccess<bool>(locked);
        return true;
    }

    // Postfix on WaitScreen.Update, every frame. SubmersedVR has just written its switch there: locked while loading and
    // free otherwise. So whenever this isn't reached, for whatever reason, the buttons are free by themselves.
    public static void WaitScreen_Postfix()
    {
        TennisHub.Watch();
        Check();
    }

    // Postfix on SubmersedVR.VRCameraRig.LateUpdate, which has just put the rig on your character.
    public static void Rig_Postfix(MonoBehaviour __instance, GameObject ___uiRig, Component ___laserPointer, Component ___laserPointerUI)
    {
        if (!_rig || !_uiRig)
        {
            _rig = __instance.transform;
            _uiRig = ___uiRig ? ___uiRig.transform : null;
        }
        _pointer = ___laserPointer;
        _uiPointer = ___laserPointerUI;
        Check();
        try
        {
            Nail();
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Prefix on SubmersedVR.VRQuickSlots.Activate: the tool wheel, which doesn't ask SubmersedVR's switch.
    public static bool QuickSlots_Prefix() => !IsLocked;

    // Postfix on GUIHand.UpdateActiveTarget, which finds what the right controller points at. The game writes its name
    // there without any button, also for lockers and plants that the hall has hidden, and it would flicker at each swing.
    public static void Target_Postfix(ref GameObject ___activeTarget, ref float ___activeHitDistance)
    {
        if (IsLocked && _isVr)
        {
            ___activeTarget = null;
            ___activeHitDistance = 0f;
        }
    }

    /// <summary>
    /// Several times a frame. Asks again whether the game may be without its buttons right now, and whether you still
    /// belong at the table at all. The lock isn't something that has to be undone: it ends as soon as this isn't asked, or
    /// the answer is no. Otherwise Nitrox's "Lost connection", with its only button, could never be closed.
    /// </summary>
    public static void Check()
    {
        if (!IsHeld)
        {
            return;
        }
        try
        {
            int silence = Time.frameCount - Math.Max(_takenAt, TennisHub.DrawnAt);
            bool mustLeave = MustLeave(_ship), isCut = !mustLeave && IsCut();
            if (mustLeave || isCut || silence > NoMorePictures)
            {
                Plugin.Log.LogInfo($"You are back in the ship: {(mustLeave ? WhereNow() : isCut ? "the session is over" : $"no picture for {silence} frames")}.");
                Give();
                return;
            }
            // At a guest's table Y or B bring his panel first. SteamVR's own menu button always means the menu.
            if (TennisHands.MenuDown && IsLocked && (!HasGuest || TennisHands.IsMenuButton))
            {
                OpenMenu();
            }
            if (StandSums.MayLock(IsHeld, IsPaused, IsWindowOpen(), silence <= LongestSilence))
            {
                Lock();
            }
            else
            {
                Free();
            }
            if (IsHeld)
            {
                FollowChoice();
                WatchHead();
                MoveBody();
            }
        }
        catch (Exception e)
        {
            Failed(e);
            Try(Unlock);
        }
    }

    /// <summary>
    /// The game wants you somewhere else, or there is nobody left to stand here. Whoever has passed out counts as alive,
    /// but a friend can only pull him to air when nothing holds him here.
    /// </summary>
    private static bool MustLeave(SubRoot ship)
    {
        Player player = Player.main;
        return !player || !ship || ship.subDestroyed || player.currentSub != ship || !player.IsAlive() || player.cinematicModeActive
            || player.GetMode() != Player.Mode.Normal || player.currentMountedVehicle || Blackout.IsOut || !MainCameraControl.main;
    }

    // For the log, when somebody was thrown out and wonders why.
    private static string WhereNow()
    {
        Player player = Player.main;
        return !player ? "there is no player" : !_ship || _ship.subDestroyed ? "the ship is gone"
            : $"aboard {player.currentSub == _ship}, alive {player.IsAlive()}, moved by the game {player.cinematicModeActive}, {player.GetMode()}, "
                + $"in a vehicle {(bool)player.currentMountedVehicle}, passed out {Blackout.IsOut}";
    }

    /// <summary>
    /// The session is over, or Nitrox lost its server: that still counts as a session until its window is closed. A
    /// Nitrox that never said it was connected can't be asked, and isn't a reason to throw anybody out.
    /// </summary>
    private static bool IsCut()
    {
        if (!_wasInSession)
        {
            return false;
        }
        bool isConnected = NitroxBridge.Tennis.IsConnected;
        _wasConnected |= isConnected;
        return !ShipHome.InSession || (_wasConnected && !isConnected);
    }

    /// <summary>A menu, the PDA, or one of Nitrox's questions wants an answer.</summary>
    private static bool IsWindowOpen()
    {
        // Nitrox closes its questions without telling the game's input, which then names a menu that is long gone.
        uGUI_InputGroup window = FPSInputModule.current ? FPSInputModule.current.lastGroup : null;
        return (window && window.isActiveAndEnabled && window.selected) || IsMenuOpen();
    }

    private static bool IsMenuOpen() => IngameMenu.main && IngameMenu.main.gameObject.activeInHierarchy;

    private static void Lock()
    {
        if (!_isVr)
        {
            IsLocked = true;
            return;
        }
        HandDesk.TakeBoth(Owner); // Every time, because the desk forgets it when it is cleared.
        if (!IsLocked)
        {
            IsLocked = true;
            GameInput.AutoMove = false;
            if (Inventory.main && Inventory.main.quickSlots != null)
            {
                Inventory.main.quickSlots.DeselectImmediate();
            }
        }
        SwitchOff(_pointer, ref _pointerOff);
        SwitchOff(_uiPointer, ref _uiPointerOff);
        TennisReadout.Hide();
        _locked() = true;
    }

    /// <summary>Whether nothing else has taken both of your hands, as passing out does.</summary>
    private static bool AreHandsFree()
    {
        bool areFree = HandDesk.TakeBoth(Owner);
        HandDesk.GiveBack(Owner);
        return areFree;
    }

    /// <summary>The opposite, and in the same frame. Nothing to do when it isn't locked.</summary>
    private static void Free()
    {
        if (!IsLocked)
        {
            return;
        }
        IsLocked = false;
        if (_isVr)
        {
            _locked() = WaitScreen.IsWaiting;
        }
        HandDesk.GiveBack(Owner);
        SwitchOn(ref _pointerOff);
        SwitchOn(ref _uiPointerOff);
        TennisReadout.Give();
    }

    private static void SwitchOff(Component pointer, ref GameObject isOff)
    {
        if (pointer && pointer.gameObject.activeSelf)
        {
            isOff = pointer.gameObject;
            isOff.SetActive(false);
        }
    }

    /// <summary>Only what was switched off here. Somebody else may have had a reason.</summary>
    private static void SwitchOn(ref GameObject isOff)
    {
        if (isOff)
        {
            isOff.SetActive(true);
        }
        isOff = null;
    }

    /// <summary>
    /// Frees everything and opens the game's menu. The lock comes back by itself when the menu is closed. The game doesn't
    /// always open it, for example while it saves: then the next try leaves the table, so there is always a way out.
    /// </summary>
    public static void OpenMenu()
    {
        if (!IsHeld || IsMenuOpen())
        {
            return;
        }
        Free();
        GameInput.ClearInput(); // What was pressed for the table isn't meant for the menu.
        if (IngameMenu.main)
        {
            IngameMenu.main.Open();
        }
        if (IsMenuOpen())
        {
            _failedMenus = 0;
        }
        else if (++_failedMenus > 1)
        {
            Give();
        }
    }

    private static void Failed(Exception e)
    {
        Guard.Failed(e);
        if (!Guard.On)
        {
            Give();
        }
    }
}
