using BepInEx.Configuration;

namespace HundoBuddy;

/// <summary>
/// Crates, databoxes, sealed doors and pets, the same for everyone, and air that you share. Each has its own file. An
/// error in one of them doesn't stop the others.
/// </summary>
internal static class WorldTogether
{
    private static readonly Feature[] Parts =
    {
        new("Sealed doors", SealedDoors.Tick, SealedDoors.Reset),
        new("Cuddlefish", PetSync.Tick, PetSync.Reset),
        new("Stroking the cuddlefish", PetTouch.Tick, PetTouch.Reset),
        new("Shared air", SharedAir.Tick, SharedAir.Reset),
        new("Fed stalkers", () => { }, FedStalkers.Reset),
        new("Telling a newcomer", Tell, () => _next = int.MaxValue),
    };

    private static int _next = int.MaxValue; // Which of the remembered things a newcomer hears about next.
    private static volatile bool _newcomer;

    public static void Bind(ConfigFile config)
    {
        PetTouch.Bind(config);
        SharedAir.Bind(config);
        OptionsPage.Bind(config);
    }

    public static void Register()
    {
        WorldNews.Register();
        OpenedThings.Register();
        SealedDoors.Register();
        PetSync.Register();
        PetTouch.Register();
        FedStalkers.Register();
        BagCreatures.Register();
        SharedAir.Register();
        OptionsPage.Register();
        HandSync.PeerFound += () => _newcomer = true;
    }

    public static void Tick()
    {
        foreach (Feature part in Parts)
        {
            part.Tick();
        }
    }

    public static void Reset()
    {
        foreach (Feature part in Parts)
        {
            part.Reset();
        }
    }

    /// <summary>
    /// Tells everything this PC remembers, one thing each frame, the newest first. Each thing is a small message that
    /// says how it is, so it does no harm that whoever knew it already hears it again.
    /// </summary>
    private static void Tell()
    {
        if (_newcomer)
        {
            _newcomer = false;
            _next = 0;
        }
        if (_next == int.MaxValue)
        {
            return;
        }
        int pets = HomeMemory.Mine.Pets.Count;
        if (_next < pets)
        {
            PetSync.Tell(_next++);
        }
        else if (_next - pets < HomeMemory.Mine.Opened.Count)
        {
            WorldNews.Send(WorldNews.Opened, HomeMemory.Mine.Opened.IdAt(_next++ - pets));
        }
        else
        {
            _next = int.MaxValue;
        }
    }
}
