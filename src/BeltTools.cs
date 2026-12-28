using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The first four quick slots on your body: right hip, left hip, right shoulder, left shoulder. Close your empty right
/// hand there and that tool is in it. Close it there again and it is back.
///
/// It presses the quick slot, just like the number keys, so the game, Nitrox and your friend see nothing new. What is
/// hard is not drawing a knife with every fidget. See BeltGate for that, and OwnBody for how it knows where your hips are.
/// </summary>
internal static class BeltTools
{
    private const int Places = 4; // The fifth slot is only in the tool wheel. There is no good fifth place on a body.
    private const float ShowsAt = 0.32f; // Metres from the hand. Further away there is no picture.

    // From upright eyes: right, up and ahead. None is behind you, where the headset loses sight of the hand. A hanging hand is
    // 30 cm from the hip, one in the lap 28, and one on an armrest 18.
    private static Vector3 _rightHip = new(0.24f, -0.62f, 0f), _leftHip = new(-0.2f, -0.58f, 0.05f);
    private static Vector3 _rightShoulder = new(0.2f, -0.12f, -0.04f), _leftShoulder = new(-0.18f, -0.2f, 0.02f);
    private static readonly string[] Names = { "right hip", "left hip", "right shoulder", "left shoulder" }; // For the log.
    private static float _pictureSize = 0.06f, _pictureAlpha = 0.35f; // Metres.

    private static readonly BeltGate Gate = new();
    private static readonly PaceMeter Pace = new();
    private static readonly SpriteRenderer[] Pictures = new SpriteRenderer[Places];
    private static readonly TechType[] Shown = new TechType[Places];
    private static ConfigEntry<bool> _on;
    private static ConfigEntry<float> _reach, _height;
    private static GameObject _root;
    private static int _nearest = -1; // The place that is nearest to the hand, or -1 while nobody knows.
    private static float _distance;

    private sealed class Reach : Grab
    {
        public override int Rank => HandDesk.Body;

        public override bool Ready(Player player) => _on.Value && MayUse(player);

        public override bool WithFullHand(int hand) => hand == 1;

        // The gate knows what the hand means. Which of the things in reach is nearest doesn't matter: this is the last one.
        public override float Distance(int hand, HandPlace at) => hand == 1 && Works(Gate.Offer) ? 0f : float.MaxValue;

        public override string Hint(int hand, out string key)
        {
            bool full = Inventory.main.GetHeld() != null;
            key = full ? "belt-back" : "belt-take";
            return full ? "Close your grip to put it back" : "Close your grip to take it";
        }

        public override string Missed(int hand, HandPlace at) => hand == 1 && Works(_nearest) && _distance < 2f * _reach.Value
            ? $"{_distance:0.00} m from the {Names[_nearest]}{(_distance > _reach.Value ? "" : ", but it only passed or rested there")}" : null;

        public override bool Take(int hand, HandPlace at)
        {
            int slot = Gate.Offer;
            Gate.Used();
            if (Works(slot))
            {
                RightFist.Took();
                Inventory.main.quickSlots.SlotKeyDown(slot); // Draws it, or puts it away when it is out.
                Haptics.Buzz(Haptics.Hand.Right, 0.05f, 110f, 0.8f);
            }
            return false;
        }

        public override bool Hold(int hand, HandPlace at) => false;

