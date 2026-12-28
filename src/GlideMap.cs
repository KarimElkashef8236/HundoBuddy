using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HundoBuddy;

/// <summary>
/// The Seaglide's map and torch, both on one button in VR, and a map that can be read in a headset.
///
/// The game has one switch for "you want the map" and "the map can be shown here". It turns that off above water, aboard
/// and without a battery, so your choice was lost each time. Every Seaglide in the world also reads your buttons, whoever
/// holds it. And SubmersedVR has two of the game's buttons on A: "take" and the map, so every pickup switched the map.
///
/// Here the wish is kept apart from whether it is possible, and only the Seaglide in your own hand listens. In VR the
/// trigger drives it (see GlideThrottle), so a short press of A is the torch and holding A is the map. A press on something
/// you point at takes that and does nothing here: ButtonReferee has settled it before.
///
/// The torch is in GlideTorch, the map for VR in GlideMapView, GlideMapGround, GlideMapMarks and GlideMapLabels, and the
/// lamps for the battery in GlideGauge. On a monitor the map stays the game's own. It only keeps its ground for a minute
/// after you put the Seaglide away, puts new pieces in the right place at once, and costs nothing while it is off.
/// </summary>
internal static class GlideMap
{
    private const string ButtonsText = "Right trigger: go, A: light, hold A: map";
    private const int MaxFailures = 5;
    private const float KeepFor = 60f;      // Seconds the game's own ground stays after the map was last seen.
    private const float SaveAfter = 3f;     // Seconds, because writing the settings takes a moment.

    // Can be changed while the game runs, to try things out.
    private static float _housingSpeed = 5f;                 // As fast as the game's map fades. The game has 1.
    private static float _housingGlow = 0.35f;               // In VR, where the white housing looks like a lamp. 0 to 1.
    private static float _gameMapFades = 1.2f;               // Seconds until the game's own map is gone from sight.

    private static readonly GlideButton Button = new();
    // Each on its own: if the map keeps failing, the game's own takes over, and the buttons still work.
    private static readonly Feature View = new("GlideMapView", ShowView, GlideMapView.GiveUp);
    private static readonly Feature Placing = new("GlideMapPlace", PlaceView, GlideMapView.GiveUp);
    private static readonly Feature Marks = new("GlideMapMarks", GlideMapMarks.Tick, GlideMapMarks.GiveUp);
    private static readonly Feature MarksPlacing = new("GlideMapMarksPlace", GlideMapMarks.Late, GlideMapMarks.GiveUp);
    private static readonly Feature Gauge = new("GlideGauge", () => GlideGauge.Tick(_held), GlideGauge.GiveUp);
    private static readonly Feature GaugePlacing = new("GlideGaugePlace", () => GlideGauge.Late(_held), GlideGauge.GiveUp);

    private static ConfigEntry<bool> _clearMap, _onMonitor, _inVr;

    private static Action<MiniWorld> _place; // MiniWorld.UpdatePosition()
    private static Pickupable _heldItem;
    private static Seaglide _held;
    private static VehicleInterface_MapController _map; // The part of it that has the map.
    private static MiniWorld _gameMap;
    private static float _gameMapUsed = -1000f, _lastUnderwater = -1000f, _saveAt;
    private static bool _wanted, _possible, _shown, _started;
    private static int _failures, _tickedAt = -100;

    /// <summary>
    /// In VR, A is read right after the game has found what you point at, and the torch doesn't read the trigger itself.
    /// Not when that isn't set up or keeps failing.
    /// </summary>
    public static bool ReadsHand => Hooks.SubmersedVr && Works && Hooks.IsInstalled("GUIHand.OnUpdate");

    /// <summary>Whether this is still running. If it isn't, everything has to be as in the game.</summary>
    private static bool Works => _failures <= MaxFailures && Time.frameCount - _tickedAt < 5;

    /// <summary>Whether your map is open. With the clear map, the game's own is off all the time.</summary>
    /// <param name="gameMap">The game's own in the Seaglide you hold.</param>
    public static bool IsOpen(MiniWorld gameMap) => GlideMapRules.IsOpen(Works, _shown, gameMap && gameMap.active);

