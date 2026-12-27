using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddy.Pool;

/// <summary>
/// Parts of models as one shape each, put together on other threads. They are only numbers and belong to no table, ship or
/// light, so they are kept for good: whoever takes a cue again must not wait for them. Pure.
/// </summary>
internal sealed class PoolMerges
{
    private readonly Func<string, Task<ModelFile>> _read;
    private readonly Dictionary<string, Task<PoolModel>> _all = new();
    private int _done;

    /// <param name="read">Gives the file of a model, once for all of its parts.</param>
    public PoolMerges(Func<string, Task<ModelFile>> read) => _read = read;

    /// <summary>How many have been finished. When it is another number than before, it is worth asking again.</summary>
    public int Done => Volatile.Read(ref _done);

    /// <summary>Begins when it is asked for the first time.</summary>
    /// <param name="wants">See PoolModel.Of.</param>
    /// <param name="word">What makes this choice of parts differ from another one.</param>
    public Task<PoolModel> Of(string model, string part, Predicate<string> wants, string word)
    {
        string name = model + "/" + part + word;
        if (!_all.TryGetValue(name, out Task<PoolModel> merge))
        {
            merge = _read(model).ContinueWith(file => PoolModel.Of(file.Result, part, wants), TaskScheduler.Default);
            merge.ContinueWith(_ => Interlocked.Increment(ref _done), TaskScheduler.Default);
            _all.Add(name, merge);
        }
        return merge;
    }

    /// <summary>Those that went wrong are begun anew when somebody asks for them again.</summary>
    public void ForgetFailed()
    {
        List<string> failed = null;
        foreach (KeyValuePair<string, Task<PoolModel>> merge in _all)
        {
            if (merge.Value.IsFaulted)
            {
                (failed ??= new List<string>()).Add(merge.Key);
            }
        }
        failed?.ForEach(name => _all.Remove(name));
    }
}

/// <summary>
/// The one place where the pool gets its models and materials from, so that nobody else has to know how the hall's light
/// works. A model that isn't there yet gives null and is asked for again; the game goes on with plain shapes until then.
/// </summary>
internal static class PoolArt
{
    /// <summary>The files: all tables with their lamps, the balls with their racks, cues with rests and chalk.</summary>
    internal const string Tables = "pooltables", Balls = "balls", Cues = "cues";

    /// <summary>When it is drawn. The room is 2972: what is thrown onto its floor or onto the cloth has to come after it.</summary>
    internal const int TableOrder = 2960, LooseOrder = 2966, MarkOrder = 2973;

    /// <summary>What the light of each of the Surroundings has behind its name.</summary>
    private static readonly string[] Endings = { "-dark", "-ship", "" };

    private const int Ship = (int)Surroundings.Cyclops;

    private static readonly HookGuard HallGuard = new("the hall's light on the pool table");
    private static readonly PoolMerges Merges = new(ModelStock.FileSoon);
    private static readonly Dictionary<string, Mesh> Shapes = new(); // One for each piece that was ever seen, kept like the pieces.
    private static readonly HashSet<string> Missing = new(); // Lights that aren't in this plugin.
    private static readonly List<KeyValuePair<HallLight, Material>> Looks = new();
    private static MaterialPropertyBlock _turned, _shaded;
    private static HallLight _light, _tableLight;
    private static int _place = -1;
    private static bool _isSnooker, _isFound;

    // ---------- Light ----------

    /// <summary>
    /// Turns the light with the ship. Once for each picture. True when it is another light than before: then everything
    /// has to be made anew.
    /// </summary>
    /// <param name="room">How the ship stands in the world.</param>
    /// <param name="isAboard">I only look on from the ship: its light, whatever the hall does.</param>
    public static bool Tick(Quaternion room, TablePlan table, bool isAboard)
    {
        int place = Ship;
        float level = 1f;
        if (!isAboard)
        {
            Ask(out place, out level);
        }
        bool isSnooker = table.Balls == BallSet.Snooker, isNew = false;
        if (place != _place || isSnooker != _isSnooker || !_isFound && ModelLooks.IsReady)
        {
            _place = place;
            _isSnooker = isSnooker;
            _isFound = ModelLooks.IsReady;
            HallLight light = _light, tableLight = _tableLight;
            Find(Endings[place]);
            isNew = !ReferenceEquals(light, _light) || !ReferenceEquals(tableLight, _tableLight);
        }
        Aim(_light, room, level);
        if (!ReferenceEquals(_light, _tableLight))
        {
            Aim(_tableLight, room, level);
        }
        return isNew;
    }

