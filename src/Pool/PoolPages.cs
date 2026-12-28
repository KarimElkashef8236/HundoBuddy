using System;
using System.Collections.Generic;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;

namespace HundoBuddy.Pool;

/// <summary>
/// The buttons of the pool on the panel. They share the numbers of <see cref="PanelButton"/>, whose first hundred belong
/// to the tennis. Leave, Back, Yes, NotYet, GameMenu, NextPage, GoOn, StandHere and what is on the strips below are the
/// tennis's own.
/// </summary>
internal enum PoolButton : byte
{
    EightBall = 100, NineBall, TenBall, Straight, Blackball, Snooker, Killer, Speed, Practice,
    WithFriend, Easy, Normal, Hard,
    Reds6, Reds10, Reds15, SmallTable, LargeTable,
    HelpOff, HelpNormal, HelpEasy,
    Play, Again, Back, RackForMe, RackForYou, Anywhere,
    PushOut, Safety, WrongCall, WasGood, WasFoul, PlayAgain, TakeBack, GiveUp, Really, Stalemate, NextRack, OtherGame, TableTennis, OneMore,
    Undo, Redo, SameShot, NewRack, Understood, HighView,

    /// <summary>
    /// Where you play, and a press goes on to the next one. Three buttons and not one with other words: the panel only
    /// writes itself anew when its buttons change.
    /// </summary>
    RoomDark, RoomShip, RoomGames,

    /// <summary>The page about the lines. The match begins. Without the friend from here on. The question is taken back.</summary>
    Help, Start, PlayAlone, Withdraw,

    /// <summary>For controllers without X and A.</summary>
    LineUp, LowView,

    /// <summary>The cue that you hold. A press takes the next one.</summary>
    CueUsual, CueJump, CueBreak,

    /// <summary>How far the table brings the hands and the cue together, in the order of HandMagnet. A press takes the next one.</summary>
    MagnetCalm, MagnetStrong, MagnetOff,
}

internal enum PoolPage : byte
{
    /// <summary>"There is no table. Don't lean on it and don't put a controller on it." Before the first game, once ever.</summary>
    Danger,
    Alone, Games, MoreGames, Against, Table, Help, Playing, More, Choice, WrongCall, GiveUp, Asked, Waits, RackOver, MatchOver, Practice, Cut,

    /// <summary>The second pages of Alone and Practice, and where you stand and how high the table is.</summary>
    AloneMore, PracticeMore, View,
}

/// <summary>What holding Y or B does at the table.</summary>
internal enum HoldDoes : byte { Nothing, BringPanel, GameMenu }

/// <summary>All that decides which page it is and which buttons are on it.</summary>
internal struct PoolPageFacts
{
    public PoolSituation Now;
    public PoolMoment Moment;
    /// <summary>The page that you opened yourself. One that comes by itself, like the first of them: none.</summary>
    public PoolPage Opened;
    public bool HasSeenDanger, IsPlaying, IsMyTurn, HasFriend, DoesFriendOffer, IsMyOfferOpen, MayFix, IsPractice, CanUndo, CanRedo, HasShot, IsCut;
    /// <summary>With IsCut, the page on which I wait for him: he is at the table all the same, with balls of his own.</summary>
    public bool IsFriendAlone;
    public PoolWish OpenWish;
    public bool IsMyWish;
    /// <summary>The friend knows the pool table and stands here, so switching has to be agreed.</summary>
    public bool MaySwitch;

    /// <summary>What was played last: the first button of the first page. A match that was left and can go on takes its place.</summary>
    public PoolGame LastGame;
    public bool HasKept;

    /// <summary>What is being put together on the pages from the game to "Start".</summary>
    public PoolRules Wanted;

    /// <summary>What the friend offers, or wants to go to when it is another game of the hall, or says about the last shot.</summary>
    public PoolGame Offered;
    public HallKind OfferedHall;
    public PoolFix AskedFix;

