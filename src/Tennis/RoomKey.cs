using System;
using HundoBuddy.Halls;
using TMPro;
using UnityEngine;

namespace HundoBuddy.Tennis;

/// <summary>
/// The key on the games wall for what you see around a game, which you can also choose while nobody plays. A fingertip
/// presses it, the laser, or the crosshair on a monitor. It is one of the radio's keys (RadioSet), on a panel of which you
/// see nothing. Without the model it is a flat button that says what is chosen.
/// </summary>
internal sealed class RoomKey
{
    /// <summary>What can be pressed, in the panel's units of 0.4 mm: the cap and the gap around it.</summary>
    internal const float Size = 165f;

    private static readonly HelmPadLayout.Spot Cap = new(0f, 0f, Size, Size), Card = new(0f, 0f, 420f, 130f);
    private static readonly Func<string> Hint = () => TennisStand.IsHeld ? null : "Change what is around you while you play. " + HallRoom.Word;

    private const float TipAhead = 0.135f; // Metres from the middle of the palm to the tip of a stretched finger.
    private const float Meant = 0.08f;     // A finger that ends this near the key is there to press it,
    private const float StillMeant = 0.5f; // and so is a hand that has pressed it less than so many seconds ago.

    private static float _reach = 1.5f; // Metres from your eyes, within which your fingertips are looked at.

    private readonly WallPanel _panel = new("HundoBuddyRoomKey");
    private readonly FingerPlate _plate;
    private readonly RadioSet.Key _key;     // Null without the model,
    private readonly TextMeshProUGUI _word; // and this one with it.

    /// <param name="plane">What a finger has to go through, with z into the wall.</param>
    /// <param name="cap">Null without the model. It goes in along the z axis of what it hangs on.</param>
    public RoomKey(SubRoot ship, Transform plane, Transform cap, Transform ring, Action pressed)
    {
        HelmPadLayout.Spot spot = cap ? Cap : Card;
        Transform home = ship.transform;
        _panel.Open(ship, home.InverseTransformPoint(plane.position), Quaternion.Inverse(home.rotation) * plane.rotation, spot.Width, spot.Height);
        _plate = _panel.Button(spot, Hint, () =>
        {
            if (_key != null)
            {
                RadioSet.Dip(_key, Time.unscaledTime);
            }
            pressed();
        }).Plate;
        if (cap)
        {
            _key = new RadioSet.Key { Body = cap, Ring = ring.gameObject, Home = cap.localPosition };
            _key.Ring.SetActive(false);
            _panel.Root.gameObject.AddComponent<CanvasGroup>().alpha = 0f; // It still feels the finger and the laser.
        }
        else
        {
            _word = WallPanel.Text(_panel.Root, spot, 42f, TextAlignmentOptions.Midline);
        }
    }

    /// <summary>Every frame.</summary>
    public void Tick(float now)
    {
        if (!_panel.Exists)
        {
            return;
        }
        Camera camera = MainCamera.camera;
        bool isNear = camera && !TennisStand.IsHeld && (camera.transform.position - _panel.Root.position).magnitude < _reach;
        _panel.Tick(now, isNear);
        if (_key != null)
        {
            RadioSet.Follow(_key, isNear && _plate.TouchedAt == now ? RadioFace.KeyIn(_plate.Through) : 0f, now < _plate.LitUntil, now);
        }
        else if (_word.text != HallRoom.Word)
        {
            _word.text = HallRoom.Word;
        }
    }

    /// <summary>
    /// The upper cue hangs right below the key. A hand that makes a fist with one finger stretched, to press the key, is near
    /// enough to take that cue, and with it a game of pool would begin.
    /// </summary>
    public bool IsMeantBy(HandPlace hand, float now) => _panel.Exists
        && ((_plate.TouchedAt > 0f && now - _plate.TouchedAt < StillMeant) || (_plate.PressedAt > 0f && now - _plate.PressedAt < StillMeant)
            || PointsAt(hand.Palm, hand.Wrist, _panel.Root.position));

    /// <summary>Whether a finger that is stretched the way the hand points ends at this place.</summary>
    internal static bool PointsAt(Vector3 palm, Vector3 wrist, Vector3 key)
        => (palm + (palm - wrist).normalized * TipAhead - key).sqrMagnitude < Meant * Meant;

    public void Remove() => _panel.Remove();
}

/// <summary>What stands on the sign: the usual words, and for a moment something else.</summary>
internal sealed class SignWords
{
    private string _news = "";
    private float _until;

    public string Usual { get; set; } = "";

    /// <summary>For so many seconds this is more important.</summary>
    public void Tell(string news, float now, float seconds)
    {
        _news = news;
        _until = now + seconds;
    }

    public string At(float now) => now < _until ? _news : Usual;
}
