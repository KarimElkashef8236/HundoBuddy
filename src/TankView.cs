using System;
using System.Collections.Generic;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Shows the eggs in an aquarium aboard, lying in the sand, and what hatched from them, swimming above.
///
/// The aquarium only knows how to show its small fish. The things in it are ordinary items that are switched off, as
/// everything in a locker is. So this makes a picture of each: its meshes, bones and movements, without any of the
/// scripts, so nothing in it can bite, make a sound or be found by Nitrox.
///
/// Every game does this for itself. The places and paths follow from the game's clock and the item's id, so you and a
/// friend see the same egg in the same place, and the young one in the same turn.
/// </summary>
internal static class TankView
{
    private sealed class Picture
    {
        public Pickupable Item;
        public Transform Tank, Body;
        public Animator[] Moves;
        public Quaternion Lies;
        public int Seed, Look;
        public bool IsEgg;
        public int Spot;
    }

    /// <summary>Where eggs lie: between the corals, on the sand. In the aquarium's axes, in metres.</summary>
    private static readonly Vector3[] Spots =
    {
        new(0.72f, 0.4f, -0.14f), new(-0.78f, 0.5f, 0.14f), new(0f, 0.42f, 0.14f), new(-0.78f, 0.43f, -0.14f),
        new(0.82f, 0.4f, 0.14f), new(-0.08f, 0.46f, -0.14f), new(-0.52f, 0.43f, 0.14f), new(0.28f, 0.42f, 0f),
    };

    private const int MostYoung = 6;
    private const float InSight = 20f, OutOfSight = 26f; // Further out than in, or they would come and go at the line.

    // How large they are, along their longest side, and how far an egg sinks into the sand.
    private static float _eggSize = 0.24f, _youngSize = 0.38f, _sunk = 0.02f;
    // The young swim a flat figure of eight.
    private static float _swimLong = 0.7f, _swimWide = 0.09f, _swimHigh = 1.05f, _swimRise = 0.25f, _swimPeriod = 26f;

    private static readonly ShipSystems.Faults Trouble = new("tank-view", "Couldn't show the eggs in an aquarium");
    private static readonly List<Picture> Pictures = new();
    private static int _look;
    private static bool _made, _more; // One picture in each frame, so nobody sees it stutter.

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (Trouble.Off || !DayNightCycle.main)
        {
            return;
        }
        try
        {
            if (_look != ShipKeeper.Looks || _more)
            {
                _look = ShipKeeper.Looks;
                LookAround();
            }
            double now = DayNightCycle.main.timePassed;
            foreach (Picture picture in Pictures)
            {
                Move(picture, now);
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
            Reset();
        }
    }

    public static void Reset()
    {
        foreach (Picture picture in Pictures)
        {
            Remove(picture);
        }
        Pictures.Clear();
        _more = false;
    }

    private static void Remove(Picture picture)
    {
        if (picture.Body)
        {
            UnityEngine.Object.Destroy(picture.Body.gameObject);
        }
    }

    // ---------- What there is to show ----------

    private static void LookAround()
    {
        _made = _more = false;
        Camera camera = MainCamera.camera;
        foreach (ShipKeeper.Ship ship in ShipKeeper.Ships)
        {
            foreach (ShipKeeper.Box box in ship.Boxes)
            {
                if (!box.Tank || !box.Storage || box.Storage.container == null || !camera)
                {
                    continue;
                }
                Transform tank = box.Tank.transform;
                float within = Pictures.Exists(p => p.Tank == tank) ? OutOfSight : InSight;
                if ((tank.position - camera.transform.position).sqrMagnitude < within * within)
                {
                    LookAt(box);
                }
            }
        }
        for (int i = Pictures.Count - 1; i >= 0; i--)
        {
            if (Pictures[i].Look != _look || !Pictures[i].Body)
            {
                Remove(Pictures[i]);
                Pictures.RemoveAt(i);
            }
        }
    }

    private static void LookAt(ShipKeeper.Box box)
    {
        int young = 0;
        foreach (InventoryItem item in (IEnumerable<InventoryItem>)box.Storage.container)
        {
            Pickupable thing = item.item;
            bool isEgg = thing && thing.GetComponent<CreatureEgg>();
            if (!thing || (!isEgg && (thing.GetComponent<AquariumFish>() || ++young > MostYoung)))
            {
                continue;
            }
            Picture known = Pictures.Find(p => ReferenceEquals(p.Item, thing) && p.Tank == box.Tank.transform);
            if (known != null)
            {
                known.Look = _look;
                continue;
            }
            int seed = NitroxBridge.TryGetId(thing.gameObject, out Guid id) ? id.GetHashCode() & 0xFFFF : 0;
            int spot = isEgg ? FreeSpot(box.Tank.transform, seed) : 0;
            if (spot >= 0)
            {
                if (_made)
                {
                    _more = true; // In the next frame. The known ones after it still have to be seen.
                    continue;
                }
                _made = true;
                Pictures.Add(Make(thing, box.Tank.transform, isEgg, seed, spot));
            }
        }
    }

