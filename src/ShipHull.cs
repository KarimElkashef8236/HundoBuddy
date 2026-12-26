using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The Cyclops's health, leaks and last minutes, the same for everyone.
///
/// Only one player's game works out what happens to the ship: whoever is or was last at the helm. Nitrox 1.8.1 passes
/// on little of it:
///   - Health is only sent along with something else, such as a switch at the helm. So a passenger could see a healthy
///     ship while it was close to breaking, and the server saved the old number. It is now sent after every change,
///     with Nitrox's own message about the ship, so friends without HundoBuddy get it too.
///   - The ship said "hull low" too late or not at all for passengers, because Nitrox checks the number from before
///     the hit. It is now checked here, for everyone.
///   - The game gives you 18 seconds to leave a ship without health. A passenger got no warning. If the pilot stood up
///     in that time, Nitrox even told the others that the ship was already gone, and it blew up around them. That
///     message now waits for the real end, and everyone gets the alarm, the ship's voice and the seconds left.
///   - Holes are not saved. A damaged ship came back without any, and as the hull is repaired by welding holes, there
///     was nothing to weld. The game's own rule for how many holes go with how much health is applied once after
///     loading.
///   - Someone who joins later was not told about holes, fires and open doors. They are sent when they arrive.
/// </summary>
internal static class ShipHull
{
    /// <summary>How long the game waits in SubRoot.OnTakeDamage before it destroys the ship.</summary>
    internal const int SecondsToLeave = 18;

    private const string EndOfShip = "DestroyCyclopsSubRoot";
    private const float CheckEvery = 0.25f;
    private const float SettleTime = 1f;        // A new ship needs a moment to set itself up and get its number.
    private const float EngineSettleTime = 2f;
    private const float JoinerDelay = 2f;
    private const float LastCallAt = 7f;
    private const float Grace = 8f;             // After the end was due. The game itself takes 2.5 of these.
    private const float WreckNoteDelay = 10f;
    private const float DoorTime = 0.1f;        // Not 0: the game divides by it.
    private const float Reach = 100f;
    private const int MaxFailures = 5;

    private sealed class Ship
    {
        public SubRoot Sub;
        public LiveMixin Hull;
        public CyclopsExternalDamageManager Damage;
        public CyclopsEngineChangeState Engine;
        public Vector3[] Places;      // Of the holes, in the ship's axes.
        public Openable[] Doors;
        public bool[] DoorsAtFirst;
        public object Id;
        public float ReadyAt;
        public bool Known;

        public readonly HealthNews Health = new();
        public bool EngineOn;
        public float EngineChangedAt;

        public readonly LeakNews Leaks = new();
        public bool WatchingLeaks;

        public bool Doomed, OursToTell, LastCallDone;
        public float EndsAt;
        public bool AlarmStarted, GameAlarm;

        public bool WreckNoted;
        public float WreckNoteAt;
    }

    private static readonly List<Ship> Ships = new();
    private static ConfigEntry<bool> _leakNotes;
    private static AccessTools.FieldRef<SubRoot, float> _healthBefore;
    private static AccessTools.FieldRef<CyclopsEngineChangeState, bool> _engineStarting;
    private static MethodInfo _needsHole, _makeHole, _showSpray;
    private static float _nextCheck, _joinerAt;
    private static bool _someoneNew, _explained;
    private static int _failures;

    /// <summary>Makes the settings. Called once, when the plugin starts.</summary>
    public static void Bind(ConfigFile config)
    {
        _leakNotes = config.Bind("Cyclops", "LeakNotes", true,
            "Show a short note when the Cyclops you are in springs a leak, with the room and the side of the ship to weld.");
    }

