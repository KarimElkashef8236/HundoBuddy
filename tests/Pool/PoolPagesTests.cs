using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests.Pool;

/// <summary>The panel at the pool table: there is always a way out, and never a button too many.</summary>
internal static class PoolPagesTests
{
    private static readonly PoolPage[] Every = (PoolPage[])Enum.GetValues(typeof(PoolPage));

    public static void Run()
    {
        List<PoolPageFacts> all = AllFacts().ToList();
        Shapes(all);
        WaysOut(all);
        Pages();
        Rooms(all);
        Cues(all);
        Tennis(all);
        Choices();
        Words();
        Sums(all);
    }

    private static PoolPageFacts Playing(PoolPhase phase = PoolPhase.Shot, PoolGame game = PoolGame.EightBall) => new()
    {
        HasSeenDanger = true, IsPlaying = true, IsMyTurn = true, HasLowerButtons = true,
            Now = new PoolSituation { Game = game, Phase = phase, Turn = Side.A, Winner = Side.A },
    };

    private static PoolPageFacts Alone => new() { HasSeenDanger = true, HasLowerButtons = true };

    /// <summary>Everything that can come together, also what never should.</summary>
    private static IEnumerable<PoolPageFacts> AllFacts()
    {
        var random = new System.Random(11);
        for (int i = 0; i < 20000; i++)
        {
            bool Is(double chance = 0.5) => random.NextDouble() < chance;
            var game = (PoolGame)random.Next(0, 8);
            yield return new PoolPageFacts
            {
                Now = new PoolSituation
                {
                    Game = game, Phase = (PoolPhase)random.Next(0, 6), Turn = Is() ? Side.A : Side.B, Winner = (Side)random.Next(0, 3),
                        Choices = (PoolChoice)random.Next(0, 64),
                    MayPushOut = Is(0.2),
                },
                Moment = (PoolMoment)random.Next(0, 4), Opened = Every[random.Next(Every.Length)], HasSeenDanger = Is(0.95),
                    IsPlaying = Is(0.8), IsMyTurn = Is(), HasFriend = Is(),
                DoesFriendOffer = Is(0.05), IsMyOfferOpen = Is(0.05), MayFix = Is(), IsPractice = Is(0.2), CanUndo = Is(), CanRedo = Is(),
                    HasShot = Is(), IsCut = Is(0.05),
                OpenWish = Is(0.1) ? (PoolWish)random.Next(0, 25) : PoolWish.None, IsMyWish = Is(), MaySwitch = Is(),
                    LastGame = (PoolGame)random.Next(0, 9), HasKept = Is(),
                Wanted = PoolRules.Usual(game), Offered = (PoolGame)random.Next(0, 9), OfferedHall = (HallKind)random.Next(0, 3),
                    AskedFix = (PoolFix)random.Next(0, 3),
                Room = (byte)random.Next(0, 3), IsTight = Is(0.1), HasLowerButtons = Is(), Magnet = (HandMagnet)random.Next(0, 3), HasRoomBelow = Is(), HasNoTennis = Is(0.2),
                Cue = PoolArt.Held[random.Next(0, 3)],
            };
        }
    }

    /// <summary>Looked at many things, and here is one that was wrong, or null.</summary>
    internal static void None(string name, string wrong) => Check(name, wrong == null, wrong ?? "");

    private static string Named(PanelButton button) => PoolPages.Button(button) ?? button.ToString();

    private static void Shapes(List<PoolPageFacts> all)
    {
        string many = null, few = null, twice = null, cut = null;
        var layout = new TennisPanelLayout();
        foreach (PoolPageFacts facts in all)
        {
            foreach (PoolPage page in Every)
            {
                PanelButton[] buttons = PoolPages.Buttons(page, facts);
                string line = page + ": " + string.Join(", ", buttons.Select(Named));
                many = buttons.Length > 6 ? line : many;
                few = buttons.Length == 0 || !buttons.Contains(PanelButton.Leave) && !buttons.Contains(PanelButton.Back) ? line : few;
                twice = buttons.Distinct().Count() < buttons.Length ? line : twice;
                layout.Set(buttons);
                string title = PoolPages.Title(page, facts);
                cut = layout.Pages > 1 || !Fits(title, layout.TitleSpot(0)) ? $"{line} / {title}" : cut;
            }
        }
        None("pool panel: no page has more than six buttons", many);
        None("pool panel: every page has Leave or Back", few);
        None("pool panel: no button is there twice", twice);
        None("pool panel: every page is one page of the panel, and its title fits with letters of 11 mm", cut);
    }