    public static void Bind(ConfigFile config)
    {
        _clearMap = config.Bind("Seaglide", "ClearMap", true,
            "In VR, show the Seaglide's map as a steady, clear model of the sea floor with you, your friends, the Cyclops, vehicles "
            + "and beacons on it. Turn off for the game's own map.");
        _inVr = config.Bind("Seaglide", "MapInVr", false,
            "VR: whether the Seaglide's map is on. Holding A changes this, so you find the map as you left it.");
        _onMonitor = config.Bind("Seaglide", "MapOn", true,
            "Without VR: whether the Seaglide's map is on. The map button changes this, so you find the map as you left it.");
        GlideGauge.Bind(config);
    }

    public static void Register()
    {
        Hooks.Add(Hooks.Game, "VehicleInterface_MapController", "Update", typeof(GlideMap), prefix: nameof(MapUpdate_Prefix));
        Hooks.Add(Hooks.Game, "MiniWorld", "ClearAllChunks", typeof(GlideMap), prefix: nameof(ClearGround_Prefix));
        Hooks.Add(Hooks.Game, "MiniWorld", "GetOrMakeChunk", typeof(GlideMap), postfix: nameof(NewGround_Postfix));
        GlideTorch.Register();
        if (Hooks.SubmersedVr)
        {
            Hooks.Add(Hooks.Game, "GUIHand", "OnUpdate", typeof(GlideMap), postfix: nameof(HandUpdate_Postfix));
            Hooks.Add(Hooks.Game, "Seaglide", "GetCustomUseText", typeof(GlideMap), postfix: nameof(UseText_Postfix));
        }
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        _tickedAt = Time.frameCount;
        if (!_started)
        {
            _started = true;
            _wanted = Setting.Value;
            Setting.SettingChanged += (_, _) => _wanted = Setting.Value;
            _place = AccessMethod();
            if (Hooks.SubmersedVr)
            {
                // Your head, hands and what is in them each move at their own time in a frame. This is after all of them.
                ManagedUpdate.Subscribe(ManagedUpdate.Queue.PreCanvasFirst, Late);
            }
        }
        LookInHand();
        GlideTorch.Tick(_held);
        float now = Time.unscaledTime;
        Player player = Player.main;
        if (player && player.IsUnderwater())
        {
            _lastUnderwater = now;
        }
        _possible = _held && player && GlideMapRules.CanShow(_held.HasEnergy(),
            player.currentSub || player.currentEscapePod, now - _lastUnderwater);
        _shown = _possible && _wanted;
        if (_saveAt > 0f && now >= _saveAt)
        {
            Save();
        }
        if (Hooks.SubmersedVr)
        {
            View.Tick();
            Marks.Tick();
            Gauge.Tick();
        }
    }

    private static ConfigEntry<bool> Setting => Hooks.SubmersedVr ? _inVr : _onMonitor;

    private static Action<MiniWorld> AccessMethod()
    {
        MethodInfo method = AccessTools.DeclaredMethod(typeof(MiniWorld), "UpdatePosition", Type.EmptyTypes);
        return method == null ? null : (Action<MiniWorld>)Delegate.CreateDelegate(typeof(Action<MiniWorld>), method);
    }

    private static void LookInHand()
    {
        Pickupable item = Inventory.main ? Inventory.main.GetHeld() : null;
        if (ReferenceEquals(item, _heldItem) && (item || _held is null))
        {
            return;
        }
        _heldItem = item;
        _held = item ? item.GetComponent<Seaglide>() : null;
        _map = null; // It reports in by itself, in MapUpdate_Prefix.
        Button.Forget(); // Otherwise a press from before would switch the map as soon as you draw the Seaglide.
    }

    /// <summary>In VR, unless you want the game's own map or ours can't be shown.</summary>
    private static bool UsesClearMap => Hooks.SubmersedVr && _clearMap.Value && !GlideMapView.Broken;

    private static void ShowView()
    {
        bool on = _shown && UsesClearMap;
        if (!on)
        {
            GlideMapView.Closed();
        }
        GlideMapView.Tick(UsesClearMap ? _map : null, on);
    }

    private static void Late()
    {
        Placing.Tick();
        MarksPlacing.Tick();
        GaugePlacing.Tick();
    }

    private static void PlaceView()
    {
        GlideMapView.Late(_held);
        if (!UsesClearMap && _gameMap && _gameMap.isActiveAndEnabled && _gameMap.materialInstance)
        {
            // The game has levelled its map before the hand moved. Once more now, or it trembles.
            _place?.Invoke(_gameMap);
        }
    }

