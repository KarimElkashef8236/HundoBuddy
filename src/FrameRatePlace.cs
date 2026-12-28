using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy;

/// <summary>Where you are, for the line about the frame rate: each place has its own things to draw.</summary>
internal static class FrameRatePlace
{
    public static string Word()
    {
        Player player = Player.main;
        SubRoot sub = player.currentSub;
        HallKind game = HallGames.Mine, watched = HallWatcher.Kind;
        string playing = watched != HallKind.None ? $"watching in {Room(TennisHall.IsFull, HallRoom.Around)}" : game == HallKind.None ? null : $"{(game == HallKind.Pool ? "pool" : "table tennis")} in {Room(TennisHall.IsFull, HallRoom.Around)}";
        return playing ?? Word(sub, sub && sub.isCyclops, player.isPiloting, player.GetVehicle(), player.currentEscapePod);
    }

    internal static string Word(bool isInside, bool isCyclops, bool isPiloting, bool isInVehicle, bool isInPod) =>
        isInVehicle ? "in a small vehicle"
        : isInPod ? "in the lifepod"
        : !isInside ? "outside"
        : !isCyclops ? "in a base"
        : isPiloting ? "at the helm" : "aboard";

    internal static string Room(bool isFull, Surroundings around) =>
        !isFull || around == Surroundings.Cyclops ? "the ship" : around == Surroundings.GamesRoom ? "the games room" : "the dark hall";
}
