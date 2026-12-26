using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Light moods for the inside of the Cyclops, and high beams, the same for everyone.
///
/// Both are on the switches the ship already has: a short press does what it always did, holding it for half a second does
/// the new thing. The switch reacts to the press itself, before anyone can know how long it will be. So while the lights
/// are on, a press waits until you let go. With the lights off it works at once, as there is no mood to change.
///
/// Nitrox shares whether the lights are on. The mood and the high beams are sent by HundoBuddy, see LightMemory. Without
/// it, a friend just sees the ship's normal light.
/// </summary>
internal static class ShipLights
{
    private const float HoldFor = 0.5f, LookEvery = 1f, SaveAfter = 3f;
    private const int MaxFailures = 5;
    private const string BeamsOnHint = "Hold: high beams", BeamsOffHint = "Hold: normal beams";

    internal enum Hold { Waiting, Short, Long }

    private sealed class Ship
    {
        public SubRoot Root;
        public CyclopsLightingPanel Panel;
        public MoodPainter Painter;
        public HeadlightPair Headlights;
        public long Id;
    }

    private static readonly List<Ship> Ships = new();
    private static readonly LightMemory Memory = new();
    private static bool _loaded, _unsaved, _tellAll;
    private static float _nextLook, _saveAt;
    private static volatile string _saveProblem;
    private static int _failures, _lastTick = -10;

    // Another light for a moment, only in this game.
    private static SubRoot _shownIn;
    private static int _shownMood;
    private static float _shownUntil;

    // The switch you point at, and the press that waits.
    private static Component _pointedAt;
    private static Ship _pointedShip;
    private static int _pointedFrame = -10;
    private static Ship _held;
    private static Component _heldSwitch;
    private static bool _heldInside, _heldOwesPress;
    private static float _heldSince;

