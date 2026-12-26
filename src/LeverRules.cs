using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>The places of the speed lever, from pulled all the way back. Sent to the pilot, so numbers must stay as they are.</summary>
internal enum SpeedOrder : byte
{
    Astern = 0,
    Stop = 1,
    Slow = 2,
    Standard = 3,
    Flank = 4,
}

/// <summary>
/// Where the speed lever stands, which place a hand has pushed it to, and what it says to the others. In the ship's axes,
/// where the bow is at negative z. Pure code, for testing.
/// </summary>
internal static class LeverRules
{
    /// <summary>
    /// What it turns around: on the walkway left of the wheel. A hand on the wheel's rim ends 0.1 metres before it, and the
    /// finger buttons hang above it. The pilot's shoulder and somebody standing behind it both reach it.
    /// </summary>
    internal static Vector3 Pivot = new(0.485f, 0.33f, -24f);
    internal static float Arm = 0.24f;    // Metres from there to the knob.
    internal static float Apart = 23f;    // Degrees between two places.
    private static float _sticks = 3f;    // Degrees past the middle between two places before it goes to the next.
    private static float _lowest = 0.08f; // Metres above the pivot. A hand on the lever is always higher.
    private static float _give = 0.55f;   // How far it follows a hand between two places. The rest is the click.

    /// <summary>Above this heat the engine starts to burn often, so the lever leaves "flank" by itself.</summary>
    public const int TooHot = 5;
    /// <summary>It has to cool down to this before "flank" works again.</summary>
    public const int CoolAgain = 3;

    // ---------- The lever ----------

    /// <summary>Degrees from upright, towards the bow when positive.</summary>
    public static float AngleOf(SpeedOrder place) => ((int)place - (int)SpeedOrder.Slow) * Apart;

    /// <summary>The way the arm points at this angle.</summary>
    public static Vector3 Way(float angle) => new(0f, Mathf.Cos(angle * Mathf.Deg2Rad), -Mathf.Sin(angle * Mathf.Deg2Rad));

    /// <summary>
    /// The angle of a hand around the pivot. A hand that sinks below it counts as level with it: otherwise a hand at the
    /// far end would come round underneath, and flank would turn into astern.
    /// </summary>
    public static float AngleAt(Vector3 palm) =>
        (float)(Math.Atan2(Pivot.z - palm.z, Math.Max(palm.y - Pivot.y, _lowest)) * 180.0 / Math.PI);

    /// <summary>Metres from a hand to the knob or the upper part of the arm.</summary>
    public static float Miss(Vector3 palm, float angle)
    {
        Vector3 way = Way(angle), from = palm - Pivot;
        return Vector3.Distance(from, way * Mathf.Clamp(Vector3.Dot(from, way), Arm * 0.6f, Arm));
    }

    /// <summary>The place a hand has pushed it to. It stays where it was until the hand is clearly nearer to the next.</summary>
    public static SpeedOrder Place(float angle, SpeedOrder was)
    {
        if (Math.Abs(angle - AngleOf(was)) < Apart * 0.5f + _sticks)
        {
            return was;
        }
        return (SpeedOrder)Mathf.Clamp(Mathf.RoundToInt(angle / Apart) + (int)SpeedOrder.Slow, (int)SpeedOrder.Astern, (int)SpeedOrder.Flank);
    }

    /// <summary>Where the lever is drawn in a hand: pulled towards its place, so it clicks from one to the next.</summary>
    public static float Drawn(float angle, SpeedOrder place)
    {
        float rest = AngleOf(place);
        return rest + Mathf.Clamp(angle - rest, -Apart, Apart) * _give;
    }

    /// <summary>Between the first and the last place, with a little room to push.</summary>
    public static float Within(float angle) => Mathf.Clamp(angle, AngleOf(SpeedOrder.Astern) - 5f, AngleOf(SpeedOrder.Flank) + 5f);

    // ---------- What it says ----------

    /// <summary>The lever only shows what the ship does: whether the cruise control pushes, which way, and in which motor mode.</summary>
    /// <param name="mode">The game's motor mode: 0 slow, 1 standard, 2 flank.</param>
    public static SpeedOrder Shown(bool cruises, bool astern, int mode) =>
        !cruises ? SpeedOrder.Stop : astern ? SpeedOrder.Astern : (SpeedOrder)((int)SpeedOrder.Slow + Mathf.Clamp(mode, 0, 2));

    /// <summary>
    /// The motor mode a place asks for, or -1 to leave it alone. Going astern keeps the mode, but not flank: that would
    /// heat the engine for nothing.
    /// </summary>
    public static int ModeFor(SpeedOrder order, int now) => order switch
    {
        SpeedOrder.Slow or SpeedOrder.Standard or SpeedOrder.Flank => (int)order - (int)SpeedOrder.Slow,
        SpeedOrder.Astern when now == 2 => 1,
        _ => -1,
    };

    public static string Name(SpeedOrder order) => order switch
    {
        SpeedOrder.Astern => "Astern",
        SpeedOrder.Stop => "Stop",
        SpeedOrder.Slow => "Slow",
        SpeedOrder.Standard => "Standard",
        _ => "Flank",
    };

    // ---------- Asking the pilot's game ----------

    private const byte No = 0x80;

    public static byte PackAsk(SpeedOrder order) => (byte)order;

    public static byte PackNo(CruiseRefusal why) => (byte)(No | (byte)why);

    /// <summary>Whether somebody asks for a speed. A newer version may know more places than this one.</summary>
    public static bool IsAsk(byte data, out SpeedOrder order)
    {
        order = (SpeedOrder)data;
        return data <= (byte)SpeedOrder.Flank;
    }

    public static bool IsNo(byte data, out CruiseRefusal why)
    {
        why = (CruiseRefusal)(data & ~No);
        return (data & No) != 0;
    }

    // ---------- Steering by hand while the lever holds the speed ----------

    /// <summary>Whether a hand on the wheel or the stick turns or lifts the ship now.</summary>
    public static bool Steers(float stick) => Math.Abs(stick) > 0.05f;

    /// <summary>
    /// Whether the ship still swings from a turn that ended a moment ago. Its new heading is where that ends. Holding on
    /// to the heading of the moment you let go would swing it back.
    /// </summary>
    /// <param name="since">Seconds since the last push.</param>
    public static bool Swings(float since, float speed, float still) => since < 0.2f || (since < 4f && Math.Abs(speed) > still);
}

/// <summary>
/// Whether the pilot's stick takes the ship away from the speed lever: only when it is pushed against the way the lever
/// goes. It has to be let go first, because they may still be pushing that way when they set it. Pure code, for testing.
/// </summary>
internal sealed class LeverStick
{
    private bool _letGo;

    public void Restart() => _letGo = false;

    /// <param name="stick">Forward when positive.</param>
    public bool TakesOver(float stick, bool astern)
    {
        float against = astern ? stick : -stick;
        if (!_letGo)
        {
            _letGo = against < 0.2f;
            return false;
        }
        return against > 0.5f;
    }
}
