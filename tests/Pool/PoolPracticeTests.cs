using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Pool;

namespace HundoBuddyTests.Pool;

/// <summary>Undo, redo and the same shot again.</summary>
internal static class PoolPracticeTests
{
    public static void Run()
    {
        Cases();
        Fifty();
        ByChance();
    }

    // ---------- The cases of the model ----------

    // The places in the cases are only names. Each letter becomes a place on the table.
    private static double PlaceOf(string word) => word == "hand" ? -0.9 : word == "rack" ? 0.9 : 0.02 * (word[0] - 'a');

    private static string WordAt(double x) => x < -0.8 ? "hand" : x > 0.8 ? "rack" : ((char)('a' + (int)Math.Round(x / 0.02))).ToString();

    private static void Cases()
    {
        int count = 0, wrong = 0;
        foreach (Dictionary<string, object> file in PoolCases.All().Where(one => (string)one["game"] == "practice"))
        {
            count++;
            var book = new PracticeBook();
            PoolLayout now = new();
            foreach (Dictionary<string, object> step in ((List<object>)file["do"]).Cast<Dictionary<string, object>>())
            {
                Do(book, now, ((string)step["practice"]).Split(' '));
            }
            Dictionary<string, object> want = file.Part("expect").Part("now");
            string got = string.Join(" ", Enumerable.Range(0, PoolBalls.Most).Where(ball => PoolBalls.Has(now.On,
                ball)).Select(ball => ball + "=" + WordAt(now.XOf(ball)))),
                expected = string.Join(" ", want.OrderBy(pair => int.Parse(pair.Key)).Select(pair => pair.Key + "=" + pair.Value));
            if (got != expected)
            {
                wrong++;
                Program.Check($"practice: {file["id"]} {file["name"]}", false, $"{got}, expected {expected}");
            }
        }
        Program.Check("practice: all cases", count == 12 && wrong == 0, $"{count} cases, {wrong} differ");
    }

    private static void Do(PracticeBook book, PoolLayout now, string[] words)
    {
        switch (words[0])
        {
            case "undo":
                book.TryUndo(now, now);
                break;
            case "redo":
                book.TryRedo(now, now);
                break;
            case "same":
                book.TrySame(now, now);
                break;
            case "put":
                book.Keep(now);
                now.Put(int.Parse(words[1]), PlaceOf(words[2]), 0);
                break;
            case "take":
                book.Keep(now);
                now.Take(int.Parse(words[1]));
                break;
            case "rack":
                book.Keep(now);
                now.Clear();
                for (int ball = 0; ball <= 9; ball++)
                {
                    now.Put(ball, PlaceOf("rack"), 0);
                }
                break;
            case "shot":
                book.KeepShot(now);
                foreach (string[] move in words.Skip(1).Select(word => word.Split('=')))
                {
                    int ball = int.Parse(move[0]);
                    if (move[1] == "pot" && ball != 0)
                    {
                        now.Take(ball);
                    }
                    else
                    {
                        now.Put(ball, PlaceOf(move[1] == "pot" ? "hand" : move[1]), 0);
                    }
                }
                break;
            default:
                throw new FormatException(words[0]);
        }
    }

    // ---------- The rest ----------

    private static void Fifty()
    {
        var book = new PracticeBook();
        PoolLayout now = new();
        for (int i = 0; i < 80; i++)
        {
            book.Keep(now);
            now.Put(1, 0.01 * i, 0);
        }
        int back = 0, forth = 0;
        while (book.TryUndo(now, now))
        {
            back++;
        }
        bool isOldest = Math.Abs(now.XOf(1) - 0.29) < 0.0001;
        while (book.TryRedo(now, now))
        {
            forth++;
        }
        Program.Check("practice: fifty steps back and forth, and not one more", back == 50 && forth == 50 && isOldest && Math.Abs(now.XOf(1) - 0.79) < 0.0001,
            $"{back} back, {forth} forth, ball at {now.XOf(1):0.00}");
        book.Clear();
        Program.Check("practice: nothing is left after clearing", !book.CanUndo && !book.CanRedo && !book.HasShot && !book.TrySame(now, now) && !book.TryUndo(now, now));
    }

    /// <summary>Against a book that simply keeps everything.</summary>
    private static void ByChance()
    {
        var chance = new Random(5);
        var book = new PracticeBook();
        PoolLayout now = new();
        List<int> past = new(), future = new();
        int shot = -1, wrong = 0;
        now.Put(1, 0, 0);
        void Work(bool isChecked)
        {
            int at = now.X[1];
            switch (chance.Next(6))
            {
                case 0:
                case 1:
                    book.Keep(now);
                    if (isChecked)
                    {
                        past.Add(at);
                        future.Clear();
                    }
                    now.Put(1, chance.NextDouble(), 0);
                    break;
                case 2:
                    book.KeepShot(now);
                    if (isChecked)
                    {
                        past.Add(at);
                        future.Clear();
                        shot = at;
                    }
                    now.Put(1, chance.NextDouble(), 0);
                    break;
                case 3:
                    if (book.TrySame(now, now) && isChecked)
                    {
                        past.Add(at);
                        future.Clear();
                        wrong += now.X[1] == shot ? 0 : 1;
                    }
                    break;
                case 4:
                    if (book.TryUndo(now, now) && isChecked)
                    {
                        wrong += past.Count > 0 && past[past.Count - 1] == now.X[1] ? 0 : 1;
                        past.RemoveAt(past.Count - 1);
                        future.Add(at);
                    }
                    break;
                default:
                    if (book.TryRedo(now, now) && isChecked)
                    {
                        wrong += future.Count > 0 && future[future.Count - 1] == now.X[1] ? 0 : 1;
                        future.RemoveAt(future.Count - 1);
                        past.Add(at);
                    }
                    break;
            }
            if (isChecked)
            {
                past.RemoveRange(0, Math.Max(0, past.Count - PracticeBook.Steps));
                wrong += book.CanUndo == past.Count > 0 && book.CanRedo == future.Count > 0 && book.HasShot == shot >= 0 ? 0 : 1;
            }
        }
        for (int i = 0; i < 20000; i++)
        {
            Work(true);
        }
        long garbage = PoolRefereeTests.Garbage(() =>
        {
            for (int i = 0; i < 2000; i++)
            {
                Work(false);
            }
        });
        Program.Check("practice: 20000 steps by chance, the same as a book that keeps everything", wrong == 0 && garbage == 0,
            $"{wrong} wrong, {garbage} bytes of garbage");
    }
}
