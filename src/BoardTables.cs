using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>One table with a game on it, as this game knows it.</summary>
internal sealed class BoardTable
{
    public long Key;
    public Guid Id;
    public Constructable Table;
    public BoardSurface Surface;
    public BoardState State;
    public BoardView View;
    public readonly SignPicks Picks = new();
    public readonly TakeBack Undo = new();
    public bool Introduced;           // The others know which table the number means.
    public bool WordsChanged;
    public float LookAt, ComputerAt = float.PositiveInfinity;

    /// <summary>Built, and not being taken apart.</summary>
    public bool Stands => Table && Table.constructed && Table.gameObject.activeInHierarchy;
}

/// <summary>
/// The games on the tables, and keeping them the same for everyone.
///
/// A game belongs to its table, by the table's own id in Nitrox. Every change is sent whole (see BoardState), and
/// before the first one goes out what the table's id is. Whoever joins later is told all of it by everyone who knows
/// it. So is whoever turns the setting off and on again: that forgets every table, and the others can't notice, so
/// this game asks for them. A table that is taken apart takes its board along, in every game by itself.
/// </summary>
internal static class BoardTables
{
    // Event data. HandDuel has the numbers after these.
    private const byte Name = 1, State = 2, Pick = 3, Ask = 4;

    private const int MostTables = 24;
    private const float LookEvery = 1f, TellAfter = 2f;
    private const float FriendWithin = 4f;
    private static float _drawWithin = 14f, _playWithin = 2.3f, _computerThinks = 0.9f;

    private static readonly Dictionary<long, BoardTable> Tables = new();
    private static readonly List<ushort> Friends = new();
    private static readonly Dictionary<byte, string> Names = new();
    private static readonly Evening Evening = new();
    private static readonly System.Random Dice = new();
    private static readonly bool[] Picked = new bool[2];
    private static readonly Func<byte, bool> IsHere = id => id == _me || Names.ContainsKey(id);
    private static readonly Func<byte, string> NameOf = id => Names.TryGetValue(id, out string name) ? name : "Your friend";

    private static byte _me;
    private static float _nextLook, _tellAt = float.PositiveInfinity;
    private static bool _asked; // For what is on the tables already.

    /// <summary>The table you can play at now, or null.</summary>
    internal static BoardTable Near { get; private set; }

    public static void Register() => HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;

    // ---------- Every frame ----------

