using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Cheers: two bottles or cups meet, both of you hear the clink and feel it, and aboard it goes into the ship's log.
///
/// It works like a high five (see HighFives): each game compares your own drink with the one drawn in your friend's hand,
/// tells the other when they meet, and HandContact sees to it that one clink is one clink on both sides.
/// </summary>
internal static class Toast
{
    // The game has no sound of two bottles, but it has bottles. The first one it knows is used.
    private static readonly string[] Clinks =
    {
        "event:/loot/pickup_glass", "event:/loot/pickup_filteredwater", "event:/loot/pickup_bigwaterbottle", "event:/loot/pickup_quartz",
    };

    private const float ArmsLength = 2.5f; // Friends further away than this can't be reached.

    // Metres. A bottle is thicker than an empty hand, so the palms are still this much further apart when they meet.
    private static float _thickness = 0.06f;

    private static readonly Dictionary<ushort, HandContact[]> Contacts = new();
    private static readonly HandTrail[] Trails = { new(), new() };
    private static ConfigEntry<bool> _on;
    private static FMODAsset _clink;
    private static bool _soundless;

    public static void Bind(ConfigFile config) => _on = config.Bind("Together", "Cheers", true,
        "VR: when you and a friend each hold a drink, knock them together for a toast. Aboard your Cyclops it goes into the ship's log, once an evening.");

    public static void Register() => PeerEvents.Listen(PeerEvents.Cheers, Received);

    internal static bool IsDrink(TechType type) => type is TechType.FilteredWater or TechType.DisinfectedWater or TechType.BigFilteredWater
        or TechType.WaterFiltrationSuitWater or TechType.Coffee;

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !_on.Value || HandSync.DrawnHands.Count == 0 || !MainCamera.camera)
        {
            return;
        }
        bool left = HasDrink(0), right = HasDrink(1);
        if ((!left && !right) || !HandSync.LocalHands(out Transform leftHand, out Transform rightHand))
        {
            return;
        }
        float now = Time.unscaledTime;
        Vector3 me = MainCamera.camera.transform.position; // Measured from here, so that swimming along isn't a swing of the arm.
        Trails[0].Add(now, leftHand.position + leftHand.rotation * HelmWheelHands.Palm(0) - me);
        Trails[1].Add(now, rightHand.position + rightHand.rotation * HelmWheelHands.Palm(1) - me);
        foreach (KeyValuePair<ushort, RemoteVrHands> friend in HandSync.DrawnHands)
        {
            RemoteVrHands theirs = friend.Value;
            if (!theirs || (theirs.transform.position - me).sqrMagnitude > ArmsLength * ArmsLength)
            {
                continue;
            }
            for (int pair = 0; pair < 4; pair++)
            {
                bool mineLeft = pair % 2 == 0, theirLeft = pair < 2;
                if ((mineLeft ? left : right) && IsDrink(FriendCarry.Shows(friend.Key, theirLeft)) && theirs.TryPalm(theirLeft, out Vector3 palm))
                {
                    Follow(friend.Key, mineLeft, theirLeft, palm, me, now);
                }
            }
        }
    }

    public static void Reset() => Contacts.Clear();

    private static bool HasDrink(int hand)
    {
        Pickupable item = InHand.Carried(hand);
        return item && IsDrink(item.GetTechType());
    }

    private static void Follow(ushort friend, bool myLeft, bool theirLeft, Vector3 palm, Vector3 me, float now)
    {
        float distance = Trails[myLeft ? 0 : 1].Distance(now, palm - me) - _thickness;
        switch (ContactOf(friend, myLeft, theirLeft).Step(now, distance))
        {
            case HandContact.Result.Met:
                Clink(friend, myLeft, palm);
                PeerEvents.Send(PeerEvents.Cheers, HighFives.Pack(myLeft, theirLeft, false, friend), palm, Quaternion.identity);
                break;
            case HandContact.Result.Told:
                Clink(friend, myLeft, palm);
                break;
        }
    }

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        HighFives.Unpack(data, out bool theirLeft, out bool myLeft, out _);
        // Not when it was somebody else's drink, or when this game hasn't seen the two come near each other.
        if (NitroxBridge.InSession(out ushort me) && HighFives.IsFor(data, me) && Contacts.ContainsKey(sender))
        {
            ContactOf(sender, myLeft, theirLeft).Tell(Time.unscaledTime, false);
        }
    }

    private static HandContact ContactOf(ushort friend, bool myLeft, bool theirLeft)
    {
        if (!Contacts.TryGetValue(friend, out HandContact[] pairs))
        {
            pairs = new[] { new HandContact(), new HandContact(), new HandContact(), new HandContact() };
            Contacts[friend] = pairs;
        }
        return pairs[(myLeft ? 0 : 1) + (theirLeft ? 0 : 2)];
    }

    private static void Clink(ushort friend, bool left, Vector3 place)
    {
        Haptics.Buzz(left ? Haptics.Hand.Left : Haptics.Hand.Right, 0.05f, 160f, 0.9f);
        PlayClink(place);
        ShipsLog.YouToasted(NitroxBridge.NameOf(NitroxBridge.FindRemote(friend), friend));
    }

    /// <summary>Glass on glass.</summary>
    public static void PlayClink(Vector3 place)
    {
        if (!_clink && !_soundless)
        {
            foreach (string path in Clinks)
            {
                if (GameSounds.Exists(path))
                {
                    _clink = GameSounds.Asset(path);
                    break;
                }
            }
            _soundless = !_clink;
        }
        if (_clink)
        {
            FMODUWE.PlayOneShot(_clink, place, 1f);
        }
    }
}
