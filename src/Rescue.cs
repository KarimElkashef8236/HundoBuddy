using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>When it gets dangerous: pulling a friend out, Reapers, and somebody who took the headset off.</summary>
internal static class Rescue
{
    // Each on its own, so that a mistake in one of them doesn't turn off the others. Nobody must be left lying there.
    private static readonly Feature[] Parts =
    {
        new("Blackout", Blackout.Tick, Blackout.Reset),
        new("HeadsetOff", HeadsetOff.Tick, HeadsetOff.Reset),
        new("ReaperHold", ReaperHold.Tick, ReaperHold.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        Blackout.Bind(config);
        HeadsetOff.Bind(config);
        ReaperHold.Bind(config);
    }

    public static void Register()
    {
        Blackout.Register();
        HeadsetOff.Register();
        ReaperHold.Register();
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