    private static string FilePath => Path.Combine(BepInEx.Paths.ConfigPath, "HundoBuddy-lights.json");

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "CyclopsLightingPanel", "Start", typeof(ShipLights), postfix: nameof(PanelStart_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlLightingButton", "OnHandHover", typeof(ShipLights), postfix: nameof(InsideHover_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlLightingButton", "OnHandClick", typeof(ShipLights), prefix: nameof(InsideClick_Prefix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlFloodlightsButton", "OnHandHover", typeof(ShipLights), postfix: nameof(FloodHover_Postfix));
        Hooks.Add(Hooks.Game, "CyclopsLightingControlFloodlightsButton", "OnHandClick", typeof(ShipLights), prefix: nameof(FloodClick_Prefix));
        PeerEvents.Listen(PeerEvents.LightMood, Received);
        HandSync.PeerFound += () => _tellAll = true; // Only noted here: it is raised while a message is being read.
    }

    // ---------- The ships ----------

    // Postfix on CyclopsLightingPanel.Start, once for every Cyclops that appears.
    public static void PanelStart_Postfix(CyclopsLightingPanel __instance)
    {
        try
        {
            SubRoot root = __instance.cyclopsRoot;
            // Nitrox keeps an empty copy of the ship for its walking, which nobody ever sees.
            if (!root || !root.isCyclops || root.name == "VirtualCyclops")
            {
                return;
            }
            var ship = new Ship
            {
                Root = root, Panel = __instance, Painter = MoodPainter.For(root),
                Headlights = HeadlightPair.For(root, __instance.floodlightsHolder), Id = ShipId.Of(root),
            };
            if (ship.Painter == null || ship.Headlights == null)
            {
                Plugin.Log.LogWarning($"This Cyclops has other lights than HundoBuddy knows, so it has no {(ship.Painter == null ? "light moods" : "high beams")}.");
            }
            Ships.Add(ship);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Tick()
    {
        _lastTick = Time.frameCount;
        if (!_loaded)
        {
            _loaded = true;
            Load();
        }
        TickSwitch();
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + LookEvery;
            Look();
        }
        foreach (Ship ship in Ships)
        {
            if (!ship.Root)
            {
                continue; // Lost. Look() forgets it.
            }
            byte state = ship.Id != 0 ? Memory.State(ship.Id) : (byte)0;
            int mood = ShipLife.LightMoods.Value ? MoodLook.Known(LightMemory.Mood(state)) : 0;
            bool shown = Time.unscaledTime < _shownUntil && ReferenceEquals(ship.Root, _shownIn);
            ship.Painter?.Tick(shown ? _shownMood : mood, Time.deltaTime);
            ship.Headlights?.Tick(ShipLife.HighBeams.Value && LightMemory.Beams(state));
        }
        if (_unsaved && Time.unscaledTime >= _saveAt)
        {
            Save();
        }
        if (_saveProblem != null)
        {
            Plugin.LogOnce("lights-save", $"Couldn't write down which lights your Cyclops has, so they are forgotten when you quit. {_saveProblem}");
            _saveProblem = null;
        }
    }

    /// <summary>The mood the players chose for this ship.</summary>
    public static int MoodIn(SubRoot ship) => ShipLife.LightMoods.Value ? MoodLook.Known(LightMemory.Mood(Memory.State(ShipId.Of(ship)))) : 0;

    /// <summary>Shows another mood for a while. Nobody is told, nothing is remembered, and after that the chosen one is back.</summary>
    public static void ShowFor(SubRoot ship, int mood, float seconds)
    {
        _shownIn = ship;
        _shownMood = mood;
        _shownUntil = Time.unscaledTime + seconds;
    }

    public static void Reset()
    {
        _held = null;
        _shownIn = null;
        _pointedAt = null;
        _pointedShip = null;
        _tellAll = false;
        if (_unsaved)
        {
            Save();
        }
        foreach (Ship ship in Ships)
        {
            if (ship.Root)
            {
                ship.Painter?.Restore();
                ship.Headlights?.Restore();
            }
        }
    }

    private static void Look()
    {
        for (int i = Ships.Count - 1; i >= 0; i--)
        {
            if (!Ships[i].Root || !Ships[i].Panel)
            {
                Ships.RemoveAt(i);
                continue;
            }
            Ships[i].Id = ShipId.Of(Ships[i].Root); // Nitrox can give a ship its id after it appeared.
        }
        if (_tellAll && HandSync.AnyPeer)
        {
            _tellAll = false;
            foreach (Ship ship in Ships)
            {
                Tell(ship.Id);
            }
        }
    }

    // ---------- Sharing and remembering ----------

    private static void Tell(long id)
    {
        int since = Memory.Since(id);
        if (id != 0 && since > 0)
        {
            PeerEvents.Send(PeerEvents.LightMood, Memory.State(id), ShipId.Pack(id, since), Quaternion.identity);
        }
    }

    // A ship that isn't here yet is remembered all the same, and gets its lights when it appears.
    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (ShipId.Unpack(position, out long id, out int since) && Memory.Hear(id, data, since))
        {
            SaveSoon();
        }
    }

    private static void Change(Ship ship, byte state)
    {
        double now = NitroxBridge.SharedTime(out double shared) ? shared : DayNightCycle.main ? DayNightCycle.main.timePassedAsFloat : 0;
        Memory.Change(ship.Id, state, (int)Math.Max(1, Math.Min(now, ShipId.Limit - 1)));
        Tell(ship.Id);
        SaveSoon();
        FMODUWE.PlayOneShot(ship.Panel.vn_lightsOn, ship.Panel.transform.position);
        Haptics.Buzz(Haptics.Hand.Both, 0.06f, 120f, 0.3f);
    }

    private static void SaveSoon()
    {
        _unsaved = true;
        _saveAt = Time.unscaledTime + SaveAfter;
    }

    private static void Load()
    {
        try
        {
            Memory.Load(FilePath);
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"Couldn't read which lights your Cyclops had. They start as normal. {e.Message}");
        }
    }

