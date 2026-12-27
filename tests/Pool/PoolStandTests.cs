using System;
using HundoBuddy;
using HundoBuddy.Halls;
using HundoBuddy.Pool;
using HundoBuddy.Tennis;
using UnityEngine;

namespace HundoBuddyTests.Pool;

/// <summary>Where one may stand, and what the server is told.</summary>
internal static class PoolStandTests
{
    private const float Step = 0.0133f; // One picture at 90 a second, at full speed.

    private static readonly TableSize[] Tables = (TableSize[])Enum.GetValues(typeof(TableSize));

    public static void Run()
    {
        Func<HallArea> before = PoolStandPlan.Free;
        try
        {
            Floor();
            Start();
            foreach (HallArea area in new[] { HallArea.LargeRoom, HallArea.ShipsRoom })
            {
                PoolStandPlan.Free = () => area;
                Stick(area);
            }
            Over();
            Avatar();
        }
        finally
        {
            PoolStandPlan.Free = before;
        }
    }

    private static void Check(string name, bool ok, string detail = "") => Program.Check("pool stand: " + name, ok, detail);

    private static PoolStandPlan Plan(TableSize table) => new(null, TablePlan.Of(table));

    /// <summary>The floor of the ship's middle room that is always free, from the plan.</summary>
    private static bool IsFloor(Vector3 at) => at.x is >= -2.5601f and <= 2.3401f && at.z is >= -3.2001f and <= 0.3001f && at.y == 0.75f
        && !(at.x is > -0.85f and < 0.75f && at.z > 0.1001f);

    private static void Floor()
    {
        int off = 0, moved = 0, places = 0;
        foreach (TableSize table in Tables)
        {
            PoolStandPlan plan = Plan(table);
            for (float x = HallRoom.Left - 1f; x <= HallRoom.Right + 1f; x += 0.05f)
            {
                for (float z = HallRoom.Back - 1f; z <= HallRoom.Front + 1f; z += 0.05f)
                {
                    places++;
                    var head = new Vector2(x, z);
                    Vector3 stands = plan.OnFloor(head);
                    off += IsFloor(stands) ? 0 : 1;
                    moved += IsFloor(new Vector3(x, 0.75f, z)) && (Math.Abs(stands.x - x) > 1e-4f || Math.Abs(stands.z - z) > 1e-4f) ? 1 : 0;
                    for (float facing = 0f; facing < 360f; facing += 90f)
                    {
                        off += IsFloor(plan.ToSend(new Vector3(x, 0.75f, z), facing)) ? 0 : 1;
                        off += IsFloor(plan.ToSend(new Vector3(x, 0.3f, z), facing)) ? 0 : 1; // Down on a shot.
                    }
                }
            }
        }
        Check("the walking copy is on free floor of the ship, wherever the head is in the room and a metre beyond", off == 0, $"{off} of {places}");
        Check("and right below the head wherever that is free floor", moved == 0, moved.ToString());
    }

