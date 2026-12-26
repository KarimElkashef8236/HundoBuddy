using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HundoBuddy;

/// <summary>
/// Call the cuddlefish: hold an empty hand to your mouth for a moment, as if you whistled, or press a key. Yours
/// answers and comes to you. When you have none, the nearest one does, and is yours from then on.
///
/// It stops just in front of you, near enough to stroke. When you are inside the Cyclops it comes to the bow window
/// instead (see PetEscort), and when you are in a base it waits outside until you come out. One that is too far away to
/// swim is put into the water at the edge of what you see, on the side it was on, as the game itself does when it has
/// lost you.
/// </summary>
internal static class PetCall
{
    private const string Answer = "event:/creature/cute_fish/command_follow", Glad = "event:/creature/cute_fish/idle";
    private const float WaitFor = 6f, ComesFor = 25f, StaysFor = 8f, HeardFrom = 40f, TooFar = 30f, PutAt = 14f;

    // From your eyes to your mouth, and how near the palm has to be. In metres.
    private static Vector3 _mouth = new(0f, -0.09f, 0.08f);
    private static float _near = 0.16f, _away = 0.22f;
    private static float _still = 0.07f; // A hand that moves more than this waves, or wipes your mask.
    private static float _holdFor = 0.6f; // Seconds, so that a hand that passes by doesn't call.
    // Where it stops: in front of your eyes and a little below.
    private static float _inFront = 1.25f, _inFrontOfVehicle = 4f, _below = 0.2f, _youMayMove = 1.2f;

    private static readonly ShipSystems.Faults Trouble = new("pet-call", "Couldn't call a cuddlefish");
    private static readonly float[] AtMouthSince = { -1f, -1f };
    private static readonly Vector3[] CameTo = new Vector3[2];
    private static readonly bool[] Counted = new bool[2];

    private static ConfigEntry<bool> _on;
    private static ConfigEntry<string> _keyName;
    private static string _readName;
    private static Key _key;
    private static CuteFish _coming;
    private static float _nextCall, _comesUntil;
    private static bool _arrived;
    private static Vector3 _place;

    public static void Bind(ConfigFile config)
    {
        _on = config.Bind("World", "CallTheCuddlefish", true,
            "Hold an empty hand to your mouth for a moment to call your cuddlefish. It comes to you, or to the bow window when you are in the Cyclops.");
        _keyName = config.Bind("World", "CallTheCuddlefishKey", "K", "The key that does the same on the keyboard, such as K or J.");
    }

    /// <summary>Called every frame.</summary>
    public static void Tick()
    {
        if (Trouble.Off || (PetSync.All.Count == 0 && HomeMemory.Mine.Pets.Count == 0)) // Not before you have ever had one.
        {
            return;
        }
        try
        {
            if (_on.Value && Time.unscaledTime >= _nextCall && ShipHome.InSession && IsAsking())
            {
                Call();
            }
            if (_coming is object)
            {
                Come();
            }
        }
        catch (Exception e)
        {
            Trouble.Note(e);
        }
    }

    public static void Reset()
    {
        _coming = null;
        AtMouthSince[0] = AtMouthSince[1] = -1f;
        Counted[0] = Counted[1] = false;
    }

    // ---------- Asking ----------

    private static bool IsAsking()
    {
        Player player = Player.main;
        if (!player || !player.IsAlive() || (player.cinematicModeActive && !HelmControls.Steering()) || WaitScreen.IsWaiting || !MainCamera.camera)
        {
            return false;
        }
        return KeyPressed() || HandAtMouth();
    }

    private static bool KeyPressed()
    {
        if (!ReferenceEquals(_readName, _keyName.Value))
        {
            _readName = _keyName.Value;
            _key = KeyName(_readName) is string key ? (Key)Enum.Parse(typeof(Key), key) : Key.None;
        }
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && _key != Key.None && Application.isFocused && !HelmControls.Typing() && HelmControls.HandsFree()
               && keyboard[_key].wasPressedThisFrame;
    }