    // The hall is somebody else's. Whatever goes wrong there, the table keeps a light.
    private static void Ask(out int place, out float level)
    {
        place = 0;
        level = 1f;
        if (!HallGuard.On)
        {
            return;
        }
        try
        {
            place = (int)HallRoom.Around;
            level = HallRoom.Level;
        }
        catch (Exception e)
        {
            HallGuard.Failed(e);
        }
    }

    /// <summary>The light on what lies on the table and on the hands. Null while there is none.</summary>
    internal static HallLight Light => _light;

    /// <summary>Whether a lamp may hang over the table. The ship's ceiling is too low for it.</summary>
    public static bool HasLamp => _place != Ship;

    // The light that falls on a table is painted. For the snooker tables it was painted with a lamp of their own.
    private static void Find(string ending)
    {
        _light = _tableLight = null;
        if (!_isFound)
        {
            return;
        }
        _light = Of("pool" + ending) ?? Of("pool");
        _tableLight = !_isSnooker ? _light : Of("snooker" + ending) ?? Of("snooker") ?? _light;
    }

    private static HallLight Of(string name)
    {
        if (Missing.Contains(name))
        {
            return null;
        }
        try
        {
            return HallLight.Of(name);
        }
        catch (Exception)
        {
            Missing.Add(name); // Another one will do.
            return null;
        }
    }

    private static void Aim(HallLight light, Quaternion room, float level)
    {
        if (light != null)
        {
            light.Turn(room * Turned);
            light.Level = level;
        }
    }

    /// <summary>The models lie with the table's length along z.</summary>
    internal static readonly Quaternion Turned = new(0f, 0.70710678f, 0f, 0.70710678f);

    // ---------- Models ----------

    /// <summary>Loads the lights, the table and the balls in the background. When somebody comes near the wall, and
    /// again when he takes a cue.</summary>
    public static void Want(TableSize table)
    {
        ModelStock.Want(Tables);
        ModelStock.Want(Balls);
        ModelStock.Want(Cues);
        HallGlove.Want();
        HallDrone.Want();
        HallRoom.WantLights();
        if (TablePlan.Of(table).Balls == BallSet.Snooker)
        {
            HallLight.Want("snooker"); // The same lamps in all of the Surroundings, see Find.
        }
        foreach ((string model, string part, Predicate<string> wants, string word) in PiecesOf(table))
        {
            Merges.Of(model, part, wants, word);
        }
    }

    /// <summary>What PoolLook makes of the models for a table, so that all of it is there before the first break. Only the
    /// line of a game that has its own comes later.</summary>
    internal static IEnumerable<(string Model, string Part, Predicate<string> Wants, string Word)> PiecesOf(TableSize table)
    {
        TablePlan plan = TablePlan.Of(table);
        string key = KeyOf(table);
        yield return (Tables, key, IsBody, "");
        yield return (Tables, LampOf(table), null, "");
        yield return (Tables, key, node => IsMark(node, PoolGame.EightBall), LinesWord(PoolGame.EightBall));
        if (plan.HasPockets)
        {
            yield return (Tables, key, IsTray, TrayWord);
            yield return (Balls, RackOf(plan, PoolGame.EightBall), null, "");
            yield return (Balls, RackOf(plan, PoolGame.NineBall), null, "");
        }
        foreach (CueKind cue in Held)
        {
            yield return (Cues, CueOf(table, cue, false), null, "");
            yield return (Cues, CueOf(table, cue, true), null, "");
        }
        yield return (Cues, "RestCross", null, "");
        yield return (Cues, "RestSpider", null, "");
        yield return (Cues, "Chalk", null, "");
    }

