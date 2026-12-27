using System;
using System.Collections.Generic;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

using PlayMode = HundoBuddy.Tennis.PlayMode; // Other parts of the game have this, too.

/// <summary>What one player sees and hears: the ball that comes, jumps, and sounds that fit to what is seen.</summary>
internal sealed partial class Watcher
{
    private void CheckBall(TwoPcs.Pc pc, Eye eye)
    {
        Flight ball = pc.Match.Incoming;
        if (ball == null)
        {
            eye.WasThere = false;
            return;
        }
        bool isNew = !eye.WasThere || pc.Match.IncomingZero != eye.Zero;
        double along = pc.Shown - pc.Match.IncomingZero;
        if (isNew)
        {
            if (eye.WasThere && _game.Setting.Rules.Mode != PlayMode.Free && !_game.Setting.Restarts)
            {
                Fail(Row.RealSpeed, "the ball that comes was moved");
            }
            WorstAlong = Math.Max(WorstAlong, along);
            if ((along > 0.040 + 1e-9 || along < -1e-9) && IsCalm)
            {
                Fail(Row.StartsNear, $"it starts {along * 1000:F1} ms along");
            }
            // From the packet that brought it to the picture that shows it: this frame.
            if (_game.Setting.Cuts == null && _game.Time - eye.HeardAt > 2.3 / pc.Rate + 0.15 * (_game.Setting.Hitches > 0 ? 1 : 0))
            {
                Fail(Row.NeverBoth, $"nobody had the ball for {(_game.Time - eye.HeardAt) * 1000:F0} ms after the message was there");
            }
            eye.SeenAt = pc.Shown;
            MeasureGap(pc, eye);
        }
        else if (pc.Shown > eye.SeenAt + 0.070)
        {
            // After the blend the ball is where it really is, and it moves on by exactly as much as time goes by.
            ball.At(pc.Shown - eye.Zero, out V3 place, out _, out _);
            double off = (place - pc.Picture.Ball).Len;
            if (!(off <= 1e-6))
            {
                Fail(Row.RealSpeed, $"it is {off * 100:F1} cm off its way");
            }
        }
        eye.WasThere = true;
        eye.Ball = ball;
        eye.Zero = pc.Match.IncomingZero;
    }

    private static void Remember(TwoPcs.Pc pc, Eye eye)
    {
        Picture now = pc.Picture;
        eye.Last[eye.Pictures++ % eye.Last.Length] = new Seen
        {
            Shown = pc.Shown, MyBat = now.MyBat.Place, FriendBat = now.FriendBat.Place, Ball = now.Ball, BallSpeed = now.BallSpeed, HasBall = now.HasBall,
            IsHeld = now.IsBallHeld,
        };
    }

    /// <summary>
    /// How far my picture had the old ball from where the friend struck it, when his bat was there in my picture, too. The
    /// match says such a number itself, but with the clock by which it also places the ball. So this one comes only from
    /// what was drawn: his real swing in his own pictures is looked for in mine, which tells how much later I see it.
    /// </summary>
    private void MeasureGap(TwoPcs.Pc pc, Eye eye)
    {
        if (!_said.TryGetValue(pc.Match.Count, out Said said) || said.Type != Codec.HitEvent)
        {
            return;
        }
        Eye his = _eyes[_game.Other(pc)];
        double struck = said.Shown - said.Hit.Age; // By his clock.
        var delays = new List<double>();
        for (int i = Math.Max(0, eye.Pictures - 12); i < eye.Pictures; i++)
        {
            Seen mine = eye.Last[i % eye.Last.Length];
            if (TryFind(his, mine.FriendBat, struck, out double when))
            {
                delays.Add(mine.Shown - when);
            }
        }
        if (delays.Count < 2 || eye.Pictures == 0)
        {
            return;
        }
        delays.Sort();
        double at = struck + delays[delays.Count / 2], along = pc.Shown - pc.Match.IncomingZero;
        if (along > 1e-9 && along < 0.040 - 1e-9)
        {
            StartsOff.Add((said.Hit.BeforeTime == 0, Math.Abs(pc.Match.IncomingZero - at))); // Else it had no choice.
        }
        // The last picture with the old ball in it, before that moment or a bit after.
        Seen last = eye.Last[(eye.Pictures - 1) % eye.Last.Length];
        for (int i = eye.Pictures - 1; i > Math.Max(0, eye.Pictures - 12) && last.Shown > at; i--)
        {
            last = eye.Last[(i - 1) % eye.Last.Length];
        }
        if (last.HasBall && !last.IsHeld && said.Hit.BeforeTime > 0)
        {
            Gaps.Add((said.Hit.BeforeTime, (V3.Add(last.Ball, last.BallSpeed, at - last.Shown) - said.Hit.Launch.P).Len));
        }
    }