    /// <summary>Queues the hooks and starts listening. Called once, from Hooks.Initialize.</summary>
    public static void Register()
    {
        Hooks.Add(Hooks.Game, "SubControl", "Start", typeof(ShipHull), postfix: nameof(Start_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsHelmHUDManager", "Update", typeof(ShipHull), postfix: nameof(HelmScreen_Postfix));
        Hooks.Add(Hooks.Client, "NitroxClient.GameLogic.Cyclops", "BroadcastMetadataChange", typeof(ShipHull), prefix: nameof(ShareShip_Prefix));
        Hooks.Add(Hooks.Client, "NitroxClient.Communication.Packets.Processors.PlayerJoinedMultiplayerSessionProcessor", "Process",
            typeof(ShipHull), postfix: nameof(Joined_Postfix));
        PeerEvents.Listen(PeerEvents.AbandonShip, AbandonShip_Received);
        HandSync.PeerFound += () => _someoneNew = true;
    }

    /// <summary>Finds the private parts of the game this needs, or throws with what is missing.</summary>
    internal static void ResolveGame()
    {
        if (_showSpray != null)
        {
            return;
        }
        _healthBefore = AccessTools.FieldRefAccess<SubRoot, float>("oldHPPercent");
        _engineStarting = AccessTools.FieldRefAccess<CyclopsEngineChangeState, bool>("startEngine");
        _needsHole = Method("EvaluatePlaceNewPoint");
        _makeHole = Method("CreatePoint");
        _showSpray = Method("ToggleLeakPointsBasedOnDamage");
    }

    private static MethodInfo Method(string name) => AccessTools.Method(typeof(CyclopsExternalDamageManager), name)
                                                     ?? throw new MissingMethodException("CyclopsExternalDamageManager", name);

    // Postfix on SubControl.Start, which only a Cyclops has. Runs once for each, also for a wreck.
    public static void Start_Postfix(SubControl __instance)
    {
        try
        {
            SubRoot sub = __instance.GetComponent<SubRoot>();
            CyclopsExternalDamageManager damage = sub ? sub.damageManager : null;
            var engine = __instance.GetComponentInChildren<CyclopsEngineChangeState>(true);
            if (!damage || !damage.subLiveMixin || !engine || Ships.Exists(known => known.Sub == sub))
            {
                return;
            }
            Openable[] doors = sub.GetComponentsInChildren<Openable>(true);
            Ships.Add(new Ship
            {
                Sub = sub,
                Hull = damage.subLiveMixin,
                Damage = damage,
                Engine = engine,
                Places = Array.ConvertAll(damage.damagePoints, hole => sub.transform.InverseTransformPoint(hole.transform.position)),
                Doors = doors,
                DoorsAtFirst = Array.ConvertAll(doors, door => door.isOpen),
                ReadyAt = Time.time + SettleTime,
            });
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hull-start", $"Couldn't get to know a Cyclops, so its health isn't shared: {e}");
        }
    }

    // Postfix on Nitrox's PlayerJoinedMultiplayerSessionProcessor.Process. The server sends that once the new player has
    // finished loading.
    public static void Joined_Postfix() => _joinerAt = Time.time + JoinerDelay;

    // Prefix on Nitrox's Cyclops.BroadcastMetadataChange(NitroxId id). It calls a ship without health destroyed, so for a
    // ship that is about to explode it would make everyone else's explode now. The real end has a message of its own.
    public static bool ShareShip_Prefix(object __0)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            foreach (Ship ship in Ships)
            {
                if (ship.Id != null && ship.Sub && ship.Id.Equals(__0))
                {
                    return ship.Sub.subDestroyed || !(ship.Doomed || ship.Hull.health <= 0f || ship.Sub.IsInvoking(EndOfShip));
                }
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
        return true;
    }

    // Postfix on CyclopsHelmHUDManager.Update, every frame for every ship.
    public static void HelmScreen_Postfix(CyclopsHelmHUDManager __instance, int ___lastPowerPctUsedForString, bool ___oldWarningState)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            // Without power cells the game divides zero by zero, and shows what is left of that: "-2147483648%". It only
            // writes the text again when the number changes, so this stays until there is a cell.
            if (___lastPowerPctUsedForString == int.MinValue && __instance.powerText.text != "0%")
            {
                __instance.powerText.text = "0%";
            }
            for (int i = 0; i < Ships.Count; i++)
            {
                if (Ships[i].Doomed && Ships[i].Sub == __instance.subRoot)
                {
                    KeepAlarmOn(Ships[i], ___oldWarningState);
                }
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>
    /// The game turns the alarm off again every frame unless there is a fire or an attack. It tells the lights and the
    /// siren only when its own mind changes, so they need to hear from us just then.
    /// </summary>
    private static void KeepAlarmOn(Ship ship, bool gameAlarm)
    {
        if (ship.Sub.subDestroyed)
        {
            return;
        }
        ship.Sub.subWarning = true;
        if (!ship.AlarmStarted || ship.GameAlarm != gameAlarm)
        {
            ship.AlarmStarted = true;
            ship.GameAlarm = gameAlarm;
            RefreshAlarm(ship);
        }
    }

    private static void RefreshAlarm(Ship ship) => ship.Sub.BroadcastMessage("NewAlarmState", null, SendMessageOptions.DontRequireReceiver);

    /// <summary>Called every frame, once Nitrox has loaded.</summary>
    public static void Tick()
    {
        float now = Time.time;
        if (Ships.Count == 0 || now < _nextCheck)
        {
            return;
        }
        _nextCheck = now + CheckEvery;
        if (!NitroxBridge.ResolveHull() || !NitroxBridge.InSession(out _) || WaitScreen.IsWaiting || !Player.main)
        {
            return;
        }
        ResolveGame();
        bool someoneNew = _someoneNew, joined = _joinerAt > 0f && now >= _joinerAt;
        _someoneNew = false;
        _joinerAt = joined ? 0f : _joinerAt;
        for (int i = Ships.Count - 1; i >= 0; i--)
        {
            Ship ship = Ships[i];
            if (!ship.Sub)
            {
                Ships.RemoveAt(i);
                continue;
            }
            // Nitrox keeps a hidden copy of the ship for friends to walk in. That one never gets a number.
            if (now < ship.ReadyAt || (ship.Id ??= NitroxBridge.SharedId(ship.Sub.gameObject)) == null)
            {
                continue;
            }
            if (ship.Sub.subDestroyed)
            {
                ship.Doomed = false;
                NoteWreck(ship, now);
                continue;
            }
            if (!ship.Known)
            {
                ship.Known = true;
                FirstLook(ship, now);
            }
            GuardHoles(ship);
            Speak(ship);
            WatchForTheEnd(ship, now, someoneNew);
            if (ship.Doomed || !(ship.Hull.health > 0f))
            {
                continue;
            }
            ShareHealth(ship, now);
            TellAboutLeaks(ship, now);
            if (joined)
            {
                CatchUp(ship);
            }
        }
    }

    private static void FirstLook(Ship ship, float now)
    {
        ship.Health.Start(ship.Hull.health, now);
        ship.EngineOn = ship.Engine.motorMode.engineOn;
        ship.EngineChangedAt = now;
        // The game starts every ship off as if it had been whole. Loaded with little health, it would answer the hit that
        // takes the rest with "hull low" and never explode.
        _healthBefore(ship.Sub) = ship.Hull.GetHealthFraction();
        // Looked at before the holes are put back, so that you are told where those are.
        ship.Leaks.Start(HolesIn(ship));
        ship.WatchingLeaks = IsAboard(ship);
        if (ship.Hull.health > 0f && ship.Damage.isActiveAndEnabled && NitroxBridge.IsShipOurs(ship.Id))
        {
            RestoreHoles(ship);
        }
    }

    /// <summary>
    /// Makes the holes that go with the ship's health, by the game's own rule. The game does this when the ship is set
    /// up, but Nitrox blocks it then, because at that moment nobody is in charge of the ship yet. Nitrox tells the others
    /// about each hole.
    /// </summary>
    private static void RestoreHoles(Ship ship)
    {
        bool any = false;
        for (int i = 0; i < ship.Places.Length && (bool)_needsHole.Invoke(ship.Damage, null); i++)
        {
            _makeHole.Invoke(ship.Damage, null);
            any = true;
        }
        if (any)
        {
            _showSpray.Invoke(ship.Damage, null);
        }
    }

    /// <summary>
    /// Says "hull low" and "hull critical" when the health crosses the line, whoever's game worked it out. In the game that
    /// did, the ship has spoken already and noted the new health, so nothing is said twice. Repairs are noted too: the
    /// game doesn't, and stays silent when a repaired ship gets into trouble again.
    /// </summary>
    private static void Speak(Ship ship)
    {
        ref float before = ref _healthBefore(ship.Sub);
        float now = ship.Hull.GetHealthFraction();
        HullWarning warning = ship.Doomed ? HullWarning.None : HullRules.Warning(before, now);
        before = now;
        if (warning != HullWarning.None)
        {
            // Only heard by players aboard. The game sees to that.
            ship.Sub.voiceNotificationManager.PlayVoiceNotification(
                warning == HullWarning.Critical ? ship.Sub.hullCriticalNotification : ship.Sub.hullLowNotification);
        }
    }

    private static void ShareHealth(Ship ship, float now)
    {
        bool engineOn = ship.Engine.motorMode.engineOn;
        if (engineOn != ship.EngineOn)
        {
            ship.EngineOn = engineOn;
            ship.EngineChangedAt = now;
        }
        if (!ship.Health.Due(ship.Hull.health, ship.Hull.maxHealth, now))
        {
            return;
        }
        if (!NitroxBridge.IsShipOurs(ship.Id))
        {
            ship.Health.Done(now); // It came from the others.
            return;
        }
        // The same message says whether the engine runs. While it starts, that is true here and not yet true for the
        // others, and they would press the start button again.
        if (now - ship.EngineChangedAt >= EngineSettleTime && (engineOn || !_engineStarting(ship.Engine)))
        {
            NitroxBridge.ShareShip(ship.Id);
            ship.Health.Done(now);
        }
    }

    // ---------- The last seconds ----------

    private static void WatchForTheEnd(Ship ship, float now, bool someoneNew)
    {
        if (!ship.Doomed)
        {
            if (ship.Sub.IsInvoking(EndOfShip))
            {
                Doom(ship, SecondsToLeave, ours: true);
                TellAbandonShip(ship);
            }
            else if (!(ship.Hull.health > 0f) && NitroxBridge.IsShipOurs(ship.Id))
            {
                StartCountdown(ship);
            }
            return;
        }
        if (ship.OursToTell && someoneNew && now < ship.EndsAt)
        {
            TellAbandonShip(ship);
        }
        if (!ship.LastCallDone && now >= ship.EndsAt - LastCallAt)
        {
            ship.LastCallDone = true;
            if (IsAboard(ship) && now < ship.EndsAt)
            {
                Say(HullRules.LastCall(HullRules.SecondsLeft(ship.EndsAt, now)));
            }
        }
        if (now > ship.EndsAt + Grace)
        {
            // The game that counted down is gone, because that player left or dropped out.
            ship.Doomed = false;
            ship.Sub.subWarning = false;
            RefreshAlarm(ship);
            Say("The Cyclops did not explode after all. Weld it before the next hit.");
        }
    }

    /// <summary>
    /// One hit that takes a ship from above a quarter of its health to nothing only makes the game say "hull low". It
    /// would then stay at zero for good, neither lost nor to be saved. So what the game skipped is done here.
    /// </summary>
    private static void StartCountdown(Ship ship)
    {
        ship.Sub.Invoke("PowerDownCyclops", SecondsToLeave - 5);
        ship.Sub.Invoke(EndOfShip, SecondsToLeave);
        SayAbandonShip(ship);
        Doom(ship, SecondsToLeave, ours: true);
        TellAbandonShip(ship);
    }

    private static void SayAbandonShip(Ship ship)
    {
        VoiceNotificationManager voice = ship.Sub.voiceNotificationManager;
        voice.ClearQueue();
        voice.PlayVoiceNotification(ship.Sub.abandonShipNotification, addToQueue: false, forcePlay: true);
    }

    private static void Doom(Ship ship, int seconds, bool ours)
    {
        ship.Doomed = true;
        ship.OursToTell = ours;
        ship.LastCallDone = seconds <= LastCallAt;
        ship.EndsAt = Time.time + seconds;
        ship.AlarmStarted = false;
        Say(HullRules.AbandonNote(seconds, IsAboard(ship)));
    }

    private static void TellAbandonShip(Ship ship) =>
        PeerEvents.Send(PeerEvents.AbandonShip, (byte)HullRules.SecondsLeft(ship.EndsAt, Time.time), ship.Sub.transform.position,
            Quaternion.identity);

    private static void AbandonShip_Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        Ship ship = Nearest(position);
        if (ship == null || ship.Doomed || ship.Sub.subDestroyed || data == 0)
        {
            return;
        }
        Doom(ship, Math.Min((int)data, SecondsToLeave), ours: false);
        SayAbandonShip(ship);
    }

    /// <summary>The ship at that place. There can be more than one, and a moving one is a little further on by now.</summary>
    private static Ship Nearest(Vector3 position)
    {
        Ship best = null;
        float least = Reach * Reach;
        foreach (Ship ship in Ships)
        {
            float distance = ship.Sub ? (ship.Sub.transform.position - position).sqrMagnitude : float.MaxValue;
            if (distance < least)
            {
                best = ship;
                least = distance;
            }
        }
        return best;
    }

    /// <summary>Nitrox doesn't save a wreck, so whatever is still in it is gone after the next start of the server.</summary>
    private static void NoteWreck(Ship ship, float now)
    {
        if (ship.WreckNoted)
        {
            return;
        }
        if (ship.WreckNoteAt <= 0f)
        {
            ship.WreckNoteAt = now + WreckNoteDelay;
        }
        else if (now >= ship.WreckNoteAt && Player.main.IsAlive())
        {
            ship.WreckNoted = true;
            // The server keeps its last ten saves, one every two minutes. After that the ship can't be brought back.
            Plugin.Log.LogWarning($"The Cyclops was lost at about {DateTime.Now.AddSeconds(-WreckNoteDelay):HH:mm}. To get it back, stop "
                                  + "the server within 20 minutes and restore a backup from before that time.");
            GameMessages.Show("The Cyclops is a wreck. Empty its lockers soon: what is left in them is lost when the server restarts.");
        }
    }

    // ---------- Holes ----------

    /// <summary>
    /// The health of a hole is how far it is welded: 1 when it is torn, 35 when it is closed. But the fist of a Prawn Suit
    /// or an explosion can take that 1 as well, and the game doesn't mend what is dead, so the hole stayed open for good.
    ///
    /// Nitrox made it worse. It looks for the ten holes by their name, which is the same for all of them, so the first
    /// hole of every ship has a number. When that one died, Nitrox took it away in the games of all friends, and those
    /// failed at every damage to the ship from then on. So no hole can be hurt here, and none keeps a number, which also
    /// holds when a friend without HundoBuddy hits it.
    /// </summary>
    private static void GuardHoles(Ship ship)
    {
        foreach (CyclopsDamagePoint hole in ship.Damage.damagePoints)
        {
            if (!hole || !hole.liveMixin)
            {
                continue;
            }
            hole.liveMixin.invincible = true;
            if (hole.liveMixin.health <= 0f)
            {
                hole.RestoreHealth();
            }
            NitroxBridge.DropSharedId(hole.gameObject);
        }
    }

    private static int HolesIn(Ship ship)
    {
        int holes = 0;
        for (int i = 0; i < ship.Places.Length; i++)
        {
            CyclopsDamagePoint hole = ship.Damage.damagePoints[i];
            if (hole && hole.gameObject.activeSelf)
            {
                holes |= 1 << i;
            }
        }
        return holes;
    }

    private static void TellAboutLeaks(Ship ship, float now)
    {
        if (!_leakNotes.Value || !IsAboard(ship))
        {
            ship.WatchingLeaks = false;
            return;
        }
        int holes = HolesIn(ship);
        if (!ship.WatchingLeaks)
        {
            ship.WatchingLeaks = true;
            ship.Leaks.Start(holes); // You just came aboard. These were there before.
        }
        int tell = ship.Leaks.Update(holes, now);
        if (tell != 0)
        {
            GameMessages.Show(HullRules.LeakNote(tell, ship.Places, explain: !_explained));
            _explained = true;
        }
    }

    /// <summary>Tells a player who has just joined about holes, fires and open doors. The others know all this already.</summary>
    private static void CatchUp(Ship ship)
    {
        if (NitroxBridge.IsShipOurs(ship.Id))
        {
            ShipFires.ForgetFiresThatAreOut(ship.Damage.subFire);
            if (HolesIn(ship) != 0 || ship.Damage.subFire.GetFireCount() > 0)
            {
                NitroxBridge.ShareHoles(ship.Sub);
            }
        }
        for (int i = 0; i < ship.Doors.Length; i++)
        {
            Openable door = ship.Doors[i];
            if (door && door.isOpen != ship.DoorsAtFirst[i] && NitroxBridge.SharedId(door.gameObject) is object id)
            {
                NitroxBridge.ShareDoor(id, door.isOpen, DoorTime);
            }
        }
    }

    // ---------- Small things ----------

    private static bool IsAboard(Ship ship) => Player.main && Player.main.currentSub == ship.Sub;

    /// <summary>Goes before other notes, because the seconds in it would be wrong later.</summary>
    private static void Say(string note)
    {
        if (Plugin.ShowMessages.Value)
        {
            GameMessages.ShowUrgent(note);
        }
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("hull", $"Something went wrong with the Cyclops's hull. That part stops if it keeps happening. {e}");
    }

    /// <summary>Called when a multiplayer session ends, before the next Tick.</summary>
    public static void Reset()
    {
        Ships.Clear();
        _nextCheck = _joinerAt = 0f;
        _someoneNew = _explained = false;
    }
}
