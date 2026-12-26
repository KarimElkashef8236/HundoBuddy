using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HundoBuddy;
using UnityEngine;
using static HundoBuddyTests.Program;
using Random = System.Random;

namespace HundoBuddyTests;

/// <summary>The games at the table, rock, paper, scissors with the hands, and leaving together.</summary>
internal static class BoardGamesTests
{
    private const byte Ann = 1, Ben = 2, Cat = 3;

    private static readonly Func<byte, bool> Everyone = _ => true;

    public static void Run()
    {
        Rules();
        Computer();
        Messages();
        Moves();
        Crossing();
        SignsAtTheTable();
        Layout();
        Words();
        Shaking();
        Showing();
        Duels();
        Leaving();
        Numbers();
        Pointing();
    }

    private static ulong Bits(params int[] places) => places.Aggregate(0UL, (all, place) => all | (1UL << place));

    // Plays columns one after the other, the first side first.
    private static void Drop(string columns, out ulong first, out ulong second)
    {
        first = second = 0;
        for (int i = 0; i < columns.Length; i++)
        {
            int column = columns[i] - '0';
            ulong stone = 1UL << FourInARow.Place(column, FourInARow.Height(first | second, column));
            if (i % 2 == 0) first |= stone; else second |= stone;
        }
    }