    /// <summary>Whether a text fits with letters that can be read from half a metre. A letter is a good half as wide as high.</summary>
    private static bool Fits(string title, TennisBoardLayout.Spot at)
    {
        if (string.IsNullOrEmpty(title) || title.Length > 72)
        {
            return false;
        }
        const float Letters = 11f;
        int inLine = (int)(at.Width / (0.55f * Letters)), lines = (int)(at.Height / (1.2f * Letters)), used = 1, now = 0;
        foreach (string word in title.Split(' '))
        {
            if (now > 0 && now + 1 + word.Length > inLine)
            {
                used++;
                now = 0;
            }
            now += word.Length + (now > 0 ? 1 : 0);
        }
        return used <= lines;
    }

    // Presses Back and More only. From everywhere "Leave" has to come up soon, also while a friend asks or is gone.
    private static void WaysOut(List<PoolPageFacts> all)
    {
        string lost = null, stuck = null;
        int most = 0;
        foreach (PoolPageFacts given in all)
        {
            PoolPageFacts facts = given;
            int presses = 0;
            for (PoolPage page = PoolPages.Choose(facts); !PoolPages.Buttons(page, facts).Contains(PanelButton.Leave); page = PoolPages.Choose(facts))
            {
                if (++presses > 6 || !PoolPages.TryOpen(PanelButton.Back, page, facts, out PoolPage next))
                {
                    lost = $"{page} opened {facts.Opened}, playing {facts.IsPlaying}, practice {facts.IsPractice}";
                    break;
                }
                facts.Opened = next;
            }
            most = Math.Max(most, presses);
            // "More" always leads to another page.
            PoolPage shown = PoolPages.Choose(given);
            if (PoolPages.Buttons(shown, given).Contains(PanelButton.NextPage))
            {
                PoolPageFacts further = given;
                PoolPages.TryOpen(PanelButton.NextPage, shown, given, out further.Opened);
                stuck = PoolPages.Choose(further) == shown ? shown.ToString() : stuck;
            }
        }
        Check("pool panel: Back leads to Leave from everywhere, with three presses at most", lost == null && most <= 3, lost ?? $"{most} presses");
        None("pool panel: More always leads on", stuck);
    }

