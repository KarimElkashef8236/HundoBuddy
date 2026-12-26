using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>Why the cruise control went off. Sent to the other players, so numbers must stay as they are.</summary>
internal enum CruiseEnd : byte
{
    Quiet = 0, // Nothing to say, as when the ship is gone.
    Switched = 1,
    Steered = 2,
    EngineOff = 3,
    NoPower = 4,
    Hit = 5,
    HelmTaken = 6,
    Blocked = 7,
    Unseen = 8,
    Left = 9,
    Deep = 10,
    Stuck = 11,
    Flank = 12,
    BlockedAstern = 13,
    UnseenAstern = 14,
}

/// <summary>Why the ship can't be set going now. Sent to whoever asked, so numbers must stay as they are.</summary>
internal enum CruiseRefusal : byte
{
    Quiet = 0, // Nothing to say.
    NoPower = 1,
    Flank = 2,
    TooHot = 3,
    Deep = 4,
    Unseen = 5,
    Blocked = 6,
    NotOurs = 7,
    NotAboard = 8,
    Off = 9,
}

/// <summary>
/// The sums behind the cruise control: how hard to push which way, and when to stop. The ship loses half its speed
/// every second and a bit, so without power it rolls on for two metres for every metre per second. Pure code, for testing.
/// </summary>
internal static class CruiseRules
{
    public const float Drag = 0.5f;             // The ship's own, per second.
    public const float StopAt = 12f;            // Metres of water to keep in front of the bow.
    public const float Arrived = 14f;           // Close enough to that to call it stopped.
    public const float AsternStopAt = 6f;       // Less behind the stern: it goes slower that way, to get out of tight places.
    public const float AsternArrived = 8f;
    public const float AsternPush = 0.6f;
    public const float SlowEnough = 1.2f;       // Below the speed at which a bump does damage.
    public const float DeepestStart = 5f;       // Metres above crush depth. Room for a ship that is still sinking.
    public const float Deepest = 3f;
    public const float RepeatEvery = 2f;        // Tells the other players again, for whoever comes aboard later.
    public const float ForgetAfter = 7f;
    private const float LeastStick = 0.3f;

    // ---------- Setting it ----------

    /// <summary>Whether the stick is far enough forward to set a speed. Leaning it a little is not meant.</summary>
    public static bool PushedForward(float stick) => stick > LeastStick;

    /// <summary>The push to keep up. Nobody holds a stick at exactly full, so nearly full counts as that.</summary>
    public static float Held(float stick) => stick >= 0.85f ? 1f : Mathf.Max(stick, LeastStick);

    /// <summary>Whether the ship stays clear of its crush depth when it is set now.</summary>
    public static bool DeepEnough(float depth, float sinking, float crushDepth) =>
        depth + Mathf.Max(0f, sinking) / Drag <= crushDepth - DeepestStart;

    // ---------- Steering ----------

    /// <summary>The speed from which the ship still rolls out in time, with this much open water ahead.</summary>
    public static float AllowedSpeed(float clear, float stopAt = StopAt) => Mathf.Max(0f, clear - stopAt) * Drag;

    /// <param name="held">The push the player set.</param>
    /// <param name="push">What a full push adds to the speed each second.</param>
    public static float Forward(float held, float speed, float allowed, float push) =>
        push > 0.01f ? Mathf.Clamp((allowed - speed) * 1.5f / push, -1f, held) : 0f;

    /// <summary>Back to the heading, without swinging past it.</summary>
    /// <param name="off">Radians to turn, to the right when positive.</param>
    /// <param name="push">What a full push adds to the turn each second.</param>
    public static float Turn(float off, float push) =>
        push > 0.01f && Mathf.Abs(off) > 0.005f ? Mathf.Clamp(off / push, -0.5f, 0.5f) : 0f;

    /// <summary>Back to the depth, slowly enough not to bob.</summary>
    /// <param name="up">Metres to rise.</param>
    /// <param name="rising">How fast the ship already rises.</param>
    public static float Rise(float up, float rising, float push)
    {
        if (push <= 0.01f || (Mathf.Abs(up) < 0.15f && Mathf.Abs(rising) < 0.05f))
        {
            return 0f;
        }
        return Mathf.Clamp((up * 0.25f - rising * 0.8f) / push, -0.5f, 0.5f);
    }

    // ---------- Telling the others ----------

    private const byte On = 0x80, SlowsDown = 0x01, Backwards = 0x02; // Older versions don't look at the last one.

    public static byte PackOn(bool slowing, bool astern = false) => (byte)(On | (slowing ? SlowsDown : 0) | (astern ? Backwards : 0));

    public static byte PackOff(CruiseEnd why) => (byte)why;

    public static bool IsOn(byte data) => (data & On) != 0;

    public static bool IsSlowing(byte data) => IsOn(data) && (data & SlowsDown) != 0;

    public static bool IsAstern(byte data) => IsOn(data) && (data & Backwards) != 0;

    public static CruiseEnd EndOf(byte data) => (CruiseEnd)data;

