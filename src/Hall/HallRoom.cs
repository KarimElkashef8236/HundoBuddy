using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HundoBuddy.Art;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;
using UnityEngine.Rendering;

namespace HundoBuddy.Halls;

/// <summary>What you see around a game. Each player for himself: nothing of it is ever sent.</summary>
internal enum Surroundings : byte { DarkHall, Cyclops, GamesRoom }

/// <summary>
/// Which room stands around a game, in the axes of the ship. The dark hall of 5.96 x 4.25 m only fades in and out. When
/// it is full and nothing of the ship is drawn any more, the modelled room of 7.4 x 5.6 m takes its place while it is
/// still black, and its lamps go up. The way out is the same backwards, lamps first. The pool needs more space than the
/// table tennis, so its dark hall grows to the size of the modelled room in the same way, only without lamps.
///
/// Everything here hangs on the dark hall. So it goes with it, whatever way that is: a leak, a lost ship, a mistake.
/// </summary>
internal static class HallRoom
{
    /// <summary>The room's walls, floor and ceiling. The middle is that of both tables.</summary>
    internal const float Left = -3.75f, Right = 3.65f, Back = -4.23f, Front = 1.37f, Floor = -0.81f, Top = 2.09f;
    internal const float MiddleX = -0.05f, MiddleZ = -1.43f;

    private const string Section = "Games", Model = "gamesroom", Sea = "Sea", Tight = "This table is tight in the Cyclops.";
    private const int Order = 2972; // After the tables at 2960 and what lies on them, before flat shadows at 2973.
    private const float Along = 90f; // The model is as long as a table, and those stand along the ship's width.

    /// <summary>What a game needs of the ship's room, from the middle to both sides: across the ship, and along it. Metres.</summary>
    internal static readonly Vector2 ForTennis = new(2.70f, 1.00f), ForPool = new(2.70f, 1.55f);

    /// <summary>Seconds. In an alarm it is gone at once.</summary>
    internal static float LampsUp = 0.6f, LampsDown = 0.25f;

    /// <summary>Seconds in which the new room is still black, and how far its lamps have to be up before you play in it.</summary>
    internal static float DarkFor = 0.1f, LitFrom = 0.5f;

    /// <summary>The sea behind the panes: how far it moves to each side, and how fast at most. Metres, a second.</summary>
    internal static float SeaWay = 0.30f, SeaSpeed = 0.015f;

    private static readonly HookGuard Guard = new("the room around the game");
    private static readonly TennisMade Made = new();
    private static readonly RoomSteps Now = new();
    private static readonly Bounds Box = TennisRoom.Between(Left, Right, Back, Front);
    private static readonly string[] Words = { "Room: dark hall", "Room: Cyclops", "Room: games room" };

    private static ConfigEntry<Surroundings> _chosen;
    private static Surroundings? _instead;
    private static SubRoot _ship;
    private static HallKind _game;
    private static bool _isWanted, _isHallUp, _isTightSaid, _isLightAsked;
    private static float _fadeIn = 0.5f, _fadeOut = 0.3f;
    private static HallWalls _walls;
    private static TennisPiece _largeDark;
    private static ModelThing _room;
    private static Transform _place, _largeOn, _roomOn, _sea; // The first is what everything hangs on. It goes with the ship.
    private static Vector3 _seaAt;
    private static HallKind _roomFor, _lightFor;
    private static Surroundings _lightAround;
    private static HallLight _light, _roomLight;

    // ---------- What the player chooses ----------

    /// <summary>Binds the setting. Whoever had switched the old calm hall off sees his ship, as before.</summary>
    public static void Bind(ConfigFile config)
    {
        ConfigEntry<bool> old = config.Bind("TableTennis", "CalmHall", true, "Now a choice of three: Surroundings, under Games.");
        bool hadNoHall = !old.Value;
        config.Remove(old.Definition);
        _chosen = config.Bind(Section, "Surroundings", Surroundings.DarkHall,
            "What you see around you while you play table tennis or pool: a calm dark hall, your Cyclops (without what stands in the way of the game), or a games room at the sea floor. Only for you.");
        if (hadNoHall)
        {
            _chosen.Value = Surroundings.Cyclops;
        }
        config.Save(); // The old one is gone from the file, too, so it can't come back over a later choice.
    }

    public static Surroundings Chosen => _instead ?? _chosen?.Value ?? Surroundings.DarkHall;

