using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Halls;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>
/// The radios by the games: they stand clear of the walls and within reach of whoever plays, a real finger finds their large
/// keys, and nothing that belongs to the game presses one.
/// </summary>
internal static class RadioHallTests
{
    private const float ToUnits = 0.001f / HelmPadLayout.UnitSize;

    public static void Run()
    {
        Places();
        LargeKeys();
        Fingers();
        Strokes();
        WhichOne();
        Sound();
        Sources();
        KnobsAtTheHelm();
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("radio by the games: " + what, ok, more);

    // As Unity turns something by Quaternion.Euler(lean, turn, 0).
    private static Vector3 Turned(Vector3 at, float turn, float lean)
    {
        float a = lean * Mathf.Deg2Rad, b = turn * Mathf.Deg2Rad;
        var leant = new Vector3(at.x, at.y * Mathf.Cos(a) - at.z * Mathf.Sin(a), at.y * Mathf.Sin(a) + at.z * Mathf.Cos(a));
        return new Vector3(leant.x * Mathf.Cos(b) + leant.z * Mathf.Sin(b), leant.y, -leant.x * Mathf.Sin(b) + leant.z * Mathf.Cos(b));
    }

    /// <summary>Every corner of the set that leans, and of its yoke, which only turns. In metres from what it turns around.</summary>
    private static void Corners(out List<Vector3> leans, out List<Vector3> turns, out List<Vector3> post)
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(RadioSet.Model));
        leans = new List<Vector3>();
        turns = new List<Vector3>();
        post = new List<Vector3>();
        foreach (ModelFile.Node node in file.Nodes.Where(node => node.Shape >= 0 && node.Name != "StandRail"))
        {
            bool isSet = false, isYoke = false;
            for (ModelFile.Node on = node; on != null; on = on.Parent >= 0 ? file.Nodes[on.Parent] : null)
            {
                isSet |= on.Name == "Set";
                isYoke |= on.Name == "Yoke";
            }
            foreach (Vector3 corner in file.Shapes[node.Shape].Places)
            {
                Vector3 at = corner;
                for (ModelFile.Node on = node; on != null; on = on.Parent >= 0 ? file.Nodes[on.Parent] : null)
                {
                    at = on.Place + on.Turn * new Vector3(at.x * on.Size.x, at.y * on.Size.y, at.z * on.Size.z);
                }
                (isSet ? leans : isYoke ? turns : post).Add(at * RadioPlaces.Size);
            }
        }
        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float y in new[] { -1f, 1f })
            {
                HelmPadLayout.Spot board = RadioFace.Board;
                leans.Add(new Vector3((board.X + x * board.Width * 0.5f) * HelmPadLayout.UnitSize, (board.Y + y * board.Height * 0.5f) * HelmPadLayout.UnitSize, -RadioFace.Front)
                    * RadioPlaces.Size);
            }
        }
    }

    private static void Places()
    {
        Corners(out List<Vector3> leans, out List<Vector3> turns, out List<Vector3> post);
        float back = 0f, front = 0f, side = 0f, low = 9f, high = 0f;
        for (float turn = -RadioPlaces.TurnsMost; turn <= RadioPlaces.TurnsMost; turn += 10f)
        {
            for (float lean = 0f; lean <= RadioPlaces.LeansMost; lean += 10f)
            {
                foreach (Vector3 at in leans.Select(at => Turned(at, RadioPlaces.Faces + turn, lean)).Concat(turns.Select(at => Turned(at, RadioPlaces.Faces + turn, 0f))))
                {
                    back = Mathf.Max(back, -at.z);
                    front = Mathf.Max(front, at.z);
                    side = Mathf.Max(side, Mathf.Abs(at.x));
                    low = Mathf.Min(low, at.y + RadioPlaces.High);
                    high = Mathf.Max(high, at.y + RadioPlaces.High);
                }
            }
        }
        string size = $"back {back:0.000}, front {front:0.000}, side {side:0.000}, from {low:0.000} to {high:0.000}";
        var walls = new[]
        {
            (Name: "small", At: RadioPlaces.InHall(RadioAt.HallLeft, HallWalls.Dark, 0), Wall: HallArea.Home.Back),
            (Name: "large dark", At: RadioPlaces.InHall(RadioAt.HallLeft, HallWalls.LargeDark, 0), Wall: HallRoom.Back),
            (Name: "games room", At: RadioPlaces.InHall(RadioAt.HallLeft, HallWalls.GamesRoom, 0), Wall: HallRoom.Back),
            (Name: "beside the folded table", At: RadioPlaces.BesideGames(0)[0], Wall: -11.0f),
        };
        foreach ((string name, Vector2 at, float wall) in walls)
        {
            Check($"{name}: however it is turned, nothing of it is in the wall", at.y - back > wall + 0.01f, $"{at.y - back - wall:0.000}; {size}");
        }
        Check("it is between the hands and the eyes, with its aerial a little higher", low > 0.70f && high < 1.60f, size);
    }

    private static void LargeKeys()
    {
        HelmPadLayout.Spot[] keys = Enumerable.Range(0, RadioFace.BoardKeys).Select(RadioFace.BoardKey).ToArray();
        float narrowest = keys.Min(key => Mathf.Min(key.Width, key.Height)) * HelmPadLayout.UnitSize * RadioPlaces.Size;
        Check("the large keys are larger than the error of a hand", narrowest >= 0.075f, narrowest.ToString("0.000"));
        float Low(HelmPadLayout.Spot spot) => spot.Y - spot.Height * 0.5f;
        float High(HelmPadLayout.Spot spot) => spot.Y + spot.Height * 0.5f;
        float Left(HelmPadLayout.Spot spot) => spot.X - spot.Width * 0.5f;
        float Right(HelmPadLayout.Spot spot) => spot.X + spot.Width * 0.5f;
        bool isApart = true;
        foreach (HelmPadLayout.Spot a in keys)
        {
            foreach (HelmPadLayout.Spot b in keys.Where(b => !b.Equals(a)))
            {
                isApart &= Left(a) >= Right(b) + 8f * ToUnits || Left(b) >= Right(a) + 8f * ToUnits || Low(a) >= High(b) + 8f * ToUnits || Low(b) >= High(a) + 8f * ToUnits;
            }
        }
        Check("they are apart, and all on what lies behind them", isApart && keys.All(key => Left(key) > Left(RadioFace.Board) && Right(key) < Right(RadioFace.Board)
            && Low(key) > Low(RadioFace.Board) && High(key) < High(RadioFace.Board)));
        Check("they hang below the set and not over it", High(RadioFace.Board) < -RadioFace.Height * 0.5f * ToUnits, High(RadioFace.Board).ToString("0"));
        Check("BoardLow is where the lowest ends", Mathf.Abs(keys.Min(Low) - RadioFace.BoardLow * ToUnits) < 0.01f);

        RadioPlaces.Post(RadioPlaces.High, RadioPlaces.Size, out float shorter, out float up);
        Check("the shorter post begins at the set and ends on the floor", Mathf.Abs((-RadioPlaces.PostTop * shorter + up) + RadioPlaces.PostTop) < 1e-4f
            && Mathf.Abs((-RadioPlaces.PostLow * shorter + up) * RadioPlaces.Size + RadioPlaces.High) < 1e-4f && shorter > 0.3f && shorter < 1f, shorter.ToString("0.00"));
        ModelFile file = ModelFile.Read(ModelStock.Load(RadioSet.Model));
        ModelFile.Node post = file.Nodes.Single(node => node.Name == "StandFloor");
        Check("and in the model it hangs on nothing that moves", post.Parent < 0 || file.Nodes[post.Parent].Name != "Yoke" && file.Nodes[post.Parent].Name != "Set");
        Check("and isn't moved there already", post.Place.magnitude < 1e-5f && (post.Size - new Vector3(1f, 1f, 1f)).magnitude < 1e-5f);
    }

    /// <summary>A finger as FingerPad follows it, on the plane with all the keys.</summary>
    private sealed class Poke
    {
        public readonly List<int> Pressed = new();
        private readonly FingerPress _press = new();
        private float _blockedUntil = float.NegativeInfinity;
        private Vector3 _before;

        /// <param name="at">In metres from the middle of the front, z through it.</param>
        public void Step(float now, Vector3 at)
        {
            Vector3 before = _before;
            _before = at;
            if (!_press.Step(now, at.z))
            {
                return;
            }
            at = FingerPress.Through(before, at);
            float x = at.x / RadioPlaces.Size / HelmPadLayout.UnitSize, y = at.y / RadioPlaces.Size / HelmPadLayout.UnitSize;
            int key = Enumerable.Range(0, RadioFace.BoardKeys).Where(i => RadioFace.BoardKey(i).Contains(x, y)).DefaultIfEmpty(-1).First();
            if (key >= 0 && now >= _blockedUntil)
            {
                _blockedUntil = now + 0.5f;
                Pressed.Add(key);
            }
        }

        public void Lost() => _press.Lost();
    }

    private static Vector3 MiddleOf(int key) =>
        new Vector3(RadioFace.BoardKey(key).X, RadioFace.BoardKey(key).Y, 0f) * (HelmPadLayout.UnitSize * RadioPlaces.Size);

    private static void Fingers()
    {
        var random = new System.Random(7);
        float Any(float size) => (float)(random.NextDouble() * 2 - 1) * size;
        int wrong = 0, missed = 0, twice = 0, notCalm = 0, notReached = 0;
        const int Many = 3000;
        for (int i = 0; i < Many; i++)
        {
            int key = random.Next(RadioFace.BoardKeys);
            // A real finger: beside it by up to 3 cm, trembling, at an angle, at any speed, at 30 to 90 pictures a second.
            Vector3 to = MiddleOf(key) + new Vector3(Any(0.03f), Any(0.03f), 0f), from = to + new Vector3(Any(0.12f), Any(0.12f) - 0.1f, -0.30f);
            float rate = 30f + 60f * (float)random.NextDouble(), speed = 0.3f + 0.9f * (float)random.NextDouble(), way = 0.345f / speed;
            var poke = new Poke();
            var calm = new RadioCalm();
            bool isReached = false;
            for (float t = 0f; t < 2f * way + 0.3f; t += 1f / rate)
            {
                // In, a moment of rest 1.5 to 4.5 cm behind it, and back.
                float share = t < way ? t / way : t < way + 0.2f ? 1f : Mathf.Max(0f, 1f - (t - way - 0.2f) / way);
                float tremble = 0.003f * Mathf.Sin(t * 40f + i);
                Vector3 at = from + (to - from) * (share * 1.1f) + new Vector3(tremble, -tremble, tremble) + new Vector3(Any(0.0005f), Any(0.0005f), Any(0.0005f));
                bool isCalm = calm.Step(t, at, isThing: false);
                isReached |= poke.Pressed.Count == 0 && at.z < -0.03f
                    && RadioPlaces.IsReached(at.x * 1000f / RadioPlaces.Size, at.y * 1000f / RadioPlaces.Size, at.z);
                if (isCalm)
                {
                    poke.Step(t, at);
                }
                else
                {
                    notCalm += t > 0.1f ? 1 : 0;
                    poke.Lost();
                }
            }
            missed += poke.Pressed.Count == 0 ? 1 : 0;
            twice += poke.Pressed.Count > 1 ? 1 : 0;
            wrong += poke.Pressed.Count > 0 && poke.Pressed[0] != key ? 1 : 0;
            notReached += isReached ? 0 : 1;
        }
        Check("a finger that is off by 3 cm and trembles presses the key it means, once", missed == 0 && twice == 0 && wrong == 0 && notCalm == 0,
            $"{missed} missed, {twice} twice, {wrong} wrong, {notCalm} too fast, of {Many}");
        Check("and it is known before that it comes", notReached == 0, notReached.ToString());

        var lost = new Poke();
        for (float t = 0f; t < 1f; t += 0.02f)
        {
            // The controller vanishes 10 cm before the key and comes back 4 cm behind it.
            if (t < 0.4f)
            {
                lost.Step(t, MiddleOf(1) + new Vector3(0f, 0f, -0.30f + t * 0.5f));
            }
            else if (t < 0.45f)
            {
                lost.Lost();
            }
            else
            {
                lost.Step(t, MiddleOf(1) + new Vector3(0f, 0f, 0.04f));
            }
        }
        Check("a controller that comes back behind a key presses nothing", lost.Pressed.Count == 0);
    }

    private static void Strokes()
    {
        Check("a hand that means it may press", RadioPlaces.MayPress(true, true, false, false, 0.9f));
        Check("no press while the controller isn't seen, in a rally, at the game's own panel, or beside where you look",
            !RadioPlaces.MayPress(false, true, false, false, 1f) && !RadioPlaces.MayPress(true, false, false, false, 1f) && !RadioPlaces.MayPress(true, true, true, false, 1f)
            && !RadioPlaces.MayPress(true, true, false, true, 1f) && !RadioPlaces.MayPress(true, true, false, false, 0.5f));

        // A swing goes through a key at 2 to 10 m/s, the bat's end more slowly than its blade. It comes to rest behind it and goes back.
        int pressed = 0;
        for (int i = 0; i < 400; i++)
        {
            float fastest = 2.2f + i * 0.02f, rate = 36f + i % 55, length = 0.9f;
            bool isThing = i % 2 == 0;
            var poke = new Poke();
            var calm = new RadioCalm();
            for (float t = 0f; t < 1.2f; t += 1f / rate)
            {
                // Speeds up and slows down as an arm does; the key is in the middle of the way.
                float whole = length * 1.6f / fastest, share = Mathf.Clamp01(t / whole), way = share * share * (3f - 2f * share);
                Vector3 at = MiddleOf(i % 6) + new Vector3(0f, 0f, (way - 0.5f) * length);
                if (calm.Step(t, at, isThing))
                {
                    poke.Step(t, at);
                }
                else
                {
                    poke.Lost();
                }
            }
            pressed += poke.Pressed.Count;
        }
        Check("a stroke through it presses nothing, also when the panel of the game is lit", pressed == 0, pressed.ToString());

        // With one controller it is the end of the bat that presses. The headset's pictures come unevenly, by up to 12 ms.
        var random = new System.Random(5);
        int missed = 0;
        const int Many = 1000;
        for (int i = 0; i < Many; i++)
        {
            float speed = 0.3f + 0.35f * (float)random.NextDouble();
            var poke = new Poke();
            var calm = new RadioCalm();
            for (float t = 0f; t < 0.33f / speed; t += 0.008f + 0.012f * (float)random.NextDouble())
            {
                Vector3 at = MiddleOf(i % 6) + new Vector3(0f, 0f, -0.30f + (t + 0.012f * (float)random.NextDouble()) * speed);
                if (calm.Step(t, at, isThing: true))
                {
                    poke.Step(t, at);
                }
                else
                {
                    poke.Lost();
                }
            }
            missed += poke.Pressed.Count == 1 ? 0 : 1;
        }
        Check("the end of a bat that comes calmly presses, also when the pictures come unevenly", missed == 0, $"{missed} of {Many} missed");
    }

    private static void WhichOne()
    {
        const float None = float.MaxValue;
        Check("alone it stays at the helm", RadioPlaces.Nearest(0, new[] { 30f, None, None, None }) == 0);
        Check("nothing can be seen: it stays where it is", RadioPlaces.Nearest(2, new[] { None, None, None, None }) == 2);
        Check("the ship is hidden: it goes to the hall", RadioPlaces.Nearest(0, new[] { None, 3f, 2f, None }) == 2);
        int at = 1, changes = 0;
        for (int i = 0; i < 400; i++)
        {
            float sway = 0.2f * Mathf.Sin(i * 0.3f);
            int now = RadioPlaces.Nearest(at, new[] { None, 1.6f + sway, 1.6f - sway, None });
            changes += now != at ? 1 : 0;
            at = now;
        }
        Check("between two of them it doesn't go back and forth", changes == 0, changes.ToString());
        Check("and it comes to the other one when you go there", RadioPlaces.Nearest(1, new[] { None, 2f, 1.4f, None }) == 2);

        // From where the players stand, and as far as a step of the stick takes them.
        foreach (HallWalls walls in new[] { HallWalls.None, HallWalls.Dark, HallWalls.LargeDark, HallWalls.GamesRoom })
        {
            string far = "";
            foreach (RadioAt which in new[] { RadioAt.HallLeft, RadioAt.HallRight })
            {
                Vector2 set = RadioPlaces.InHall(which, walls, 0);
                float nearest = which == RadioAt.HallLeft ? -1.45f : 1.35f, x = which == RadioAt.HallLeft ? Mathf.Clamp(set.x, -3.02f, nearest) : Mathf.Clamp(set.x, nearest, 2.92f);
                float away = new Vector2(x - set.x, Mathf.Max(0f, -3.2f - set.y)).magnitude - RadioFace.Front * RadioPlaces.Size;
                far += away > 0.5f ? $"{which} {away:0.00}; " : "";
            }
            Check($"{walls}: whoever plays table tennis gets there with the stick, and his arm does the rest", far == "", far);
        }
        Check("the two are apart from the table, and from each other", Enumerable.Range(0, RadioPlaces.ChoicesInHall(HallWalls.None)).All(i =>
        {
            Vector2 left = RadioPlaces.InHall(RadioAt.HallLeft, HallWalls.None, i), right = RadioPlaces.InHall(RadioAt.HallRight, HallWalls.None, i);
            return left.y < HallRoom.MiddleZ - HallRoom.ForPool.y && right.x - left.x > 2.5f && left.x > HallArea.Home.Left && right.x < HallArea.Home.Right;
        }));
        FoldedApart();
    }

    private static void FoldedApart()
    {
        for (byte spot = 0; spot < TennisPlace.Spots.Length; spot++)
        {
            foreach (Vector2 at in RadioPlaces.BesideGames(spot))
            {
                Vector3 table = TennisPlace.Spots[spot];
                bool isWall = spot < 2 || at.x != 0f; // At the side wall it is 9 metres away.
                float apart = Mathf.Abs(table.x - at.x) - FoldedTable.Width * 0.5f - 0.35f;
                Check($"the folded table at place {spot} leaves room for a radio at x {at.x}", spot == 2 ? table.z - at.y > 5f : isWall && apart > 0.4f, apart.ToString("0.00"));
                Check("and the door does", Mathf.Abs(at.x) - 0.35f > 0.9f);
            }
        }
    }

    private static void Sound()
    {
        Check("as loud as decided: 0.75 near, 0.55 at 6 m", Mathf.Abs(RadioPlaces.Loud(0.5f) - 0.75f) < 1e-4f && Mathf.Abs(RadioPlaces.Loud(1.5f) - 0.75f) < 1e-4f
            && Mathf.Abs(RadioPlaces.Loud(6f) - 0.55f) < 1e-4f && Mathf.Abs(RadioPlaces.Loud(20f) - 0.55f) < 1e-4f);
        bool falls = true;
        for (float at = 0f; at < 8f; at += 0.1f)
        {
            falls &= RadioPlaces.Loud(at + 0.1f) <= RadioPlaces.Loud(at) && RadioPlaces.Loud(at) - RadioPlaces.Loud(at + 0.1f) < 0.01f;
        }
        Check("and without a jump between", falls);
        RadioRules.Inside(new Vector3(0f, 0.8f, -1.43f), out float before, out _);
        Check("that is more than what came from the bridge until now", RadioPlaces.Loud(3f) > before * 1.4f, before.ToString("0.00"));
    }

    private static void Sources()
    {
        // Two sources, 18 pieces, 5 files.
        int Go(int at, int playing, int files = 5) => RadioFace.NextSource(at, playing, 2, 18, files);
        Check("off: the first source, the second one, the game's pieces, your files, and round", Go(-1, -1) == 0 && Go(0, -1) == 1 && Go(1, -1) == 2 && Go(2, -1) == 20
            && Go(20, -1) == 0 && Go(23, -1) == 0);
        Check("without files there is no stop for them", Go(9, -1, 0) == 0 && Go(1, -1, 0) == 2);
        int at = 9;
        for (int i = 0; i < 4; i++)
        {
            at = Go(at, 9);
        }
        Check("once round and it is where it was, so nothing changes", at == 9, at.ToString());
        Check("without any source it works as well", RadioFace.NextSource(3, 3, 0, 18, 2) == 18 && RadioFace.NextSource(18, 3, 0, 18, 2) == 3 && RadioFace.NextSource(3, 3, 0, 18, 0) == 3);
    }

    /// <summary>A knob is taken from further away now. What is beside it must not be mixed up with it.</summary>
    private static void KnobsAtTheHelm()
    {
        var random = new System.Random(11);
        float Any(float size) => (float)(random.NextDouble() * 2 - 1) * size;
        Quaternion About(Vector3 axis, float degrees)
        {
            float half = degrees * Mathf.Deg2Rad * 0.5f, size = axis.magnitude;
            return new Quaternion(axis.x / size * Mathf.Sin(half), axis.y / size * Mathf.Sin(half), axis.z / size * Mathf.Sin(half), Mathf.Cos(half));
        }
        Vector3 into = new(0f, 0f, 1f);
        int taken = 0, other = 0, all = 0;
        for (int i = 0; i < 4000; i++)
        {
            bool isLeft = i % 2 == 0;
            int which = i / 2 % 2;
            HandBar.Knob(RadioFace.Knob(which), into).Fit(isLeft, default, About(new Vector3(Any(1f), Any(1f), 0.01f), Any(40f)), out Vector3 wrist, out Quaternion turn);
            // Off by up to 8 cm in any direction, but not into the set.
            var off = new Vector3(Any(1f), Any(1f), -Mathf.Abs(Any(1f)));
            off *= 0.08f * (float)random.NextDouble() / off.magnitude;
            all++;
            taken += Takes(isLeft, wrist + off, turn, which) ? 1 : 0;
            other += Takes(isLeft, wrist + off, turn, 1 - which) ? 1 : 0;
        }
        // The few others have their fingers before a key.
        Check("a hand that is off by up to 8 cm takes the knob it means", taken >= all * 0.94f && other == 0, $"{taken} of {all}, the other one {other}");

        int byKey = 0;
        for (int i = 0; i < 2000; i++)
        {
            // A fingertip on a key, with the fist closed behind it.
            bool isLeft = i % 2 == 0;
            Vector3 key = i % 7 < 3 ? new Vector3((i % 7 - 1) * RadioFace.KeysApart, RadioFace.KeysY, 0f) : new Vector3(Any(80f), RadioFace.RowY[i % 7 - 3], 0f);
            Quaternion reaching = Reaching(isLeft, into);
            Vector3 tip = key * 0.001f + new Vector3(Any(0.01f), Any(0.01f), -RadioFace.Front - 0.02f);
            Vector3 wrist = tip - reaching * (new Vector3(0.17f, 0.04f, -0.02f) * (isLeft ? -1f : 1f));
            byKey += Takes(isLeft, wrist, reaching, 0) || Takes(isLeft, wrist, reaching, 1) ? 1 : 0;
        }
        Check("a finger on a key takes no knob", byKey == 0, byKey.ToString());
    }

    private static Quaternion Reaching(bool isLeft, Vector3 into)
    {
        float side = isLeft ? -1f : 1f;
        Quaternion first = HandBar.FromTo(new Vector3(side, 0f, 0f), into);
        return HandBar.FromTo(first * new Vector3(0f, side, 0f), new Vector3(0f, -1f, 0f)) * first;
    }

    // As the knob asks it.
    private static bool Takes(bool isLeft, Vector3 wrist, Quaternion turn, int which) =>
        RadioPanel.IsWithin(RadioFace.Miss(isLeft, wrist, turn, RadioFace.Knob(which), isHeld: false), isLeft, wrist, turn);
}