    /// <summary>Where you play, as a number of the setting: 0 the dark hall, 1 the Cyclops, 2 the games room.</summary>
    public byte Room;

    /// <summary>What you hold in your hand.</summary>
    public CueKind Cue;

    /// <summary>How far the table brings your hands and the cue together.</summary>
    public HandMagnet Magnet;

    /// <summary>The strip below the panel already has that button on every page: HallPanel.ShowBelow(PanelButton.Surroundings).</summary>
    public bool HasRoomBelow;

    /// <summary>The table is large for the ship, and that has not been said yet.</summary>
    public bool IsTight;

    /// <summary>The controllers have X and A. Without them "Line up" and "Low" are buttons here.</summary>
    public bool HasLowerButtons;

    /// <summary>The table tennis is switched off on this PC, or it has failed. Then there is no button that leads to it.</summary>
    public bool HasNoTennis;
}

/// <summary>
/// Which page the panel shows. Every page has "Leave" or a way back to one that has it, no question hides the way out, and
/// no page has more than six buttons.
/// </summary>
internal static class PoolPages
{
    private const int Most = 6;

    // Every row of buttons that was ever shown, by page. A panel is asked in every picture, so the same facts give the same array.
    private static readonly List<PanelButton[]>[] Kept = new List<PanelButton[]>[(int)PoolPage.View + 1];
    private static readonly PanelButton[] Row = new PanelButton[Most];
    private static int _count;

    // ---------- Which page ----------

    public static PoolPage Choose(in PoolPageFacts facts)
    {
        if (!facts.HasSeenDanger)
        {
            return PoolPage.Danger;
        }
        if (facts.IsCut)
        {
            return PoolPage.Cut;
        }
        if (facts.DoesFriendOffer || IsQuestion(facts.OpenWish) && !facts.IsMyWish)
        {
            return PoolPage.Asked;
        }
        if (facts.IsMyOfferOpen || IsQuestion(facts.OpenWish))
        {
            return PoolPage.Waits;
        }
        if (IsStillOpen(facts.Opened, facts))
        {
            return facts.Opened;
        }
        if (facts.IsPractice)
        {
            return PoolPage.Practice;
        }
        if (!facts.IsPlaying)
        {
            return PoolPage.Alone;
        }
        if (facts.Moment is PoolMoment.Shot or PoolMoment.Settle)
        {
            return PoolPage.Playing; // What comes next is only known when the balls lie.
        }
        return facts.Now.Phase switch
        {
            PoolPhase.Choice when facts.Now.Choices != PoolChoice.None => facts.IsMyTurn ? PoolPage.Choice : PoolPage.Waits,
            PoolPhase.Over => PoolPage.RackOver,
            PoolPhase.Match => PoolPage.MatchOver,
            _ => PoolPage.Playing,
        };
    }

    private static bool IsQuestion(PoolWish wish) =>
        wish is PoolWish.AskFix or PoolWish.AskStalemate or PoolWish.AskTakeBack or PoolWish.AskSameAgain;

    private static bool IsOver(in PoolPageFacts facts) => facts.Now.Phase is PoolPhase.Over or PoolPhase.Match;

    /// <summary>A page that you opened stays until it makes no sense any more. All others come and go by themselves.</summary>
    private static bool IsStillOpen(PoolPage page, in PoolPageFacts facts) => page switch
    {
        PoolPage.Help or PoolPage.View => true,
        PoolPage.Games or PoolPage.MoreGames or PoolPage.Against or PoolPage.Table => !facts.IsPlaying || facts.IsPractice || IsOver(facts),
        PoolPage.AloneMore => !facts.IsPlaying && !facts.IsPractice,
        PoolPage.PracticeMore => facts.IsPractice,
        PoolPage.More => facts.IsPlaying && !facts.IsPractice,
        PoolPage.WrongCall => facts.IsPlaying && facts.MayFix && !facts.IsPractice,
        PoolPage.GiveUp => facts.IsPlaying && !IsOver(facts) && !facts.IsPractice,
        _ => false,
    };