    private static void Pages()
    {
        PoolPageFacts facts = default;
        Check("pool panel: the warning comes first, once", PoolPages.Choose(facts) == PoolPage.Danger && PoolPages.Choose(Alone) == PoolPage.Alone);
        Check("pool panel: the warning says what matters", PoolPages.Title(PoolPage.Danger, facts).StartsWith("There is no table."));
        facts = Playing();
        Check("pool panel: while you play", PoolPages.Choose(facts) == PoolPage.Playing);
        facts.IsCut = facts.DoesFriendOffer = true;
        Check("pool panel: a lost line goes before a question", PoolPages.Choose(facts) == PoolPage.Cut);
        PoolPageFacts over = Playing(PoolPhase.Match);
        over.IsCut = true;
        string silent = PoolPages.Title(PoolPages.Choose(over), over);
        over.IsFriendAlone = true;
        string alone = PoolPages.Title(PoolPages.Choose(over), over);
        Check("pool panel: a match that is over waits for nobody", silent == "No word from your friend." && alone == "Your friend plays on alone.",
            $"{silent} {alone}");
        facts.IsCut = false;
        facts.Opened = PoolPage.Help;
        Check("pool panel: a question goes before a page that you opened", PoolPages.Choose(facts) == PoolPage.Asked);
        facts.DoesFriendOffer = false;
        Check("pool panel: and after it that page is there again", PoolPages.Choose(facts) == PoolPage.Help);
        facts = Playing();
        foreach (PoolWish wish in new[] { PoolWish.AskFix, PoolWish.AskStalemate, PoolWish.AskTakeBack, PoolWish.AskSameAgain })
        {
            facts.OpenWish = wish;
            facts.IsMyWish = false;
            bool isAsked = PoolPages.Choose(facts) == PoolPage.Asked && PoolPages.Title(PoolPage.Asked, facts).Length > 10;
            facts.IsMyWish = true;
            Check($"pool panel: {wish} is a question to one and a wait for the other", isAsked && PoolPages.Choose(facts) == PoolPage.Waits
                && PoolPages.Buttons(PoolPage.Waits, facts).Contains((PanelButton)PoolButton.Withdraw));
        }
        facts = Playing(PoolPhase.Choice);
        facts.Now.Choices = PoolChoice.Play | PoolChoice.Again;
        Check("pool panel: whoever has to choose gets the choices", PoolPages.Choose(facts) == PoolPage.Choice);
        facts.IsMyTurn = false;
        Check("pool panel: the other one waits and may go", PoolPages.Choose(facts) == PoolPage.Waits
            && PoolPages.Buttons(PoolPage.Waits, facts).Contains(PanelButton.Leave)
            && !PoolPages.Buttons(PoolPage.Waits, facts).Contains((PanelButton)PoolButton.Withdraw));
        facts = Playing(PoolPhase.Over);
        facts.Moment = PoolMoment.Shot;
        bool holds = PoolPages.Choose(facts) == PoolPage.Playing;
        facts.Moment = PoolMoment.Rest;
        Check("pool panel: the end of a rack waits until the balls lie", holds && PoolPages.Choose(facts) == PoolPage.RackOver);
        Check("pool panel: the end of a match", PoolPages.Choose(Playing(PoolPhase.Match)) == PoolPage.MatchOver);
        facts = Playing();
        facts.Opened = PoolPage.WrongCall;
        facts.MayFix = true;
        bool isThere = PoolPages.Choose(facts) == PoolPage.WrongCall;
        facts.MayFix = false;
        Check("pool panel: a page that makes no sense any more goes by itself", isThere && PoolPages.Choose(facts) == PoolPage.Playing);
        facts = Alone;
        facts.LastGame = PoolGame.Snooker;
        Check("pool panel: the last game is offered first", PoolPages.Buttons(PoolPage.Alone, facts)[0] == (PanelButton)PoolButton.Snooker);
        facts.HasKept = true;
        Check("pool panel: a match that was left goes on", PoolPages.Buttons(PoolPage.Alone, facts)[0] == PanelButton.GoOn);
        // Three presses to the first break: the game, against whom, start.
        facts = Alone;
        PoolPages.TryOpen(PoolPages.Buttons(PoolPage.Alone, facts)[0], PoolPage.Alone, facts, out facts.Opened);
        Check("pool panel: from the game to against whom", PoolPages.Choose(facts) == PoolPage.Against
            && !PoolPages.Buttons(PoolPage.Against, facts).Contains((PanelButton)PoolButton.WithFriend));
        facts.HasFriend = true;
        Check("pool panel: the friend is offered when he is there", PoolPages.Buttons(PoolPage.Against,
            facts)[0] == (PanelButton)PoolButton.WithFriend);
        foreach (PoolGame game in Enum.GetValues(typeof(PoolGame)))
        {
            if (game != PoolGame.Practice)
            {
                Check($"pool panel: the button of {game} means it", PoolPages.TryGame((PanelButton)PoolPages.Of(game), out PoolGame meant)
                    && meant == game);
                facts.Wanted = PoolRules.Usual(game);
                bool hasSizes = PoolPages.Buttons(PoolPage.Table, facts).Any(b => (PoolButton)b is PoolButton.SmallTable or PoolButton.LargeTable);
                Check($"pool panel: {game} asks for a table where there are two", hasSizes == PoolPages.HasTablePage(game)
                    && PoolPages.Buttons(PoolPage.Table, facts).Contains((PanelButton)PoolButton.Start));
            }
        }
        Check("pool panel: buttons of the tennis are no game", !PoolPages.TryGame(PanelButton.Yes, out _)
            && !PoolPages.TryGame((PanelButton)PoolButton.Practice, out _));
        facts = Playing(game: PoolGame.NineBall);
        facts.Now.MayPushOut = true;
        Check("pool panel: push out only for the one whose turn it is", PoolPages.Buttons(PoolPage.More,
            facts).Contains((PanelButton)PoolButton.PushOut));
        facts.IsMyTurn = false;
        Check("pool panel: and not for the other", !PoolPages.Buttons(PoolPage.More, facts).Contains((PanelButton)PoolButton.PushOut));
        Check("pool panel: a safety is said at 8-ball and straight pool", new[] { PoolGame.EightBall, PoolGame.Straight, PoolGame.Snooker,
            PoolGame.NineBall }
            .Select(g => PoolPages.Buttons(PoolPage.More,
                Playing(game: g)).Contains((PanelButton)PoolButton.Safety)).SequenceEqual(new[] { true, true, false, false }));
        PoolPageFacts bare = Playing();
        bare.HasLowerButtons = false;
        PanelButton[] low = PoolPages.Buttons(PoolPage.Playing, bare);
        Check("pool panel: without X and A the panel lines up and bends down", low.Contains((PanelButton)PoolButton.LineUp)
            && low.Contains((PanelButton)PoolButton.LowView)
            && PoolPages.Buttons(PoolPage.View, bare).Contains((PanelButton)PoolButton.Help));
    }

