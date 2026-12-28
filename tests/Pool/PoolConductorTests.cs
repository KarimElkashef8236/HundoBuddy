using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;

namespace HundoBuddyTests.Pool;

/// <summary>
/// PoolTable itself can't run without the game. But its settings can be looked at, and the order in which it does things,
/// where another order would leave somebody without hands or with a ball that jumps.
/// </summary>
internal static class PoolConductorTests
{
    public static void Run()
    {
        Settings();
        Guide();
        OldFriend();
        Order();
        Ways();
    }

    private static void Check(string name, bool isRight, string detail = "") => Program.Check("pool, conductor: " + name, isRight, detail);

    /// <summary>Every setting is in the table of docs/SETTINGS.md, with the value that it begins with, and fits on the options page.</summary>
    private static void Settings()
    {
        string path = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N") + ".cfg");
        try
        {
            var config = new ConfigFile(path, false);
            PoolTable.Bind(config);
            var wrong = new List<string>();
            string[] settings = TableTennisTests.Data("SETTINGS.md").Split('\n');
            foreach (ConfigDefinition key in config.Keys)
            {
                ConfigEntryBase entry = config[key];
                string value = entry.DefaultValue is bool on ? on ? "true" : "false" : Convert.ToString(entry.DefaultValue, System.Globalization.CultureInfo.InvariantCulture);
                string row = $"| `{key.Section}.{key.Key}` | `{value}` | ";
                if (settings.Count(line => line.StartsWith(row, StringComparison.Ordinal)) != 1)
                {
                    wrong.Add(row);
                }
            }
            int rows = settings.Count(line => line.StartsWith("| `Pool.", StringComparison.Ordinal));
            Check("every setting is in docs/SETTINGS.md as it is", wrong.Count == 0 && config.Count == 15 && rows == config.Count, $"{config.Count} settings, {rows} rows {string.Join(", ", wrong)}");
            var titles = (KeyValuePair<string, string>[])typeof(OptionsPage).GetField("Titles", WiringTests.Any).GetValue(null);
            string[] vague = config.Keys.Where(key => config.Keys.Any(other => other.Key != key.Key && other.Section == PoolTable.Section
                && config[key].Description.Description.Contains(other.Key))).Select(key => key.Key).ToArray();
            Check("each of them can be understood without another one", vague.Length == 0, string.Join(", ", vague));
            Check("they are all on a page of the options", titles.Any(one => one.Key == PoolTable.Section) && config.Keys.All(key => OptionsPage.CanShow(config[key])));
        }
        finally
        {
            typeof(PoolTable).GetFields(WiringTests.Any).Where(field => typeof(ConfigEntryBase).IsAssignableFrom(field.FieldType)).ToList().ForEach(field => field.SetValue(null, null));
            File.Delete(path);
        }
    }

    /// <summary>
    /// What is said about a friend with whom there is no pool. 0.8.0 says the same about somebody with this version, by the
    /// same line of code, because his messages have another version.
    /// </summary>
    private static void OldFriend()
    {
        var talk = (PoolTalk)typeof(PoolTable).GetProperty("Talk", WiringTests.Any).GetValue(null);
        string Why(ushort id, ModVersion mod, byte version)
        {
            PeerCheck.Heard(id, mod, true);
            talk.Hear(id, new PoolTableMessage { Word = version == PoolCodec.Version ? PoolTableWord.Gone : PoolTableWord.Hello, Version = version }, true, 100);
            string why = (string)WiringTests.Of(typeof(PoolTable), "WhyNoPool").Invoke(null, new object[] { id });
            PeerCheck.Forget(id);
            talk.Keep(new List<ushort>());
            return why;
        }
        const string Needs = "Your friend needs the newest HundoBuddy for pool";
        string old = Why(41, new ModVersion(0, 8, 0), 1), silent = Why(42, new ModVersion(0, 7, 0), PoolCodec.Version), newer = Why(43, new ModVersion(0, 9, 1), 3),
            off = Why(44, new ModVersion(0, 9, 0), PoolCodec.Version);
        Check("a friend with 0.8.0 needs the newest HundoBuddy, one who has it has the table switched off", old == Needs && silent == Needs && newer == Needs
            && off == "Your friend has the pool table switched off", $"{old}, {off}");
    }