    /// <summary>Whoever looks on is in the room of the one who plays. My own choice stays as it is, and counts again afterwards.</summary>
    /// <param name="his">Null: mine.</param>
    internal static void Follow(Surroundings? his)
    {
        if (his == _instead)
        {
            return;
        }
        _instead = his;
        if (Chosen == Surroundings.GamesRoom)
        {
            ModelStock.Want(Model);
        }
        WantLights();
    }

    /// <summary>For a button. It says what is chosen now, and pressing it goes on to the next one.</summary>
    public static string Word => Words[(int)Chosen];

    /// <summary>The next of the three, for the buttons on the panels and on the wall. May be called in the middle of a rally.</summary>
    public static void Next()
    {
        if (_chosen == null)
        {
            return;
        }
        ModelStock.Want(Model); // It takes a second or two, so begin before it is this one's turn.
        _chosen.Value = After(_chosen.Value, !ModelStock.HasFailed(Model) && Guard.On);
        WantLights();
    }

    internal static Surroundings After(Surroundings now, bool hasRoom) => now switch
    {
        Surroundings.DarkHall => Surroundings.Cyclops,
        Surroundings.Cyclops when hasRoom => Surroundings.GamesRoom,
        _ => Surroundings.DarkHall,
    };

    // ---------- What the games ask ----------

    /// <summary>Something larger than the dark hall of the tennis stands there: the modelled room, or the pool's own dark hall.</summary>
    public static bool IsShown => _walls > HallWalls.Dark;

    /// <summary>Which walls are drawn around the game. While the ship is still to be seen behind them it says so as well.</summary>
    public static HallWalls Walls => _walls;

    /// <summary>For the light of everything in it, 0 to 1.</summary>
    public static float Level => Now.Level;

    /// <summary>It is light enough to play. Always, except for the short while in which the lamps go up.</summary>
    public static bool IsLit => Now.Level >= LitFrom;

    /// <summary>Whose light the things of the game stand in at the moment.</summary>
    public static Surroundings Around => Now.Around;

    /// <summary>
    /// The light for the balls, the cue and the table. When it is another one than in the last picture, make their looks
    /// anew. Its level and its turn are looked after here. Null when there is none, and then the plain looks have to do.
    /// It is made when somebody asks for it.
    /// </summary>
    public static HallLight Light
    {
        get
        {
            if (!_isLightAsked || _lightAround != Around || _lightFor != _game)
            {
                _isLightAsked = true;
                _lightAround = Around;
                _lightFor = _game;
                _light = Find(LightFor(_game, Around));
                Turn(_light);
            }
            return _light;
        }
    }

    /// <summary>Has the lights read that a game may need next, on another thread. Early, or a picture is lost over it.</summary>
    public static void WantLights()
    {
        foreach (string name in LightsFor(Chosen))
        {
            HallLight.Want(name);
        }
    }

    /// <summary>
    /// Those of both games, because nobody knows which one is taken from the wall next. The ship's is for whoever stops while
    /// his friend plays on, and the games room only comes out of the dark hall. Its own are four times as large as the
    /// others, so they have to be chosen first.
    /// </summary>
    internal static IEnumerable<string> LightsFor(Surroundings chosen)
    {
        foreach (HallKind game in new[] { HallKind.Tennis, HallKind.Pool })
        {
            yield return LightFor(game, Surroundings.DarkHall);
            yield return LightFor(game, Surroundings.Cyclops);
            if (chosen == Surroundings.GamesRoom)
            {
                yield return LightFor(game, Surroundings.GamesRoom);
            }
        }
    }

    private static HallLight Find(string name)
    {
        try
        {
            return HallLight.Of(name);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("hall-light-" + name, $"The light {name} for the things in the hall can't be used. {e.Message}");
            return null;
        }
    }

    /// <summary>Which light a game is played in: a name for HallLight.Of.</summary>
    public static string LightFor(HallKind game, Surroundings around) => LightFor(game, around, HasLight);

    internal static string LightFor(HallKind game, Surroundings around, Predicate<string> isThere)
    {
        string usual = game == HallKind.Pool ? "pool" : "tennis";
        string own = around switch
        {
            Surroundings.DarkHall => usual + "-dark",
            Surroundings.Cyclops => usual + "-ship",
            _ => usual,
        };
        return isThere(own) ? own : usual;
    }

    private static bool HasLight(string name) => typeof(HallRoom).Assembly.GetManifestResourceInfo("HundoBuddy.light-" + name + ".hba") != null;

    /// <summary>Where a step of the stick, or a button that puts you somewhere, may take you now.</summary>
    internal static HallArea Free => IsShown ? HallArea.LargeRoom : HallArea.ShipsRoom;