    // ---------- From page to page ----------

    /// <summary>
    /// What a button does that only turns the page. For a game's button <see cref="TryGame"/> says which one was meant.
    /// </summary>
    /// <param name="page">Which one is shown.</param>
    /// <param name="opened">For <see cref="PoolPageFacts.Opened"/>. Danger: none, back to the page that comes by itself.</param>
    /// <returns>False: it does something else, and that is the caller's.</returns>
    public static bool TryOpen(PanelButton button, PoolPage page, in PoolPageFacts facts, out PoolPage opened)
    {
        opened = PoolPage.Danger;
        if (button == PanelButton.Back)
        {
            opened = Behind(page, facts);
            return true;
        }
        if (button == PanelButton.NextPage)
        {
            opened = Next(page);
            return true;
        }
        if (TryGame(button, out _))
        {
            opened = PoolPage.Against;
            return true;
        }
        opened = (PoolButton)button switch
        {
            PoolButton.OtherGame => PoolPage.Games,
            PoolButton.Help => PoolPage.Help,
            PoolButton.WrongCall => PoolPage.WrongCall,
            PoolButton.GiveUp => PoolPage.GiveUp,
            _ => PoolPage.Danger,
        };
        return opened != PoolPage.Danger;
    }

    private static PoolPage Next(PoolPage page) => page switch
    {
        PoolPage.Alone => PoolPage.AloneMore,
        PoolPage.Games => PoolPage.MoreGames,
        PoolPage.Practice => PoolPage.PracticeMore,
        PoolPage.Playing or PoolPage.Choice or PoolPage.RackOver or PoolPage.MatchOver => PoolPage.More,
        PoolPage.AloneMore or PoolPage.PracticeMore or PoolPage.More => PoolPage.View,
        _ => PoolPage.Danger,
    };

    private static PoolPage Behind(PoolPage page, in PoolPageFacts facts)
    {
        PoolPage second = facts.IsPractice ? PoolPage.PracticeMore : facts.IsPlaying ? PoolPage.More : PoolPage.AloneMore;
        return page switch
        {
            PoolPage.MoreGames or PoolPage.Against => PoolPage.Games,
            PoolPage.Table => PoolPage.Against,
            PoolPage.WrongCall or PoolPage.GiveUp => PoolPage.More,
            PoolPage.View => second,
            PoolPage.Help when second == PoolPage.More && facts.HasLowerButtons && !IsOver(facts) => PoolPage.Danger,
            PoolPage.Help => second != PoolPage.AloneMore && !facts.HasLowerButtons ? PoolPage.View : second,
            _ => PoolPage.Danger,
        };
    }

    public static bool TryGame(PanelButton button, out PoolGame game)
    {
        game = (PoolButton)button switch
        {
            PoolButton.NineBall => PoolGame.NineBall,
            PoolButton.TenBall => PoolGame.TenBall,
            PoolButton.Straight => PoolGame.Straight,
            PoolButton.Blackball => PoolGame.Blackball,
            PoolButton.Snooker => PoolGame.Snooker,
            PoolButton.Killer => PoolGame.Killer,
            PoolButton.Speed => PoolGame.Speed,
            _ => PoolGame.EightBall,
        };
        return (PoolButton)button is >= PoolButton.EightBall and <= PoolButton.Speed;
    }

    public static PoolButton Of(PoolGame game) => game switch
    {
        PoolGame.NineBall => PoolButton.NineBall,
        PoolGame.TenBall => PoolButton.TenBall,
        PoolGame.Straight => PoolButton.Straight,
        PoolGame.Blackball => PoolButton.Blackball,
        PoolGame.Snooker => PoolButton.Snooker,
        PoolGame.Killer => PoolButton.Killer,
        PoolGame.Speed => PoolButton.Speed,
        _ => PoolButton.EightBall,
    };