    // ---------- Buttons ----------

    /// <summary>GUIHand.OnUpdate() lets A take what you point at. Right after that it is clear what a press was for.</summary>
    internal static void HandUpdate_Postfix(GUIHand __instance)
    {
        if (!_held || !ReadsHand)
        {
            return;
        }
        try
        {
            Player player = __instance.player;
            bool free = player && player.IsFreeToInteract() && AvatarInputHandler.main && AvatarInputHandler.main.IsEnabled()
                        && !player.GetPDA().isInUse;
            // The game hears nothing of an A that takes, opens or presses something.
            switch (Button.Update(Time.unscaledTime, GameInput.GetButtonHeld(GameInput.Button.AltTool), free))
            {
                case GlideButton.Step.Short:
                    GlideTorch.Switch(_held);
                    break;
                case GlideButton.Step.Long when _possible:
                    Switch(!_wanted);
                    Haptics.Buzz(Haptics.Hand.Right, 0.06f, 60f, 0.4f);
                    break;
                case GlideButton.Step.Long when !_held.HasEnergy():
                    GlideThrottle.SayEmpty();
                    break;
                case GlideButton.Step.Long:
                    GlideThrottle.Refuse("glide-map", "The Seaglide's map only works under water.");
                    break;
            }
        }
        catch (Exception e)
        {
            Failed("reading its buttons", e);
        }
    }

    /// <summary>
    /// What A does something with, or null. The game also has a target when you point at a coral that only a knife can use,
    /// or at something that can't be picked up right now. Something A has just taken can't be picked up either, but still
    /// counts: that is what the press was for. It is told by being switched off, as everything in your bag is. What a
    /// friend holds stays switched on.
    /// </summary>
    internal static IHandTarget PointedAt(GUIHand hand)
    {
        GameObject target = hand.GetActiveTarget();
        IHandTarget use = target ? target.GetComponent<IHandTarget>() : null;
        return use is Pickupable item && !GlideMapRules.IsForA(item.isPickupable, !item.gameObject.activeSelf) ? null : use;
    }

    /// <summary>
    /// Whether the laser is on a button of a screen. A and the trigger press that as well, at the end of the frame. This
    /// goes by the same rules as FPSInputModule.ProcessMousePress(...).
    /// </summary>
    internal static bool PointsAtScreen() => PointsAtScreen(out _, out _);

    /// <param name="far">Metres to a screen that isn't a menu, so nothing has to be opened first. 0: it is one, or there is none.</param>
    /// <param name="part">What the laser is on.</param>
    internal static bool PointsAtScreen(out float far, out GameObject part)
    {
        far = 0f;
        part = null;
        FPSInputModule laser = FPSInputModule.current;
        if (!laser)
        {
            return false;
        }
        laser.GetPointerDataFromInputModule(out PointerEventData pointer); // What it returns only says whether that is new.
        part = pointer.pointerCurrentRaycast.gameObject;
        if (!part)
        {
            return false;
        }
        uGUI_InputGroup menu = part.GetComponentInParent<uGUI_InputGroup>();
        if (menu)
        {
            return menu.IsAcceptedToOpenWithButton(PointerEventData.InputButton.Left);
        }
        far = pointer.pointerCurrentRaycast.distance;
        return ExecuteEvents.GetEventHandler<IPointerDownHandler>(part) || ExecuteEvents.GetEventHandler<IPointerClickHandler>(part);
    }

    private static void Switch(bool on)
    {
        _wanted = on;
        _saveAt = Time.unscaledTime + SaveAfter;
    }

    private static void Save()
    {
        _saveAt = 0f;
        Setting.Value = _wanted;
    }

    // ---------- The game's own map ----------