    /// <summary>The table, where the players stand, and the boards at its ends. Nothing that is built there is drawn while you play.</summary>
    internal static Bounds Needs(HallKind game)
    {
        Vector2 half = game == HallKind.Pool ? ForPool : ForTennis;
        return TennisRoom.Between(MiddleX - half.x, MiddleX + half.x, MiddleZ - half.y, MiddleZ + half.y);
    }

    /// <summary>The nearest free place.</summary>
    internal static Vector2 Inside(Vector2 spot) => Free.Nearest(spot);

    /// <summary>
    /// Once in each game: a sentence for the panel when this table fills the ship's room. Null otherwise. Nobody is kept
    /// from playing on it.
    /// </summary>
    public static string TightWord(TableSize table)
    {
        if (_isTightSaid || Chosen != Surroundings.Cyclops || !HallArea.IsTight(table))
        {
            return null;
        }
        _isTightSaid = true;
        return Tight;
    }

    // ---------- Coming and going ----------

    /// <summary>The hall for a game: the dark one as ever, and the room that comes when it is full.</summary>
    public static void Build(SubRoot ship, HallKind game)
    {
        TennisHall.Build(ship);
        if (_ship != ship || _place != TennisHall.Place)
        {
            Forget(); // Also when the dark hall has been put away behind our back.
            Now.Start(Chosen);
        }
        _ship = ship;
        _place = TennisHall.Place;
        _game = game;
        _isTightSaid = false;
        WantLights();
        if (Chosen == Surroundings.GamesRoom)
        {
            ModelStock.Want(Model);
        }
    }

    /// <summary>In or out. With 0 seconds, or in an alarm, everything is gone in this picture.</summary>
    /// <param name="keeps">What stays in sight besides the hall and the players: the root of the game.</param>
    public static void Fade(bool isShown, float seconds, Transform keeps)
    {
        TennisHall.Keep(keeps);
        TennisHall.MakeWay(isShown ? Needs(_game) : null);
        _isWanted = isShown;
        if (isShown)
        {
            _fadeIn = seconds;
        }
        else
        {
            _fadeOut = seconds;
        }
        if (!isShown && seconds <= 0f)
        {
            Now.Drop();
            _isHallUp = false;
            Draw(HallWalls.None);
            TennisHall.Fade(false, 0f);
            return;
        }
        Step(0f);
    }

    /// <summary>Every frame, also while you only wait for the fade out.</summary>
    public static void Tick()
    {
        TennisHall.Tick();
        Step(Time.unscaledDeltaTime);
        if (_walls == HallWalls.GamesRoom && _sea && SeaSpeed > 0f && SeaWay > 0f)
        {
            // Back and forth instead of round and round: a picture that ends somewhere would show its edge.
            _sea.localPosition = _seaAt + new Vector3(0f, 0f, SeaWay * Mathf.Sin(Time.unscaledTime * SeaSpeed / SeaWay));
        }
    }

    private static void Turn(HallLight light)
    {
        if (light != null && _ship)
        {
            light.Turn(_ship.transform.rotation * StandSums.Turn(Along));
            light.Level = Level;
        }
    }

    private static void Step(float seconds)
    {
        bool hasModel = false, hasLarge = false;
        if (Guard.On && _ship && TennisHall.Place)
        {
            try
            {
                hasModel = Chosen == Surroundings.GamesRoom && MakeRoom();
                hasLarge = _game == HallKind.Pool && MakeLargeDark();
            }
            catch (Exception e)
            {
                Failed(e);
                hasModel = hasLarge = false;
            }
        }
        // The room that is on its way out has to be there until its lamps are down.
        hasModel |= _walls == HallWalls.GamesRoom && _room != null && _room.Root && Guard.On;
        hasLarge |= _walls == HallWalls.LargeDark && _largeDark != null && Guard.On;
        Now.Step(_isWanted, Chosen, _game == HallKind.Pool, TennisHall.HidesShip, !TennisHall.IsGone, hasModel, hasLarge, seconds);
        Draw(Now.Walls);
        if (Now.IsHallUp != _isHallUp)
        {
            _isHallUp = Now.IsHallUp;
            TennisHall.Fade(_isHallUp, _isHallUp ? _fadeIn : _fadeOut);
        }
        Turn(_light);
        if (!ReferenceEquals(_light, _roomLight))
        {
            Turn(_roomLight);
        }
    }