    /// <summary>The next room is asked for: this button says where you are now.</summary>
    public static bool IsRoom(PanelButton button) => (PoolButton)button is PoolButton.RoomDark or PoolButton.RoomShip or PoolButton.RoomGames;

    private static PoolButton RoomOf(byte room) => room == 1 ? PoolButton.RoomShip : room == 2 ? PoolButton.RoomGames : PoolButton.RoomDark;

    /// <summary>There is something to choose on the page before "Start": blackball has only one table.</summary>
    public static bool HasTablePage(PoolGame game) => game != PoolGame.Blackball;

    /// <summary>So large that one can hardly stand around it in the ship's room.</summary>
    public static bool IsTightAboard(TableSize table) => table is not (TableSize.Pool8 or TableSize.English7);

    private static bool IsLarge(TableSize table) => table is TableSize.Pool9 or TableSize.Snooker12;

    // ---------- Y or B held ----------

    /// <summary>
    /// A panel that is far away comes. When it is here already, or there is none, the game's menu opens: some pages have no
    /// button for it, and there has to be a way to it from all of them.
    /// </summary>
    public static HoldDoes Hold(bool isPlanted, bool isFar) =>
        isPlanted ? HoldDoes.Nothing : isFar ? HoldDoes.BringPanel : HoldDoes.GameMenu;

    /// <summary>What the ring says meanwhile. Null: the tennis's word for the game's menu.</summary>
    public static string Ring(HoldDoes does) => does == HoldDoes.BringPanel ? "Bring panel" : null;

    /// <summary>
    /// Metres from the cloth to the middle of a panel that is brought. Its trays hang 18 cm lower and have to clear balls and
    /// rails: whoever bends down has his eyes so low that it would come inside the table.
    /// </summary>
    internal const float LowestPanel = 0.26f;

    private const float Beside = 52f; // Degrees.

    /// <summary>
    /// How far to the right of the way I look it is brought. One that comes by itself has to be seen, so it is right before
    /// me. One that I call while I stand behind the cue ball would hide that ball, and my bridge hand would go through its
    /// buttons. So it comes beside me, on the side of the hand that doesn't press.
    /// </summary>
    public static float Aside(bool isCalled, bool isCueLeft) => !isCalled ? 0f : isCueLeft ? -Beside : Beside;

    // ---------- What is on it ----------