    /// <summary>The panel says which cue you hold, wherever the strip below it already has the button for the room.</summary>
    private static void Cues(List<PoolPageFacts> all)
    {
        PanelButton[] cues = { (PanelButton)PoolButton.CueUsual, (PanelButton)PoolButton.CueJump, (PanelButton)PoolButton.CueBreak };
        string wrong = null;
        foreach (PoolPageFacts one in all)
        {
            foreach (CueKind held in PoolArt.Held)
            {
                PoolPageFacts facts = one;
                facts.Cue = held;
                foreach (PoolPage page in Every)
                {
                    PanelButton[] shown = PoolPages.Buttons(page, facts).Where(cues.Contains).ToArray();
                    PanelButton wanted = cues[held == CueKind.Usual ? 0 : held == CueKind.Jump ? 1 : 2];
                    bool isRight = page is PoolPage.Playing or PoolPage.Practice && facts.HasRoomBelow ? shown.Length == 1 && shown[0] == wanted : shown.Length == 0;
                    wrong = isRight ? wrong : $"{page} with {held}: {string.Join(", ", shown.Select(Named))}";
                }
            }
        }
        None("pool panel: while you play it says once which cue you hold, and nowhere else", wrong);
        Check("pool panel: and that in words", string.Join(", ", cues.Select(Named)) == "Cue: playing, Cue: jump, Cue: break");
    }

    private static void Rooms(List<PoolPageFacts> all)
    {
        string without = null;
        foreach (PoolPageFacts facts in all)
        {
            foreach (PoolPage page in new[] { PoolPage.Alone, PoolPage.Playing, PoolPage.Practice, PoolPage.RackOver, PoolPage.MatchOver,
                PoolPage.Waits, PoolPage.Cut })
            {
                PanelButton[] rooms = PoolPages.Buttons(page, facts).Where(PoolPages.IsRoom).ToArray();
                PoolButton wanted = facts.Room == 0 ? PoolButton.RoomDark : facts.Room == 1 ? PoolButton.RoomShip : PoolButton.RoomGames;
                bool isRight = facts.HasRoomBelow ? rooms.Length == 0 : rooms.Length == 1 && (PoolButton)rooms[0] == wanted;
                without = isRight ? without : $"{page}, {facts.Room}, {(facts.HasRoomBelow ? "also below" : "not below")}";
            }
        }
        None("pool panel: the room can be changed once on the first page and while you play", without);
        PoolPageFacts tight = Alone;
        tight.IsTight = true;
        string dark = PoolPages.Title(PoolPage.Alone, tight);
        tight.Room = 1;
        Check("pool panel: a large table is only called tight in the Cyclops", dark == "Pool"
            && PoolPages.Title(PoolPage.Alone, tight) == "This table is tight in the Cyclops."
            && PoolPages.Title(PoolPage.Danger, tight).StartsWith("There is no"));
        foreach (TableSize size in Enum.GetValues(typeof(TableSize)))
        {
            Check($"pool panel: {size} is {(PoolPages.IsTightAboard(size) ? "" : "not ")}tight there", PoolPages.IsTightAboard(size)
                == TablePlan.Of(size).OuterLength >= TablePlan.Of(TableSize.Snooker9).OuterLength, $"{TablePlan.Of(size).OuterLength:0.00} m");
        }
    }