    /// <summary>All of it in one picture: the one room goes, the other one comes, and nothing of the ship is seen between them.</summary>
    private static void Draw(HallWalls walls)
    {
        bool wasLarge = IsShown;
        _walls = walls;
        if (wasLarge && !IsShown)
        {
            HallStand.ComeHome(); // Before the small walls stand around him, or the ship's.
        }
        if (_room != null && _room.Root)
        {
            Switch(_room.Root.gameObject, walls == HallWalls.GamesRoom);
        }
        _largeDark?.Show(walls == HallWalls.LargeDark);
        TennisHall.Replace(IsShown, Box);
    }

    private static void Switch(GameObject thing, bool isOn)
    {
        if (thing.activeSelf != isOn)
        {
            thing.SetActive(isOn);
        }
    }

    // ---------- Making them ----------

    /// <summary>The modelled room, dark and hidden at first. False while the model or its light isn't there, or never will be.</summary>
    private static bool MakeRoom()
    {
        if (_room != null && _room.Root && _roomOn == TennisHall.Place && _roomFor == _game)
        {
            return true;
        }
        if (!ModelStock.IsReady(Model))
        {
            return false;
        }
        string name = LightFor(_game, Surroundings.GamesRoom);
        if (!HallLight.IsRead(name))
        {
            return false;
        }
        HallLight light = HallLight.Of(name);
        ModelThing made = ModelStock.MakeInHall(Model, TennisHall.Place, light, Order);
        if (made == null)
        {
            return false;
        }
        _room?.Remove(); // The other game's. The new one takes its place in this picture.
        _room = made;
        _roomLight = light;
        Turn(light);
        _roomOn = TennisHall.Place;
        _roomFor = _game;
        _room.Root.localPosition = new Vector3(MiddleX, Floor, MiddleZ);
        _room.Root.localRotation = StandSums.Turn(Along);
        bool isTennis = _game != HallKind.Pool;
        Only("LampsOn", isTennis);
        Only("PanesOn", isTennis);
        Only("LampsOff", !isTennis);
        Only("PanesOff", !isTennis);
        _sea = _room.Find(Sea);
        _seaAt = _sea ? _sea.localPosition : Vector3.zero;
        _room.Root.gameObject.SetActive(_walls == HallWalls.GamesRoom);
        return true;
    }

    private static void Only(string part, bool isShown)
    {
        Transform found = _room.Find(part);
        if (found)
        {
            found.gameObject.SetActive(isShown);
        }
    }

    private static bool MakeLargeDark()
    {
        if (_largeDark != null && _largeOn == TennisHall.Place)
        {
            return true;
        }
        Made.Drop();
        _largeDark = null;
        Material look = Made.Plain(2990, hides: true);
        look.SetInt("_SrcBlend", (int)BlendMode.One); // It is never half there.
        look.SetInt("_DstBlend", (int)BlendMode.Zero);
        Mesh mesh = Made.Keep(TennisShapes.Hall(HallArea.LargeHall).ToMesh("HundoBuddyLargeHall"));
        _largeDark = new TennisPiece(Made, "LargeWalls", TennisHall.Place, mesh, look);
        _largeDark.Show(false);
        _largeOn = TennisHall.Place;
        return true;
    }

    private static void Failed(Exception e)
    {
        Guard.Failed(e);
        if (!Guard.On)
        {
            Plugin.Log.LogError("The rooms around the games are off until the game starts again. You play in the dark hall.");
        }
    }

    /// <summary>Everything gone and all of the ship visible again, in this very frame. Also when it was destroyed before.</summary>
    public static void Clear()
    {
        if (HallGames.IsSwitching)
        {
            return;
        }
        try
        {
            TennisHall.Clear();
        }
        finally
        {
            Forget();
        }
    }

    private static void Forget()
    {
        Now.Drop();
        _walls = HallWalls.None;
        _isWanted = _isHallUp = _isLightAsked = false;
        // Whoever looks at a game from the ship has the same light for its things.
        FullUp(_light);
        FullUp(_roomLight);
        try
        {
            if (_room != null && _room.Root)
            {
                _room.Root.gameObject.SetActive(false); // Unity only takes it away at the end of the frame.
                _room.Remove();
            }
            _largeDark?.Show(false);
            Made.Drop();
        }
        finally
        {
            _room = null;
            _largeDark = null;
            _place = _largeOn = _roomOn = _sea = null;
            _ship = null;
            _light = _roomLight = null;
        }
    }

    private static void FullUp(HallLight light)
    {
        if (light != null)
        {
            light.Level = 1f;
        }
    }
}