    public static PanelButton[] Buttons(PoolPage page, in PoolPageFacts facts)
    {
        _count = 0;
        switch (page)
        {
            case PoolPage.Danger:
                Add(PoolButton.Understood);
                Add(PanelButton.Leave);
                break;
            case PoolPage.Alone:
                Add(facts.HasKept ? PanelButton.GoOn : (PanelButton)Of(facts.LastGame));
                Add(PoolButton.OtherGame);
                Add(PoolButton.Practice);
                Add(RoomOf(facts.Room), !facts.HasRoomBelow);
                Add(PanelButton.NextPage);
                Add(PanelButton.Leave);
                break;
            case PoolPage.AloneMore:
                Add(PoolButton.Help);
                Add(PoolButton.TableTennis, !facts.HasNoTennis);
                Add(PanelButton.GameMenu);
                Add(PanelButton.NextPage);
                Add(PanelButton.Back);
                break;
            case PoolPage.Games:
                Add(PoolButton.EightBall);
                Add(PoolButton.NineBall);
                Add(PoolButton.Snooker);
                Add(PanelButton.NextPage);
                Add(PanelButton.Back);
                break;
            case PoolPage.MoreGames:
                Add(PoolButton.TenBall);
                Add(PoolButton.Straight);
                Add(PoolButton.Blackball);
                Add(PoolButton.Killer);
                Add(PoolButton.Speed);
                Add(PanelButton.Back);
                break;
            case PoolPage.Against:
                Add(PoolButton.WithFriend, facts.HasFriend);
                Add(PoolButton.Easy, !facts.HasFriend); // Nobody is left standing at a table where the other one plays the computer.
                Add(PoolButton.Normal, !facts.HasFriend);
                Add(PoolButton.Hard, !facts.HasFriend);
                Add(PoolButton.Practice);
                Add(PanelButton.Back);
                break;
            case PoolPage.Table:
                AddTables(facts.Wanted);
                Add(PoolButton.Start);
                Add(PanelButton.Back);
                break;
            case PoolPage.Help:
                Add(PoolButton.HelpOff);
                Add(PoolButton.HelpNormal);
                Add(PoolButton.HelpEasy);
                Add(PoolButton.MagnetCalm + (byte)facts.Magnet);
                Add(PanelButton.Back);
                break;
            case PoolPage.View:
                Add(PoolButton.Help, HasHelpHere(facts));
                Add(PoolButton.HighView, HasHelpHere(facts) || facts.IsPractice);
                Add(PanelButton.StandHere);
                Add(PanelButton.Back);
                break;
            case PoolPage.Playing:
                AddLow(facts);
                Add(PoolButton.Help, facts.HasLowerButtons);
                Add(PoolButton.HighView, facts.HasLowerButtons);
                AddRoomOrCue(facts);
                Add(PanelButton.GameMenu);
                Add(PanelButton.NextPage);
                Add(PanelButton.Leave);
                break;
            case PoolPage.Practice:
                Add(PoolButton.Undo, facts.CanUndo);
                Add(PoolButton.Redo, facts.CanRedo);
                Add(PoolButton.SameShot, facts.HasShot);
                Add(PoolButton.NewRack, !facts.HasShot);
                AddRoomOrCue(facts);
                Add(PanelButton.NextPage);
                Add(PanelButton.Leave);
                break;
            case PoolPage.PracticeMore:
                Add(PoolButton.NewRack, facts.HasShot);
                Add(PoolButton.OtherGame, facts.HasLowerButtons || !facts.HasShot);
                AddLow(facts);
                Add(PoolButton.Help, facts.HasLowerButtons);
                Add(PanelButton.GameMenu);
                Add(PanelButton.NextPage);
                Add(PanelButton.Back);
                break;
            case PoolPage.More:
                Add(PoolButton.WrongCall, facts.MayFix);
                if (IsOver(facts))
                {
                    Add(PoolButton.Help, facts.HasLowerButtons);
                    Add(PanelButton.GameMenu);
                }
                else
                {
                    bool mayPushOut = facts.IsMyTurn && facts.Now.MayPushOut;
                    Add(PoolButton.PushOut, mayPushOut);
                    Add(PoolButton.Safety, !mayPushOut && facts.IsMyTurn && facts.Now.Game is PoolGame.EightBall or PoolGame.Straight);
                    Add(PoolButton.Stalemate, facts.Now.Game is not (PoolGame.Killer or PoolGame.Speed));
                    Add(PoolButton.GiveUp);
                }
                Add(PanelButton.NextPage);
                Add(PanelButton.Back);
                break;
            case PoolPage.Choice:
                AddChoices(facts.Now.Choices);
                break;
            case PoolPage.WrongCall:
                Add(PoolButton.WasGood);
                Add(PoolButton.WasFoul);
                Add(PoolButton.PlayAgain);
                Add(PanelButton.Back);
                break;
            case PoolPage.GiveUp:
                Add(PoolButton.Really);
                Add(PanelButton.Back);
                break;
            case PoolPage.Asked:
                Add(PanelButton.Yes);
                Add(PanelButton.NotYet);
                Add(PanelButton.Leave);
                break;
            case PoolPage.Waits:
                bool isMine = facts.IsMyOfferOpen || facts.IsMyWish && IsQuestion(facts.OpenWish);
                Add(PoolButton.Withdraw, isMine);
                Add(RoomOf(facts.Room), !facts.HasRoomBelow);
                Add(PanelButton.GameMenu);
                Add(PanelButton.Leave);
                break;
            case PoolPage.RackOver:
            case PoolPage.MatchOver:
                Add(page == PoolPage.RackOver ? PoolButton.NextRack : PoolButton.OneMore);
                Add(PoolButton.OtherGame);
                Add(PoolButton.TableTennis, !facts.HasNoTennis);
                Add(RoomOf(facts.Room), !facts.HasRoomBelow);
                Add(PanelButton.NextPage);
                Add(PanelButton.Leave);
                break;
            case PoolPage.Cut:
                Add(PoolButton.PlayAlone);
                Add(RoomOf(facts.Room), !facts.HasRoomBelow);
                Add(PanelButton.GameMenu);
                Add(PanelButton.Leave);
                break;
        }
        return Same(page);
    }

