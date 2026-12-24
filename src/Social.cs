using System;

namespace HundoBuddy;

/// <summary>
/// The things that make playing together feel like it: high fives, "look here" markers, warnings about a friend in
/// trouble, and doors that are the same for everyone. This sets them up and runs each one on its own, so an error in
/// one can't reach the game or the others.
/// </summary>
internal static class Social
{
    private static readonly Feature[] Features =
    {
        new("High fives", HighFives.Tick, HighFives.Reset),
        new("'Look here' markers", Markers.Tick, Markers.Reset),
        new("Watching over friends", FriendWatch.Tick, FriendWatch.Reset),
        new("Shared bulkhead doors", DoorSync.Tick, DoorSync.Reset),
        new("Controller vibration", Haptics.Tick, Haptics.Reset), // Last, so it plays what the others just asked for.
    };

    private static volatile bool _sessionEnded;

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.PlayerStatsProcessor", "Process", typeof(FriendWatch),
            postfix: nameof(FriendWatch.Stats_Postfix));

        Hooks.Add(Hooks.Game, "BulkheadDoor", "Awake", typeof(DoorSync), postfix: nameof(DoorSync.Awake_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.BuildingResyncProcessor", "Process", typeof(DoorSync),
            postfix: nameof(DoorSync.Resync_Postfix));
        foreach (string method in new[] { "OnHandClick", "OnPlayerCinematicModeEnd" })
        {
            Hooks.Add(Hooks.Game, "BulkheadDoor", method, typeof(DoorSync),
                prefix: nameof(DoorSync.Use_Prefix), postfix: nameof(DoorSync.Use_Postfix));
        }

        PeerEvents.Listen(PeerEvents.Touch, HighFives.Received);
        PeerEvents.Listen(PeerEvents.Marker, Markers.Received);
        PeerEvents.Listen(PeerEvents.Door, DoorSync.Received);
        HandSync.PeerFound += DoorSync.PeerFound;
        // Only noted here: Nitrox raises this in the middle of its own cleaning up.
        NitroxBridge.SessionEnded += () => _sessionEnded = true;
    }

    /// <summary>Called every frame by the plugin, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        bool ended = _sessionEnded;
        _sessionEnded = false;
        foreach (Feature feature in Features)
        {
            if (ended)
            {
                feature.Reset();
            }
            feature.Tick();
        }
    }

    private sealed class Feature
    {
        private const int MaxFailures = 5;

        private readonly string _name;
        private readonly Action _tick, _reset;
        private int _failures;

        public Feature(string name, Action tick, Action reset)
        {
            _name = name;
            _tick = tick;
            _reset = reset;
        }

        public void Tick()
        {
            if (_failures > MaxFailures)
            {
                return;
            }
            try
            {
                _tick();
            }
            catch (Exception e)
            {
                Plugin.LogOnce("social-" + _name, $"{_name}: something went wrong. It turns itself off if this keeps happening. {e}");
                if (++_failures > MaxFailures)
                {
                    Plugin.Log.LogWarning($"{_name}: turned off after repeated errors.");
                    Reset(); // Leaves nothing behind, such as a beam in mid-air.
                }
            }
        }

        public void Reset()
        {
            try
            {
                _reset();
            }
            catch (Exception e)
            {
                Plugin.LogOnce("social-reset-" + _name, $"{_name}: cleaning up failed. {e}");
            }
        }
    }
}