    /// <summary>What to say when it goes off, or null for nothing. A newer version may know more reasons.</summary>
    public static string Text(CruiseEnd why, bool mine) => why switch
    {
        CruiseEnd.Quiet => null,
        CruiseEnd.Steered => "Cruise control off: steering by hand.",
        CruiseEnd.EngineOff => "Cruise control off: the engine is off.",
        CruiseEnd.NoPower => "Cruise control off: no power.",
        CruiseEnd.Hit => "Cruise control off: the ship hit something.",
        CruiseEnd.HelmTaken => mine ? "Cruise control off: someone else took the helm." : "Cruise control off: the helm changed hands.",
        CruiseEnd.Blocked => "The ship stopped: something is ahead.",
        CruiseEnd.Unseen => "The ship stopped: the sea ahead hasn't loaded.",
        CruiseEnd.Left => mine ? "Cruise control off: you left the ship." : "Cruise control off: whoever set it left the ship.",
        CruiseEnd.Deep => "Cruise control off: too close to crush depth.",
        CruiseEnd.Stuck => "Cruise control off: the ship is stuck.",
        CruiseEnd.Flank => "Cruise control off: flank speed would overheat the engine.",
        CruiseEnd.BlockedAstern => "The ship stopped: something is behind it.",
        CruiseEnd.UnseenAstern => "The ship stopped: the sea behind it hasn't loaded.",
        _ => "Cruise control off.",
    };

    /// <summary>What to say when it can't be set, or null for nothing.</summary>
    /// <param name="lever">Whether somebody moved the speed lever, rather than pressing the button for cruise control.</param>
    public static string Text(CruiseRefusal why, bool lever) => why switch
    {
        CruiseRefusal.NoPower => lever ? "The speed lever needs the engine and power." : "Cruise control needs the engine and power.",
        CruiseRefusal.Flank => lever ? "Flank speed only works while somebody sits at the helm."
            : "No cruise control at flank speed: the engine would overheat.",
        CruiseRefusal.TooHot => "The engine is too hot for flank speed.",
        CruiseRefusal.Deep => lever ? "The ship is too close to crush depth." : "No cruise control this close to crush depth.",
        CruiseRefusal.Unseen => lever ? "The sea that way hasn't loaded yet." : "No cruise control: the sea ahead hasn't loaded yet.",
        CruiseRefusal.Blocked => lever ? "Something is right in the way." : "No cruise control: something is right ahead.",
        CruiseRefusal.NotOurs => lever ? "Nobody aboard steers this ship. Sit down at the helm once." : null, // Nitrox is handing over the ship.
        CruiseRefusal.NotAboard => "Whoever steered this ship last isn't aboard. Sit down at the helm once.",
        CruiseRefusal.Off => "The pilot has cruise control or the speed lever turned off.",
        _ => null,
    };
}

/// <summary>
/// Whether the pilot takes over by pushing the stick. It has to be let go first: they still hold it forward after
/// setting the cruise control, and when they walk up to the chair.
///
/// A wheel in their hands is another matter: it doesn't spring back, so it may well be turned already, and a small turn
/// of it is meant. So it counts from where it was, and bringing it back to the middle is no steering. Pure code, for
/// testing.
/// </summary>
internal sealed class HelmStick
{
    private const float WheelTurned = 0.15f; // Some 8 degrees, and 4 more around straight ahead that steer nothing.
    private const float WheelPulled = 0.5f;

    private bool _letGo, _held;
    private float _turn, _pull; // How far the wheel was turned and pulled, less what it came back since.

    /// <summary>Nobody at the helm, or typing there, or it was only just set.</summary>
    public void Restart() => _letGo = _held = false;

    /// <param name="stick">What the game steers by: sideways, up, and forward.</param>
    /// <param name="wheel">Whether a hand has the wheel. The first two numbers are the wheel's then.</param>
    public bool TakesOver(Vector3 stick, bool wheel)
    {
        if (wheel)
        {
            _turn = Back(_held ? _turn : stick.x, stick.x);
            _pull = Back(_held ? _pull : stick.y, stick.y);
            if (Math.Abs(stick.x - _turn) > WheelTurned || Math.Abs(stick.y - _pull) > WheelPulled)
            {
                return true;
            }
            stick.x = stick.y = 0f;
        }
        _held = wheel;
        float most = Math.Max(Math.Abs(stick.x), Math.Max(Math.Abs(stick.y), Math.Abs(stick.z)));
        if (!_letGo)
        {
            _letGo = most < 0.2f;
            return false;
        }
        return most > 0.5f;
    }

    /// <summary>Follows towards the middle, but not away from it, and not past it.</summary>
    private static float Back(float was, float now) => Mathf.Clamp(now, Math.Min(was, 0f), Math.Max(was, 0f));
}

/// <summary>Notices that the ship pushes against something without getting anywhere. Pure code, for testing.</summary>
internal sealed class StuckWatch
{
    private const float Patience = 5f;
    private float _movedAt = float.NaN;

    public bool Update(float now, float forward, float speed)
    {
        if (float.IsNaN(_movedAt) || forward < 0.25f || speed > 0.7f)
        {
            _movedAt = now;
        }
        return now - _movedAt > Patience;
    }
}
