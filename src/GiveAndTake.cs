using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>What two hands can pass on: things, first aid, a toast, and eating with your hands. Each has its own file.</summary>
internal static class GiveAndTake
{
    // In this order: first where everyone is, then what arrives, what is in your hands, and what you do with it. The game
    // draws an arriving tool in your right hand. When it is for the left one, that has to be undone before InHand looks,
    // or it puts away what the right hand carries.
    private static readonly Feature[] Parts =
    {
        new("Where your friends are", FriendBodies.Tick, FriendBodies.Reset),
        new("Handing things over", HandOver.Tick, HandOver.Reset),
        new("Things in your hand", InHand.Tick, InHand.Reset),
        new("Eating by hand", EatByHand.Tick, EatByHand.Reset),
        new("First aid for a friend", FirstAid.Tick, FirstAid.Reset),
        new("Cheers", Toast.Tick, Toast.Reset),
        new("Dinner", () => { }, Dinner.Reset),
    };

    public static void Bind(ConfigFile config)
    {
        InHand.Bind(config);
        EatByHand.Bind(config);
        HandOver.Bind(config);
        FirstAid.Bind(config);
        Toast.Bind(config);
        Dinner.Bind(config);
    }

    public static void Register()
    {
        InHand.Register();
        EatByHand.Register();
        HandOver.Register();
        FirstAid.Register();
        Toast.Register();
        Dinner.Register();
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