    /// <summary>When his bat really was at this place, near his strike. Only while it moves so fast that this is clear.</summary>
    private static bool TryFind(Eye his, V3 place, double struck, out double when)
    {
        const double Near = 0.25, Fast = 2.0, Off = 0.03;
        double nearest = Off;
        when = double.NaN;
        for (int i = Math.Max(1, his.Pictures - his.Last.Length + 1); i < his.Pictures; i++)
        {
            Seen from = his.Last[(i - 1) % his.Last.Length], to = his.Last[i % his.Last.Length];
            V3 way = to.MyBat - from.MyBat;
            double time = to.Shown - from.Shown;
            if (Math.Abs(to.Shown - struck) > Near || way.Len < Fast * time)
            {
                continue;
            }
            double part = Math.Max(0, Math.Min(1, V3.Dot(place - from.MyBat, way) / V3.Dot(way, way)));
            double off = (V3.Add(from.MyBat, way, part) - place).Len;
            if (off < nearest)
            {
                nearest = off;
                when = from.Shown + part * time;
            }
        }
        return nearest < Off;
    }

    private void CheckJump(TwoPcs.Pc pc, Eye eye)
    {
        Picture before = pc.Before, now = pc.Picture;
        foreach (News news in pc.News)
        {
            if (news.Kind == NewsKind.FriendStroke)
            {
                // What the eye had seen of the old ball since his stroke, in both directions, is part of what has to be hidden.
                double along = pc.Shown - pc.Match.IncomingZero;
                // When the message comes sooner than usual, the old ball isn't at his bat yet.
                V3 real = _said.TryGetValue(pc.Match.Count, out Said said) && said.Type == Codec.HitEvent
                    ? V3.Add(said.Hit.Launch.P, said.Hit.Launch.V, along) : now.Ball;
                double gap = Math.Max(now.LastGap + (before.BallSpeed.Len + now.BallSpeed.Len) * Math.Min(0.040, along), (real - now.Ball).Len);
                eye.BlendSpeed = gap > 0.6 ? 1e9 : 1.5 * gap / 0.070; // A larger one isn't hidden.
                eye.BlendUntil = pc.Shown + 0.070;
            }
        }
        // More than one message at once, so what comes now is another ball. Its first packet may take a moment.
        eye.DeadUntil = pc.Match.Count > eye.Count + 1 ? _game.Time + 0.1 : eye.DeadUntil;
        eye.Count = pc.Match.Count;
        if (!before.HasBall || !now.HasBall || _game.Time < eye.DeadUntil)
        {
            return;
        }
        bool isTaken = now.IsBallHeld && !before.IsBallHeld; // It appears in a hand.
        if (isTaken || (before.IsBallHeld && now.IsBallHeld))
        {
            return;
        }
        double time = pc.Shown - pc.ShownBefore, fastest = Math.Max(before.BallSpeed.Len / Math.Max(0.5, before.OutgoingRate), now.BallSpeed.Len);
        double way = (now.Ball - before.Ball).Len, blend = pc.ShownBefore < eye.BlendUntil ? eye.BlendSpeed * time : 0;
        if (now.IsBallHeld || time > 0.1)
        {
            return;
        }
        double jump = way - 1.02 * fastest * time - blend;
        WorstJump = jump > WorstJump ? jump : WorstJump;
        if (!(jump <= (_game.Setting.Hitches > 0 ? 0.10 : 0.05))) // Neither may it be no number.
        {
            Fail(Row.NoJump, $"the ball of {pc.Me} jumps by {jump * 100:F0} cm, gap {now.LastGap * 100:F0} cm, in {pc.Match.Truth.Phase}, after {time * 1000:F0} ms");
        }
        // Nor may it hang in the air for a picture. Only where it flies on the same way, so without a bounce in between.
        double a = before.BallSpeed.Len, b = now.BallSpeed.Len, hang = 0.98 * Math.Min(a, b) * time - way - blend;
        if (hang > (_game.Setting.Hitches > 0 ? 0.10 : 0.05) && V3.Dot(before.BallSpeed, now.BallSpeed) > 0.9 * a * b)
        {
            Fail(Row.NoJump, $"the ball of {pc.Me} hangs, {hang * 100:F0} cm too short, in {pc.Match.Truth.Phase}, after {time * 1000:F0} ms");
        }
    }

