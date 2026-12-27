using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>Small games at a table or with the hands alone, and leaving the planet together.</summary>
internal static class BoardGames
{
    private const byte LastOfTables = 4; // The event's data up to here is for BoardTables, the rest for HandDuel.

    // Each on its own, so that one that fails doesn't take the others along.
    private static readonly Feature Tables = new("TableGames", TickTables, ResetTables);
    private static readonly Feature Duels = new("RockPaperScissors", HandDuel.Tick, HandDuel.Reset);
    private static readonly Feature Launch = new("LeaveTogether", LaunchVote.Tick, LaunchVote.Reset);

    private static ConfigEntry<bool> _tables, _duels;
    private static bool _tablesWereOn, _duelsWereOn;

    /// <summary>The first version that can play. A friend with an older one is there, but can't answer.</summary>
    public static readonly ModVersion Since = new(0, 7, 0);

    public static bool TablesOn => _tables != null && _tables.Value;

    public static bool DuelsOn => _duels != null && _duels.Value;

    public static void Bind(ConfigFile config)
    {
        _tables = config.Bind("Together", "TableGames", true,
            "Noughts and crosses, four in a row, and rock, paper, scissors on a bar table, desk or counter aboard, with a friend or against "
            + "the computer. In VR, lay an open hand on the table for a second. You can take your pieces from the tray by hand. "
            + "On a monitor, look at the table top and click.");
        _duels = config.Bind("Together", "RockPaperScissors", true,
            "In VR: face a friend and shake your fists three times together, then show rock, paper or scissors. Scissors is the index finger "
            + "stretched out of the fist. Three rounds win.");
        LaunchVote.Bind(config);
    }

    public static void Register()
    {
        BoardTables.Register();
        BoardPointing.Register();
        BoardHand.Register();
        LaunchVote.Register();
        PeerEvents.Listen(PeerEvents.BoardGame, Received);
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (data <= LastOfTables)
        {
            BoardTables.Received(sender, data, position, rotation);
        }
        else
        {
            HandDuel.Received(sender, data, position, rotation);
        }
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (TablesOn || DuelsOn)
        {
            BoardPictures.Prepare();
        }
        if (TablesOn && Player.main)
        {
            BoardPieces.Want();
        }
        Run(Tables, TablesOn, ref _tablesWereOn);
        Run(Duels, DuelsOn, ref _duelsWereOn);
        Launch.Tick();
    }

    private static void Run(Feature feature, bool on, ref bool wasOn)
    {
        if (on)
        {
            feature.Tick();
        }
        else if (wasOn)
        {
            feature.Reset();
        }
        wasOn = on;
    }

    private static void TickTables()
    {
        BoardTables.Tick();
        BoardPointing.Tick();
    }

    private static void ResetTables()
    {
        BoardPointing.Reset();
        BoardHand.Reset();
        BoardTables.Reset();
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        Tables.Reset();
        Duels.Reset();
        Launch.Reset();
    }
}