    /// <summary>The way over to the table tennis, but only on a PC that has one.</summary>
    private static void Tennis(List<PoolPageFacts> all)
    {
        string wrong = null;
        foreach (PoolPageFacts facts in all)
        {
            foreach (PoolPage page in Every)
            {
                bool isThere = PoolPages.Buttons(page, facts).Contains((PanelButton)PoolButton.TableTennis);
                bool isWanted = !facts.HasNoTennis && page is PoolPage.AloneMore or PoolPage.RackOver or PoolPage.MatchOver;
                wrong = isThere == isWanted ? wrong : $"{page}, {(facts.HasNoTennis ? "no" : "a")} tennis";
            }
        }
        None("pool panel: a button to the table tennis where it is of use, and none when it is switched off", wrong);
    }

    private static void Choices()
    {
        (PoolChoice Choice, PoolButton Button)[] each =
        {
            (PoolChoice.Play, PoolButton.Play), (PoolChoice.Again, PoolButton.Again), (PoolChoice.Back, PoolButton.Back),
            (PoolChoice.RackForMe, PoolButton.RackForMe), (PoolChoice.RackForYou, PoolButton.RackForYou), (PoolChoice.Anywhere, PoolButton.Anywhere),
        };
        string wrong = null;
        for (int mask = 1; mask < 64; mask++)
        {
            PoolPageFacts facts = Playing(PoolPhase.Choice);
            facts.Now.Choices = (PoolChoice)mask;
            PanelButton[] buttons = PoolPages.Buttons(PoolPage.Choice, facts);
            foreach ((PoolChoice choice, PoolButton button) in each)
            {
                bool isWanted = (facts.Now.Choices & choice) != 0 && (mask != 63 || choice != PoolChoice.Play); // Whoever strikes plays on, too.
                wrong = buttons.Contains((PanelButton)button) != isWanted ? $"{facts.Now.Choices}: {button}" : wrong;
            }
            wrong = buttons.Length > 6 || !buttons.Contains(PanelButton.Leave) ? $"{facts.Now.Choices}" : wrong;
        }
        None("pool panel: a choice shows what may be chosen and nothing else", wrong);
    }

    private static void Words()
    {
        var seen = new Dictionary<string, PoolButton>();
        foreach (PoolButton button in Enum.GetValues(typeof(PoolButton)))
        {
            string words = PoolPages.Button((PanelButton)button);
            bool isGood = words != null && words.Length is >= 2 and <= 17 && words.Split(' ').All(w => w.Length <= 9)
                && words.All(c => c is >= ' ' and < (char)127);
            Check($"pool panel: words for {button}", isGood && !seen.ContainsKey(words), words ?? "");
            if (words != null)
            {
                seen[words] = button;
            }
        }
        foreach (PanelButton button in Enum.GetValues(typeof(PanelButton)))
        {
            bool isOfTheCue = button is PanelButton.LeftHand or PanelButton.RightHand;
            Check($"pool panel: {button} is the tennis's", PoolPages.Button(button)?.StartsWith("Cue to ") ?? !isOfTheCue && (int)button < 100);
        }
        var said = new HashSet<string>();
        foreach (PoolPageFacts facts in AllFacts().Take(4000))
        {
            foreach (PoolPage page in Every)
            {
                said.Add(PoolPages.Title(page, facts));
            }
        }
        string bad = said.FirstOrDefault(t => t.Any(c => c is < ' ' or > '~') || t.Length > 60 && !t.StartsWith("There is no table."));
        Check("pool panel: no sentence is longer than 60 letters", bad == null && said.Count > 40, bad ?? $"{said.Count}");
        Check("pool panel: buttons that belong together share a row", PoolPages.IsPair(PanelButton.Lower, PanelButton.Higher)
            && PoolPages.IsPair((PanelButton)PoolButton.Undo, (PanelButton)PoolButton.Redo)
            && PoolPages.IsPair((PanelButton)PoolButton.SmallTable, (PanelButton)PoolButton.LargeTable)
                && !PoolPages.IsPair((PanelButton)PoolButton.Reds15, (PanelButton)PoolButton.SmallTable)
            && !PoolPages.IsPair(PanelButton.Higher, PanelButton.Lower));
        Held();
        Brought();
    }

