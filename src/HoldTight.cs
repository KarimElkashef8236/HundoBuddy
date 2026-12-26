using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Being carried along: by a friend's vehicle, the hull of the ship, a reefback, or on a rope behind the ship. Each has
/// its own file. An error in one of them doesn't stop the others.
/// </summary>
internal static class HoldTight
{
    private static readonly Feature[] Parts =
    {
        new("Being carried", HangMotor.Tick, () => { }),
        new("Hanging on", HangOn.Tick, HangOn.Reset),
        new("Riding a reefback", ReefbackRide.Tick, ReefbackRide.Reset),
        new("Friends who hang on", HangFriends.Tick, HangFriends.Reset),
        new("Water skiing", ShipRope.Tick, ShipRope.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        HangOn.Bind(config);
        ReefbackRide.Bind(config);
        ShipRope.Bind(config);
    }

    public static void Register()
    {
        HangMotor.Register();
        HangFriends.Register();
        ShipRope.Register();
        if (Hooks.SubmersedVr)
        {
            HandDesk.Add("Hanging on", new HangGrab());
            HangHands.Register();
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }
}
