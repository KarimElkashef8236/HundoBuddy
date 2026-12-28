using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The torch in the other hand, or on the shoulder, so that the right hand is free for a tool.
///
/// With the flashlight in your right hand, close the left hand on it and it sits there. Or close either hand at your
/// left shoulder, and it stays there as a lamp that shines where you look. The other way round you take it back.
///
/// For the game and Nitrox it is put away, in the bag, like any tool. What you see is a picture of it with the same
/// light, and the battery of the real one runs down as usual. So it can't be lost or doubled: whatever happens to the
/// real one, the picture only goes away. It hangs at the shoulder while the left hand is needed for the PDA, and is
/// off in vehicles and at a helm.
/// </summary>
internal static class TorchClip
{
    /// <summary>Where it is. The numbers are sent to friends, so never change one.</summary>
    internal enum Place : byte { None = 0, Hand = 1, Shoulder = 2 }

    private const float LampTime = 0.12f; // Seconds. The lamp follows your head a little softer than your eyes do.
    private const float LampMeets = 6f;   // Metres ahead, where the lamp shines right at what you look at.
    private const float RestAfter = 0.4f; // Seconds between two clicks of the switch.
    private const float FistTime = 0.4f;  // Seconds in which the index finger belongs to a closing hand.

    // From upright eyes: right, up and ahead. Beside the cheek, where you don't see it unless you look for it.
    private static Vector3 _shoulder = new(-0.18f, -0.18f, 0f);
    private static float _reachTorch = 0.14f, _reachShoulder = 0.15f; // Metres.

    private static readonly object Owner = new();
    private static ConfigEntry<bool> _on;
    private static Place _place, _shown;
    private static bool _lit, _explained;
    private static float _switchedAt = -100f, _closedAt = -100f;
    private static int _tickedAt = -100, _tookAt = -100;
    private static Pickupable _item;
    private static FlashLight _torch;
    private static TorchPicture _picture;
    private static Quaternion _look;

    // How it lies in the left hand: the torch in the axes of the wrist, and the wrist in those of the controller.
    private static Vector3 _inHand, _wrist;
    private static Quaternion _inHandTurn, _wristTurn;

    private sealed class Reach : Grab
    {
        public override int Rank => HandDesk.Thing;

        // Without Tick there would be no picture, and a torch that just vanished into the bag.
        public override bool Ready(Player player) => _on.Value && Time.frameCount - _tickedAt <= 2 && IsUpAndAbout(player) && !PdaIsOpen(player)
            && (_place != Place.None || (InRightHand() && TorchPicture.IsLoaded));

        // The right hand brings the torch to the shoulder. With another tool in it, it can't take the torch.
        public override bool WithFullHand(int hand) => hand == 1 && _place == Place.None;

        public override float Distance(int hand, HandPlace at)
        {
            Place from = _place;
            if (from == Place.None && hand == 0)
            {
                FlashLight torch = InRightHand();
                return torch && HeldPlace.Try(1, out HeldPlace held)
                    ? HandReach.Within((held.Point(torch.transform.TransformPoint(Middle)) - at.Palm).magnitude, _reachTorch) : float.MaxValue;
            }
            if (_shown == Place.Hand && hand == 1)
            {
                return HelmWheelHands.TryWrist(0, out Vector3 wrist, out Quaternion turn)
                    ? HandReach.Within((wrist + turn * HelmWheelHands.Palm(0) - at.Palm).magnitude, _reachTorch) : float.MaxValue;
            }
            float away = (from != Place.None || InRightHand()) && TryShoulder(out Vector3 shoulder)
                ? HandReach.Within((shoulder - at.Palm).magnitude, _reachShoulder) : float.MaxValue;
            if (away < float.MaxValue && VoiceButton.HasNearer(hand, away))
            {
                return float.MaxValue; // You talk with this hand at your ear, close to the shoulder.
            }
            if (hand == 1 && away < float.MaxValue)
            {
                RightFist.IsNear();
            }
            return away;
        }

