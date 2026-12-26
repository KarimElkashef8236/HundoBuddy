using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The right hand closes on something at your body: a tool on the belt, or the torch.
///
/// A fist pulls the trigger as well, a moment before or after the grip. The trigger works whatever is in that hand, so
/// a flare taken from the belt would be thrown at once, and a torch would be off when it hangs at the shoulder. Aboard,
/// ShipHands already tells such a pull from a real one (see FistTrigger). It asks here, so that it knows about these
/// things too.
/// </summary>
internal static class RightFist
{
    private static int _nearAt = -100;
    private static float _tookAt = -100f;

    /// <summary>Whether there was anything of this since the session began. Before that nobody has to ask SteamVR.</summary>
    public static bool IsUsed { get; private set; }

    /// <summary>The open hand could take or put away something here. Say it every frame.</summary>
    public static void IsNear()
    {
        _nearAt = Time.frameCount;
        IsUsed = true;
    }

    /// <summary>It just did.</summary>
    public static void Took()
    {
        _tookAt = Time.unscaledTime;
        IsUsed = true;
    }

    public static bool MayClose => Time.frameCount - _nearAt <= 1;

    public static bool Closed(float now, float within) => now - _tookAt < within;

    public static void Reset()
    {
        _nearAt = -100;
        _tookAt = -100f;
        IsUsed = false;
    }
}
