using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Fires in the Cyclops that everyone sees and can put out together.
///
/// Nitrox has all the messages for this, but it looks up a fire by its number, and nobody gives a fire one. So a fire
/// burned only in the game of whoever drives, or drove last, while a friend aboard stood in an empty room and lost the
/// ship to it. With a number, Nitrox's own messages work, also for a friend without HundoBuddy.
///
/// That brings out three more faults, which are put right here:
///   - A fire that starts where one burns already gave the burning one the SHIP's number, and Nitrox lost the ship.
///   - Of what you spray, only the last drop reached the others, so two extinguishers were no faster than one.
///   - Someone who joined was never told what burns.
/// </summary>
internal static class ShipFires
{
    private const string Fires = "NitroxClient.GameLogic.Fires";
    private const string Processors = "NitroxClient.Communication.Packets.Processors.";
    private const float JoinerDelay = 3f;    // A new player's ship needs a moment before it can burn.
    private const int MaxTries = 20;
    private const int MaxFailures = 5;

    /// <summary>A fire that is being sprayed, and what the others don't know about it yet.</summary>
    private sealed class Spray
    {
        public Fire Fire;
        public object Id;
        public Guid Number;
        public readonly SprayTally Tally = new();
        public readonly SprayTeam Team = new();
    }

    public static ConfigEntry<bool> DuckUnderSmoke, CoolTheEngine;

