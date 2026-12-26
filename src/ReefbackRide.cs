using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Riding a reefback. You can hold on to it with a hand, like to a ship (see HangOn). But its back is a place to be, so
/// standing or lying on it is enough: stay still for a moment, and it takes you along. You can still swim about on it,
/// as if it stood still, and leave by swimming up. That needs no VR.
///
/// The game knows nothing like that. There, a reefback slides away under you.
///
/// Every game moves reefbacks by itself, on the same course. When yours has strayed by more than 5 m, Nitrox puts it back
/// at once. If you are on it, you come along, with a blink in VR, instead of being left in the water.
/// </summary>
internal static class ReefbackRide
{
    private const float LookEvery = 0.1f, Stay = 0.4f;
    private const float Furthest = 20f; // Metres. Then it isn't the same ride any more.

    // Not constants, so they can be tried out while the game runs. Metres and seconds, from your eyes down.
    private static float _touch = 0.95f, _leave = 1.8f, _still = 0.5f, _softly = 1f, _slow = 3f;

    private static ConfigEntry<bool> _on;
    private static HangThing _back;       // What is under you.
    private static bool _rides;
    private static float _share, _stillFor, _nextLook, _seenAt;
    private static Vector3 _added;

    public static bool On => _on.Value;

    /// <summary>Whether it moves you, or did a moment ago.</summary>
    public static bool Carries => _share > 0f && _back != null;

    public static void Bind(ConfigFile config) => _on = config.Bind("World", "RideReefbacks", true,
        "Stand or lie still on the back of a reefback for a moment, and it takes you along. In VR you can also hold on to it "
        + "with an empty hand.");

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        Player player = Player.main;
        if (!_on.Value || !HangOn.Swims(player))
        {
            Reset();
            return;
        }
        if (HangOn.Thing != null)
        {
            // Your hand does it now. If you let go while you are on its back, you stay there.
            _rides = HangOn.Thing.Kind == HangKind.Reefback;
            _share = 0f;
            _added = Vector3.zero;
            _back = _rides ? HangOn.Thing : null;
            _seenAt = Time.time;
            return;
        }
        if (Time.time >= _nextLook)
        {
            _nextLook = Time.time + LookEvery;
            LookDown(player);
        }
        if (_back != null && (Time.time - _seenAt > Stay || !_back.IsThere))
        {
            _rides = false;
        }
        bool still = GameInput.GetMoveDirection().sqrMagnitude < 0.01f;
        _stillFor = still && _back != null ? _stillFor + Time.deltaTime : 0f;
        if (!_rides && _back != null && _stillFor > _still && Time.time - _seenAt < Stay && _back.Motion.Sure
            && (player.rigidBody.velocity - SpeedOfBack()).sqrMagnitude < _slow * _slow)
        {
            _rides = true;
        }
        _share = Mathf.MoveTowards(_share, _rides ? 1f : 0f, Time.deltaTime / _softly);
        if (_rides)
        {
            HangFriends.Ride(_back);
        }
        else
        {
            HangFriends.StopRiding();
            if (_share <= 0f && Time.time - _seenAt > Stay)
            {
                _back = null;
            }
        }
    }

    private static void LookDown(Player player)
    {
        float far = _rides ? _leave : _touch;
        int solid = LayerID.DefaultCollisionMask & ~(1 << LayerID.Player);
        if (!Physics.Raycast(player.transform.position, Vector3.down, out RaycastHit hit, far, solid, QueryTriggerInteraction.Ignore)
            || !hit.rigidbody || hit.normal.y < 0.5f || !NitroxBridge.InSession(out _))
        {
            return;
        }
        if (_back == null || _back.Body != hit.rigidbody)
        {
            if (_share > 0f || !hit.rigidbody.TryGetComponent(out Reefback _))
            {
                return;
            }
            _back = HangThing.Of(hit.rigidbody);
        }
        _seenAt = Time.time;
    }

    private static Vector3 SpeedOfBack() => _back.Motion.SpeedAt(_back.FromWorld(Player.main.transform.position));

    /// <summary>How much of your speed came from the reefback in the last step of the physics.</summary>
    public static Vector3 Added => _added;

    /// <summary>How much of your speed comes from it in this step.</summary>
    public static Vector3 Add() => _added = Mathf.SmoothStep(0f, 1f, _share) * SpeedOfBack();

    /// <summary>Called once per frame, when everything is where it will be drawn.</summary>
    public static void Look()
    {
        if (_back == null || HangOn.Thing != null || !_back.IsThere)
        {
            return;
        }
        _back.Look();
        if (_rides && _back.Motion.Jump != Vector3.zero)
        {
            ComeAlong(_back);
        }
    }

    /// <summary>It was put somewhere else, and you are on it.</summary>
    public static void ComeAlong(HangThing back)
    {
        Player player = Player.main;
        Vector3 to = player.transform.position + back.Motion.Jump;
        if (back.Motion.Jump.sqrMagnitude < Furthest * Furthest && to.y < player.GetWaterLevel()
            && player.playerController.WayToPositionClear(to, back.Body.gameObject, ignoreLiving: true))
        {
            ViewFade.Dark(stay: false);
            player.SetPosition(to);
        }
    }

    public static void Reset()
    {
        if (_rides)
        {
            HangFriends.StopRiding();
        }
        _back = null;
        _rides = false;
        _share = _stillFor = 0f;
        _added = Vector3.zero;
    }
}
