using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>Hearing your friend from where they are, and seeing what they see.</summary>
internal static class Senses
{
    private static readonly Feature[] Parts =
    {
        new("VoiceChat", VoiceChat.Tick, VoiceChat.Reset),
        new("FriendScreen", FriendScreen.Tick, FriendScreen.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        VoiceChat.Bind(config);
        FriendScreen.Bind(config);
    }

    public static void Register()
    {
        VoiceChat.Register();
        FriendScreen.Register();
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
