using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Picking a creature on the sonar map: with a fingertip or the laser in VR, with the crosshair and the mouse on a monitor.
///
/// Where you point and touch is worked out at the end of a frame, when the ship, your head and your hands have all moved.
/// The text and the button follow in the next one, at the moment the game looks up what it would use itself. The button
/// that marks also presses the helm's buttons and uses whatever else you point at. So a press at a blip does nothing here
/// while you point at one of those buttons, or at something nearer than the blip.
/// </summary>
internal static class SeaMapPointing
{
    private sealed class Finger
    {
        public Haptics.Hand Hand;
        public Transform Middle, Tip;
        public GameObject Controller;
        public readonly ControllerTracking Tracking = new();
        public readonly BlipTouch Touch = new();
    }

    private const float TipBeyondJoint = 0.02f;
    private const float LookAgain = 1f;

    private static readonly HookGuard Guard = new("pointing at the sea map");
    private static readonly Finger[] Fingers = { new() { Hand = Haptics.Hand.Left }, new() { Hand = Haptics.Hand.Right } };

    private static bool _allowed, _hasRig;
    private static int _buttonAt = -100; // The frame in which a button was pointed at.
    private static int _offeredAt = -100; // The frame in which a blip got the text and the press.
    private static float _lookAt;
    private static string _text, _textName;
    private static int _textMetres;

    /// <summary>The creature you point at, or null.</summary>
    internal static SeaMap.Blip PointedAt { get; private set; }

    /// <summary>The laser or the crosshair is on one of the game's own buttons.</summary>
    internal static bool OnButton => Time.frameCount - _buttonAt <= 1;

