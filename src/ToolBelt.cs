using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Tools on your body and in both hands. Each feature has files of its own, which say what they do and why it works,
/// and turns itself off on its own if it fails.
/// </summary>
internal static class ToolBelt
{
    private static readonly Feature[] Parts =
    {
        new("WeldTogether", WeldTogether.Tick, WeldTogether.Reset),
        new("BladeClash", BladeClash.Tick, BladeClash.Reset),
        new("FriendTorch", FriendTorch.Tick, FriendTorch.Reset),
    };

    // Only with SubmersedVR.
    private static readonly Feature[] InVr =
    {
        new("RightFist", () => { }, RightFist.Reset),
        new("BeltTools", BeltTools.Tick, BeltTools.Reset),
        new("TorchClip", TorchClip.Tick, TorchClip.Reset),
        new("BladeSwing", BladeSwing.Tick, BladeSwing.Reset),
        new("GlideTwoHands", GlideTwoHands.Tick, GlideTwoHands.Reset),
        new("OwnHands", () => { }, OwnHands.Reset),
        new("BarHands", () => { }, BarHands.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        BeltTools.Bind(config);
        TorchClip.Bind(config);
        BladeSwing.Bind(config);
        BladeClash.Bind(config);
        WeldTogether.Bind(config);
        GlideTwoHands.Bind(config);
    }

    public static void Register()
    {
        WeldTogether.Register();
        BladeClash.Register();
        FriendTorch.Register();
        if (Hooks.SubmersedVr)
        {
            BeltTools.Register();
            TorchClip.Register();
            BladeSwing.Register();
            GlideTwoHands.Register();
            OwnHands.Register();
            BarHands.Register();
            ArmsAfterDeath.Register();
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        Run(Parts);
        if (Hooks.SubmersedVr)
        {
            Run(InVr);
        }
    }

    private static void Run(Feature[] parts)
    {
        foreach (Feature part in parts)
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
        foreach (Feature part in InVr)
        {
            part.Reset();
        }
    }
}