    // Without X and A the first page is full, so these two are one page further.
    private static bool HasHelpHere(in PoolPageFacts facts) => !facts.HasLowerButtons && (facts.IsPlaying || facts.IsPractice);

    // There is only place for one of them. The button on the controller takes another cue as well.
    private static void AddRoomOrCue(in PoolPageFacts facts) => Add(!facts.HasRoomBelow ? RoomOf(facts.Room) : facts.Cue switch
    {
        CueKind.Jump => PoolButton.CueJump,
        CueKind.Break => PoolButton.CueBreak,
        _ => PoolButton.CueUsual,
    });

    private static void AddLow(in PoolPageFacts facts)
    {
        Add(PoolButton.LineUp, !facts.HasLowerButtons);
        Add(PoolButton.LowView, !facts.HasLowerButtons);
    }

    private static void AddTables(in PoolRules wanted)
    {
        if (wanted.Game == PoolGame.Snooker)
        {
            Add(PoolButton.Reds6);
            Add(PoolButton.Reds10);
            Add(PoolButton.Reds15);
            Add(IsLarge(wanted.Table) ? PoolButton.SmallTable : PoolButton.LargeTable);
        }
        else if (HasTablePage(wanted.Game))
        {
            Add(PoolButton.SmallTable);
            Add(PoolButton.LargeTable);
        }
    }

    private static void AddChoices(PoolChoice choices)
    {
        int count = 0;
        for (int bits = (int)choices; bits != 0; bits &= bits - 1)
        {
            count++;
        }
        Add(PoolButton.Play, (choices & PoolChoice.Play) != 0 && count < Most); // A shot says the same.
        Add(PoolButton.Again, (choices & PoolChoice.Again) != 0);
        Add(PoolButton.Back, (choices & PoolChoice.Back) != 0);
        Add(PoolButton.RackForMe, (choices & PoolChoice.RackForMe) != 0);
        Add(PoolButton.RackForYou, (choices & PoolChoice.RackForYou) != 0);
        Add(PoolButton.Anywhere, (choices & PoolChoice.Anywhere) != 0);
        Add(PanelButton.NextPage, count < Most - 1);
        Add(PanelButton.Leave);
    }

    private static void Add(PoolButton button, bool isThere = true) => Add((PanelButton)button, isThere);

    private static void Add(PanelButton button, bool isThere = true)
    {
        if (isThere)
        {
            Row[_count++] = button;
        }
    }

    private static PanelButton[] Same(PoolPage page)
    {
        List<PanelButton[]> kept = Kept[(int)page] ??= new List<PanelButton[]>();
        foreach (PanelButton[] one in kept)
        {
            bool isSame = one.Length == _count;
            for (int i = 0; isSame && i < _count; i++)
            {
                isSame = one[i] == Row[i];
            }
            if (isSame)
            {
                return one;
            }
        }
        var made = new PanelButton[_count];
        Array.Copy(Row, made, _count);
        kept.Add(made);
        return made;
    }

    // ---------- Words ----------