    /// <summary>A ball in nobody's hand may only stand still when it lies on something, whatever has become of the line or the rally.</summary>
    private void CheckHang(TwoPcs.Pc pc, Eye eye)
    {
        Picture before = pc.Before, now = pc.Picture;
        bool stands = before.HasBall && now.HasBall && !before.IsBallHeld && !now.IsBallHeld && (now.Ball - before.Ball).Len < 1e-5;
        eye.StandsFor = stands ? eye.StandsFor + pc.Shown - pc.ShownBefore : 0;
        if (eye.StandsFor > 0.05 && !IsLying(now.Ball))
        {
            Fail(Row.NeverHangs, $"the ball of {pc.Me} hangs at {now.Ball.x:F2}, {now.Ball.y:F2}, {now.Ball.z:F2} in {pc.Match.Truth.Phase}");
            eye.StandsFor = 0;
        }
    }

    internal static bool IsLying(V3 ball)
    {
        const double Nearly = 0.005;
        return ball.z < Ball.FloorHeight + Ball.R + Nearly || (Ball.IsOverTop(ball) && ball.z > 0 && ball.z < Ball.R + Nearly);
    }

    /// <summary>What was told ahead for a moment has to be seen at that moment, unless it was taken back.</summary>
    private void CheckSounds(TwoPcs.Pc pc, Eye eye)
    {
        foreach (News news in pc.News)
        {
            switch (news.Kind)
            {
                case NewsKind.MyStrokeSoon:
                    StrokesAhead++;
                    eye.Ahead.Add(news);
                    break;
                case NewsKind.TableBounce or NewsKind.EdgeBounce or NewsKind.NetTouch or NewsKind.FloorBounce:
                    eye.Ahead.Add(news);
                    break;
                case NewsKind.MyStroke:
                    eye.Ahead.RemoveAll(told => told.Kind == NewsKind.MyStrokeSoon && Math.Abs(told.At - news.At) < 0.040);
                    if (_said.TryGetValue(pc.Match.Count, out Said mine) && mine.By == pc.Me && mine.Type == Codec.HitEvent)
                    {
                        mine.IsBlack = news.IsBlack;
                        _said[pc.Match.Count] = mine;
                    }
                    break;
                case NewsKind.FriendStroke when _said.TryGetValue(pc.Match.Count, out Said his) && his.By != pc.Me && his.IsBlack is bool isBlack:
                    RedHeard += isBlack ? 0 : 1;
                    BlackHeard += isBlack ? 1 : 0;
                    OtherSideHeard += isBlack != news.IsBlack ? 1 : 0;
                    break;
                case NewsKind.Silence:
                    int nearest = -1;
                    for (int i = 0; i < eye.Ahead.Count; i++)
                    {
                        nearest = nearest < 0 || Math.Abs(eye.Ahead[i].At - news.At) < Math.Abs(eye.Ahead[nearest].At - news.At) ? i : nearest;
                    }
                    if (nearest >= 0 && Math.Abs(eye.Ahead[nearest].At - news.At) < 1e-6)
                    {
                        StrokesTakenBack += eye.Ahead[nearest].Kind == NewsKind.MyStrokeSoon ? 1 : 0;
                        eye.Ahead.RemoveAt(nearest);
                    }
                    else
                    {
                        Fail(Row.Sounds, "a silence for nothing");
                    }
                    break;
            }
        }
        for (int i = eye.Ahead.Count - 1; i >= 0; i--)
        {
            News told = eye.Ahead[i];
            if (told.At > pc.Shown || (told.Kind == NewsKind.MyStrokeSoon && told.At > pc.Shown - 0.05))
            {
                continue;
            }
            eye.Ahead.RemoveAt(i);
            if (told.Kind == NewsKind.MyStrokeSoon)
            {
                Fail(Row.Sounds, "a stroke was told that never came");
                continue;
            }
            Bounces++;
            if (told.At < pc.ShownBefore || !pc.Before.HasBall)
            {
                continue; // The ball was new in this picture, and a bounce of a moment ago belongs to it.
            }
            double from = (told.Place - pc.Before.Ball).Len, to = (told.Place - pc.Picture.Ball).Len;
            double way = Math.Max(pc.Before.BallSpeed.Len, pc.Picture.BallSpeed.Len) / 0.6 * (pc.Shown - pc.ShownBefore);
            if (Math.Min(from, to) > way + 0.06 && pc.Shown > eye.BlendUntil)
            {
                Fail(Row.Sounds, $"a {told.Kind} is heard {Math.Min(from, to) * 100:F0} cm from the ball");
            }
        }
    }
}