    // On another thread: writing a file can take longer than a frame may in VR.
    private static void Save()
    {
        _unsaved = false;
        string text = Memory.ToText(), path = FilePath;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                LightMemory.Write(path, text);
            }
            catch (Exception e)
            {
                _saveProblem = e.Message;
            }
        });
    }

    // ---------- The switches ----------

    // OnHandHover(GUIHand) runs every frame while you point at the switch, OnHandClick(GUIHand) once when you press it.
    public static void InsideHover_Postfix(Component __instance) => Hovering(__instance, true);

    public static void FloodHover_Postfix(Component __instance) => Hovering(__instance, false);

    public static bool InsideClick_Prefix(Component __instance) => Pressed(__instance, true);

    public static bool FloodClick_Prefix(Component __instance) => Pressed(__instance, false);

    private static void Hovering(Component button, bool inside)
    {
        if (_failures > MaxFailures)
        {
            return;
        }
        try
        {
            if (_pointedAt != button)
            {
                _pointedAt = button;
                _pointedShip = ShipOf(button);
            }
            _pointedFrame = Time.frameCount;
            string hint = CanHold(_pointedShip, inside) ? HintFor(Memory.State(_pointedShip.Id), inside, IsOn(_pointedShip, inside)) : null;
            if (hint != null)
            {
                HandReticle.main.SetText(HandReticle.TextType.HandSubscript, hint, false);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>What holding the switch would do, or null when it does no more than a short press.</summary>
    internal static string HintFor(byte state, bool inside, bool on)
    {
        if (inside)
        {
            return on ? MoodLook.All[MoodLook.Next(LightMemory.Mood(state))].Hint : null;
        }
        return !LightMemory.Beams(state) ? BeamsOnHint : on ? BeamsOffHint : null;
    }

    /// <summary>Returns whether the switch should do its usual thing right now.</summary>
    private static bool Pressed(Component button, bool inside)
    {
        if (_failures > MaxFailures)
        {
            return true;
        }
        try
        {
            FinishShort(); // A press that is still waiting comes first.
            Ship ship = ShipOf(button);
            if (!CanHold(ship, inside))
            {
                return true;
            }
            bool on = IsOn(ship, inside);
            if (inside && !on)
            {
                return true;
            }
            _held = ship;
            _heldSwitch = button;
            _heldInside = inside;
            _heldOwesPress = on;
            _heldSince = Time.unscaledTime;
            return !on;
        }
        catch (Exception e)
        {
            _held = null;
            Failed(e);
            return true;
        }
    }

    private static void TickSwitch()
    {
        if (_held == null)
        {
            return;
        }
        if (!_held.Root || !_held.Panel || ShipLife.Aboard() != _held.Root)
        {
            _held = null;
            return;
        }
        bool pointing = _pointedAt == _heldSwitch && Time.frameCount - _pointedFrame <= 2;
        switch (Judge(GameInput.GetButtonHeld(GameInput.Button.LeftHand), pointing, Time.unscaledTime - _heldSince))
        {
            case Hold.Short:
                FinishShort();
                break;
            case Hold.Long:
                FinishLong();
                break;
        }
    }

    internal static Hold Judge(bool held, bool pointing, float seconds) =>
        !held || !pointing ? Hold.Short : seconds < HoldFor ? Hold.Waiting : Hold.Long;

    // Goes through the ship's own methods, so Nitrox tells the others as always.
    private static void FinishShort()
    {
        Ship ship = _held;
        _held = null;
        if (ship == null || !_heldOwesPress || !ship.Panel)
        {
            return;
        }
        if (_heldInside)
        {
            ship.Panel.ToggleInternalLighting();
        }
        else
        {
            ship.Panel.ToggleFloodlights();
        }
    }

    private static void FinishLong()
    {
        Ship ship = _held;
        _held = null;
        // Your friend can have turned them off meanwhile, or the power is gone.
        if (!CanHold(ship, _heldInside) || !IsOn(ship, _heldInside))
        {
            return;
        }
        byte state = Memory.State(ship.Id);
        int mood = LightMemory.Mood(state);
        bool beams = LightMemory.Beams(state);
        if (_heldInside)
        {
            Change(ship, LightMemory.Pack(MoodLook.Next(mood), beams));
        }
        else if (_heldOwesPress || !beams)
        {
            Change(ship, LightMemory.Pack(mood, _heldOwesPress ? !beams : true));
        }
    }

    private static Ship ShipOf(Component button)
    {
        var panel = button.GetComponentInParent<CyclopsLightingPanel>();
        foreach (Ship ship in Ships)
        {
            if (panel && ship.Panel == panel)
            {
                return ship;
            }
        }
        return null;
    }

    private static bool IsOn(Ship ship, bool inside) => inside ? ship.Panel.lightingOn : ship.Panel.floodlightsOn;

    /// <summary>
    /// Whether holding this switch does anything now. Not without power and in silent running, when the switch does
    /// nothing either, and not when this part of HundoBuddy has turned itself off: a press would wait for ever.
    /// </summary>
    private static bool CanHold(Ship ship, bool inside)
    {
        if (ship == null || ship.Id == 0 || !ship.Root || !ship.Panel || Time.frameCount - _lastTick > 2)
        {
            return false;
        }
        bool wanted = inside ? ShipLife.LightMoods.Value && ship.Painter != null : ShipLife.HighBeams.Value && ship.Headlights != null;
        return wanted && !ship.Root.silentRunning && ship.Root.powerRelay && ship.Root.powerRelay.GetPowerStatus() != PowerSystem.Status.Offline;
    }

    private static void Failed(Exception e)
    {
        _failures++;
        Plugin.LogOnce("ship-lights", $"The Cyclops's light switches did only their usual thing: {e}");
    }
}