    /// <summary>Something that was wanted has been put together since this was another number.</summary>
    internal static int Finished => Merges.Done;

    /// <summary>The name of a table in the file.</summary>
    internal static string KeyOf(TableSize table) => table switch
    {
        TableSize.Pool9 => "pool_9ft",
        TableSize.English7 => "english_7ft",
        TableSize.Snooker9 => "snooker_9ft",
        TableSize.Snooker12 => "snooker_12ft",
        TableSize.Carom10 => "carom_10ft",
        _ => "pool_8ft",
    };

    internal static string LampOf(TableSize table) => TablePlan.Of(table).Balls == BallSet.Snooker ? "LampLong" : "Lamp3";

    /// <summary>The cues that a hand can hold, in the order in which one goes from one to the next.</summary>
    internal static readonly CueKind[] Held = { CueKind.Usual, CueKind.Jump, CueKind.Break };

    internal static string CueOf(TableSize table, CueKind cue, bool isFriends) => (cue switch
    {
        CueKind.Jump => "CueJump",
        CueKind.Break => "CueBreak",
        _ => IsThin(TablePlan.Of(table), cue) ? "CueSnooker" : "CuePool",
    }) + (isFriends ? "Friend" : "");

    /// <summary>The ash cue for the small balls. The ones for breaks and jumps are those for pool on every table.</summary>
    internal static bool IsThin(TablePlan table, CueKind cue) =>
        table.Balls is BallSet.Snooker or BallSet.Blackball && cue is not (CueKind.Jump or CueKind.Break);

    /// <summary>How much longer than its model a cue is. For carom one plays with the cue for pool, but with a shorter one.</summary>
    internal static float CueStretch(TableSize table, CueKind cue)
    {
        TablePlan plan = TablePlan.Of(table);
        return (float)(plan.LengthOf(cue) / TablePlan.Of(IsThin(plan, cue) ? TableSize.Snooker12 : TableSize.Pool9).LengthOf(cue));
    }

    /// <summary>The wooden frame that a rack is set up in.</summary>
    internal static string RackOf(TablePlan table, PoolGame game) => game is PoolGame.NineBall ? "RackDiamond" : table.Balls switch
    {
        BallSet.Snooker => "RackSnooker",
        BallSet.Blackball => "RackEnglish",
        _ => "RackPool",
    };

    /// <summary>
    /// Lines and spots depend on the game, and the shadow on the floor is drawn after the floor. So neither is part of the
    /// table. The shelf for the potted balls stands by itself, too.
    /// </summary>
    internal static bool IsBody(string node) => !node.StartsWith("Marks_") && !node.StartsWith("Shade_") && !IsTray(node);

    /// <summary>The shelf at the foot where the potted balls lie. Carom has none.</summary>
    internal static bool IsTray(string node) => node.EndsWith("_Tray");

    /// <summary>What tells the shelf's pieces apart from the table's. See <see cref="MakeMerged"/>.</summary>
    internal const string TrayWord = "tray";

    /// <summary>What is painted on the cloth for a game.</summary>
    internal static bool IsMark(string node, PoolGame game) => node.StartsWith("Shade_")
        || node.StartsWith("Marks_") && (node.EndsWith("_common") || node.EndsWith(game == PoolGame.Straight ? "_14.1" : "_headstring"));

    /// <summary>What tells the lines of one game apart from those of the others. See <see cref="MakeMerged"/>.</summary>
    internal static string LinesWord(PoolGame game) => game == PoolGame.Straight ? "straight" : "lines";