        // It is done with one closing of the hand, so the desk has nothing to hold.
        public override bool Take(int hand, HandPlace at)
        {
            bool done = _place == Place.None ? Begin(hand == 0 ? Place.Hand : Place.Shoulder)
                : hand == 1 ? BackToRight()
                : Move(_place == Place.Hand ? Place.Shoulder : Place.Hand);
            if (done)
            {
                Closed(hand);
                Haptics.Buzz((Haptics.Hand)hand, 0.05f, 110f, 0.8f);
            }
            return false;
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }

    // The middle of the flashlight's body, in its own axes.
    private static readonly Vector3 Middle = new(0f, 0.07f, 0.02f);

    public static void Bind(ConfigFile config) => _on = config.Bind("Tools", "TorchInOtherHand", true,
        "VR: with the flashlight in your right hand, close your left hand on it to take it over, or close either hand at your left shoulder "
        + "to wear it as a lamp. Close your empty right hand on it to take it back. The left trigger switches it.");

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register()
    {
        HandDesk.Add("the torch in the other hand", new Reach());
        HandSync.PeerFound += () => FriendTorch.TellAgain();
    }

    /// <summary>Whether the lamp hangs at your shoulder, so nothing else is there.</summary>
    public static bool AtShoulder => _place != Place.None && _shown == Place.Shoulder;

    /// <summary>Whether this item is the one in the other hand.</summary>
    public static bool Has(InventoryItem item) => _place != Place.None && item != null && ReferenceEquals(item.item, _item);

    /// <summary>The flashlight in your right hand, or null.</summary>
    private static FlashLight InRightHand() => Inventory.main ? Inventory.main.GetHeldTool() as FlashLight : null;

    private static bool IsUpAndAbout(Player player) =>
        player && player.IsAlive() && player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !player.cinematicModeActive;

    private static bool PdaIsOpen(Player player) => player.GetPDA() && player.GetPDA().isInUse;

    private static bool TryShoulder(out Vector3 world)
    {
        world = default;
        if (!OwnBody.Try(out BodyFrame body))
        {
            return false;
        }
        world = HelmWheelHands.Room.TransformPoint(body.Shoulder(_shoulder));
        return true;
    }

    // ---------- Taking it ----------

    private static bool Begin(Place where)
    {
        FlashLight torch = InRightHand();
        if (!torch || !torch.pickupable || !torch.toggleLights || !Learn(torch))
        {
            return false;
        }
        _torch = torch;
        _item = torch.pickupable;
        _lit = torch.toggleLights.lightsActive;
        _look = MainCamera.camera.transform.localRotation;
        Inventory.main.quickSlots.DeselectImmediate();
        Move(where);
        if (!_explained)
        {
            _explained = true;
            GameMessages.Show("The torch stays lit there. Close your empty right hand on it to take it back.");
        }
        return true;
    }

    /// <summary>A fist pulls the trigger as well. That is no click of the switch, neither before nor after the grip.</summary>
    private static void Closed(int hand)
    {
        _tookAt = Time.frameCount;
        if (hand == 1)
        {
            RightFist.Took();
            return;
        }
        _closedAt = Time.unscaledTime;
        if (_closedAt - _switchedAt < FistTime)
        {
            _lit = !_lit;
            _switchedAt = -100f;
        }
    }

    private static bool Move(Place where)
    {
        _place = where;
        return true;
    }

    /// <summary>Learns from the right hand how the left one holds it: the same, in a mirror.</summary>
    private static bool Learn(FlashLight torch)
    {
        Transform bone = HelmWheelHands.Wrist(1), target = OwnHands.RightTarget;
        if (!target || !HandAxes.Try(bone, false, out HandAxes right) || !HandAxes.Try(HelmWheelHands.Wrist(0), true, out HandAxes left))
        {
            return false;
        }
        Transform body = torch.transform;
        Quaternion toTorch = Quaternion.Inverse(body.rotation);
        Vector3 wrist = HandAxes.Swap(toTorch * (bone.position - body.position), Vector3.right);
        _inHandTurn = Quaternion.Inverse(left.Mirrored(right, toTorch * bone.rotation, Vector3.right));
        _inHand = _inHandTurn * -wrist;
        _wrist = HandAxes.Swap(target.localPosition, Vector3.right);
        _wristTurn = left.Mirrored(right, target.localRotation, Vector3.right);
        return true;
    }