    private static void Start()
    {
        bool isRight = true, isFree = true;
        foreach (TableSize table in Tables)
        {
            PoolStandPlan plan = Plan(table);
            double rail = plan.Table.OuterLength / 2;
            isRight &= Math.Abs(plan.Spot.x - (-0.05 - rail - 0.55)) < 1e-4 && Math.Abs(plan.Spot.y + 1.43f) < 1e-4f && plan.Yaw == 90f;
            isFree &= HallArea.ShipsRoom.Nearest(plan.Spot) == plan.Spot;
        }
        Check("you start 55 cm behind the head of the table, looking along it", isRight);
        Check("that is inside the ship's own room for every table", isFree);
        PoolStandPlan changed = Plan(TableSize.Pool8);
        float before = changed.Spot.x;
        changed.Table = TablePlan.Of(TableSize.Snooker12);
        Check("another table has another place", changed.Spot.x < before - 0.3f);
        changed.Spot = new Vector2(1f, -3f);
        changed.Yaw = 0f;
        Check("and somebody who comes second can be put somewhere else", changed.Spot == new Vector2(1f, -3f) && changed.Yaw == 0f);
        bool isBehind = true, isKnown = true;
        foreach (TableSize table in Tables)
        {
            PoolStandPlan plan = Plan(table);
            Vector2 head = plan.Spot;
            plan.StandAt(Side.B);
            Vector2 foot = plan.Spot;
            isBehind &= Math.Abs(foot.x + head.x + 0.1f) < 1e-4f && foot.y == head.y && plan.Yaw == 270f;
            plan.StandAt(Side.A);
            isBehind &= plan.Spot == head && plan.Yaw == 90f;
            isKnown &= plan.EndAt(head) == Side.A && plan.EndAt(foot) == Side.B && plan.EndAt(head + new Vector2(0.3f, -0.4f)) == Side.A
                && plan.EndAt(foot + new Vector2(0f, 0.8f)) == Side.None && plan.EndAt(PoolStandPlan.SpotOf(0, plan.Table.OuterWidth / 2 + 0.3)) == Side.None;
        }
        Check("the other end is just as far behind the foot of the table, looking back along it", isBehind);
        Check("it is known at which end somebody stands, and that he has walked away", isKnown);
        Vector2 spot = PoolStandPlan.SpotOf(1, 0.5);
        Check("the table's axes are the ship's, around its own middle", Near(spot, 0.95f, -0.93f) && PoolStandPlan.YawOf(new V3(1, 0, 0)) == 90f && PoolStandPlan.YawOf(new V3(0, 1, 0)) == 0f
            && Math.Abs(PoolStandPlan.YawOf(new V3(-1, 0, 0)) - 270f) < 1e-3f && Math.Abs(PoolStandPlan.YawOf(new V3(0, -1, 0)) - 180f) < 1e-3f);
        Check("the height goes from 20 cm lower to 50 cm higher", changed.LowestHeight == -0.2f && changed.HighestHeight == 0.5f);
    }

    private static bool Near(Vector2 at, float x, float y) => Math.Abs(at.x - x) < 1e-4f && Math.Abs(at.y - y) < 1e-4f;

    /// <summary>How deep a head is over the wood, with the 5 cm around it.</summary>
    private static float Depth(TablePlan table, Vector2 at) => Math.Min((float)table.OuterLength / 2 + 0.05f - Math.Abs(at.x + 0.05f), (float)table.OuterWidth / 2 + 0.05f - Math.Abs(at.y + 1.43f));

    private static void Stick(HallArea area)
    {
        var random = new System.Random(3);
        string where = area.Left < -3.2f ? "in the room" : "in the ship";
        int over = 0, outside = 0, steps = 0;
        foreach (TableSize table in Tables)
        {
            PoolStandPlan plan = Plan(table);
            for (int walk = 0; walk < 60; walk++)
            {
                Vector2 at = plan.Spot;
                double way = random.NextDouble() * 2 * Math.PI;
                for (int i = 0; i < 700; i++, steps++)
                {
                    way += (random.NextDouble() - 0.5) * 0.4;
                    at += plan.Step(at, new Vector2((float)Math.Cos(way) * Step, (float)Math.Sin(way) * Step));
                    over += Depth(plan.Table, at) > 1e-4f ? 1 : 0;
                    outside += (area.Nearest(at) - at).magnitude > 1e-4f ? 1 : 0;
                }
            }
        }
        Check($"the stick never takes you over a table or into a wall {where}", over == 0 && outside == 0, $"{over} over, {outside} outside of {steps}");

        PoolStandPlan pool = Plan(TableSize.Pool9);
        Vector2 side = pool.Spot + new Vector2(0.45f, 0f);
        for (int i = 0; i < 400; i++)
        {
            side += pool.Step(side, new Vector2(Step * 0.7f, Step * 0.7f));
        }
        Check($"pushed against the table at a slant you go along it {where}", side.y > -1.43f + pool.Table.OuterWidth / 2 && side.x > 0.5f, $"{side.x:0.00} {side.y:0.00}");

        // One's own feet go anywhere, and the stick must neither pull anybody back nor help him further out.
        var far = new Vector2(area.Left - 0.4f, -1.4f);
        Check($"who has walked out on his own isn't pulled back {where}", pool.Step(far, new Vector2(-Step, 0f)) == Vector2.zero && pool.Step(far, new Vector2(Step, 0f)).x == Step
            && pool.Step(far, new Vector2(0f, Step)).y == Step);
    }