    /// <summary>
    /// A part of a model and all that hangs on it, as one thing that is drawn with as few calls as it has looks, in the
    /// light of now. Null while it isn't there, or when there is no such part. When it was made before, it costs next to nothing.
    /// </summary>
    /// <param name="order">When it is drawn, see <see cref="TableOrder"/>.</param>
    /// <param name="word">What makes this choice of parts differ from another one.</param>
    public static GameObject MakeMerged(string model, string part, Transform parent, int order, Predicate<string> wants = null, string word = "")
    {
        HallLight light = model == Tables ? _tableLight : _light;
        Task<PoolModel> merge = Merges.Of(model, part, wants, word);
        if (light == null || merge.Status != TaskStatus.RanToCompletion || merge.Result == null)
        {
            return null;
        }
        PoolModel made = merge.Result;
        Material[] looks = ModelStock.LooksInHall(model, light, order, made.Looks);
        if (looks == null)
        {
            return null;
        }
        string name = model + "/" + part + word;
        if (!Shapes.TryGetValue(name, out Mesh shape) || !shape)
        {
            Shapes[name] = shape = made.ToMesh("HundoBuddy " + name);
        }
        var thing = new GameObject("HundoBuddyPool " + part);
        thing.transform.SetParent(parent, false);
        thing.AddComponent<MeshFilter>().sharedMesh = shape;
        var renderer = thing.AddComponent<MeshRenderer>();
        GlideMapGround.Plain(renderer, looks[0]);
        renderer.sharedMaterials = looks;
        return thing;
    }

    // ---------- Looks ----------

    /// <summary>The picture of all balls, in the light of now. Null while it isn't there.</summary>
    public static Material BallLook() => _light == null ? null : Keep(ModelStock.LookInHall(Balls, Balls, _light, LooseOrder));

    /// <summary>A look without pictures for a shape that is made in code. Null while there is no light.</summary>
    /// <param name="mirrors">0.04 plastic, 0.25 lacquer and balls.</param>
    /// <param name="gloss">0 chalk, 1 polished.</param>
    public static Material Plain(Color colour, float mirrors, float gloss, int order) =>
        _light == null ? null : Keep(_light.Plain(colour, mirrors, gloss, order, mirrors > 0.1f ? 0.55f : 0.2f));

    private static Material Keep(Material look)
    {
        if (look)
        {
            Looks.Add(new KeyValuePair<HallLight, Material>(_light, look));
        }
        return look;
    }

    // The lamps hang lower than the walls are far, so what they do changes with the place. Metres over the cloth.
    private static float _lampsAt = 1.0f, _picturedAt = 0.06f;

    /// <summary>
    /// A shiny thing mirrors the lamps from where it lies. Without this all balls have their glints at the same place, and
    /// they don't wander while one rolls. For each ball, in every picture.
    /// </summary>
    /// <param name="share">How much of the light gets there: less than 1 under the rail.</param>
    public static void Shine(Renderer ball, V3 at, float share = 1f)
    {
        if (_light == null)
        {
            return;
        }
        if (share < 1f)
        {
            _shaded ??= new MaterialPropertyBlock();
            _shaded.SetMatrix(HallLight.Turned, _light.TurnAt(FromMiddle(at), _lampsAt));
            _light.Dim(_shaded, share);
            ball.SetPropertyBlock(_shaded);
            return;
        }
        _turned ??= new MaterialPropertyBlock();
        _turned.SetMatrix(HallLight.Turned, _light.TurnAt(FromMiddle(at), _lampsAt));
        ball.SetPropertyBlock(_turned);
    }

    /// <summary>A place on the table in the axes of the models, from where the light was pictured.</summary>
    internal static Vector3 FromMiddle(V3 at) => new(-(float)at.y, (float)at.z - _picturedAt, (float)at.x);

    /// <summary>A look that was made here isn't used any more.</summary>
    public static void Forget(Material look)
    {
        int at = Looks.FindIndex(one => one.Value == look);
        if (at >= 0)
        {
            Looks[at].Key.Forget(look);
            Looks.RemoveAt(at);
        }
    }

    private static void ForgetLooks()
    {
        foreach (KeyValuePair<HallLight, Material> look in Looks)
        {
            if (look.Value)
            {
                look.Key.Forget(look.Value);
            }
        }
        Looks.Clear();
    }

    /// <summary>The table is put away. What was made of the models stays for the next one.</summary>
    public static void Clear()
    {
        ForgetLooks();
        Merges.ForgetFailed();
        _light = _tableLight = null;
        _place = -1;
        _isFound = false;
    }
}