    /// <summary>What the game's input calls a key. Null when there is no such key, so then only the hand calls.</summary>
    internal static string KeyName(string name) =>
        Array.Find(Enum.GetNames(typeof(Key)), key => string.Equals(key, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool HandAtMouth()
    {
        if (!HelmControls.HandsFree() || !PetHands.Palms(out Vector3 leftPalm, out Vector3 rightPalm))
        {
            AtMouthSince[0] = AtMouthSince[1] = -1f;
            return false;
        }
        PetTouch.HandsFree(out bool left, out bool right, true);
        Transform eyes = MainCamera.camera.transform;
        Vector3 leftAt = eyes.InverseTransformPoint(leftPalm) - _mouth, rightAt = eyes.InverseTransformPoint(rightPalm) - _mouth;
        // The ear is only 20 cm away, and a hand there talks over the radio.
        bool calls = IsHeld(0, left && !VoiceButton.HasNearer(0, leftAt.magnitude), leftAt);
        return IsHeld(1, right && !VoiceButton.HasNearer(1, rightAt.magnitude), rightAt) || calls;
    }

    /// <param name="at">Where the palm is, seen from your mouth.</param>
    private static bool IsHeld(int hand, bool isFree, Vector3 at)
    {
        float now = Time.unscaledTime, distance = at.magnitude;
        bool wasThere = AtMouthSince[hand] >= 0f;
        if (!isFree || distance > (wasThere ? _away : _near))
        {
            AtMouthSince[hand] = -1f;
            Counted[hand] = distance <= _near; // It brought something to eat. The empty hand after that doesn't call.
            return false;
        }
        if (!wasThere && !Counted[hand])
        {
            AtMouthSince[hand] = now;
            CameTo[hand] = at;
            Haptics.Buzz((Haptics.Hand)hand, 0.02f, 150f, 0.3f); // You are at the right place.
        }
        else if (!Counted[hand] && !IsStill(CameTo[hand], at))
        {
            AtMouthSince[hand] = now;
            CameTo[hand] = at;
        }
        if (Counted[hand] || now - AtMouthSince[hand] < _holdFor) // Once it counted, not again until it has been away.
        {
            return false;
        }
        Counted[hand] = true;
        Haptics.Buzz((Haptics.Hand)hand, 0.15f, 90f, 0.6f);
        return true;
    }

    internal static bool IsStill(Vector3 before, Vector3 now) => (now - before).sqrMagnitude < _still * _still;

    // ---------- It comes ----------

    private static void Call()
    {
        _nextCall = Time.unscaledTime + WaitFor;
        PetSync.Pet pet = Choose();
        if (pet == null)
        {
            GameMessages.Show("No cuddlefish is near enough to hear you.");
            return;
        }
        PetSync.Claim(pet);
        Called(pet.Fish);
        if (NitroxBridge.TryGetId(pet.Fish.gameObject, out Guid id))
        {
            ShipPet.Send(ShipPet.Called, id);
        }
        _coming = pet.Fish;
        _comesUntil = Time.unscaledTime + ComesFor;
        _arrived = false;
    }

    /// <summary>A friend called one.</summary>
    public static void Heard(Guid id)
    {
        GameObject body = NitroxBridge.FindObject(id);
        if (body && body.TryGetComponent(out CuteFish fish))
        {
            Called(fish);
        }
    }

    /// <summary>Something else wants this fish now.</summary>
    internal static void LetBe(CuteFish fish)
    {
        if (ReferenceEquals(_coming, fish))
        {
            _coming = null;
        }
    }

    private static void Called(CuteFish fish)
    {
        PetEscort.Called(fish);
        Vector3 me = MainCamera.camera ? MainCamera.camera.transform.position : fish.transform.position;
        if ((fish.transform.position - me).sqrMagnitude < HeardFrom * HeardFrom)
        {
            PetTouch.Play(fish, Answer, null, 0f);
        }
    }

    /// <summary>Your own that is nearest. Without one, the nearest of all.</summary>
    private static PetSync.Pet Choose()
    {
        NitroxBridge.InSession(out ushort me);
        PetSync.Pet chosen = null;
        bool isMine = false;
        float best = float.MaxValue;
        foreach (PetSync.Pet pet in PetSync.All)
        {
            if (!pet.Fish || !IsLoose(pet.Fish))
            {
                continue;
            }
            bool mine = pet.Known && pet.Word.Owner == me;
            float distance = (pet.Fish.transform.position - Player.main.transform.position).sqrMagnitude;
            if (chosen == null || IsBetter(mine, distance, isMine, best))
            {
                chosen = pet;
                isMine = mine;
                best = distance;
            }
        }
        return chosen;
    }

    internal static bool IsBetter(bool mine, float distance, bool otherIsMine, float otherDistance) =>
        mine != otherIsMine ? mine : distance < otherDistance;

    /// <summary>Alive, in the sea, and in nobody's bag or tank.</summary>
    internal static bool IsLoose(CuteFish fish) =>
        fish.gameObject.activeInHierarchy && fish.liveMixin && fish.liveMixin.IsAlive() && !fish.waterParkCreature.IsInsideWaterPark();

    private static void Come()
    {
        Player player = Player.main;
        if (!_coming || !IsLoose(_coming) || !player || !player.IsAlive() || !MainCamera.camera || Time.unscaledTime > _comesUntil)
        {
            _coming = null;
            return;
        }
        if (PetSync.IsFriends(_coming))
        {
            _coming = null; // It goes to whoever called last. When you both do at once, all games agree on who that is.
            return;
        }
        if (PetEscort.Has(_coming) || player.currentSub || player.currentEscapePod)
        {
            return; // It can't come in, and in a Cyclops it goes to the window. When you come out in time, it comes to you.
        }
        Transform eyes = MainCamera.camera.transform;
        float distance = player.currentMountedVehicle ? _inFrontOfVehicle : _inFront;
        // Once it is there it stays put when you only turn your head, or you could never lay a hand on it.
        if (!_arrived || (_place - eyes.position).sqrMagnitude > (distance + _youMayMove) * (distance + _youMayMove))
        {
            _place = eyes.position + Ahead(eyes.forward) * distance + Vector3.down * _below;
            _place.y = Mathf.Min(_place.y, -0.6f); // It stays in the water when you don't.
        }
        if ((_coming.transform.position - eyes.position).sqrMagnitude > TooFar * TooFar
            && NitroxBridge.Systems.IsOurs(_coming.gameObject)) // Until then a friend's game would put it back.
        {
            Fetch(_coming, eyes.position);
        }
        PetSteer.To(_coming, _place, (eyes.position - _place).normalized, 5f);
        if (!_arrived && (_coming.transform.position - _place).sqrMagnitude < 0.8f * 0.8f)
        {
            _arrived = true;
            _comesUntil = Time.unscaledTime + StaysFor;
            PetTouch.Play(_coming, Glad, null, 0f);
        }
    }

    /// <summary>The way you look, but never quite up or down: it would hang over your head.</summary>
    internal static Vector3 Ahead(Vector3 look)
    {
        look.y = Mathf.Clamp(look.y, -0.5f, 0.5f);
        return look.sqrMagnitude > 0.01f ? look.normalized : Vector3.forward;
    }

    /// <summary>Puts it where it can swim to you in a few seconds: in open water, with nothing between you.</summary>
    private static void Fetch(CuteFish fish, Vector3 eyes)
    {
        Vector3 away = fish.transform.position - eyes;
        for (int i = 0; i < 8; i++)
        {
            Vector3 place = eyes + Around(away, i) * PutAt;
            place.y = Mathf.Min(place.y, -1.5f);
            Vector3 way = place - eyes;
            if (IsFree(place, 0.8f) && !HitsRock(eyes, way))
            {
                fish.transform.position = place;
                return;
            }
        }
    }

    /// <summary>Level, first the side it is on, then further and further around you.</summary>
    internal static Vector3 Around(Vector3 away, int step)
    {
        float turn = (step + 1) / 2 * (step % 2 == 0 ? 1 : -1) * Mathf.PI / 4f + Mathf.Atan2(away.x, away.z);
        return new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
    }

    private static bool HitsRock(Vector3 from, Vector3 way)
    {
        int hits = UWE.Utils.RaycastIntoSharedBuffer(from, way.normalized, way.magnitude, -5, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
        {
            if (!UWE.Utils.sharedHitBuffer[i].collider.attachedRigidbody)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether there is neither rock nor anything built. Ships and creatures move away, so they don't count.</summary>
    internal static bool IsFree(Vector3 place, float radius)
    {
        int found = UWE.Utils.OverlapSphereIntoSharedBuffer(place, radius, -5, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < found; i++)
        {
            if (!UWE.Utils.sharedColliderBuffer[i].attachedRigidbody)
            {
                return false;
            }
        }
        return true;
    }
}
