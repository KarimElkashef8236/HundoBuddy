using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Tennis;

/// <summary>
/// How high somebody's eyes are at the tables through a whole evening: heads that sway, a room that is centred again and
/// again, a floor that jumps, and people who are bent when they take a bat. TennisStand does the same with these classes.
/// </summary>
internal static class StandWatchTests
{
    private static System.Random _random;

    public static void Run()
    {
        _random = new System.Random(77);
        Jumps();
        Necks();
        ManyRecentres();
        Wild();
        Rises();
        LastResort();
        Held();
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("eyes: " + name, ok, detail);

    private static float Between(float from, float to) => from + (to - from) * (float)_random.NextDouble();

    /// <summary>
    /// Somebody at the table in his real room. The room's numbers come from a middle that he can put where he is, as holding
    /// the button of the headset does, and from a floor that nobody can trust.
    /// </summary>
    private sealed class Player
    {
        private readonly RecentreWatch _recentre = new();
        private readonly RiseWatch _rise = new();
        private readonly HeightWatch _wrong = new();
        private readonly bool _knowsZero;
        private Vector3 _middle;    // Of his room's numbers, in his real room.
        private float _ahead;       // Which way they call ahead, in degrees.
        private float _zero;        // How high SteamVR says that middle is, over a floor that may be wrong.
        private float _footing;
        public Vector3 At = new(0f, 1.6f, 0f); // His real head.
        public float Looks;         // In his real room, in degrees.
        public float Now, Eyes = 1.55f, Patience = 3f;
        public int Blinks, Puts;
        public bool IsLevel = true;

        public Player(bool knowsZero = true)
        {
            _knowsZero = knowsZero;
            _recentre.Restart();
        }

        private Vector3 Head => StandSums.Turn(-_ahead) * (At - _middle);
        private float Heading => Looks - _ahead;
        private TennisSteam.Zero Zero => _knowsZero ? new TennisSteam.Zero(0f, _zero, 0f, 0f, 1f) : default;

        /// <summary>His eyes over the ship's floor, as he sees it.</summary>
        public float Sees => _footing + Head.y - StandSums.Floor;

        public void Take()
        {
            Measure();
            Puts = Blinks = 0;
        }

        private void Measure()
        {
            _footing = StandSums.Height(Head.y, Eyes);
            _recentre.Settle(Zero);
            _rise.Start(Now, Head.y);
            _wrong.Restart();
            Puts++;
            Blinks++;
        }

        /// <summary>The button of the headset. The driver's floor may jump with it.</summary>
        public void Recentre(float floor)
        {
            _middle = At;
            _ahead = Looks;
            _zero = At.y - floor;
        }

        /// <summary>The headset finds itself somewhere else, without any button.</summary>
        public void Slip(Vector3 by) => _middle += by;

        public void Frame(float seconds)
        {
            Now += seconds;
            HeadJump jump = _recentre.Step(Now, Zero, Head, Heading, out bool isSeen);
            Blinks += isSeen ? 1 : 0;
            if (jump != HeadJump.None)
            {
                Measure();
                Last = jump;
                return;
            }
            if (_recentre.IsOpen)
            {
                return;
            }
            float rise = _rise.Step(Now, Head.y, IsLevel, !float.IsInfinity(Patience));
            if (rise > 0f)
            {
                _footing -= rise;
                Blinks++;
            }
            else if (_wrong.Step(Now, Head, IsLevel, Sees - Eyes, Patience))
            {
                Measure();
            }
        }

        public HeadJump Last { get; private set; }

        /// <summary>He stands there for a while, as steady as people are.</summary>
        public void Stand(float seconds, float hertz, float height)
        {
            Vector3 middle = At;
            for (float t = 0f; t < seconds; t += 1f / hertz)
            {
                At = new Vector3(middle.x + 0.012f * (float)Math.Sin(Now * 1.7f), Mathf.MoveTowards(At.y, height + 0.004f * (float)Math.Sin(Now * 2.3f), 0.9f / hertz),
                    middle.z + 0.01f * (float)Math.Cos(Now * 1.3f));
                Frame(1f / hertz);
            }
        }
    }

    private static readonly float[] Rates = { 30f, 36f, 72f, 90f, 120f };

    /// <summary>A button of the headset, wherever he stands and whatever the driver says of the floor then.</summary>
    private static void Jumps()
    {
        string wrong = "";
        foreach (float hertz in Rates)
        {
            foreach (bool knowsZero in new[] { true, false })
            {
                foreach (float floor in new[] { 0.75f, 0f, -0.75f })
                {
                    foreach (float walked in new[] { 0f, 0.2f, 0.8f })
                    {
                        var player = new Player(knowsZero);
                        player.Recentre(0f);
                        player.Take();
                        player.Stand(5f, hertz, 1.6f);
                        for (float far = 0f; far < walked; far += 1f / hertz)
                        {
                            player.At += new Vector3(1f / hertz, 0f, 0f);
                            player.Frame(1f / hertz);
                        }
                        player.Recentre(floor);
                        player.Stand(1f, hertz, 1.6f);
                        bool isRight = Math.Abs(player.Sees - 1.55f) < 0.03f && player.Puts <= 1 && (walked == 0f || player.Last == HeadJump.Recentred);
                        wrong += isRight ? "" : $" {hertz} Hz, floor {floor}, walked {walked}: {player.Sees:0.00}, {player.Last}, {player.Puts} times;";
                    }
                }
            }
        }
        Check("a room that is centred anew puts you right, also from the same height, whatever its floor does", wrong == "", wrong);

        // Twice from the same place, as SteamVR sees it: the same zero, but the head is thrown to the middle.
        var twice = new Player();
        twice.Recentre(0.75f);
        twice.Take();
        twice.Stand(2f, 72f, 1.6f);
        for (int i = 0; i < 60; i++)
        {
            twice.At += new Vector3(0.01f, 0f, 0.005f);
            twice.Frame(1f / 72f);
        }
        twice.At.y = 1.6f;
        twice.Recentre(0.75f);
        twice.Stand(0.5f, 72f, 1.6f);
        Check("the second time from the same height is noticed by the head", twice.Last == HeadJump.Recentred && twice.Puts == 1, $"{twice.Last} {twice.Puts}");

        var lost = new Player();
        lost.Recentre(0f);
        lost.Take();
        lost.At += new Vector3(0.4f, 0f, 0f);
        lost.Stand(2f, 72f, 1.6f);
        int puts = lost.Puts;
        lost.Slip(new Vector3(0.3f, -0.4f, 0.2f));
        lost.Stand(0.5f, 72f, 1.6f);
        Check("a headset that finds itself somewhere else isn't a new middle, but you are put right as well",
            lost.Last == HeadJump.Thrown && lost.Puts == puts + 1 && Math.Abs(lost.Sees - 1.55f) < 0.03f, $"{lost.Last} {lost.Puts} {lost.Sees:0.00}");
    }

    /// <summary>What a head does in the wildest rally, with pictures that come late.</summary>
    private static void Necks()
    {
        int seen = 0;
        foreach (float hertz in Rates)
        {
            for (int game = 0; game < 20; game++)
            {
                var player = new Player();
                float phase = Between(0f, 6f), fast = Between(2f, 7f);
                player.Recentre(0f);
                player.Patience = float.PositiveInfinity;
                for (int i = 0; i < 600; i++)
                {
                    if (i == 1)
                    {
                        player.Take(); // In the middle of it.
                    }
                    float t = player.Now;
                    // Up to 2.5 m/s and 700 degrees a second, and now and then a picture that takes a quarter of a second.
                    player.At = new Vector3(0.35f * (float)Math.Sin(t * fast + phase), 1.55f + 0.05f * (float)Math.Sin(t * 5f), 0.3f * (float)Math.Cos(t * fast * 0.9f));
                    player.Looks = 100f * (float)Math.Sin(t * fast + phase);
                    player.IsLevel = Math.Sin(t * 3f) > -0.5;
                    player.Frame(1f / hertz + (i % 97 == 0 ? 0.05f : 0f));
                }
                seen += player.Puts;
            }
        }
        Check("no head in a rally is taken for a new middle, however fast it is and however late the pictures come", seen == 0, $"{seen}");
    }

    /// <summary>63 of them in one evening: each time you stand right again, and never in the dark for long.</summary>
    private static void ManyRecentres()
    {
        var player = new Player();
        player.Recentre(0.75f);
        player.Take();
        int wrong = 0;
        for (int i = 0; i < 63; i++)
        {
            player.At = new Vector3(Between(-0.4f, 0.4f), 1.6f, Between(-0.4f, 0.4f));
            player.Looks += Between(-60f, 60f);
            player.Recentre(i % 3 == 0 ? 0.75f : i % 3 == 1 ? 0f : -0.45f);
            player.Stand(i % 5 == 0 ? 20f : 2.2f, 72f, 1.6f);
            wrong += Math.Abs(player.Sees - 1.55f) < 0.03f ? 0 : 1;
        }
        Check("63 times in an evening, and every time you stand right again", wrong == 0, $"{wrong}");
    }

    private static void Wild()
    {
        var player = new Player();
        player.Recentre(0f);
        player.Take();
        for (int i = 0; i < 72 * 60; i++)
        {
            player.Slip(new Vector3(0.3f * (i % 2 == 0 ? 1 : -1), 0f, 0f)); // It never holds still.
            player.Frame(1f / 72f);
        }
        Check("a room that never holds still doesn't keep you in the dark", player.Puts < 45, $"{player.Puts} times in a minute");
    }

    // ---------- Bent, and low ----------

    private static void Rises()
    {
        string wrong = "";
        foreach (float hertz in Rates)
        {
            foreach (float bent in new[] { 0.10f, 0.25f, 0.45f })
            {
                foreach (float after in new[] { 0.1f, 1f, 2.5f })
                {
                    var player = new Player();
                    player.Recentre(0f);
                    player.At.y = 1.6f - bent;
                    player.Take();
                    player.Stand(after, hertz, 1.6f - bent);
                    player.Stand(8f, hertz, 1.6f);
                    bool isRight = Math.Abs(player.Sees - 1.55f) < 0.03f && player.Blinks <= 2;
                    wrong += isRight ? "" : $" {hertz} Hz, {bent} m, after {after} s: {player.Sees:0.00}, {player.Blinks} blinks;";
                }
            }
        }
        Check("bent while you take the bat, and right as soon as you stand", wrong == "", wrong);

        var ducks = new Player();
        ducks.Recentre(0f);
        ducks.Take();
        ducks.Stand(1f, 72f, 1.6f);
        ducks.Patience = float.PositiveInfinity; // A rally.
        ducks.Stand(2f, 72f, 1.15f);
        ducks.Stand(6f, 72f, 1.6f);
        Check("ducking for a ball never lifts the floor", ducks.Blinks == 0 && Math.Abs(ducks.Sees - 1.55f) < 0.02f, $"{ducks.Blinks} {ducks.Sees:0.00}");

        var plays = new Player();
        plays.Recentre(0f);
        plays.At.y = 1.3f;
        plays.Take();
        plays.Patience = float.PositiveInfinity;
        plays.Stand(6f, 72f, 1.6f);
        int during = plays.Blinks;
        plays.Patience = 3f;
        plays.Stand(0.2f, 72f, 1.6f);
        Check("nobody is moved while a ball is played, but right after it", during == 0 && plays.Blinks == 1 && Math.Abs(plays.Sees - 1.55f) < 0.03f, $"{during} {plays.Blinks} {plays.Sees:0.00}");

        var reads = new Player { IsLevel = false };
        reads.Recentre(0f);
        reads.At.y = 1.5f;
        reads.Take();
        reads.Stand(3f, 72f, 1.6f);
        Check("a head that looks down at the panel says nothing about your height", reads.Blinks == 0);
    }

    private static void LastResort()
    {
        var sits = new Player();
        sits.Recentre(0f);
        sits.Take();
        sits.Stand(6f, 72f, 1.6f);
        sits.Stand(2.5f, 72f, 1.15f); // On a chair, without a word.
        bool isLow = sits.Sees < 1.2f;
        sits.Stand(3f, 72f, 1.15f);
        Check("whoever is far too low and looks ahead for three seconds is put right", isLow && Math.Abs(sits.Sees - 1.55f) < 0.03f && sits.Blinks == 1, $"{isLow} {sits.Sees:0.00} {sits.Blinks}");
        sits.Stand(6f, 72f, 1.6f);
        Check("and again when he has stood up", Math.Abs(sits.Sees - 1.55f) < 0.03f, $"{sits.Sees:0.00}");

        var moves = new Player();
        moves.Recentre(0f);
        moves.Take();
        moves.Stand(6f, 72f, 1.6f);
        moves.Stand(0.6f, 72f, 1.2f);
        moves.At.x = 0f;
        int before = moves.Blinks;
        float start = moves.Now;
        for (int i = 0; i < 72 * 10; i++)
        {
            moves.At = new Vector3(0.2f * (float)Math.Sin((moves.Now - start) * 2f), 1.2f, 0f);
            moves.Frame(1f / 72f);
        }
        Check("but not while he moves about down there", moves.Blinks == before);
        var aims = new Player { Patience = 8f };
        aims.Recentre(0f);
        aims.Take();
        aims.Stand(6f, 72f, 1.6f);
        aims.Stand(6f, 72f, 1.05f);
        Check("nor while he looks along a cue for some seconds", aims.Blinks == 0);
    }

    // ---------- The button that goes on ----------

    private static void Held()
    {
        string wrong = "";
        foreach (float hertz in Rates)
        {
            var held = new HeldPress();
            held.Start(11, 0f);
            var at = new List<float>();
            for (float now = 0f; now < 3.2f; now += 1f / hertz)
            {
                bool isAway = now % 0.5f < 0.06f; // You have just moved, and for a picture or two the finger seems to be somewhere else.
                if (held.Step(now, !isAway))
                {
                    at.Add(now);
                }
            }
            wrong += at.Count is >= 5 and <= 6 && at[0] is > 0.65f and < 0.85f && at.Zip(at.Skip(1), (a, b) => b - a).All(gap => gap > 0.45f) ? "" : $" {hertz} Hz: {string.Join(", ", at)}";
        }
        Check("a finger that stays on \"Table lower\" goes on, with time to see between two steps", wrong == "", wrong);
        var gone = new HeldPress();
        gone.Start(11, 0f);
        int pressed = 0;
        for (float now = 0f; now < 5f; now += 1f / 72f)
        {
            pressed += gone.Step(now, now < 0.4f || now > 1f) ? 1 : 0;
        }
        Check("and ends as soon as it is taken away", pressed == 0 && gone.Place < 0);
    }
}