    private static readonly List<Spray> Sprays = new();
    private static readonly HashSet<Guid> GoneOut = new();
    private static bool _friendSprays;
    private static float _shareAt;
    private static int _tries, _failures;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        DuckUnderSmoke = config.Bind("Cyclops", "DuckUnderSmoke", true,
            "In VR, bend down or crouch when the Cyclops is full of smoke, and you see better: the smoke is thinner near the floor.");
        CoolTheEngine = config.Bind("Cyclops", "CoolTheEngine", true,
            "Spray the Cyclops's engine with a fire extinguisher to cool it down, so you can go flat out for longer before it catches fire.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Client, Fires, "OnCreate", typeof(ShipFires), prefix: nameof(OnCreate_Prefix));
        Hooks.Add(Hooks.Client, Fires, "Create", typeof(ShipFires), prefix: nameof(Create_Prefix));
        Hooks.Add(Hooks.Client, Fires, "OnDouse", typeof(ShipFires), prefix: nameof(OnDouse_Prefix));
        Hooks.Add(Hooks.Client, Processors + "FireDousedProcessor", "Process", typeof(ShipFires),
            prefix: nameof(Doused_Prefix), finalizer: nameof(Doused_Finalizer));
        Hooks.Add(Hooks.Client, Processors + "PlayerJoinedMultiplayerSessionProcessor", "Process", typeof(ShipFires),
            postfix: nameof(Joined_Postfix));
        Hooks.Add(Hooks.Game, "SubFire", "EngineOverheatSimulation", typeof(ShipFires),
            prefix: nameof(Overheat_Prefix), finalizer: nameof(Overheat_Finalizer));
        ShipSmoke.Register();
        EngineCooling.Register();
    }

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        try
        {
            TellWhatWasSprayed();
            TellNewPlayers();
        }
        catch (Exception e)
        {
            Failed(e);
        }
        ShipSmoke.Tick();
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
        Sprays.Clear();
        GoneOut.Clear();
        _friendSprays = false;
        _shareAt = 0f;
        ShipSmoke.Reset();
        EngineCooling.Reset();
    }

    /// <summary>Whether this Nitrox needs help with fires, and can be helped.</summary>
    private static bool Helping()
    {
        if (_failures > MaxFailures)
        {
            return false;
        }
        try
        {
            return NitroxBridge.ResolveFires();
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning("Couldn't find how this Nitrox version shares fires, so a fire in the Cyclops burns only for whoever drives it: "
                                  + e.Message);
            return false;
        }
    }

    // ---------- A fire starts ----------

    // Prefix on NitroxClient.GameLogic.Fires.OnCreate(Fire, RoomFire, int). Nitrox calls it for a fire that just started in
    // this game, and gives up when the fire has no number.
    public static void OnCreate_Prefix(Fire __0)
    {
        if (!__0 || !Helping())
        {
            return;
        }
        try
        {
            NitroxBridge.KeepFireId(__0);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // Prefix on Fires.Create(CyclopsFireData): a fire that started in another game. False when nothing is left to do.
    public static bool Create_Prefix(object __0)
    {
        if (__0 == null || !Helping())
        {
            return true;
        }
        try
        {
            NitroxBridge.ReadFire(__0, out object id, out Guid number, out SubFire ship, out CyclopsRooms room, out int node);
            if (GoneOut.Contains(number))
            {
                return false; // From a list that was made while it was still going out. It would burn in this game only.
            }
            Transform spot = SpotOf(ship, room, node);
            if (!spot || spot.childCount == 0)
            {
                return true;
            }
            Fire there = spot.GetComponentInChildren<Fire>();
            if (there && !there.IsExtinguished())
            {
                if (!id.Equals(NitroxBridge.FireId(there, out _)))
                {
                    NitroxBridge.SetFireId(there, id);
                }
                return false;
            }
            // For four seconds the last wisps of a fire that is out hold its place. In the other game they are gone already.
            for (int i = spot.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(spot.GetChild(i).gameObject);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return true;
    }

    /// <summary>The place in the ship where this fire burns, or null.</summary>
    private static Transform SpotOf(SubFire ship, CyclopsRooms room, int node)
    {
        if (ship)
        {
            foreach (Transform place in ship.fireSpawnsRoot)
            {
                if (place.TryGetComponent(out RoomLinks links) && links.room == room)
                {
                    return node >= 0 && node < place.childCount ? place.GetChild(node) : null;
                }
            }
        }
        return null;
    }

    // ---------- A fire is sprayed ----------

    // Prefix on Fires.OnDouse(Fire, float), which Nitrox calls for everything that is sprayed on any fire, by you or by a
    // message, with 10000 once the fire is out. False when it is counted here. Fires outside a Cyclops stay as they are.
    public static bool OnDouse_Prefix(Fire __0, float __1)
    {
        if (!__0 || !__0.fireSubRoot || !__0.fireSubRoot.isCyclops || !Helping())
        {
            return true;
        }
        try
        {
            Spray spray = SprayOn(__0);
            if (spray == null)
            {
                return true;
            }
            float now = Time.unscaledTime;
            bool isOut = __1 >= SprayTally.Out;
            bool isNews = isOut && GoneOut.Add(spray.Number); // Nitrox says it again as long as you keep spraying.
            bool isYours = !NitroxBridge.FireDousedByPacket();
            if (isYours)
            {
                spray.Team.YouSpray(__1, now);
                spray.Tally.Add(__1, now);
            }
            else if (isOut)
            {
                // The two copies of a fire are never quite the same size. When this one goes out from what a friend
                // sprayed, his may still burn a little, so he hears that it is out. He doesn't when it was he who said so.
                if (_friendSprays)
                {
                    spray.Tally.Add(__1, now);
                }
                else
                {
                    spray.Tally.KnownOut();
                }
            }
            if (isNews && spray.Team.HasYou(now))
            {
                ShipsLog.FireIsOut(__0.fireSubRoot, spray.Team.HasFriend(now));
            }
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    /// <summary>The tally of this fire, or null when Nitrox doesn't know the fire.</summary>
    private static Spray SprayOn(Fire fire)
    {
        for (int i = 0; i < Sprays.Count; i++)
        {
            if (ReferenceEquals(Sprays[i].Fire, fire))
            {
                return Sprays[i];
            }
        }
        object id = NitroxBridge.FireId(fire, out Guid number);
        if (id == null)
        {
            return null;
        }
        var spray = new Spray { Fire = fire, Id = id, Number = number };
        Sprays.Add(spray);
        return spray;
    }

    // Prefix on FireDousedProcessor.Process(FireDoused): a friend sprayed a fire. An unmodified Nitrox says only a
    // fraction of how much.
    public static void Doused_Prefix(object __0)
    {
        _friendSprays = false;
        if (__0 == null || !Helping())
        {
            return;
        }
        try
        {
            Fire fire = NitroxBridge.ReadDoused(__0, out float amount);
            if (!fire || !fire.fireSubRoot || !fire.fireSubRoot.isCyclops)
            {
                return;
            }
            _friendSprays = amount < SprayTally.Out;
            // Not when he only says that it is out: his copy can go out from what you sprayed.
            if (_friendSprays)
            {
                SprayOn(fire)?.Team.FriendSprays(amount, Time.unscaledTime);
            }
            float meant = SprayTally.Meant(amount);
            if (meant != amount)
            {
                NitroxBridge.ChangeDoused(__0, meant);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Doused_Finalizer() => _friendSprays = false;

    private static void TellWhatWasSprayed()
    {
        for (int i = Sprays.Count - 1; i >= 0; i--)
        {
            Spray spray = Sprays[i];
            float amount = spray.Tally.Take(Time.unscaledTime);
            if (amount > 0f)
            {
                NitroxBridge.SendDoused(spray.Id, amount);
            }
            if (!spray.Fire)
            {
                Sprays.RemoveAt(i);
            }
        }
    }

    // ---------- Someone joins ----------

    // Postfix on PlayerJoinedMultiplayerSessionProcessor.Process. The server sends that once the new player has loaded.
    public static void Joined_Postfix()
    {
        _shareAt = Time.unscaledTime + JoinerDelay;
        _tries = 0;
    }

    /// <summary>
    /// For four seconds the last wisps of a fire that is out hold its place, and Nitrox lists every place that is taken. A
    /// new player would be left with a fire that burns in their game only. So the wisps go on, but give up their place.
    /// </summary>
    internal static void ForgetFiresThatAreOut(SubFire ship)
    {
        foreach (Fire fire in ship.fireSpawnsRoot.GetComponentsInChildren<Fire>(true))
        {
            if (fire.IsExtinguished())
            {
                fire.transform.parent.SetParent(ship.transform); // The object the game removes when the four seconds are over.
            }
        }
    }

    /// <summary>
    /// The game that starts a ship's fires sends its list of them, the way Nitrox does when the hull gets a hole. Nobody
    /// needs a new list when someone else takes the helm: the fires in both games have the same numbers by then.
    /// </summary>
    private static void TellNewPlayers()
    {
        if (_shareAt <= 0f || Time.unscaledTime < _shareAt)
        {
            return;
        }
        _shareAt = 0f;
        if (!Helping())
        {
            return;
        }
        foreach (SubFire ship in UnityEngine.Object.FindObjectsOfType<SubFire>())
        {
            Fire[] fires = ship.fireSpawnsRoot.GetComponentsInChildren<Fire>();
            if (fires.Length == 0 || !ship.subRoot || !NitroxBridge.StartsFiresIn(ship.subRoot))
            {
                continue;
            }
            if (Array.Exists(fires, fire => fire.IsExtinguished()) && _tries < MaxTries)
            {
                // The list would have a fire in it that is just going out, and the new player would be left with it.
                _tries++;
                _shareAt = Time.unscaledTime + 1f;
                continue;
            }
            NitroxBridge.ShareFiresOf(ship.subRoot);
        }
    }

    // ---------- The engine runs hot ----------

    // The engine heats up while someone pushes the stick at flank speed, and the ship warns about it. Nitrox shows a
    // friend's driving but doesn't tell the game that they push the stick, so only the pilot heard it. For everyone else
    // the first sign was a fire. Each game keeps its own count, and only the pilot's can start a fire: Nitrox stops the
    // others from doing so.
    public static void Overheat_Prefix(SubControl ___subControl, out bool __state)
    {
        __state = false;
        if (_failures > MaxFailures || !___subControl)
        {
            return;
        }
        try
        {
            if (!___subControl.appliedThrottle && NitroxBridge.FriendPushesThrottle(___subControl.gameObject))
            {
                ___subControl.appliedThrottle = true;
                __state = true;
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Overheat_Finalizer(SubControl ___subControl, bool __state)
    {
        if (__state)
        {
            ___subControl.appliedThrottle = false;
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ship-fires", $"Sharing a fire in the Cyclops failed. It is left to Nitrox if this keeps happening: {e}");
    }
}