    private static void Over()
    {
        PoolStandPlan.Free = () => HallArea.LargeRoom;
        bool canLeave = true;
        foreach (TableSize table in Tables)
        {
            PoolStandPlan plan = Plan(table);
            for (int way = 0; way < 16; way++)
            {
                double turn = way * Math.PI / 8;
                Vector2 at = PoolStandPlan.SpotOf(0.1, 0.05), step = new((float)Math.Cos(turn) * Step, (float)Math.Sin(turn) * Step);
                int left = 0;
                while (Depth(plan.Table, at) > 0f && left++ < 400)
                {
                    at += plan.Step(at, step);
                }
                canLeave &= left < 400;
            }
        }
        Check("who is over the table can walk out in every direction", canLeave);
    }

    private static void Avatar()
    {
        TablePlan table = TablePlan.Of(TableSize.Pool9);
        float halfLength = (float)table.OuterLength / 2 + 0.15f, halfWidth = (float)table.OuterWidth / 2 + 0.15f;
        Check("who leans over the long side is seen beside it", Near(PoolStandPlan.BesideTable(table, PoolStandPlan.SpotOf(0.3, 0.4)), 0.25f, -1.43f + halfWidth)
            && Near(PoolStandPlan.BesideTable(table, PoolStandPlan.SpotOf(0.3, -0.4)), 0.25f, -1.43f - halfWidth));
        Check("and who leans over an end, behind that", Near(PoolStandPlan.BesideTable(table, PoolStandPlan.SpotOf(-1.2, 0.05)), -0.05f - halfLength, -1.38f)
            && Near(PoolStandPlan.BesideTable(table, PoolStandPlan.SpotOf(1.2, 0.05)), -0.05f + halfLength, -1.38f));
        Vector2 beside = PoolStandPlan.SpotOf(-2.2, 0);
        Check("who stands beside the table is seen where he is", PoolStandPlan.BesideTable(table, beside) == beside);
        bool isSteady = PoolStandPlan.Behind(-0.2f) == 0f && PoolStandPlan.Behind(0f) == 0f && PoolStandPlan.Behind(0.02f) < 0.03f;
        float before = 0f;
        for (float drop = 0f; drop <= 1.2f; drop += 0.01f)
        {
            float behind = PoolStandPlan.Behind(drop);
            isSteady &= behind >= before && behind - before < 0.05f;
            before = behind;
        }
        Check("the lower the eyes, the further behind them stand the feet, without a jump", isSteady && before > 0.46f && before < 0.53f, before.ToString("F2"));
        double off = 0, back = 0;
        for (float drop = 0f; drop <= 0.44f; drop += 0.02f)
        {
            // From the hips to the head, upright, as the figure has them, and to where the head is. Then what the back makes of it.
            Vector3 upright = new(0f, 0.62f, 0.09f), wanted = new(0f, 0.62f - drop, 0.09f + PoolStandPlan.Behind(drop));
            float degrees = BowSums.Turn(upright, wanted, Vector3.up, out Vector3 axis, out float by) ? by * Math.Sign(axis.x) : 0f;
            double lean = Math.Atan2(upright.z, upright.y) + degrees * Math.PI / 180;
            off = Math.Max(off, Math.Abs(Math.Cos(lean) * upright.magnitude - wanted.y));
            back = Math.Max(back, Math.Abs(Math.Sin(lean) * upright.magnitude - wanted.z));
        }
        Check("and so a back that bends brings the head down to the cue", off < 0.12 && back < 0.06, $"{off:F2} m too high and {back:F2} too far back at most");
        int inside = 0;
        foreach (TableSize size in Tables)
        {
            PoolStandPlan plan = Plan(size);
            for (float x = -1.8f; x <= 1.8f; x += 0.05f)
            {
                for (float y = -0.9f; y <= 0.9f; y += 0.05f)
                {
                    // His body is where his eyes are, less the lean of the avatar, and the floor of the ship lets him stand there.
                    Vector2 eyes = PoolStandPlan.BesideTable(plan.Table, PoolStandPlan.SpotOf(x, y));
                    Vector3 stands = plan.OnFloor(eyes);
                    inside += Depth(plan.Table, new Vector2(stands.x, stands.z)) > 0f ? 1 : 0;
                }
            }
        }
        Check("nobody is seen standing in a table, whatever its size", inside == 0, inside.ToString());
    }
}