    /// <summary>Y or B held: the guide promises the panel, and there has to be a way to the game's menu from every page.</summary>
    private static void Held()
    {
        Check("pool panel: Y or B brings a panel that is far away", PoolPages.Hold(false, true) == HoldDoes.BringPanel);
        Check("pool panel: and opens the game's menu when it is here already", PoolPages.Hold(false, false) == HoldDoes.GameMenu);
        Check("pool panel: but does nothing while the bridge stands", PoolPages.Hold(true, true) == HoldDoes.Nothing && PoolPages.Hold(true, false) == HoldDoes.Nothing);
        string words = PoolPages.Ring(HoldDoes.BringPanel);
        Check("pool panel: the ring says which of the two it will be", words is { Length: > 4 and < 13 } && words.Split(' ').All(word => word.Length < 7)
            && words != TennisWords.Button(PanelButton.GameMenu) && PoolPages.Ring(HoldDoes.GameMenu) == null, words ?? "nothing");
    }

    /// <summary>
    /// A panel that is brought to somebody who bends down, sits or stands: all of it is over the balls and the rails, and one
    /// that he has called leaves the shot alone.
    /// </summary>
    private static void Brought()
    {
        ModelFile court = ModelFile.Read(ModelStock.Load(TennisFrame.Model));
        Vector3[] solid = new[] { "Tray", "Below" }.SelectMany(name => court.Shapes[court.Nodes.Single(node => node.Name == name).Shape].Places).ToArray();
        solid = solid.Concat(solid.Select(at => at - new Vector3(0f, TennisPanelLayout.StripStep / 1000f, 0f)).Where(at => at.y < -0.137f)).ToArray(); // The second strip.
        float across = solid.Max(at => Math.Abs(at.x)), down = solid.Min(at => at.y), up = solid.Max(at => at.y);
        var random = new System.Random(29);
        float Between(float from, float to) => from + (to - from) * (float)random.NextDouble();
        const float Side = TennisPanelLayout.Width / 2000f, Top = TennisPanelLayout.Height / 2000f; // Where a finger may press something.
        TennisBoardLayout.Spot lowestStrip = TennisPanelLayout.Strip(TennisPanelLayout.Strips - 1);
        float strip = (lowestStrip.Y - lowestStrip.Height / 2f) / 1000f;
        float high = Enumerable.Range(0, Enum.GetValues(typeof(TableSize)).Length).Select(i => TablePlan.Of((TableSize)i))
            .Max(table => (float)Math.Max(table.RailTop, 2 * table.Radius)), lowest = float.MaxValue;
        int sunk = 0, away = 0, hidden = 0, pressed = 0, unseen = 0;
        for (int i = 0; i < 4000; i++)
        {
            // Bent down with the button, in a chair, or on his feet. The cue ball is as far before him as "Line up" puts it.
            var eyes = new Vector3(Between(-1f, 1f), i % 3 == 0 ? 0.40f : i % 3 == 1 ? Between(0.30f, 0.50f) : Between(0.75f, 0.95f), Between(-1f, 1f));
            float shot = Between(-180f, 180f), heading = shot + Between(-12f, 12f);
            Vector3 cueBall = eyes + StandSums.Turn(shot) * new Vector3(0f, 0f, Between(0.45f, 0.75f));
            cueBall.y = 0.0286f;
            bool isCueLeft = i % 2 == 0;
            foreach (bool isCalled in new[] { false, true })
            {
                TennisPanelLayout.Bring(eyes, heading, out Vector3 place, out float lean, out float turn, PoolPages.Aside(isCalled, isCueLeft), PoolPages.LowestPanel);
                Quaternion way = StandSums.Turn(turn) * CourtSums.Tilt(lean);
                float bottom = place.y + solid.Min(at => (way * at).y);
                lowest = Math.Min(lowest, bottom);
                sunk += bottom < high + 0.01f ? 1 : 0;
                away += TennisPanelLayout.IsOutOfReach(eyes, heading, place) ? 1 : 0;
                if (!isCalled)
                {
                    continue;
                }
                // Where a straight way goes through it from the front, in its own axes.
                bool Meets(Vector3 from, Vector3 to, out Vector3 at)
                {
                    Vector3 front = way * new Vector3(0f, 0f, 1f);
                    float before = Vector3.Dot(from - place, front), behind = Vector3.Dot(to - place, front);
                    Vector3 there = from + (to - from) * (before / (before - behind)) - place;
                    at = new Vector3(Vector3.Dot(there, way * new Vector3(1f, 0f, 0f)), Vector3.Dot(there, way * new Vector3(0f, 1f, 0f)), 0f);
                    return before < 0f && behind >= 0f;
                }
                hidden += Meets(eyes, cueBall, out Vector3 seen) && Math.Abs(seen.x) < across && seen.y > down && seen.y < up ? 1 : 0;
                // The bridge hand goes from before his body to the cloth behind the cue ball.
                float side = isCueLeft ? 1f : -1f;
                Vector3 rest = eyes + StandSums.Turn(shot) * new Vector3(side * Between(0.05f, 0.35f), -Between(0.15f, 0.45f), Between(0f, 0.25f));
                rest.y = Math.Max(rest.y, 0.08f);
                Vector3 bridge = cueBall - StandSums.Turn(shot) * new Vector3(Between(-0.03f, 0.03f), -Between(0.01f, 0.06f), Between(0.15f, 0.30f));
                pressed += Meets(rest, bridge, out Vector3 touched) && Math.Abs(touched.x) < Side && touched.y < Top && touched.y > strip ? 1 : 0;
                unseen += Vector3.Dot((cueBall - eyes).normalized, (place - eyes).normalized) < 0.5f ? 1 : 0; // 60 degrees.
            }
        }
        Check("pool panel: brought to somebody who bends down, it is over the balls and the rails, not in the table", sunk == 0, $"{sunk}, {lowest * 1000:0} mm over the cloth, which needs {high * 1000:0}");
        Check("pool panel: and he can reach it there", away == 0, $"{away}");
        Check("pool panel: one that he calls doesn't hide the cue ball", hidden == 0, $"{hidden}");
        Check("pool panel: nor does his bridge hand go through its buttons", pressed == 0, $"{pressed}");
        Check("pool panel: and he sees it come while he looks at that ball", unseen < 100, $"{unseen}");
        TennisPanelLayout.Bring(new Vector3(1f, 0.40f, 2f), 30f, out Vector3 usual, out _, out float faces);
        Check("pool panel: at the table tennis it is where it always was", usual == new Vector3(1f, 0.40f, 2f) + new Vector3(Mathf.Sin(30f * Mathf.Deg2Rad) * 0.40f, -0.48f,
            Mathf.Cos(30f * Mathf.Deg2Rad) * 0.40f) && faces == 30f, $"{usual} {faces}");
    }

    private static void Sums(List<PoolPageFacts> all)
    {
        PoolPageFacts[] some = all.Take(200).ToArray();
        void Ask()
        {
            foreach (PoolPageFacts facts in some)
            {
                PoolPage page = PoolPages.Choose(facts);
                PoolPages.Buttons(page, facts);
                PoolPages.Title(page, facts);
            }
        }
        Ask();
        double used = FlightTests.Allocates(Ask);
        Check("pool panel: asking in every picture makes no garbage", used == 0, $"{used} bytes");
        PoolPageFacts one = Playing();
        Check("pool panel: the same facts give the same array", ReferenceEquals(PoolPages.Buttons(PoolPage.Playing, one),
            PoolPages.Buttons(PoolPage.Playing, one)));
    }
}