    public static string Title(PoolPage page, in PoolPageFacts facts)
    {
        if (facts.IsTight && facts.Room == 1 && page is PoolPage.Alone or PoolPage.Playing or PoolPage.Practice)
        {
            return "This table is tight in the Cyclops.";
        }
        return page switch
        {
            PoolPage.Danger => "There is no table. Don't lean on it and don't put a controller on it.",
            PoolPage.Alone => "Pool",
            PoolPage.AloneMore => "Pool, more",
            PoolPage.Games or PoolPage.MoreGames => "What do you want to play?",
            PoolPage.Against => "Who do you play with?",
            PoolPage.Table => TableTitle(facts.Wanted),
            PoolPage.Help => "Normal shows your cue's line, full where the balls go.",
            PoolPage.View => "Where you stand",
            PoolPage.Playing => PoolWords.Name(facts.Now.Game),
            PoolPage.More => PoolWords.Name(facts.Now.Game),
            PoolPage.Practice or PoolPage.PracticeMore => "Practice",
            PoolPage.Choice => "What do you want to do?",
            PoolPage.WrongCall => "What was the last shot really?",
            PoolPage.GiveUp => facts.Now.Game == PoolGame.Snooker ? "Give up this frame?" : "Give up this game?",
            PoolPage.Asked => Question(facts),
            PoolPage.Waits => facts.IsMyOfferOpen || IsQuestion(facts.OpenWish) ? "Waiting for your friend to answer" : "Your friend chooses",
            PoolPage.RackOver => "Ready for the next one?",
            PoolPage.MatchOver => "That was the match!",
            PoolPage.Cut when facts.Now.Phase == PoolPhase.Match => facts.IsFriendAlone ? "Your friend plays on alone." : "No word from your friend.",
            PoolPage.Cut => facts.IsFriendAlone ? "Your friend plays on alone. The game waits." : "No word from your friend. The game waits.",
            _ => "",
        };
    }

    private static string TableTitle(in PoolRules wanted) => wanted.Game == PoolGame.Snooker
        ? (wanted.Reds, IsLarge(wanted.Table)) switch
        {
            (6, false) => "6 reds, 9 ft table",
            (6, true) => "6 reds, 12 ft table",
            (10, false) => "10 reds, 9 ft table",
            (10, true) => "10 reds, 12 ft table",
            (_, false) => "15 reds, 9 ft table",
            (_, true) => "15 reds, 12 ft table",
        }
        : !HasTablePage(wanted.Game) ? "7 ft table" : IsLarge(wanted.Table) ? "9 ft table" : "8 ft table";

    private static string Question(in PoolPageFacts facts)
    {
        if (facts.DoesFriendOffer)
        {
            return facts.OfferedHall == HallKind.Tennis ? "Your friend wants to play table tennis." : facts.Offered switch
            {
                PoolGame.NineBall => "Your friend wants to play 9-ball.",
                PoolGame.TenBall => "Your friend wants to play 10-ball.",
                PoolGame.Straight => "Your friend wants to play straight pool.",
                PoolGame.Blackball => "Your friend wants to play blackball.",
                PoolGame.Snooker => "Your friend wants to play snooker.",
                PoolGame.Killer => "Your friend wants to play Killer.",
                PoolGame.Speed => "Your friend wants to play speed pool.",
                PoolGame.Practice => "Your friend wants to play with you.",
                _ => "Your friend wants to play 8-ball.",
            };
        }
        return facts.OpenWish switch
        {
            PoolWish.AskFix when facts.AskedFix == PoolFix.WasGood => "Your friend says the last shot was good.",
            PoolWish.AskFix when facts.AskedFix == PoolFix.WasFoul => "Your friend says the last shot was a foul.",
            PoolWish.AskFix => "Your friend wants the last shot played again.",
            PoolWish.AskStalemate => "Nobody gets anywhere. Rack again?",
            PoolWish.AskTakeBack => "Your friend wants to take the last shot back.",
            PoolWish.AskSameAgain => "Your friend wants the same shot once more.",
            _ => "Your friend asks: is that all right?",
        };
    }