    private static void Rules()
    {
        int[][] lines =
        {
            new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 }, new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 },
            new[] { 0, 4, 8 }, new[] { 2, 4, 6 },
        };
        int right = 0;
        for (ulong stones = 0; stones < 512; stones++)
        {
            ulong expected = lines.Where(line => line.All(square => Stones.Has(stones, square))).Aggregate(0UL, (all, line) => all | Bits(line));
            right += Noughts.Line(stones) == expected ? 1 : 0;
        }
        Check("noughts: every line on every board", right == 512, right.ToString());
        Check("noughts: where a piece can go", Noughts.CanPlace(Bits(4), 0) && !Noughts.CanPlace(Bits(4), 4) && !Noughts.CanPlace(0, -1)
                                               && !Noughts.CanPlace(0, 9) && Noughts.IsFull(511) && !Noughts.IsFull(510));

        // Against the plain way of looking for four: from every place in every direction.
        var random = new Random(5);
        int same = 0, won = 0;
        const int Games = 3000;
        for (int game = 0; game < Games; game++)
        {
            ulong first = 0, second = 0;
            for (int i = random.Next(6, 43); i > 0; i--)
            {
                int column = random.Next(7);
                if (FourInARow.CanDrop(first | second, column))
                {
                    ulong stone = 1UL << FourInARow.Place(column, FourInARow.Height(first | second, column));
                    if (i % 2 == 0) first |= stone; else second |= stone;
                }
            }
            ulong expected = PlainFour(first);
            won += expected != 0 ? 1 : 0;
            same += FourInARow.Line(first) == expected && FourInARow.HasFour(first) == (expected != 0) ? 1 : 0;
        }
        Check("four: the same lines as looking place by place", same == Games && won > 200, $"{same} of {Games}, {won} won");
        Drop("333333", out ulong a, out ulong b);
        Check("four: a full column takes no more", !FourInARow.CanDrop(a | b, 3) && FourInARow.CanDrop(a | b, 2) && FourInARow.Height(a | b, 3) == 6
                                                   && !FourInARow.CanDrop(0, 7) && !FourInARow.CanDrop(0, -1));
        ulong everything = 0;
        for (int column = 0; column < 7; column++) everything |= 0x3FUL << (column * 7);
        Check("four: full", FourInARow.IsFull(everything) && !FourInARow.IsFull(everything & ~(1UL << FourInARow.Place(6, 5))));
        Check("four: no line from the top of one column to the next", !FourInARow.HasFour(Bits(4, 5, 7, 8)) && FourInARow.HasFour(Bits(2, 3, 4, 5)));

        Check("signs: who beats whom", Signs.Compare(HandSign.Rock, HandSign.Scissors) > 0 && Signs.Compare(HandSign.Scissors, HandSign.Paper) > 0
                                       && Signs.Compare(HandSign.Paper, HandSign.Rock) > 0 && Signs.Compare(HandSign.Rock, HandSign.Paper) < 0
                                       && Signs.Compare(HandSign.Paper, HandSign.Scissors) < 0 && Signs.Compare(HandSign.Scissors, HandSign.Rock) < 0
                                       && Signs.Compare(HandSign.Rock, HandSign.Rock) == 0 && Signs.Compare(HandSign.None, HandSign.Rock) == 0);
    }

    private static ulong PlainFour(ulong stones)
    {
        ulong found = 0;
        foreach ((int x, int y) in new[] { (1, 0), (0, 1), (1, 1), (1, -1) })
        {
            for (int column = 0; column < 7; column++)
            {
                for (int row = 0; row < 6; row++)
                {
                    var line = Enumerable.Range(0, 4).Select(i => (Column: column + i * x, Row: row + i * y)).ToArray();
                    if (line.All(p => p.Column < 7 && p.Row >= 0 && p.Row < 6 && Stones.Has(stones, FourInARow.Place(p.Column, p.Row))))
                    {
                        found |= Bits(line.Select(p => FourInARow.Place(p.Column, p.Row)).ToArray());
                    }
                }
            }
        }
        return found;
    }

    private static void Computer()
    {
        var random = new Random(7);
        bool wins = true, saves = true;
        for (int i = 0; i < 50; i++)
        {
            wins &= Noughts.Think(Bits(0, 1), Bits(3, 4), random) == 2;
            saves &= Noughts.Think(Bits(0, 8), Bits(3, 4), random) == 5;
        }
        Check("computer: takes three in a row, before it saves itself", wins);
        Check("computer: doesn't let you have three in a row", saves);
        Check("computer: nothing to do on a full board", Noughts.Think(511, 0, random) == -1);

        int[] noughts = Play(400, random, (mine, theirs) => Noughts.Think(mine, theirs, random), (mine, theirs) => Any(9, s => Noughts.CanPlace(mine | theirs, s), random),
            (all, move) => move, s => Noughts.Line(s) != 0, Noughts.IsFull);
        Check("computer: hardly ever loses noughts to somebody who doesn't think", noughts[1] < 40 && noughts[0] > 250, string.Join("/", noughts));

        // Two corners across from each other, with the computer in between: only a side would save it now.
        int traps = 0;
        for (int i = 0; i < 100; i++)
        {
            traps += Noughts.Think(Bits(4), Bits(0, 8), random) % 2 == 0 ? 1 : 0;
        }
        Check("computer: can be beaten at noughts", traps > 50, traps.ToString());

        Drop("0101", out ulong mineFour, out ulong theirsFour);
        Drop("01010", out ulong three, out _);
        Check("computer: sees four in a row coming", FourInARow.Think(theirsFour, three, random) == 0);
        Check("computer: takes four in a row", FourInARow.Think(three, theirsFour, random) == 0 && FourInARow.HasFour(three | (1UL << 3)));
        // Two in the middle of an empty bottom row: whoever gets a third one there has two ways to finish.
        Check("computer: sees two threats at once coming", FourInARow.Think(Bits(FourInARow.Place(3, 1)), Bits(FourInARow.Place(3, 0), FourInARow.Place(2, 0)), random) is 1 or 4);

        int slowest = 0;
        int[] four = Play(60, random, (mine, theirs) =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                int move = FourInARow.Think(mine, theirs, random);
                slowest = Math.Max(slowest, (int)watch.ElapsedMilliseconds);
                return move;
            }, (mine, theirs) => Any(7, c => FourInARow.CanDrop(mine | theirs, c), random),
            (all, move) => FourInARow.Place(move, FourInARow.Height(all, move)), FourInARow.HasFour, FourInARow.IsFull);
        Check("computer: always beats somebody who doesn't think at four in a row", four[0] == 60, string.Join("/", four));
        Check("computer: thinks quickly", slowest < 60, slowest + " ms");
    }

    // Wins of the computer, wins of the other one, draws. They take turns in beginning.
    private static int[] Play(int games, Random random, Func<ulong, ulong, int> computer, Func<ulong, ulong, int> other,
        Func<ulong, int, int> place, Func<ulong, bool> hasWon, Func<ulong, bool> isFull)
    {
        var results = new int[3];
        for (int game = 0; game < games; game++)
        {
            ulong mine = 0, theirs = 0;
            for (int turn = game % 2; ; turn = 1 - turn)
            {
                int move = turn == 0 ? computer(mine, theirs) : other(theirs, mine);
                ulong stone = 1UL << place(mine | theirs, move);
                if (turn == 0) mine |= stone; else theirs |= stone;
                if (hasWon(turn == 0 ? mine : theirs)) { results[turn]++; break; }
                if (isFull(mine | theirs)) { results[2]++; break; }
            }
        }
        return results;
    }

    private static int Any(int count, Func<int, bool> can, Random random)
    {
        int[] free = Enumerable.Range(0, count).Where(can).ToArray();
        return free[random.Next(free.Length)];
    }

    private static BoardState Start(BoardGame game, bool friend = true, Evening evening = null) =>
        BoardPlay.Choose(BoardPlay.Open(default, Ann, 3), Ann, game, friend, Everyone, evening ?? new Evening());

    private static BoardState Then(BoardState state, byte who, int place, Evening evening = null)
    {
        bool ok = BoardPlay.TryMove(state, who, place, Everyone, evening ?? new Evening(), out BoardState next);
        return ok ? next : throw new InvalidOperationException($"{who} can't put a piece at {place}");
    }

    private static void Messages()
    {
        var random = new Random(3);
        int same = 0;
        const int Count = 2000;
        for (int i = 0; i < Count; i++)
        {
            long table = ((long)random.Next(1 << 24) << 24) | (uint)random.Next(1, 1 << 24);
            var state = new BoardState
            {
                Version = (ushort)random.Next(1, 65536), Author = (byte)random.Next(256), Game = (BoardGame)random.Next(5), Turned = (byte)random.Next(8),
                First = new Seat((SeatKind)random.Next(3), (byte)random.Next(256)), Second = new Seat((SeatKind)random.Next(3), (byte)random.Next(256)),
                Starter = (byte)random.Next(2), FirstWins = (byte)random.Next(128), SecondWins = (byte)random.Next(128),
            };
            if (state.Game == BoardGame.Signs)
            {
                state.FirstSign = (HandSign)random.Next(4);
                state.SecondSign = (HandSign)random.Next(4);
                state.FirstRounds = (byte)random.Next(4);
                state.SecondRounds = (byte)random.Next(4);
            }
            for (int stones = random.Next(43); stones > 0 && state.Game is BoardGame.Noughts or BoardGame.Four; stones--)
            {
                int place = random.Next(state.Game == BoardGame.Four ? 7 : 9);
                if (BoardPlay.CanPut(state, place))
                {
                    ulong stone = 1UL << (state.Game == BoardGame.Four ? FourInARow.Place(place, FourInARow.Height(state.AllStones, place)) : place);
                    if (random.Next(2) == 0) state.FirstStones |= stone; else state.SecondStones |= stone;
                    state.Last = (byte)place;
                }
            }
            BoardCodec.Pack(table, state, out Vector3 position, out Quaternion rotation);
            bool whole = new[] { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, rotation.w }.All(f => f >= 0f && f < 1 << 24 && f == (int)f);
            same += whole && BoardCodec.Unpack(position, rotation, out long there, out BoardState got) && there == table
                    && !got.Replaces(state) && !state.Replaces(got) && got.AllStones == state.AllStones ? 1 : 0;
        }
        Check("board message: every game arrives as it was sent", same == Count, $"{same} of {Count}");

        BoardCodec.Pack(77, Start(BoardGame.Four), out Vector3 at, out Quaternion way);
        bool Refused(Vector3 p, Quaternion r) => !BoardCodec.Unpack(p, r, out _, out _);
        Check("board message: nonsense is refused", Refused(new Vector3(0f, 0f, at.z), way) && Refused(new Vector3(at.x + 0.5f, 0f, at.z), way)
            && Refused(at, new Quaternion(-1f, way.y, way.z, way.w)) && Refused(at, new Quaternion(way.x, way.y, way.z, 1 << 24)) && Refused(at, new Quaternion(way.x, 0f, 0f, 0f))
            && Refused(new Vector3(at.x, at.y, 0f), way) && !Refused(at, way));

        BoardCodec.PackSign(1L << 47 | 5, 65535 << 8 | 255, 1, 200, HandSign.Scissors, out at, out way);
        Check("board message: a sign arrives as it was sent", BoardCodec.UnpackSign(at, way, out long table2, out int stamp, out int side, out byte player, out HandSign sign)
            && table2 == (1L << 47 | 5) && stamp == (65535 << 8 | 255) && side == 1 && player == 200 && sign == HandSign.Scissors
            && !BoardCodec.UnpackSign(at, new Quaternion(1f, 200f, 0f, 0f), out _, out _, out _, out _, out _)
            && !BoardCodec.UnpackSign(at, new Quaternion(2f, 200f, 1f, 0f), out _, out _, out _, out _, out _));
    }

    private static void Moves()
    {
        BoardState state = Start(BoardGame.Noughts);
        Check("table: whoever chooses begins, and a friend may sit down", state.First.Is(Ann) && state.Second.Kind == SeatKind.Open && BoardPlay.Turn(state) == 0);
        Check("table: nobody moves for somebody else", !BoardPlay.TryMove(state, Ben, 4, Everyone, new Evening(), out _));
        state = Then(state, Ann, 4);
        Check("table: one move at a time", !BoardPlay.TryMove(state, Ann, 0, Everyone, new Evening(), out _) && !BoardPlay.TryMove(state, Ben, 4, Everyone, new Evening(), out _));
        state = Then(state, Ben, 0);
        Check("table: the friend's first move takes the other side", state.Second.Is(Ben) && !BoardPlay.TryMove(state, Cat, 1, Everyone, new Evening(), out _));

        var evening = new Evening();
        state = Start(BoardGame.Noughts, true, evening);
        foreach ((byte who, int place) in new[] { (Ann, 0), (Ben, 3), (Ann, 1), (Ben, 4), (Ann, 2) }) state = Then(state, who, place, evening);
        Check("table: three in a row wins and counts", BoardPlay.Winner(state) == 0 && BoardPlay.Line(state) == 7 && state.FirstWins == 1 && state.SecondWins == 0
            && BoardPlay.Turn(state) == BoardPlay.Nobody && !BoardPlay.TryMove(state, Ben, 5, Everyone, evening, out _));
        state = BoardPlay.Again(state, Ben, Everyone, evening);
        Check("table: in the next game the other one begins", BoardPlay.Turn(state) == 1 && state.AllStones == 0 && state.FirstWins == 1);
        state = BoardPlay.Choose(BoardPlay.ToMenu(state, Ben), Ben, BoardGame.Four, true, Everyone, evening);
        Check("table: another game keeps the sides and the score", state.First.Is(Ann) && state.Second.Is(Ben) && state.FirstWins == 1 && state.Starter == 0);
        Check("table: a friend who left makes room", BoardPlay.TryMove(state, Cat, 3, id => id != Ann, evening, out BoardState sat) && sat.First.Is(Cat) && sat.FirstWins == 0);

        // Alone.
        BoardState alone = Start(BoardGame.Four, friend: false);
        Check("table: alone you play the computer", alone.Second.Kind == SeatKind.Computer && BoardPlay.IsComputersSide(alone, Ann, Everyone));
        alone = Then(alone, Ann, 3);
        Check("table: only your own game moves for the computer", !BoardPlay.TryComputer(alone, Ben, new Random(1), new Evening(), out _)
            && BoardPlay.TryComputer(alone, Ann, new Random(1), new Evening(), out BoardState answered) && BoardPlay.Turn(answered) == 0 && Stones.Count(answered.SecondStones) == 1);
        Check("table: from the computer to a friend and back", BoardPlay.TrySwitch(alone, Ann, Everyone, new Evening(), out BoardState open) && open.Second.Kind == SeatKind.Open
            && open.AllStones == 0 && BoardPlay.TrySwitch(open, Ann, Everyone, new Evening(), out BoardState back) && back.Second.Kind == SeatKind.Computer);
        BoardState away = BoardPlay.PutAway(alone, Ann);
        Check("table: put away and opened again, as if new", away.Game == BoardGame.Away && BoardPlay.Open(away, Ben, 1).Version == away.Version + 1
            && BoardPlay.Choose(BoardPlay.Open(away, Ben, 1), Ben, BoardGame.Four, true, Everyone, new Evening()).First.Is(Ben));

        // Taking back.
        var undo = new TakeBack();
        BoardState before = Start(BoardGame.Noughts), after = Then(before, Ann, 4);
        undo.Moved(before, after);
        Check("undo: before the friend has moved", undo.CanUndo(after) && undo.TryUndo(after, Ann, out BoardState undone) && undone.AllStones == 0
            && undone.Replaces(after) && BoardPlay.Turn(undone) == 0 && !undo.CanUndo(undone));
        undo.Moved(before, after);
        Check("undo: not once they have", !undo.CanUndo(Then(after, Ben, 0)));
        before = Then(Start(BoardGame.Noughts, false), Ann, 0);
        undo.Moved(Start(BoardGame.Noughts, false), before);
        BoardPlay.TryComputer(before, Ann, new Random(2), new Evening(), out after);
        undo.Answered(before, after);
        Check("undo: takes the computer's answer back as well", undo.TryUndo(after, Ann, out undone) && undone.AllStones == 0 && undone.Version == after.Version + 1);
        Check("undo: a won game stays won", !Won().CanUndo(_won));
    }

    private static BoardState _won;

    private static TakeBack Won()
    {
        var evening = new Evening();
        BoardState state = Start(BoardGame.Noughts, true, evening);
        foreach ((byte who, int place) in new[] { (Ann, 0), (Ben, 3), (Ann, 1), (Ben, 4) }) state = Then(state, who, place, evening);
        _won = Then(state, Ann, 2, evening);
        var undo = new TakeBack();
        undo.Moved(state, _won);
        return undo;
    }

    /// <summary>Two games that press things at random, with messages that take a while, always end up with the same board.</summary>
    private static void Crossing()
    {
        int agreed = 0, played = 0, sameScore = 0;
        const int Evenings = 300;
        for (int seed = 0; seed < Evenings; seed++)
        {
            var random = new Random(seed);
            var states = new BoardState[2];
            var evenings = new[] { new Evening(), new Evening() };
            var picks = new[] { new SignPicks(), new SignPicks() };
            var undos = new[] { new TakeBack(), new TakeBack() };
            var post = new[] { new Queue<(int At, object Mail)>(), new Queue<(int At, object Mail)>() }; // To each of them, in order.

            void Take(int i, BoardState next)
            {
                if (next.Replaces(states[i])) states[i] = next;
            }
            void Send(int from, int now, object mail) => post[1 - from].Enqueue((now + random.Next(1, 8), mail));
            void LookAtSigns(int i, int now)
            {
                while (states[i].Game == BoardGame.Signs && picks[i].Both(states[i].Stamp))
                {
                    int stamp = states[i].Stamp;
                    BoardState next = BoardPlay.Reveal(states[i], Seat.Of(picks[i].Player(0)), picks[i].For(stamp, 0), Seat.Of(picks[i].Player(1)), picks[i].For(stamp, 1), evenings[i]);
                    Take(i, next);
                    Send(i, now, next);
                }
            }

            for (int now = 0; now < 500; now++)
            {
                for (int i = 0; i < 2; i++)
                {
                    byte me = (byte)(i + 1);
                    while (post[i].Count > 0 && post[i].Peek().At <= now)
                    {
                        switch (post[i].Dequeue().Mail)
                        {
                            case BoardState news:
                                evenings[i].Read(news);
                                Take(i, news);
                                break;
                            case ValueTuple<int, int, byte, HandSign> pick:
                                picks[i].Add(pick.Item1, pick.Item2, pick.Item3, pick.Item4);
                                break;
                        }
                        LookAtSigns(i, now);
                    }
                    if (now > 480 || random.Next(4) != 0) continue; // Then it gets quiet.
                    BoardState state = states[i], next;
                    int what = random.Next(40);
                    if (state.Game == BoardGame.Away) next = BoardPlay.Open(state, me, 0);
                    else if (state.Game == BoardGame.Menu) next = BoardPlay.Choose(state, me, (BoardGame)random.Next(2, 5), true, Everyone, evenings[i]);
                    else if (what == 0) next = BoardPlay.ToMenu(state, me);
                    else if (what == 1) next = BoardPlay.PutAway(state, me);
                    else if (what == 2 || BoardPlay.Winner(state) != BoardPlay.Nobody) next = BoardPlay.Again(state, me, Everyone, evenings[i]);
                    else if (what == 3 && undos[i].TryUndo(state, me, out next)) { }
                    else if (state.Game == BoardGame.Signs)
                    {
                        int side = BoardPlay.SideFor(state, me, Everyone);
                        var sign = Signs.Any(random);
                        if (side >= 0 && picks[i].Add(state.Stamp, side, me, sign))
                        {
                            Send(i, now, (state.Stamp, side, me, sign));
                            LookAtSigns(i, now);
                        }
                        continue;
                    }
                    else if (BoardPlay.TryMove(state, me, random.Next(9), Everyone, evenings[i], out next)) { undos[i].Moved(state, next); played++; }
                    else continue;
                    Take(i, next);
                    Send(i, now, next);
                }
            }
            agreed += !states[0].Replaces(states[1]) && !states[1].Replaces(states[0]) && post.All(p => p.Count == 0) ? 1 : 0;
            BoardState one = states[0], two = states[0];
            one.First = two.First = Seat.Of(Ann);
            one.Second = two.Second = Seat.Of(Ben);
            evenings[0].Write(ref one);
            evenings[1].Write(ref two);
            sameScore += one.FirstWins == two.FirstWins && one.SecondWins == two.SecondWins ? 1 : 0;
        }
        Check("crossing: both games always show the same board", agreed == Evenings && played > Evenings * 20, $"{agreed} of {Evenings}, {played} moves");
        Check("crossing: and the same score", sameScore == Evenings, $"{sameScore} of {Evenings}");
    }

    private static void SignsAtTheTable()
    {
        var picks = new SignPicks();
        BoardState state = Start(BoardGame.Signs);
        Check("signs: nothing is shown before both have chosen", picks.Add(state.Stamp, 0, Ann, HandSign.Rock) && !picks.Both(state.Stamp) && picks.For(state.Stamp, 1) == HandSign.None);
        Check("signs: the first choice counts", !picks.Add(state.Stamp, 0, Ann, HandSign.Paper) && picks.For(state.Stamp, 0) == HandSign.Rock);
        Check("signs: both are there", picks.Add(state.Stamp, 1, Ben, HandSign.Scissors) && picks.Both(state.Stamp));
        var evening = new Evening();
        BoardState Round(BoardState from, HandSign a, HandSign b) => BoardPlay.Reveal(from, Seat.Of(Ann), a, Seat.Of(Ben), b, evening);
        BoardState one = Round(state, HandSign.Rock, HandSign.Scissors);
        Check("signs: a round", one.FirstRounds == 1 && one.SecondRounds == 0 && one.Second.Is(Ben) && !picks.Both(one.Stamp) && one.Author == 0);
        BoardState draw = Round(one, HandSign.Rock, HandSign.Rock);
        Check("signs: a draw counts for nobody", draw.FirstRounds == 1 && draw.SecondRounds == 0 && draw.Replaces(one));
        BoardState end = Round(Round(draw, HandSign.Paper, HandSign.Rock), HandSign.Paper, HandSign.Rock);
        Check("signs: three rounds win", BoardPlay.Winner(end) == 0 && end.FirstWins == 1);
        BoardState next = Round(end, HandSign.Paper, HandSign.Scissors);
        Check("signs: then it starts over", next.FirstRounds == 0 && next.SecondRounds == 1 && next.FirstWins == 1 && BoardPlay.Winner(next) == BoardPlay.Nobody);
    }

    private static void Layout()
    {
        bool squares = true, holes = true;
        for (int square = 0; square < 9; square++)
        {
            Vector2 middle = BoardLayout.SquareMiddle(square);
            squares &= BoardLayout.SquareAt(middle.x + 45f, middle.y - 45f) == square && BoardLayout.SquareAt(middle.x - 45f, middle.y + 45f) == square;
        }
        for (int column = 0; column < 7; column++)
        {
            Vector2 low = BoardLayout.HoleMiddle(column, 0f), top = BoardLayout.HoleMiddle(column, 6f);
            holes &= BoardLayout.ColumnAt(low.x + 20f, low.y) == column && BoardLayout.ColumnAt(top.x - 20f, top.y) == column;
        }
        Check("layout: squares", squares && BoardLayout.SquareAt(151f, 0f) == -1 && BoardLayout.SquareAt(0f, -151f) == -1 && BoardLayout.SquareAt(-140f, 140f) == 0);
        Check("layout: columns", holes && BoardLayout.ColumnAt(197f, 50f) == -1 && BoardLayout.ColumnAt(0f, -5f) == -1 && BoardLayout.ColumnAt(0f, 500f) == -1);
        foreach (BoardGame game in new[] { BoardGame.Menu, BoardGame.Noughts, BoardGame.Four, BoardGame.Signs })
        {
            List<BoardLayout.Spot> spots = BoardLayout.Buttons(game);
            spots.Add(BoardLayout.WordsSpot);
            bool apart = true;
            foreach (BoardLayout.Spot spot in spots)
            {
                apart &= Math.Abs(spot.X) + spot.Width / 2f <= BoardLayout.PanelWidth / 2f && Math.Abs(spot.Y) + spot.Height / 2f <= BoardLayout.PanelHeight / 2f;
                apart &= spots.All(other => other.Button == spot.Button || Math.Abs(other.X - spot.X) >= (other.Width + spot.Width) / 2f
                                            || Math.Abs(other.Y - spot.Y) >= (other.Height + spot.Height) / 2f);
                apart &= spot.Button == BoardButton.None || BoardLayout.ButtonAt(spots, spot.X, spot.Y) == spot.Button;
            }
            Check($"layout: the buttons of {game} lie side by side on the panel", apart && spots.Count > 3);
        }
        Check("layout: which side of the table you are on", BoardLayout.Facing(10f, -1, 45f) == 0 && BoardLayout.Facing(50f, -1, 45f) == 1 && BoardLayout.Facing(-50f, -1, 45f) == 7
            && BoardLayout.Facing(25f, 0, 45f) == 0 && BoardLayout.Facing(35f, 0, 45f) == 1 && BoardLayout.Facing(340f, 0, 45f) == 0
            && BoardLayout.Facing(100f, 0, 180f) == 0 && BoardLayout.Facing(125f, 0, 180f) == 4 && BoardLayout.Facing(-170f, 4, 180f) == 4);
    }

    private static void Words()
    {
        string Name(byte id) => id == Ann ? "Ann" : id == Ben ? "Ben" : "Cat";
        string Status(BoardState state, byte me, params bool[] picked) => BoardWords.Status(state, me, Everyone, Name, picked.Length == 2 ? picked : new bool[2]);
        BoardState state = Start(BoardGame.Noughts);
        Check("words: turns", Status(state, Ann) == "Your turn" && Status(state, Ben) == "Ann's turn" && Status(Then(state, Ann, 0), Ann) == "Waiting for a friend's first move"
            && Status(Then(state, Ann, 0), Ben) == "Your turn. Sit down with a first move" && Status(Then(Start(BoardGame.Noughts, false), Ann, 0), Ann) == "The computer is thinking"
            && BoardWords.Status(state, Ben, id => id != Ann, Name, new bool[2]) == "Your turn. Sit down with a first move"
            && BoardWords.Status(Then(Then(state, Ann, 0), Ben, 1), Ben, id => id != Ann, Name, new bool[2]) == "Ann has left",
            BoardWords.Status(Then(Then(state, Ann, 0), Ben, 1), Ben, id => id != Ann, Name, new bool[2]));
        Won();
        Check("words: the end", Status(_won, Ann) == "You win!" && Status(_won, Ben) == "Ann wins!" && BoardWords.Score(_won, Ann, Name) == "You 1 : 0 Ben"
            && BoardWords.Score(_won, Ben, Name) == "You 0 : 1 Ann" && BoardWords.Score(_won, Cat, Name) == "Ann 1 : 0 Ben" && BoardWords.Score(state, Ann, Name) == "");
        BoardState signs = Start(BoardGame.Signs);
        BoardState round = BoardPlay.Reveal(signs, Seat.Of(Ann), HandSign.Rock, Seat.Of(Ben), HandSign.Paper, new Evening());
        Check("words: rock, paper, scissors", Status(signs, Ann) == "Choose one. Three rounds win" && Status(signs, Ann, true, false) == "Waiting for a friend"
            && Status(round, Ann, true, false) == "Waiting for Ben" && Status(round, Ann, false, true) == "Ben wins the round" && Status(round, Ben) == "You win the round");
    }

    // ---------- Rock, paper, scissors with the hands ----------

    /// <summary>Moves a hand at 90 frames a second and returns how far the counter got.</summary>
    private static int Most(float seconds, Func<float, Vector3> place, Func<float, bool> fist = null)
    {
        var counter = new ShakeCounter();
        var random = new Random(1);
        int most = 0;
        for (float t = 0f; t < seconds; t += 1f / 90f)
        {
            Vector3 trembling = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 0.003f;
            counter.Step(100f + t, place(t) + trembling, fist == null || fist(t));
            most = Math.Max(most, counter.Count);
        }
        return most;
    }

    private static Vector3 Bob(float t, float high, float every) => new(0.2f, -0.4f - high * 0.5f * (1f - (float)Math.Cos(t / every * 2.0 * Math.PI)), 0.35f);

    private static void Shaking()
    {
        bool all = true;
        string which = "";
        foreach (float high in new[] { 0.1f, 0.18f, 0.3f })
        {
            foreach (float every in new[] { 0.32f, 0.5f, 0.8f })
            {
                int most = Most(3f * every + 0.1f, t => Bob(Math.Min(t, 2.5f * every), high, every));
                all &= most == 3;
                which += most;
            }
        }
        Check("shake: three times, small and large, quick and slow", all, which);
        // You raise your fist, wait until your friend has done so too, and then begin. A hand is never quite still.
        Check("shake: after waiting with a raised fist", Most(4.4f, t => Bob(Mathf.Clamp(t - 3f, 0f, 1.25f), 0.17f, 0.5f)) == 3);
        Check("shake: also when it moved aside and sank a little meanwhile", Most(4.4f, t => Bob(Mathf.Clamp(t - 3f, 0f, 1.25f), 0.17f, 0.5f)
            + new Vector3(0.04f, -0.004f, 0.04f) * Math.Min(t, 3f)) == 3);
        Check("shake: twice isn't enough", Most(2.2f, t => Bob(Math.Min(t, 1f), 0.2f, 0.5f)) == 2);
        // Down for the last time, and the hand opens on the way.
        Check("shake: the hand may open in the last stroke", Most(1.6f, t => Bob(Math.Min(t, 1.25f), 0.2f, 0.5f), t => t < 1.15f) == 3);
        Check("shake: an open hand doesn't count", Most(3f, t => Bob(t, 0.2f, 0.5f), _ => false) == 0);
        Check("shake: a high five", Most(2f, t => new Vector3(0.2f, 0.1f + 0.25f * Math.Min(1f, t * 3f), 0.3f + 0.3f * (float)Math.Sin(Math.Min(t, 1f) * 3.1f))) == 0);
        Check("shake: knocking three times", Most(2f, t => new Vector3(0.2f, 0f - 0.02f * (float)Math.Abs(Math.Sin(t * 9f)), 0.4f + 0.12f * (float)Math.Abs(Math.Sin(t * 9f)))) == 0);
        Check("shake: waving a fist sideways", Most(3f, t => new Vector3(0.3f * (float)Math.Sin(t * 9f), 0.2f - 0.06f * (float)Math.Abs(Math.Sin(t * 9f)), 0.3f)) == 0);
        Check("shake: the hands of somebody who walks", Most(5f, t => new Vector3(0.2f, -0.5f + 0.025f * (float)Math.Sin(t * 11f), 0.1f + 0.1f * (float)Math.Sin(t * 5.5f))) == 0);
        Check("shake: slowly up and down, as if carrying something", Most(9f, t => Bob(t, 0.25f, 2.4f)) <= 1);
        Check("shake: the view is recentred", Most(2f, t => Bob(t, 0.2f, 0.5f) + (t > 1f ? new Vector3(0f, -0.4f, 0f) : Vector3.zero)) < 3);
    }

    private static HandSign Reads(float index, Func<float, float[]> hand, out float took)
    {
        var reader = new SignReader();
        reader.Begin(10f, index);
        for (took = 0f; took < 2f; took += 1f / 90f)
        {
            HandSign sign = reader.Step(10f + took, hand(took));
            if (sign != HandSign.None) return sign;
        }
        return HandSign.None;
    }

    private static void Showing()
    {
        float[] Hand(float index, float others) => new[] { 0.5f, index, others, others, others };
        float Opens(float t, float from, float to) => Mathf.Lerp(from, to, t / 0.12f);
        Check("sign: a fist is a rock", Reads(0.6f, _ => Hand(0.6f, 1f), out float rock) == HandSign.Rock && rock < 1f, rock.ToString("0.00"));
        Check("sign: an opening hand is paper", Reads(0.6f, t => Hand(Opens(t, 0.6f, 0f), Opens(t, 1f, 0f)), out float paper) == HandSign.Paper && paper < 0.5f, paper.ToString("0.00"));
        Check("sign: on Touch controllers the index finger alone is scissors", Reads(0.6f, t => Hand(Opens(t, 0.6f, 0f), 1f), out _) == HandSign.Scissors);
        Check("sign: with single fingers it is two", Reads(0.9f, t => new[] { 0.8f, Opens(t, 0.9f, 0.05f), Opens(t, 0.9f, 0.05f), 0.9f, 0.9f }, out _) == HandSign.Scissors);
        Check("sign: letting go of the trigger isn't scissors", Reads(1f, t => Hand(Opens(t, 1f, 0.45f), 1f), out _) == HandSign.Rock);
        // The index finger is often quicker than the grip.
        Check("sign: paper with a quick index finger", Reads(0.6f, t => Hand(0f, t < 0.1f ? 1f : Opens(t - 0.1f, 1f, 0f)), out _) == HandSign.Paper);
        Check("sign: made up its mind late", Reads(0.6f, t => Hand(0.6f, t < 0.5f ? 1f : 0f), out _) == HandSign.Paper);

        Check("thumb: up", ThumbsUp.Is(new[] { 0f, 1f, 1f, 1f, 1f }, 0.95f) && ThumbsUp.Is(new[] { 0.1f, 0.4f, 0.9f, 0.9f, 0.9f }, 0.8f));
        Check("thumb: a fist, an open hand, or a thumb to the side isn't one", !ThumbsUp.Is(new[] { 0.8f, 1f, 1f, 1f, 1f }, 1f) && !ThumbsUp.Is(new[] { 0f, 0f, 0f, 0f, 0f }, 1f)
            && !ThumbsUp.Is(new[] { 0f, 1f, 1f, 1f, 1f }, 0.3f) && !ThumbsUp.Is(new[] { 0f, 1f, 1f, 1f, 1f }, -1f));
        var thumb = new ThumbsUp();
        Check("thumb: it has to stay", thumb.Step(5f, true) == 0f && thumb.Step(5.5f, true) < 1f && thumb.Step(5.6f, false) == 0f && thumb.Step(5.7f, true) == 0f
            && thumb.Step(6.5f, true) == 1f);
    }

    /// <summary>Two games with a delay between them.</summary>
    private static string Duel(float secondLater, HandSign? first, HandSign? second, float delay)
    {
        var rounds = new[] { new DuelRound(), new DuelRound() };
        var post = new List<(float At, int To, HandSign Sign, bool Answers)>(); // None says "ready".
        float[] ready = { 1f, 1f + secondLater };
        var signs = new[] { first, second };
        var done = new[] { "", "" };
        bool[] shook = new bool[2], showed = new bool[2];
        for (float now = 0f; now < 9f; now += 1f / 72f)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!shook[i] && now >= ready[i])
                {
                    shook[i] = true;
                    post.Add((now + delay, 1 - i, HandSign.None, rounds[i].Ready(now)));
                }
                if (shook[i] && !showed[i] && now >= ready[i] + 0.4f && signs[i] != null)
                {
                    showed[i] = true;
                    rounds[i].Show(signs[i].Value);
                    post.Add((now + delay, 1 - i, signs[i].Value, false));
                }
                foreach ((float at, int to, HandSign sign, bool answers) mail in post.Where(m => m.At <= now && m.To == i).ToArray())
                {
                    if (mail.sign == HandSign.None) rounds[i].TheirReady(now, mail.answers); else rounds[i].TheyShow(mail.sign);
                    post.Remove(mail);
                }
                switch (rounds[i].Step(now))
                {
                    case DuelRound.News.Reveals:
                        done[i] += Signs.Compare(rounds[i].Mine, rounds[i].Theirs).ToString("+0;-0;0");
                        rounds[i].Clear();
                        break;
                    case DuelRound.News.Fails:
                        done[i] += "x";
                        rounds[i].Clear();
                        break;
                }
            }
        }
        return done[0] + "/" + done[1];
    }

    private static void Duels()
    {
        Check("duel: both games see the same round", Duel(0f, HandSign.Rock, HandSign.Paper, 0.06f) == "-1/+1" && Duel(0.5f, HandSign.Rock, HandSign.Scissors, 0.1f) == "+1/-1"
            && Duel(0.8f, HandSign.Paper, HandSign.Paper, 0.2f) == "0/0", Duel(0f, HandSign.Rock, HandSign.Paper, 0.06f));
        Check("duel: one fist alone starts nothing", Duel(100f, HandSign.Rock, HandSign.Rock, 0.06f) == "/" && Duel(3f, HandSign.Rock, HandSign.Rock, 0.06f) == "/");
        Check("duel: a hand that is gone ends it for both", Duel(0.2f, HandSign.Rock, null, 0.06f) == "x/x", Duel(0.2f, HandSign.Rock, null, 0.06f));
        int agree = 0, played = 0, tries = 0;
        string apart = "";
        foreach (float delay in new[] { 0.02f, 0.06f, 0.1f, 0.2f, 0.4f })
        {
            for (float later = 0f; later < 1.6f; later += 0.01f)
            {
                string both = Duel(later, HandSign.Rock, HandSign.Paper, delay);
                tries++;
                played += both == "-1/+1" ? 1 : 0;
                agree += both == "-1/+1" || both == "/" ? 1 : 0;
                apart += both == "-1/+1" || both == "/" ? "" : $" {later:F2} s with {delay:F2}: {both}";
            }
        }
        Check("duel: never a round for one of you only, however late the second one is", agree == tries && played > tries / 2 && played < tries, $"{agree} of {tries}, {played} played{apart}");
        DuelMatch mine = new(), theirs = new();
        mine.Prepare(1f);
        mine.Round(1f, 1);
        mine.Round(5f, 1);
        theirs.Round(1f, -1); // They missed the second one.
        theirs.Agree(mine.Theirs, mine.Mine);
        Check("duel: a missed round is made up for", theirs.Mine == 0 && theirs.Theirs == 2 && theirs.Winner == 0);
        mine.Round(9f, 1);
        Check("duel: three rounds win, and then it starts over", mine.Winner == 1 && Prepared(mine, 12f).Mine == 0);
        mine.Round(12f, -1);
        Check("duel: a match from long ago is over", Prepared(mine, 30f).Theirs == 1 && Prepared(mine, 200f).Theirs == 0);
    }

    private static DuelMatch Prepared(DuelMatch match, float now)
    {
        match.Prepare(now);
        return match;
    }

    // ---------- Leaving together ----------

    private static void Leaving()
    {
        var talk = new LaunchTalk();
        Check("leaving: alone, or with everyone there who can't answer, it just goes", talk.Press(1f, 0, 0) == LaunchTalk.Answer.Launch && !talk.Asks);

        Check("leaving: it asks first", talk.Press(10f, 0, 1) == LaunchTalk.Answer.Ask && talk.Press(10.3f, 0, 1) == LaunchTalk.Answer.Nothing
            && talk.Press(12f, 0, 1) == LaunchTalk.Answer.Wait && talk.Step(12f, 0, 1) == LaunchTalk.News.None);
        talk.TheyAgree(Ben);
        Check("leaving: yes from everyone counts down, then goes", talk.HasAgreed(Ben) && talk.Step(13f, 0, 0) == LaunchTalk.News.Counts && talk.Press(14f, 0, 0) == LaunchTalk.Answer.Wait
            && talk.Step(15.9f, 0, 0) == LaunchTalk.News.None && talk.Step(16.1f, 0, 0) == LaunchTalk.News.Goes && talk.Step(16.2f, 0, 0) == LaunchTalk.News.None && !talk.Asks);
        talk.Press(20f, 0, 1);
        talk.TheyAgree(Ben);
        talk.Step(21f, 0, 0);
        Check("leaving: somebody walks off during the countdown", talk.Step(22f, 1, 0) == LaunchTalk.News.Stops && talk.Step(30f, 0, 0) == LaunchTalk.News.None && !talk.HasAgreed(Ben));

        talk.Clear();
        talk.Press(40f, 0, 1);
        Check("leaving: no answer, and a second press on purpose", talk.Step(59f, 0, 1) == LaunchTalk.News.None && talk.Press(59f, 0, 1) == LaunchTalk.Answer.Wait
            && talk.Step(60.1f, 0, 1) == LaunchTalk.News.NoAnswer && talk.Step(60.2f, 0, 1) == LaunchTalk.News.None && talk.Press(62f, 0, 1) == LaunchTalk.Answer.Launch);
        talk.Press(100f, 0, 1);
        talk.Step(120.5f, 0, 1);
        talk.Step(131f, 0, 1);
        Check("leaving: too late asks again", talk.Press(132f, 0, 1) == LaunchTalk.Answer.Ask);

        talk.Clear();
        Check("leaving: somebody isn't there: a second press, as before", talk.Press(200f, 1, 0) == LaunchTalk.Answer.Ask && talk.Press(200.5f, 1, 0) == LaunchTalk.Answer.Nothing
            && talk.Press(203f, 1, 0) == LaunchTalk.Answer.Launch);
        talk.Press(300f, 1, 0);
        Check("leaving: but not long after the warning", talk.Press(312f, 1, 0) == LaunchTalk.Answer.Ask && talk.Press(314f, 1, 0) == LaunchTalk.Answer.Launch);
        talk.Press(400f, 1, 0);
        Check("leaving: with an old version nothing goes by itself when they come", talk.Step(405f, 0, 0) == LaunchTalk.News.None);
        talk.Clear();
        talk.Press(500f, 1, 0);
        bool waits = talk.Step(505f, 0, 1) == LaunchTalk.News.None;
        talk.TheyAgree(Ben);
        Check("leaving: they come up, say yes, and it goes", waits && talk.Step(506f, 0, 0) == LaunchTalk.News.Counts);

        // The friend's side.
        var ben = new LaunchTalk();
        Check("leaving: asked, the button is a yes", !ben.TheyAsk(1f, Ann, Ben) && ben.AskedBy == Ann && ben.Press(5f, 0, 1) == LaunchTalk.Answer.Agree);
        ben.SayYes();
        Check("leaving: one yes is enough", ben.SaidYes && ben.Press(6f, 0, 1) == LaunchTalk.Answer.Wait);
        ben.Step(32f, 0, 0);
        Check("leaving: an old question is forgotten", ben.AskedBy == 0 && !ben.SaidYes);

        // Three players: Ben has agreed, somebody else is still on the way, and after a while Ann asks once more.
        ben.TheyAsk(40f, Ann, Ben);
        ben.SayYes();
        Check("leaving: asked again, an earlier yes is told again", ben.TheyAsk(55f, Ann, Ben) && ben.SaidYes && ben.Press(56f, 0, 1) == LaunchTalk.Answer.Wait);
        ben.TheyStop();
        Check("leaving: but not after it was stopped", !ben.TheyAsk(60f, Ann, Ben) && !ben.SaidYes && ben.Press(61f, 0, 1) == LaunchTalk.Answer.Agree);

        // The cockpit, as it is built: its floor is 2.7 metres above the point that Nitrox measures from, a player's own point is
        // 1.5 above the floor, and the walls are 3.4 metres from the middle.
        Vector3 middle = new(100f, 50f, -20f);
        Check("leaving: with your back to the wall you are still in the cockpit", RocketCrew.SeemsNear(middle + new Vector3(3.1f, 4.2f, 0f), middle)
            && RocketCrew.SeemsNear(middle + new Vector3(-2.2f, 4.2f, 2.2f), middle) && !RocketCrew.SeemsNear(middle + new Vector3(4.2f, 4.2f, 0f), middle));

        // Both press at the same moment.
        LaunchTalk one = new(), two = new();
        one.Press(1f, 0, 1);
        two.Press(1f, 0, 1);
        bool tellAnn = two.TheyAsk(1.06f, Ann, Ben), tellBen = one.TheyAsk(1.06f, Ben, Ann);
        Check("leaving: two presses at once are two yeses, and one of you counts", tellAnn && !tellBen && one.HasAgreed(Ben) && one.Step(1.1f, 0, 0) == LaunchTalk.News.Counts
            && !two.Asks && two.SaidYes && two.Step(1.1f, 0, 0) == LaunchTalk.News.None);

        Check("leaving: where they are", LaunchTalk.Where(true, false, null, 900f, 0f) == "in the Cyclops" && LaunchTalk.Where(false, false, "Seamoth", 900f, 0f) == "in the Seamoth"
            && LaunchTalk.Where(false, false, null, 3f, 30f) == "lower in the rocket" && LaunchTalk.Where(false, false, null, 7f, 1f) == "just outside the cockpit"
            && LaunchTalk.Where(false, false, null, 300f, 40f) == "300 m away" && LaunchTalk.Where(false, true, null, 300f, 40f) == "in a base");
        Check("leaving: the list", LaunchTalk.List(new[] { "Ann", "Ben" }, new[] { "in the Cyclops", "" }) == "Ann (in the Cyclops), Ben");
    }

    /// <summary>Both kinds of games share one event, so their numbers must not meet.</summary>
    private static void Numbers()
    {
        static byte Value(Type type, string name) => (byte)type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
        byte[] tables = { Value(typeof(BoardTables), "Name"), Value(typeof(BoardTables), "State"), Value(typeof(BoardTables), "Pick"), Value(typeof(BoardTables), "Ask") };
        byte[] hands = { Value(typeof(HandDuel), "Ready"), Value(typeof(HandDuel), "Show") };
        byte last = Value(typeof(BoardGames), "LastOfTables");
        Check("messages: tables and hands don't get each other's", tables.All(n => n > 0 && n <= last) && hands.All(n => n > last) && tables.Concat(hands).Distinct().Count() == 6);
    }

    private static void Pointing()
    {
        Check("pointing: where a line meets the board", BoardPointing.Meet(new Vector3(10f, 0f, -500f), new Vector3(0f, 0f, 1000f), false, out Vector3 at, out float metres)
            && at.x == 10f && Math.Abs(metres - 0.5f) < 1e-4f);
        Check("pointing: from behind only where both can play", !BoardPointing.Meet(new Vector3(0f, 0f, 500f), new Vector3(0f, 0f, -1000f), false, out _, out _)
            && BoardPointing.Meet(new Vector3(0f, 0f, 500f), new Vector3(0f, 0f, -1000f), true, out _, out metres) && Math.Abs(metres - 0.5f) < 1e-4f
            && !BoardPointing.Meet(new Vector3(0f, 0f, 500f), new Vector3(0f, 0f, 1000f), true, out _, out _) && !BoardPointing.Meet(new Vector3(0f, 0f, -5f), new Vector3(1000f, 0f, 0f), true, out _, out _));
        BoardSurface bar = BoardSurface.Of(TechType.BarTable), desk = BoardSurface.Of(TechType.StarshipDesk);
        Check("table top: on it, beside it, above it", bar.IsOn(new Vector3(0.4f, 1f, 0.4f), 0.05f, 0.08f) && !bar.IsOn(new Vector3(0.6f, 1f, 0.6f), 0.05f, 0.08f)
            && !bar.IsOn(new Vector3(0f, 1.2f, 0f), 0.05f, 0.08f) && desk.IsOn(new Vector3(1.3f, 0.9f, 0.3f), 0.05f, 0.08f) && !desk.IsOn(new Vector3(-1.2f, 0.9f, 0f), 0.05f, 0.08f)
            && BoardSurface.Of(TechType.Bench) == null);
        Check("table top: looking down at it", bar.IsUnder(new Vector3(0f, 1.7f, -1f), new Vector3(0f, -0.6f, 0.8f)) && !bar.IsUnder(new Vector3(0f, 1.7f, -1f), new Vector3(0f, 0.1f, 1f))
            && !bar.IsUnder(new Vector3(0f, 0.5f, -1f), new Vector3(0f, -0.6f, 0.8f)) && !bar.IsUnder(new Vector3(0f, 1.7f, -3f), new Vector3(0f, -0.6f, 0.8f)));
        Check("table top: the board looks at whoever opens it", desk.Turned(new Vector3(0.2f, 1.6f, -1f)) == 0 && desk.Turned(new Vector3(0.2f, 1.6f, 1f)) == 4
            && bar.Turned(new Vector3(-1f, 1.6f, 0f)) == 2 && bar.Turned(new Vector3(1f, 1.6f, 0f)) == 6);
        Check("fall: from the top, and it ends in its place", BoardLayout.Fall(0f, 336f) == 336f && BoardLayout.Fall(0.2f, 336f) < 300f && BoardLayout.Fall(2f, 336f) == 0f
            && BoardLayout.Fall(0.1f, 0f) == 0f && BoardLayout.Fall(0.45f, 336f) > 1f);
        bool drawn = true;
        for (var picture = BoardPicture.Card; picture < BoardPicture.Count; picture++)
        {
            byte[] pixels = BoardPictures.Draw(picture, 32);
            drawn &= pixels.Any(p => p == 255 || (picture == BoardPicture.Hole && p > 100)) && pixels[0] == 0;
        }
        Check("pictures: every one has something in the middle and nothing in the corner", drawn);
    }
}