    /// <summary>What GUIDE.md puts in quotation marks about pool is on a button, word for word.</summary>
    private static void Guide()
    {
        string guide = TableTennisTests.Data("GUIDE.md");
        int start = guide.IndexOf("\n## Pool", StringComparison.Ordinal);
        string about = guide.Substring(start, guide.IndexOf("\n## ", start + 5, StringComparison.Ordinal) - start);
        var words = Enum.GetValues(typeof(PoolButton)).Cast<PoolButton>().Select(button => PoolPages.Button((PanelButton)button))
            .Concat(Enum.GetValues(typeof(PanelButton)).Cast<PanelButton>().Select(button => PoolPages.Button(button) ?? TennisWords.Button(button))).ToList();
        var quoted = Regex.Matches(about, "\"([^\"]+)\"").Cast<Match>().Select(match => match.Groups[1].Value).Where(text => text is not ("cue hand" or "bridge hand" or "Watch" or "Play me")).ToList();
        Check("the guide calls every button by its name", quoted.Count > 25 && quoted.All(words.Contains), string.Join(", ", quoted.Where(text => !words.Contains(text))));
        // Two buttons that are on no page but "More". Whoever isn't told looks for them in vain.
        string more = "\"" + TennisWords.Button(PanelButton.NextPage) + "\"";
        string[] hidden = { PoolPages.Button((PanelButton)PoolButton.Safety), PoolPages.Button((PanelButton)PoolButton.WrongCall) };
        Check("the guide says where the buttons on the second page are", hidden.All(button => about.Split('\n').Count(row =>
            row.IndexOf(more, StringComparison.Ordinal) is int at && at >= 0 && row.IndexOf("\"" + button + "\"", StringComparison.Ordinal) > at) == 1));
    }

    private static List<string> Names(string method) => WiringTests.Calls(WiringTests.Of(typeof(PoolTable), method)).Select(one => one.Name).ToList();

    private static bool Follow(List<string> calls, params string[] wanted)
    {
        int at = -1;
        foreach (string one in wanted)
        {
            at = calls.FindIndex(at + 1, call => call == one);
            if (at < 0)
            {
                return false;
            }
        }
        return true;
    }

    private static void Order()
    {
        List<string> frame = Names("Frame");
        Check("a picture: first where I stand, then the hands, the match, the balls and the sounds",
            Follow(frame, "Move", "Read", "Step", "HoldBall", "Feel", "ExpectStrike", "Play", "Work", "Draw", "Listen", "Stream"), string.Join(" ", frame));
        List<string> play = Names("Play");
        Check("the ship is looked at before anything is shown", Follow(play, "Settle", "Look", "TellAlarm", "ShowHall", "Panel", "Board", "Tick"), string.Join(" ", play));
        List<string> onlooker = Names("LookOn");
        Check("somebody who looks on gets the same picture: the match, the balls, the cues, the friend's hands and the sounds",
            Follow(onlooker, "Play", "Work", "Balls", "OtherCue", "SecondCue", "Pose", "Listen", "Tick", "Show"), string.Join(" ", onlooker));
        Check("a wish for the other game is taken back before a yes to it can count", Follow(Names("CarryOut"), "TakeBackSwitch", "TryStep", "Hear")
            && Follow(Names("TakeBackSwitch"), "get_IsMySwitchOpen", "Answer"));
        List<string> news = WiringTests.Calls(typeof(PoolTable).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Single(one => one.Name == "Hear" && one.GetParameters().Length == 2)).Select(one => one.Name).ToList();
        Check("who was put into his friend goes to the other end, unless he aims, and his panel comes along",
            Follow(news, "get_IsPlanted", "StandAt", "MoveTo", "FetchPanel"), string.Join(" ", news));
        Check("whoever takes a cue isn't put where somebody stands", Follow(Names("TakeCue"), "PutRoot", "FreePlace", "set_Place", "StandAt", "Take", "Take"));
        Check("a body that is late doesn't count", Follow(Names("FreePlace"), "HasJustCome", "BodyOf", "EndAt", "FreePlace"), string.Join(" ", Names("FreePlace")));
        Check("the friend's hands only hold a cue that is drawn", Follow(Names("PoseFriend"), "get_Robot", "Pose", "ClearLine"));
        List<string> finish = WiringTests.Calls(WiringTests.Of(typeof(PoolLook), "Finish")).Select(one => one.Name).ToList();
        Check("his gloves come on when the arms of his body are posed, and before their shade is drawn", onlooker.Contains("NoteFriendsHands")
            && !onlooker.Contains("FriendsHands") && Follow(finish, "DrawNotedHands", "DrawEffects", "Send"), string.Join(" ", finish));
        List<string> register = Names("Register");
        Check("the wire is there before anybody is told of the pool", register.IndexOf("Register") == 0);
        var leave = WiringTests.Calls(WiringTests.Of(typeof(PoolTable), "Leave"));
        int away = leave.Count(one => one.Name == "Safely");
        Check("everything is put away by itself, so nothing that fails keeps the rest", away >= 7, $"{away} parts");
    }

    /// <summary>What the players asked for: the surroundings are one press away, on every page of both games.</summary>
    private static void Ways()
    {
        bool isBelow = WiringTests.Calls(WiringTests.Of(typeof(PoolTable), "ShowPage")).Any(one => one.DeclaringType == typeof(HallPanel) && one.Name == "ShowBelow");
        bool isPressed = WiringTests.Calls(WiringTests.Of(typeof(PoolTable), "Press")).Any(one => one.DeclaringType == typeof(HallRoom) && one.Name == "Next");
        Check("the surroundings are one press away on every page", isBelow && isPressed);
    }
}