    /// <summary>The words on a button. Null: it is one of the tennis's.</summary>
    public static string Button(PanelButton button) => (PoolButton)button switch
    {
        PoolButton.EightBall => "8-ball",
        PoolButton.NineBall => "9-ball",
        PoolButton.TenBall => "10-ball",
        PoolButton.Straight => "Straight pool",
        PoolButton.Blackball => "Blackball",
        PoolButton.Snooker => "Snooker",
        PoolButton.Killer => "Killer",
        PoolButton.Speed => "Speed pool",
        PoolButton.Practice => "Practice",
        PoolButton.WithFriend => "With my friend",
        PoolButton.Easy => "Computer: easy",
        PoolButton.Normal => "Computer: normal",
        PoolButton.Hard => "Computer: hard",
        PoolButton.Reds6 => "6 reds",
        PoolButton.Reds10 => "10 reds",
        PoolButton.Reds15 => "15 reds",
        PoolButton.SmallTable => "Small table",
        PoolButton.LargeTable => "Large table",
        PoolButton.HelpOff => "Help: off",
        PoolButton.HelpNormal => "Help: normal",
        PoolButton.HelpEasy => "Help: full",
        PoolButton.Play => "I play on",
        PoolButton.Again => "You play on",
        PoolButton.Back => "Put balls back",
        PoolButton.RackForMe => "Rack, I break",
        PoolButton.RackForYou => "Rack, you break",
        PoolButton.Anywhere => "Ball anywhere",
        PoolButton.PushOut => "Push out",
        PoolButton.Safety => "Safety",
        PoolButton.WrongCall => "Wrong call?",
        PoolButton.WasGood => "It was good",
        PoolButton.WasFoul => "It was a foul",
        PoolButton.PlayAgain => "Play it again",
        PoolButton.TakeBack => "Take it back",
        PoolButton.GiveUp => "Give up",
        PoolButton.Really => "Yes, give up",
        PoolButton.Stalemate => "Stuck, rack again",
        PoolButton.NextRack => "Next game",
        PoolButton.OtherGame => "Other games",
        PoolButton.TableTennis => "Table tennis",
        PoolButton.OneMore => "One more match",
        PoolButton.Undo => "Undo",
        PoolButton.Redo => "Redo",
        PoolButton.SameShot => "Same shot",
        PoolButton.NewRack => "New rack",
        PoolButton.Understood => "Got it",
        PoolButton.HighView => "View from above",
        PoolButton.RoomDark => "Room: dark hall",
        PoolButton.RoomShip => "Room: Cyclops",
        PoolButton.RoomGames => "Room: games room",
        PoolButton.Help => "Aiming help",
        PoolButton.Start => "Start",
        PoolButton.PlayAlone => "Play on alone",
        PoolButton.Withdraw => "Never mind",
        PoolButton.LineUp => "Line up",
        PoolButton.LowView => "Bend down",
        PoolButton.CueUsual => "Cue: playing",
        PoolButton.CueJump => "Cue: jump",
        PoolButton.CueBreak => "Cue: break",
        (PoolButton)PanelButton.LeftHand => "Cue to left hand",
        (PoolButton)PanelButton.RightHand => "Cue to right hand",
        PoolButton.MagnetCalm => "Magnet: calm",
        PoolButton.MagnetStrong => "Magnet: strong",
        PoolButton.MagnetOff => "Magnet: off",
        _ => null,
    };

    /// <summary>Two buttons that share a row.</summary>
    public static bool IsPair(PanelButton first, PanelButton second) =>
        first == PanelButton.Lower && second == PanelButton.Higher
        || second == first + 1 && (PoolButton)first is PoolButton.SmallTable or PoolButton.Undo or PoolButton.LineUp or PoolButton.WasGood;
}
