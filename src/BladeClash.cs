using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Two knives that meet: sparks, a clang, and a hard tap in both hands.
///
/// Only a player in VR moves a blade by hand, so their game looks whether it meets the one drawn in a friend's hand,
/// and tells the others. What you see of a friend is a moment old, so both games hardly ever see the same meeting at
/// the same time. Whichever notices first decides, and the other one doesn't count it again.
/// </summary>
internal static class BladeClash
{
    private sealed class Rival
    {
        public ushort Id;
        public Transform Hand;
        public Knife Knife;
        public readonly PaceMeter Pace = new();
        public bool Apart = true;
        public float MetAt = -100f;
    }

    private const float LookEvery = 0.3f, ArmsLength = 3f;
    private const float Again = 0.4f; // Seconds before the same two blades can meet again.

    // Metres, and metres per second. Blades that only rest on each other make no sound.
    private static float _touching = 0.07f, _apart = 0.14f, _slowest = 1f;
    private static float _pitch = 1.9f, _ring = 1.5f; // Of the two sounds a clang is made of.

    private static readonly List<Rival> Rivals = new();
    private static readonly List<ushort> Ids = new();
    private static ConfigEntry<bool> _on;
    private static FMODAsset _ringing;
    private static float _nextLook;

    public static void Bind(ConfigFile config) => _on = config.Bind("Tools", "BladesClash", true,
        "When your knife meets your friend's, there are sparks and a clang, and in VR you both feel it.");

    public static void Register() => PeerEvents.Listen(PeerEvents.Blades, Received);

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (!Hooks.SubmersedVr || !_on.Value)
        {
            return;
        }
        Knife mine = NitroxBridge.InSession(out _) ? BladeSwing.InHand() : null;
        Transform room = HelmWheelHands.Room;
        if (!mine || !BladeLine.TryOwn(mine, room, out Vector3 guard, out Vector3 tip, out _))
        {
            if (Rivals.Count > 0)
            {
                Rivals.Clear();
                _nextLook = 0f;
            }
            return;
        }
        float now = Time.unscaledTime;
        if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            LookAround();
        }
        guard = room.TransformPoint(guard);
        tip = room.TransformPoint(tip);
        foreach (Rival rival in Rivals)
        {
            Follow(rival, guard, tip, now);
        }
    }

    private static void LookAround()
    {
        NitroxBridge.RemotePlayerIds(Ids);
        Rivals.RemoveAll(gone => !Ids.Contains(gone.Id));
        foreach (ushort id in Ids)
        {
            Rival rival = Rivals.Find(r => r.Id == id);
            if (rival == null)
            {
                Rivals.Add(rival = new Rival { Id = id });
            }
            rival.Hand = NitroxBridge.HandOf(NitroxBridge.FindRemote(id));
            rival.Knife = KnifeIn(rival.Hand);
        }
    }

    private static Knife KnifeIn(Transform hand)
    {
        for (int i = 0; hand && i < hand.childCount; i++)
        {
            if (hand.GetChild(i).TryGetComponent(out Knife knife) && knife.gameObject.activeInHierarchy)
            {
                return knife;
            }
        }
        return null;
    }

    private static void Follow(Rival rival, Vector3 guard, Vector3 tip, float now)
    {
        if (!rival.Knife || rival.Knife.transform.parent != rival.Hand || !rival.Knife.gameObject.activeInHierarchy
            || (rival.Hand.position - guard).sqrMagnitude > ArmsLength * ArmsLength)
        {
            rival.Pace.Clear();
            return;
        }
        BladeLine.Ends(rival.Knife, out Vector3 theirGuard, out Vector3 theirTip);
        // How fast the blades come together. A ship that carries you both doesn't count.
        float pace = rival.Pace.Add(now, theirTip - tip).magnitude;
        float distance = BladeLine.Closest(guard, tip, theirGuard, theirTip, out float onMine, out float onTheirs);
        if (distance > _apart)
        {
            rival.Apart = true;
        }
        else if (distance < _touching && rival.Apart && pace >= _slowest && now - rival.MetAt >= Again)
        {
            Meets(rival, now);
            Clash((Vector3.Lerp(guard, tip, onMine) + Vector3.Lerp(theirGuard, theirTip, onTheirs)) * 0.5f, true);
            PeerEvents.Send(PeerEvents.Blades, (byte)rival.Id, new Vector3(onMine, onTheirs, 0f), Quaternion.identity);
        }
    }

    private static void Meets(Rival rival, float now)
    {
        rival.Apart = false;
        rival.MetAt = now;
    }

    // A friend's game saw two blades meet: theirs, and that of the player in the byte.
    private static void Received(ushort sender, byte data, Vector3 places, Quaternion rotation)
    {
        if (!_on.Value || !NitroxBridge.InSession(out ushort me))
        {
            return;
        }
        bool mine = data == (byte)me;
        float now = Time.unscaledTime;
        if (mine && Rivals.Find(r => r.Id == sender) is Rival rival)
        {
            if (now - rival.MetAt < Again)
            {
                return; // Seen here already.
            }
            Meets(rival, now);
        }
        Knife met = mine && Inventory.main ? Inventory.main.GetHeldTool() as Knife : null;
        Knife theirs = met ? met : KnifeIn(NitroxBridge.HandOf(NitroxBridge.FindRemote(sender)));
        if (theirs)
        {
            BladeLine.Ends(theirs, out Vector3 guard, out Vector3 tip);
            Clash(Vector3.Lerp(guard, tip, met ? places.y : places.x), met);
        }
    }

    private static void Clash(Vector3 at, bool felt)
    {
        if (felt)
        {
            Haptics.Buzz(Haptics.Hand.Both, 0.07f, 160f, 1f);
            Haptics.Buzz(Haptics.Hand.Both, 0.12f, 60f, 0.5f, 0.07f);
        }
        Knife knife = Inventory.main ? Inventory.main.GetHeldTool() as Knife : null;
        if (knife)
        {
            Ring(knife.attackSound, at, _pitch);
        }
        Ring(_ringing ? _ringing : _ringing = GameSounds.Asset("event:/loot/pickup_scrapmetal"), at, _ring);
        Sparks(at);
    }

    /// <summary>
    /// The game has no sound of steel on steel. A knife that hits something and a piece of scrap metal, both played
    /// faster and so higher, come close. Played here directly, because each game makes its own.
    /// </summary>
    private static void Ring(FMODAsset asset, Vector3 at, float pitch)
    {
        if (!asset || !GameSounds.Exists(asset.path))
        {
            return;
        }
        FMOD.Studio.EventInstance sound = FMODUWE.GetEvent(asset);
        if (sound.isValid())
        {
            sound.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(at));
            sound.setPitch(pitch);
            sound.start();
            sound.release();
        }
    }

    private static void Sparks(Vector3 at)
    {
        VFXSurfaceTypeManager effects = VFXSurfaceTypeManager.main;
        ParticleSystem sparks = effects ? effects.Play(VFXSurfaceTypes.metal, VFXEventTypes.knife, at) : null;
        if (sparks)
        {
            sparks.Emit(20);
        }
        if (!MiscSettings.flashes)
        {
            return;
        }
        var flash = new GameObject("HundoBuddy blade flash");
        flash.transform.position = at;
        Light light = flash.AddComponent<Light>();
        light.color = new Color(1f, 0.75f, 0.4f);
        light.range = 2.5f;
        light.intensity = 1.6f;
        Object.Destroy(flash, 0.08f);
    }

    public static void Reset()
    {
        Rivals.Clear();
        _nextLook = 0f;
    }
}