    public static void Tick()
    {
        Near = null;
        if (!NitroxBridge.InSession(out ushort me) || !MainCamera.camera)
        {
            return;
        }
        _me = (byte)me;
        float now = Time.unscaledTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            LookWhoIsHere();
            _asked = _asked || PeerEvents.Send(PeerEvents.BoardGame, Ask, Vector3.zero, Quaternion.identity);
        }
        if (now >= _tellAt)
        {
            _tellAt = TellAll() ? float.PositiveInfinity : now + TellAfter;
        }
        Vector3 eyes = MainCamera.camera.transform.position;
        float nearest = _playWithin;
        foreach (BoardTable table in Tables.Values)
        {
            Follow(table, eyes, now);
            if (table.View == null)
            {
                continue;
            }
            float away = Vector3.Distance(eyes, table.Table.transform.TransformPoint(table.Surface.Middle));
            if (away < nearest)
            {
                nearest = away;
                Near = table;
            }
        }
        foreach (BoardTable table in Tables.Values)
        {
            table.View?.Tick(eyes, ReferenceEquals(table, Near), now);
        }
    }

    private static void Follow(BoardTable table, Vector3 eyes, float now)
    {
        if (now >= table.LookAt)
        {
            table.LookAt = now + LookEvery;
            table.WordsChanged = true; // Somebody may have left, or have another name.
            if (!table.Table)
            {
                GameObject found = NitroxBridge.FindObject(table.Id);
                table.Table = found ? found.GetComponentInChildren<Constructable>(true) : null;
                table.Surface = table.Table ? BoardSurface.Of(table.Table.techType) : null;
            }
        }
        float within = table.View != null ? _drawWithin + 3f : _drawWithin; // Further out than in, or it would come and go at the line.
        bool shown = table.State.Game != BoardGame.Away && table.Surface != null && table.Stands
                     && (table.Table.transform.position - eyes).sqrMagnitude < within * within;
        BoardView view = table.View;
        if (view != null && (!shown || !view.Exists || view.Game != table.State.Game || view.Turned != table.State.Turned))
        {
            view.Remove();
            table.View = null;
        }
        if (shown && table.View == null)
        {
            table.View = new BoardView(table.Table.transform, table.Surface, table.State);
            Draw(table, animate: false);
            table.WordsChanged = true;
        }
        if (now >= table.ComputerAt)
        {
            table.ComputerAt = float.PositiveInfinity;
            if (BoardPlay.TryComputer(table.State, _me, Dice, Evening, out BoardState next))
            {
                table.Undo.Answered(table.State, next);
                Publish(table, next);
            }
        }
        if (table.WordsChanged && table.View != null)
        {
            table.WordsChanged = false;
            Say(table);
        }
    }

    private static void LookWhoIsHere()
    {
        Names.Clear();
        NitroxBridge.RemotePlayerIds(Friends);
        foreach (ushort id in Friends)
        {
            Names[(byte)id] = NitroxBridge.NameOf(NitroxBridge.FindRemote(id), id);
        }
    }

    private static void Draw(BoardTable table, bool animate)
    {
        int mine = BoardPlay.SideFor(table.State, _me, IsHere), stamp = table.State.Stamp;
        HandSign own = mine == BoardPlay.Nobody ? HandSign.None : table.Picks.For(stamp, mine);
        bool theirs = table.Picks.For(stamp, mine == 1 ? 0 : 1) != HandSign.None;
        table.View?.Show(table.State, mine, own, theirs, animate, Time.unscaledTime);
    }

    private static void Say(BoardTable table)
    {
        BoardState state = table.State;
        Picked[0] = table.Picks.For(state.Stamp, 0) != HandSign.None;
        Picked[1] = table.Picks.For(state.Stamp, 1) != HandSign.None;
        string hint = BoardHand.CanTake(table) ? BoardWords.Hint(state, _me, IsHere) : "";
        table.View.Say(BoardWords.Status(state, _me, IsHere, NameOf, Picked), hint != "" ? hint : BoardWords.Score(state, _me, NameOf));
        table.View.SetKeys(ComputerPlays(table), button => Works(table, button));
    }

    // ---------- What you do ----------

    /// <summary>Whether a button does anything now.</summary>
    public static bool Works(BoardTable table, BoardButton button) => button switch
    {
        BoardButton.None => false,
        BoardButton.Undo => table.Undo.CanUndo(table.State),
        BoardButton.Switch => BoardPlay.SideFor(table.State, _me, IsHere) != BoardPlay.Nobody,
        BoardButton.Rock or BoardButton.Paper or BoardButton.Scissors => CanShow(table),
        _ => true,
    };

    private static bool CanShow(BoardTable table)
    {
        int side = BoardPlay.SideFor(table.State, _me, IsHere);
        return side != BoardPlay.Nobody && table.Picks.For(table.State.Stamp, side) == HandSign.None;
    }

    public static bool ComputerPlays(BoardTable table) => BoardPlay.IsComputersSide(table.State, _me, IsHere);

    /// <summary>Whether a piece of yours can go here now.</summary>
    public static bool CanPut(BoardTable table, int place)
    {
        int turn = BoardPlay.Turn(table.State);
        return turn != BoardPlay.Nobody && BoardPlay.SideFor(table.State, _me, IsHere) == turn && BoardPlay.CanPut(table.State, place);
    }

    /// <summary>The side you play, or would play if you made the next move. -1 when you only watch.</summary>
    public static int MySide(BoardTable table) => BoardPlay.SideFor(table.State, _me, IsHere);

    /// <summary>Puts a new board on a table. False when it can't have one.</summary>
    public static bool Open(Constructable thing, Vector3 eyes)
    {
        BoardSurface surface = BoardSurface.Of(thing.techType);
        if (surface == null || !thing.constructed || !NitroxBridge.InSession(out ushort me) || !NitroxBridge.TryGetId(thing.gameObject, out Guid id))
        {
            return false;
        }
        _me = (byte)me;
        BoardTable table = Know(id);
        if (table == null || table.State.Game != BoardGame.Away)
        {
            return false;
        }
        table.Table = thing;
        table.Surface = surface;
        Publish(table, BoardPlay.Open(table.State, _me, surface.Turned(thing.transform.InverseTransformPoint(eyes))));
        return true;
    }

    /// <summary>Whether there is a board on this table already.</summary>
    public static bool HasBoard(Constructable thing)
    {
        foreach (BoardTable table in Tables.Values)
        {
            if (ReferenceEquals(table.Table, thing))
            {
                return table.State.Game != BoardGame.Away;
            }
        }
        return false;
    }

    /// <summary>Puts a piece down. False when it isn't your turn or there is no room.</summary>
    public static bool Move(BoardTable table, int place)
    {
        BoardState before = table.State;
        if (!BoardPlay.TryMove(before, _me, place, IsHere, Evening, out BoardState next))
        {
            return false;
        }
        table.Undo.Moved(before, next);
        Publish(table, next);
        return true;
    }

    /// <summary>A button on the panel. False when it does nothing now.</summary>
    public static bool Press(BoardTable table, BoardButton button)
    {
        if (!Works(table, button))
        {
            return false;
        }
        BoardState state = table.State, next;
        switch (button)
        {
            case BoardButton.Noughts:
            case BoardButton.Four:
            case BoardButton.Signs:
                BoardGame game = button == BoardButton.Noughts ? BoardGame.Noughts : button == BoardButton.Four ? BoardGame.Four : BoardGame.Signs;
                next = BoardPlay.Choose(state, _me, game, FriendAt(table), IsHere, Evening);
                break;
            case BoardButton.PutAway:
                next = BoardPlay.PutAway(state, _me);
                break;
            case BoardButton.Again:
                next = BoardPlay.Again(state, _me, IsHere, Evening);
                break;
            case BoardButton.OtherGames:
                next = BoardPlay.ToMenu(state, _me);
                break;
            case BoardButton.Undo:
                if (!table.Undo.TryUndo(state, _me, out next))
                {
                    return false;
                }
                break;
            case BoardButton.Switch:
                if (!BoardPlay.TrySwitch(state, _me, IsHere, Evening, out next))
                {
                    return false;
                }
                break;
            default:
                Choose(table, button == BoardButton.Rock ? HandSign.Rock : button == BoardButton.Paper ? HandSign.Paper : HandSign.Scissors);
                return true;
        }
        Publish(table, next);
        return true;
    }

    /// <summary>Rock, paper, scissors. Against the computer the round is over at once, because it has no secrets to keep.</summary>
    private static void Choose(BoardTable table, HandSign sign)
    {
        BoardState state = table.State;
        int side = BoardPlay.SideFor(state, _me, IsHere);
        if (state.SeatOf(1 - side).Kind == SeatKind.Computer)
        {
            HandSign other = Signs.Any(Dice);
            Seat me = Seat.Of(_me);
            BoardState next = side == 0 ? BoardPlay.Reveal(state, me, sign, Seat.Computer, other, Evening)
                : BoardPlay.Reveal(state, Seat.Computer, other, me, sign, Evening);
            next.Author = _me;
            Publish(table, next);
            return;
        }
        table.Picks.Add(state.Stamp, side, _me, sign);
        SendPick(table, side);
        Draw(table, animate: false);
        table.WordsChanged = true;
        LookAtSigns(table);
    }

    /// <summary>Whether a friend who can play is at the table.</summary>
    private static bool FriendAt(BoardTable table)
    {
        Vector3 middle = table.Table ? table.Table.transform.position : Vector3.zero;
        foreach (ushort id in Friends)
        {
            GameObject body = NitroxBridge.BodyOf(NitroxBridge.FindRemote(id));
            if (body && PeerCheck.Knows(id, BoardGames.Since) && (body.transform.position - middle).sqrMagnitude < FriendWithin * FriendWithin)
            {
                return true;
            }
        }
        return false;
    }

    // ---------- Keeping it the same for everyone ----------

    /// <summary>Null when there are more tables than anybody could play at.</summary>
    private static BoardTable Know(Guid id)
    {
        long key = ShipId.From(id);
        if (Tables.TryGetValue(key, out BoardTable table))
        {
            return table;
        }
        if (key == 0 || Tables.Count >= MostTables)
        {
            return null;
        }
        table = new BoardTable { Key = key, Id = id };
        Tables[key] = table;
        return table;
    }

    private static void Publish(BoardTable table, BoardState next)
    {
        if (Take(table, next))
        {
            Tell(table);
        }
    }

    /// <summary>A newer version of a game, yours or a friend's. False when this one is as new.</summary>
    private static bool Take(BoardTable table, BoardState next)
    {
        BoardState before = table.State;
        if (!next.Replaces(before))
        {
            return false;
        }
        table.State = next;
        table.WordsChanged = true;
        int turn = BoardPlay.Turn(next);
        bool computer = turn != BoardPlay.Nobody && next.SeatOf(turn).Kind == SeatKind.Computer && next.SeatOf(1 - turn).Is(_me);
        table.ComputerAt = computer ? Time.unscaledTime + _computerThinks : float.PositiveInfinity;
        if (table.View != null && table.View.Exists && table.View.Game == next.Game)
        {
            Draw(table, animate: next.Version > before.Version);
            BoardFeel.Changed(table.Table.transform.TransformPoint(table.Surface.Middle), before, next,
                MySide(table), next.Author == _me && !IsAnswer(before), table.View.Pieces != null);
        }
        LookAtSigns(table);
        return true;
    }

    private static bool IsAnswer(BoardState before)
    {
        int turn = BoardPlay.Turn(before);
        return turn != BoardPlay.Nobody && before.SeatOf(turn).Kind == SeatKind.Computer;
    }

    /// <summary>Shows a round once both signs are there.</summary>
    private static void LookAtSigns(BoardTable table)
    {
        BoardState state = table.State;
        SignPicks picks = table.Picks;
        if (state.Game != BoardGame.Signs || !picks.Both(state.Stamp))
        {
            return;
        }
        BoardState next = BoardPlay.Reveal(state, Seat.Of(picks.Player(0)), picks.For(state.Stamp, 0),
            Seat.Of(picks.Player(1)), picks.For(state.Stamp, 1), Evening);
        if (Take(table, next) && next.SideOf(_me) != BoardPlay.Nobody)
        {
            Tell(table); // Every player's game works it out by itself. This is for whoever only watches.
        }
    }

    private static bool Tell(BoardTable table)
    {
        if (!table.Introduced)
        {
            ItemId.Pack(table.Id, 0f, out Vector3 idPosition, out Quaternion idRotation);
            table.Introduced = PeerEvents.Send(PeerEvents.BoardGame, Name, idPosition, idRotation);
        }
        BoardCodec.Pack(table.Key, table.State, out Vector3 position, out Quaternion rotation);
        return table.Introduced && PeerEvents.Send(PeerEvents.BoardGame, State, position, rotation);
    }

    private static void SendPick(BoardTable table, int side)
    {
        BoardCodec.PackSign(table.Key, table.State.Stamp, side, _me, table.Picks.For(table.State.Stamp, side), out Vector3 position, out Quaternion rotation);
        PeerEvents.Send(PeerEvents.BoardGame, Pick, position, rotation);
    }

    /// <summary>For somebody who just came. False when it couldn't be sent.</summary>
    private static bool TellAll()
    {
        foreach (BoardTable table in Tables.Values)
        {
            if (table.State.Version == 0)
            {
                continue;
            }
            table.Introduced = false;
            if (!Tell(table))
            {
                return false;
            }
            int side = table.State.SideOf(_me);
            if (side != BoardPlay.Nobody && table.State.Game == BoardGame.Signs && table.Picks.For(table.State.Stamp, side) != HandSign.None)
            {
                SendPick(table, side);
            }
        }
        return true;
    }

    public static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!BoardGames.TablesOn || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        _me = (byte)me;
        long key;
        BoardTable table;
        switch (data)
        {
            case Name:
                if (ItemId.Unpack(position, rotation, out Guid id, out _))
                {
                    Know(id);
                }
                break;
            case State:
                if (BoardCodec.Unpack(position, rotation, out key, out BoardState state) && Tables.TryGetValue(key, out table))
                {
                    Evening.Read(state);
                    if (!Take(table, state) && table.State.Replaces(state))
                    {
                        Tell(table); // They don't know the newest one yet.
                    }
                }
                break;
            case Pick:
                if (BoardCodec.UnpackSign(position, rotation, out key, out int stamp, out int side, out byte player, out HandSign sign)
                    && Tables.TryGetValue(key, out table) && player == (byte)sender && table.Picks.Add(stamp, side, player, sign))
                {
                    Draw(table, animate: false);
                    table.WordsChanged = true;
                    LookAtSigns(table);
                }
                break;
            case Ask:
                _tellAt = 0f;
                break;
        }
    }

    /// <summary>A match with the hands alone counts for the same evening. Both games count it.</summary>
    public static void CountDuel(ushort friend, bool won)
    {
        if (NitroxBridge.InSession(out ushort me))
        {
            Seat mine = Seat.Of((byte)me), theirs = Seat.Of((byte)friend);
            Evening.Add(won ? mine : theirs, won ? theirs : mine);
        }
    }

    public static void Reset()
    {
        foreach (BoardTable table in Tables.Values)
        {
            table.View?.Remove();
        }
        Tables.Clear();
        Evening.Clear();
        Names.Clear();
        Friends.Clear();
        Near = null;
        _asked = false;
        _nextLook = 0f;
        _tellAt = float.PositiveInfinity;
    }
}