    /// <summary>
    /// VehicleInterface_MapController.Update() runs for every Seaglide that is switched on, also for one on the sea floor
    /// and for the copy in a friend's hand. It reads the map button and switches the map, a glow, a dot and the light of
    /// the housing. This does the same, but only for the one in your hand, and at one speed for all of it.
    ///
    /// A friend's copy is left to GlideFriends, which also keeps the game's own code from running. Both prefixes always
    /// run, whatever the first one returns, so one has to step back, or they undo each other's work in every frame.
    /// </summary>
    internal static bool MapUpdate_Prefix(VehicleInterface_MapController __instance, MiniWorld ___miniWorld,
        Renderer ___seaglideIllumRenderer, MaterialPropertyBlock ___seaglideIllumPropertyBlock)
    {
        if (!___miniWorld || GlideFriends.ShowsMapOf(__instance.seaglide))
        {
            return true;
        }
        if (!Works)
        {
            Show(___miniWorld.gameObject, true); // The game expects it to be switched on, and only fades it.
            return true;
        }
        try
        {
            bool mine = _held && ReferenceEquals(__instance.seaglide, _held);
            if (mine)
            {
                _map = __instance;
                _gameMap = ___miniWorld;
                if (!ReadsHand && _possible && AvatarInputHandler.main.IsEnabled() && GameInput.GetButtonDown(GameInput.Button.AltTool))
                {
                    Switch(!_wanted);
                }
            }
            bool shown = mine && _shown, gameMap = shown && !UsesClearMap;
            ShowGameMap(___miniWorld, gameMap, mine && !UsesClearMap);
            Show(__instance.playerDot, gameMap);
            Show(__instance.lightVfx, gameMap);

            ___seaglideIllumRenderer.GetPropertyBlock(___seaglideIllumPropertyBlock, 1);
            Color glow = !shown ? Color.black : Hooks.SubmersedVr ? Color.white * _housingGlow : Color.white;
            ___seaglideIllumPropertyBlock.SetColor(ShaderPropertyID._GlowColor, Color.Lerp(
                ___seaglideIllumPropertyBlock.GetColor(ShaderPropertyID._GlowColor), glow, Time.deltaTime * _housingSpeed));
            ___seaglideIllumRenderer.SetPropertyBlock(___seaglideIllumPropertyBlock, 1);
            return false;
        }
        catch (Exception e)
        {
            Failed("switching its map", e);
            return true;
        }
    }

    /// <summary>
    /// Off, the game only fades its map to invisible, and goes on loading, moving and drawing it. So it is switched off
    /// completely once it has faded.
    /// </summary>
    private static void ShowGameMap(MiniWorld map, bool on, bool fades)
    {
        map.active = on;
        if (on)
        {
            _gameMapUsed = Time.unscaledTime;
        }
        bool drawn = on || (fades && Time.unscaledTime - _gameMapUsed < _gameMapFades);
        Show(map.gameObject, drawn);
    }

    private static void Show(GameObject thing, bool shown)
    {
        if (thing.activeSelf != shown)
        {
            thing.SetActive(shown);
        }
    }

    /// <summary>
    /// MiniWorld.ClearAllChunks() throws all ground away, as soon as the Seaglide is put away or its map is off. The next
    /// time it came back piece by piece. Now the ground of yours stays for a minute.
    /// </summary>
    internal static bool ClearGround_Prefix(MiniWorld __instance) =>
        !Works || !ReferenceEquals(__instance, _gameMap) || Time.unscaledTime - _gameMapUsed > KeepFor;

    /// <summary>MiniWorld.GetOrMakeChunk(...) shows a new piece of ground before it is put in its place.</summary>
    internal static void NewGround_Postfix(MiniWorld __instance)
    {
        try
        {
            if (ReferenceEquals(__instance, _gameMap) && Works)
            {
                _place?.Invoke(__instance);
            }
        }
        catch (Exception e)
        {
            Failed("placing its ground", e);
        }
    }

    /// <summary>Seaglide.GetCustomUseText() names the buttons, but in VR as they would be on a gamepad.</summary>
    internal static void UseText_Postfix(ref string __result)
    {
        if (ReadsHand)
        {
            __result = ButtonsText;
        }
    }

    private static void Failed(string what, Exception e)
    {
        Plugin.LogOnce("glide-map-" + what, $"Seaglide: {what} failed. It is left to the game if this keeps happening. {e}");
        _failures++;
    }

    /// <summary>The session has ended.</summary>
    public static void Reset()
    {
        if (_saveAt > 0f)
        {
            Save();
        }
        GlideMapMarks.Reset();
        GlideMapView.Reset();
        GlideGauge.Reset();
        GlideTorch.Reset();
        _heldItem = null;
        _held = null;
        _map = null;
        _gameMap = null;
        _possible = _shown = false;
        _gameMapUsed = _lastUnderwater = -1000f;
    }
}