    /// <summary>A blip has this frame's press. Its hook runs before that of the table games.</summary>
    internal static bool HasPress => Time.frameCount == _offeredAt;

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "LeftHandButton", "ManagedUpdate", typeof(SeaMapPointing), postfix: nameof(ButtonUpdate_Postfix));
        Hooks.Add(Hooks.Game, "GUIHand", "UpdateActiveTarget", typeof(SeaMapPointing), postfix: nameof(UpdateActiveTarget_Postfix));
    }

    // Postfix on LeftHandButton.ManagedUpdate, which the game calls every frame for the button under the pointer.
    public static void ButtonUpdate_Postfix() => _buttonAt = Time.frameCount;

    // Postfix on GUIHand.UpdateActiveTarget, which finds what the crosshair or the laser is on, just before the game shows
    // and clicks it. A blip is only a picture, so the game looks through it at what is behind, such as the pilot's chair.
    // Whichever is nearer gets the text and the press, and the other gets neither.
    public static void UpdateActiveTarget_Postfix(ref GameObject ___activeTarget, ref float ___activeHitDistance,
        bool ___suppressTooltip)
    {
        if (!_allowed || PointedAt == null || !Guard.On)
        {
            return;
        }
        try
        {
            Transform aim = Aim();
            if (!aim || !PointedAt.Shown || OnButton || FriendScreen.TakesPress)
            {
                return;
            }
            float distance = Vector3.Distance(aim.position, PointedAt.Ping.pingTop.position);
            if (BoardPointing.IsBefore(distance))
            {
                return; // Before the target is touched, so the board sees what the game found.
            }
            if (___activeTarget)
            {
                // The game keeps its own text back only for what a propulsion cannon holds, and that is in front of you.
                if (___suppressTooltip || !SeaMapRules.IsNearer(distance, ___activeHitDistance, DebugTargetConsoleCommand.radius))
                {
                    return;
                }
                ___activeTarget = null;
                ___activeHitDistance = 0f;
            }
            _offeredAt = Time.frameCount;
            ButtonReferee.PointsAtOurs();
            Offer(PointedAt);
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    /// <summary>Says what a press would do, and does it.</summary>
    private static void Offer(SeaMap.Blip blip)
    {
        HandReticle reticle = HandReticle.main;
        if (reticle)
        {
            string press = SeaMapMarks.IsMarked(blip.Thing) ? "Remove the mark"
                : PeerCheck.AnyoneSeesMarks ? "Mark for the driver" : "Mark";
            reticle.SetTextRaw(HandReticle.TextType.Hand, Text(blip));
            reticle.SetText(HandReticle.TextType.HandSubscript, press, false, GameInput.Button.LeftHand);
            reticle.SetIcon(HandReticle.IconType.Hand);
        }
        // The left trigger, A or the mouse. In VR also the right trigger, on the hand the laser comes from.
        if (GameInput.GetButtonDown(GameInput.Button.LeftHand) || (_hasRig && HandIsEmpty() && HelmInput.RightTriggerDown()))
        {
            SeaMapMarks.Toggle(blip.Thing, blip.Ping.pingTop.position, Haptics.Hand.Right);
        }
    }

    public static void Tick()
    {
        _allowed = MayMark();
        if (!_allowed)
        {
            Lost();
            return;
        }
        if (Hooks.SubmersedVr && Time.unscaledTime >= _lookAt)
        {
            _lookAt = Time.unscaledTime + LookAgain;
            FindHands();
        }
    }

    /// <summary>On foot next to the map, with no menu, PDA or camera open.</summary>
    private static bool MayMark()
    {
        Player player = Player.main;
        return SeaMapMarks.Enabled && SeaMap.Display && SeaMap.EyesAway <= SeaMapRules.PointWithin && player
               && player.GetMode() == Player.Mode.Normal && player.IsFreeToInteract() && HelmControls.HandsFree()
               && !HelmCameras.Open && !player.GetPDA().isInUse && !Builder.isPlacing;
    }

    private static bool HandIsEmpty() => Inventory.main && Inventory.main.GetHeld() == null;

    /// <summary>Kept, because the game would remember every text it is given the usual way for ever.</summary>
    private static string Text(SeaMap.Blip blip)
    {
        int metres = blip.Metres;
        if (_text == null || metres != _textMetres || !ReferenceEquals(_textName, blip.Name))
        {
            _textMetres = metres;
            _textName = blip.Name;
            _text = $"{blip.Name}, {metres} m";
        }
        return _text;
    }

    // ---------- After everything has moved ----------

    public static void Late()
    {
        if (!_allowed || !SeaMap.Display)
        {
            return;
        }
        PointedAt = FindPointedAt();
        if (_hasRig)
        {
            foreach (Finger finger in Fingers)
            {
                TouchWith(finger);
            }
        }
    }

    /// <summary>The laser, or your eyes on a monitor. The game looks along the same line.</summary>
    private static Transform Aim() => _hasRig ? PointerInput.Aim() : MainCamera.camera ? MainCamera.camera.transform : null;

    private static SeaMap.Blip FindPointedAt()
    {
        Transform aim = Aim();
        if (!aim)
        {
            return null;
        }
        Vector3 from = aim.position, direction = aim.forward;
        SeaMap.Blip best = null;
        float straightest = 0f;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (!blip.IsCreature || !blip.Shown)
            {
                continue;
            }
            float straight = SeaMapRules.Aim(from, direction, blip.Ping.pingTop.position);
            if (straight > straightest)
            {
                straightest = straight;
                best = blip;
            }
        }
        return best;
    }

    private static void TouchWith(Finger finger)
    {
        float now = Time.unscaledTime;
        bool free = finger.Tip && finger.Middle && finger.Controller && finger.Tracking.IsTracked(finger.Controller, now)
                    && (finger.Hand == Haptics.Hand.Left || HandIsEmpty());
        if (!free)
        {
            finger.Touch.Lost();
            return;
        }
        Vector3 joint = finger.Tip.position;
        Vector3 tip = joint + (joint - finger.Middle.position).normalized * TipBeyondJoint;
        SeaMap.Blip nearest = null;
        float least = float.PositiveInfinity;
        foreach (SeaMap.Blip blip in SeaMap.Blips)
        {
            if (!blip.IsCreature || !blip.Shown)
            {
                continue;
            }
            float distance = Vector3.Distance(tip, blip.Ping.pingTop.position);
            if (distance < least)
            {
                least = distance;
                nearest = blip;
            }
        }
        Transform ship = SeaMap.Ship.transform; // In its axes a hand that rests stays where it is while the ship moves.
        Vector3? nearestAt = nearest == null ? null : ship.InverseTransformPoint(nearest.Ping.pingTop.position);
        if (finger.Touch.Step(now, ship.InverseTransformPoint(tip), nearestAt))
        {
            SeaMapMarks.Toggle(nearest.Thing, nearest.Ping.pingTop.position, finger.Hand);
        }
    }

    // ---------- Your hands ----------

    /// <summary>Looks once a second, because SubmersedVR makes new hands now and then.</summary>
    private static void FindHands()
    {
        _hasRig = HandSync.LocalHands(out Transform left, out Transform right) && PointerInput.Resolve();
        Fingers[0].Controller = _hasRig && left.parent ? left.parent.gameObject : null;
        Fingers[1].Controller = _hasRig && right.parent ? right.parent.gameObject : null;
        if (!_hasRig || (Fingers[0].Tip && Fingers[1].Tip))
        {
            return;
        }
        Transform body = Player.main.armsController ? Player.main.armsController.transform : null;
        Fingers[0].Middle = Bone(body, "L", "point_mid");
        Fingers[0].Tip = Bone(body, "L", "point_mid/hand_L_point_tip");
        Fingers[1].Middle = Bone(body, "R", "point_mid");
        Fingers[1].Tip = Bone(body, "R", "point_mid/hand_R_point_tip_rig");
        if (!Fingers[0].Tip || !Fingers[1].Tip)
        {
            Plugin.LogOnce("sea-map-finger",
                "Your index finger wasn't found, so you can't touch the sea map with that hand. The laser still works.");
        }
    }

    /// <summary>SubmersedVR moves the hand out of the elbow, but not in every version.</summary>
    private static Transform Bone(Transform body, string side, string bone)
    {
        string arm = $"export_skeleton/head_rig/neck/chest/clav_{side}/clav_{side}_aim/shoulder_{side}/";
        string finger = $"hand_{side}/hand_{side}_point_base/hand_{side}_{bone}";
        Transform found = body ? body.Find(arm + finger) : null;
        return found || !body ? found : body.Find($"{arm}elbow_{side}/{finger}");
    }

    private static void Lost()
    {
        PointedAt = null;
        foreach (Finger finger in Fingers)
        {
            finger.Touch.Lost();
        }
    }

    public static void Reset()
    {
        Lost();
        _allowed = _hasRig = false;
        _lookAt = 0f;
        _text = _textName = null;
    }
}