    /// <summary>The spot that belongs to this egg, or the next free one. Below zero when all are taken.</summary>
    private static int FreeSpot(Transform tank, int seed)
    {
        int taken = 0;
        foreach (Picture picture in Pictures)
        {
            taken |= picture.IsEgg && picture.Tank == tank ? 1 << picture.Spot : 0;
        }
        return FreeSpot(taken, seed, Spots.Length);
    }

    internal static int FreeSpot(int taken, int seed, int spots)
    {
        for (int i = 0; i < spots; i++)
        {
            int spot = (seed + i) % spots;
            if ((taken & 1 << spot) == 0)
            {
                return spot;
            }
        }
        return -1;
    }

    // ---------- Where it is ----------

    private static void Move(Picture picture, double now)
    {
        if (!picture.Body || !picture.Item)
        {
            return;
        }
        if (picture.IsEgg)
        {
            float progress = picture.Item.TryGetComponent(out CreatureEgg egg) ? egg.progress : 0f;
            foreach (Animator moves in picture.Moves)
            {
                moves.SetFloat(AnimatorHashID.progress, progress);
            }
            float rock = EggRules.Rock(progress, now, picture.Seed % 16);
            picture.Body.localRotation = Quaternion.Euler(rock, 0f, rock * 0.6f) * picture.Lies;
            return;
        }
        Vector3 at = PathAt(now, picture.Seed), next = PathAt(now + 0.2, picture.Seed);
        picture.Body.localPosition = at;
        if ((next - at).sqrMagnitude > 1e-8f)
        {
            picture.Body.localRotation = Quaternion.LookRotation(next - at);
        }
    }

    /// <summary>Where a young one swims, in the aquarium's axes. Each has its own height, and starts somewhere else.</summary>
    internal static Vector3 PathAt(double time, int seed)
    {
        double turns = time / (_swimPeriod + seed % 7);
        float turn = ((float)(turns - Math.Floor(turns)) + seed % 13 / 13f) * 2f * Mathf.PI;
        return new Vector3(_swimLong * Mathf.Sin(turn), _swimHigh + (seed % 5 - 2) * 0.12f + _swimRise * 0.5f * Mathf.Sin(turn * 2f + 1f),
            _swimWide * Mathf.Sin(turn * 2f));
    }

    // ---------- The picture ----------

    private static Picture Make(Pickupable item, Transform tank, bool isEgg, int seed, int spot)
    {
        var body = new GameObject("HundoBuddyTankView");
        var picture = new Picture
        {
            Item = item, Tank = tank, Body = body.transform, IsEgg = isEgg, Seed = seed, Spot = spot, Look = _look, Moves = Array.Empty<Animator>(),
        };
        try
        {
            GameObject copy = PictureOf.Make(item.transform, LayerMask.NameToLayer("Viewmodel"), out List<Renderer> drawn, out List<Animator> moves);
            copy.transform.SetParent(body.transform, false);
            Bounds size = PictureOf.Size(drawn);
            float longest = Mathf.Max(size.size.x, size.size.y, size.size.z);
            float scale = longest > 0.001f ? (isEgg ? _eggSize : _youngSize) / longest : 1f;
            copy.transform.localScale *= scale;
            // Eggs stand on their lowest point, creatures turn around their middle.
            Vector3 foot = isEgg ? new Vector3(size.center.x, size.min.y, size.center.z) : size.center;
            copy.transform.localPosition -= foot * scale;
            var sky = body.AddComponent<SkyApplier>();
            sky.renderers = drawn.ToArray(); // The ship's own light falls on it.
            body.transform.SetParent(tank, false);
            body.transform.localPosition = isEgg ? Spots[spot] + Vector3.down * _sunk : PathAt(DayNightCycle.main.timePassed, seed);
            picture.Lies = Quaternion.Euler(0f, seed % 360, 0f);
            body.transform.localRotation = picture.Lies;
            moves.RemoveAll(m => !PictureOf.Has(m, isEgg ? AnimatorHashID.progress : AnimatorHashID.speed));
            picture.Moves = isEgg ? moves.ToArray() : picture.Moves;
            foreach (Animator move in moves)
            {
                move.SetFloat(isEgg ? AnimatorHashID.progress : AnimatorHashID.speed, isEgg ? 0f : 0.3f);
            }
            return picture;
        }
        catch
        {
            UnityEngine.Object.Destroy(body);
            throw;
        }
    }
}