        public override void LetGo(int hand, bool opened)
        {
        }
    }

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("Tools", "ToolsOnBelt", true,
            "VR: your first four quick slots are on your body: right hip, left hip, right shoulder, left shoulder. "
            + "Close your empty right hand there to take that tool, and close it there again to put it back.");
        _reach = config.Bind("Tools", "ReachForBelt", 0.16f, new ConfigDescription(
            "VR: how near your hand has to be to a tool on your belt, in metres. Smaller if you take tools by accident.",
            new AcceptableValueRange<float>(0.08f, 0.25f)));
        _height = config.Bind("Tools", "BeltHeight", 0f, new ConfigDescription(
            "VR: moves the tools at your hips up or down, in metres.", new AcceptableValueRange<float>(-0.2f, 0.2f)));
    }

    /// <summary>Only with SubmersedVR.</summary>
    public static void Register() => HandDesk.Add("the tools on your belt", new Reach());

    // The number keys put a thing from the bag into a slot while the PDA is open, so not then.
    private static bool MayUse(Player player) =>
        player && player.IsAlive() && player.GetMode() == Player.Mode.Normal && !player.currentMountedVehicle && !player.cinematicModeActive
        && !(player.GetPDA() && player.GetPDA().isInUse) && AvatarInputHandler.main && AvatarInputHandler.main.IsEnabled();

    /// <summary>With an empty hand any slot that has a tool, and with a tool in it only the place it came from.</summary>
    private static bool Works(int slot)
    {
        if (slot < 0 || (slot == Places - 1 && TorchClip.AtShoulder))
        {
            return false; // The lamp hangs where the last one would be.
        }
        if ((GlideThrottle.Pulled || GlideTogether.MotorRuns) && !GlideThrottle.PulledByFist)
        {
            return false; // The hand that drives a Seaglide is often at your hip, and closes around it all the time.
        }
        QuickSlots slots = Inventory.main.quickSlots;
        InventoryItem item = slots.GetSlotItem(slot);
        return item != null && !TorchClip.Has(item) && Works(slot, slots.GetActiveSlotID(), Inventory.main.GetHeld() != null);
    }

    internal static bool Works(int slot, int active, bool full) => full ? slot == active : active < 0;

    private static Vector3 PlaceOf(int slot, BodyFrame body) => slot switch
    {
        0 => body.Hip(_rightHip + Vector3.up * _height.Value),
        1 => body.Hip(_leftHip + Vector3.up * _height.Value),
        2 => body.Shoulder(_rightShoulder),
        _ => body.Shoulder(_leftShoulder),
    };

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        Transform room = HelmWheelHands.Room;
        if (!_on.Value || !Inventory.main || !MayUse(Player.main) || HandDesk.Busy(1) || !HelmWheelInput.Ready())
        {
            Gate.Clear();
            Pace.Clear();
            Hide();
            _nearest = -1;
            return;
        }
        if (!OwnBody.Try(out BodyFrame body) || !HelmWheelHands.IsTracked(1, Time.unscaledTime)
            || !HelmWheelHands.TryWrist(1, out Vector3 wrist, out Quaternion turn))
        {
            Gate.Lost(Time.unscaledDeltaTime);
            Pace.Clear();
            Hide();
            _nearest = -1;
            return;
        }
        Vector3 palm = room.InverseTransformPoint(wrist + turn * HelmWheelHands.Palm(1));
        _distance = float.MaxValue;
        for (int slot = 0; slot < Places; slot++)
        {
            float away = (PlaceOf(slot, body) - palm).magnitude;
            if (away < _distance)
            {
                _nearest = slot;
                _distance = away;
            }
        }
        float speed = Pace.Add(Time.unscaledTime, palm).magnitude;
        if (VoiceButton.HasNearer(1, _distance))
        {
            Gate.Lost(Time.unscaledDeltaTime); // You talk with this hand at your ear, close to the shoulder.
        }
        else
        {
            Gate.Step(_nearest, _distance, _reach.Value, speed, Time.unscaledDeltaTime);
        }
        if (Works(Gate.Offer))
        {
            RightFist.IsNear();
        }
        Draw(room, body, palm);
    }

    // ---------- The pictures ----------

    private static void Draw(Transform room, BodyFrame body, Vector3 palm)
    {
        if (!_root)
        {
            _root = new GameObject("HundoBuddyBelt");
            for (int slot = 0; slot < Places; slot++)
            {
                var made = new GameObject("Slot " + (slot + 1));
                made.transform.SetParent(_root.transform, false);
                Pictures[slot] = made.AddComponent<SpriteRenderer>();
                Shown[slot] = TechType.None;
            }
        }
        if (_root.transform.parent != room)
        {
            _root.transform.SetParent(room, false);
        }
        if (!_root.activeSelf)
        {
            _root.SetActive(true);
        }
        Vector3 eyes = MainCamera.camera.transform.localPosition;
        QuickSlots slots = Inventory.main.quickSlots;
        for (int slot = 0; slot < Places; slot++)
        {
            Vector3 place = PlaceOf(slot, body);
            float near = 1f - (place - palm).magnitude / ShowsAt;
            SpriteRenderer picture = Pictures[slot];
            bool shows = near > 0f && Works(slot) && Show(picture, slot, slots.GetSlotBinding(slot));
            if (picture.enabled != shows)
            {
                picture.enabled = shows;
            }
            if (shows)
            {
                Transform at = picture.transform;
                at.localPosition = place;
                at.localRotation = Quaternion.LookRotation(place - eyes, body.Ahead);
                picture.color = new Color(1f, 1f, 1f, Gate.Offer == slot ? 2f * _pictureAlpha : _pictureAlpha * Mathf.Clamp01(near * 3f));
            }
        }
    }

    private static bool Show(SpriteRenderer picture, int slot, TechType tool)
    {
        if (Shown[slot] != tool)
        {
            Shown[slot] = tool;
            Sprite sprite = SpriteManager.Get(tool, null);
            picture.sprite = sprite;
            if (sprite)
            {
                picture.transform.localScale = Vector3.one * (_pictureSize / Mathf.Max(0.001f, sprite.bounds.size.y));
            }
        }
        return picture.sprite;
    }

    private static void Hide()
    {
        if (_root && _root.activeSelf)
        {
            _root.SetActive(false);
        }
    }

    public static void Reset()
    {
        Gate.Clear();
        Pace.Clear();
        _nearest = -1;
        if (_root)
        {
            Object.Destroy(_root);
        }
        _root = null;
    }
}