    /// <summary>Draws the real one from the bag. The picture goes when it is in the hand, so it never gets dark.</summary>
    private static bool BackToRight()
    {
        QuickSlots slots = Inventory.main.quickSlots;
        InventoryItem item = ItemOf(_item);
        int slot = item == null ? -1 : slots.GetSlotByItem(item);
        if (slot < 0 && item != null)
        {
            slot = FirstEmpty(slots);
            if (slot >= 0)
            {
                slots.Bind(slot, item);
            }
        }
        Switch(_lit); // The real one comes out as this one is.
        if (slot < 0)
        {
            GameMessages.Show("All quick slots are taken, so the flashlight is in your bag now.");
            End();
            return true;
        }
        slots.Select(slot);
        return true;
    }

    private static InventoryItem ItemOf(Pickupable thing)
    {
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)Inventory.main.container)
        {
            if (ReferenceEquals(item.item, thing))
            {
                return item;
            }
        }
        return null;
    }

    private static int FirstEmpty(QuickSlots slots)
    {
        for (int slot = 0; slot < slots.slotCount; slot++)
        {
            if (slots.GetSlotItem(slot) == null)
            {
                return slot;
            }
        }
        return -1;
    }

    private static void Switch(bool on)
    {
        if (_torch && _torch.toggleLights.lightsActive != on)
        {
            _torch.toggleLights.SetLightsActive(on);
        }
    }

    // ---------- While it is there ----------

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        Player player = Player.main;
        _tickedAt = Time.frameCount;
        if (_place == Place.None)
        {
            if (_on.Value && InRightHand())
            {
                TorchPicture.Prepare();
            }
            return;
        }
        if (!_on.Value || !IsStillMine(player))
        {
            if (player)
            {
                Switch(_lit); // It may be in your hand already, from the tool wheel, or lie on the ground.
            }
            End();
            return;
        }
        _shown = Shown(player);
        FollowHand();
        float now = Time.unscaledTime;
        if (IsUpAndAbout(player) && now - _switchedAt > RestAfter && now - _closedAt > FistTime && HelmInput.LeftTriggerDown() && MaySwitch(player))
        {
            _switchedAt = now;
            _lit = !_lit;
            FMODAsset click = _lit ? _torch.toggleLights.onSound : _torch.toggleLights.offSound;
            if (click)
            {
                FMODUWE.PlayOneShot(click, MainCamera.camera.transform.position);
            }
            Haptics.Buzz(Haptics.Hand.Left, 0.03f, 150f, 0.5f);
        }
        EnergyMixin battery = _torch.toggleLights.energyMixin;
        bool lit = _lit && _shown != Place.None && battery && !battery.IsDepleted();
        if (lit)
        {
            battery.ConsumeEnergy(DayNightCycle.main.deltaTime * _torch.toggleLights.energyPerSecond);
        }
        Draw(lit);
        FriendTorch.Tell(_shown, lit, _inHand, _inHandTurn);
    }

    /// <summary>
    /// It has to be in the bag. Dropped, put into a locker, lost with a life or drawn again, it is there and not here.
    /// </summary>
    private static bool IsStillMine(Player player) =>
        player && player.IsAlive() && Inventory.main && _item && _torch && Inventory.main.GetHeld() != _item && Inventory.main.Contains(_item);

    private static Place Shown(Player player)
    {
        if (TennisStand.IsHeld)
        {
            // At the tennis table the trigger holds the ball, and each pull would work the switch as well. The table needs
            // no lamp either, because it shines by itself. The torch comes back when you leave.
            return Place.None;
        }
        if (player.GetMode() != Player.Mode.Normal || player.currentMountedVehicle)
        {
            return Place.None; // The vehicle has lamps of its own.
        }
        if (_place != Place.Hand || player.cinematicModeActive || PdaIsOpen(player))
        {
            return Place.Shoulder;
        }
        // For a moment after taking the torch itself the desk calls the hand busy, too.
        bool taken = !ReferenceEquals(HandDesk.Occupant(0), Owner) && Time.frameCount - _tookAt > 1
            && (HandDesk.Busy(0) || ShipHands.IsHolding(true));
        return taken ? Place.Shoulder : Place.Hand; // Back in the hand when that is free again.
    }

    private static void FollowHand()
    {
        if (_shown != Place.Hand)
        {
            HandDesk.Vacate(0, Owner);
            return;
        }
        // At the shoulder the hand is free for a moment, or the desk wouldn't let it put the torch there.
        bool there = TryShoulder(out Vector3 shoulder) && HelmWheelHands.TryWrist(0, out Vector3 wrist, out Quaternion turn)
            && (wrist + turn * HelmWheelHands.Palm(0) - shoulder).sqrMagnitude < _reachShoulder * _reachShoulder;
        if (there)
        {
            HandDesk.Vacate(0, Owner);
        }
        else
        {
            HandDesk.Occupy(0, Owner);
        }
        OwnHands.HangLeft(OwnHands.LeftController, _wrist, _wristTurn);
        OwnHands.CloseLeft();
    }

    /// <summary>The left trigger presses what the pointer is on. Only when that is nothing, it is the switch.</summary>
    private static bool MaySwitch(Player player)
    {
        if (!HelmControls.HandsFree() || player.guiHand.GetActiveTarget() || ButtonReferee.OnOurs || ButtonReferee.ScreenInReach()
            || Inventory.main.GetHeldTool() is BuilderTool)
        {
            return false;
        }
        return _shown == Place.Hand || (_shown == Place.Shoulder && !PdaIsOpen(player)
            && TryShoulder(out Vector3 shoulder) && HelmWheelHands.TryWrist(0, out Vector3 wrist, out Quaternion turn)
            && (wrist + turn * HelmWheelHands.Palm(0) - shoulder).sqrMagnitude < _reachShoulder * _reachShoulder);
    }

    private static void Draw(bool lit)
    {
        Transform room = HelmWheelHands.Room, wrist = HelmWheelHands.Wrist(0);
        if (_picture is { IsThere: false })
        {
            _picture = null;
        }
        if (_picture == null && room)
        {
            _picture = TorchPicture.Make(room);
        }
        if (_picture == null)
        {
            return;
        }
        bool visible = _shown != Place.None && room && wrist;
        _picture.Show(visible, lit, beam: _shown == Place.Hand);
        if (!visible)
        {
            return;
        }
        if (_shown == Place.Hand)
        {
            _picture.Hang(wrist, _inHand, _inHandTurn);
        }
        else if (OwnBody.Try(out BodyFrame body))
        {
            // All of this in the room, so that the lamp keeps up with you.
            Transform eyes = MainCamera.camera.transform;
            Vector3 lens = body.Shoulder(_shoulder), head = eyes.localRotation * Vector3.forward;
            Quaternion look = Quaternion.LookRotation(eyes.localPosition + head * LampMeets - lens, eyes.localRotation * Vector3.up);
            _look = Quaternion.Slerp(_look, look, 1f - Mathf.Exp(-Time.deltaTime / LampTime));
            _picture.Hang(room, lens - _look * TorchPicture.Lens, _look);
        }
    }

    /// <summary>The picture is gone, and the real one is as it was: in the bag, or wherever it went.</summary>
    private static void End()
    {
        _place = _shown = Place.None;
        _item = null;
        _torch = null;
        _picture?.Remove();
        _picture = null;
        HandDesk.Vacate(0, Owner);
        FriendTorch.Tell(Place.None, false, Vector3.zero, Quaternion.identity);
    }

    public static void Reset()
    {
        if (_place != Place.None)
        {
            End();
        }
        _explained = false;
    }
}
