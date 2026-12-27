using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// "Look at my PDA": what you have open in it is on a card at the PDA in your avatar's hand, for whoever stands near.
///
/// The PDA in a friend's hand is only the device: its screen was dark, and turned away from everybody else anyway. So your
/// game says which tab you are in and what you point at there: an item, a blueprint or an entry of the databank. Theirs
/// draws it, turned towards them (see PdaCardView). Of beacons, photos, messages and the player list only the tab's name
/// is told, because those can hold things you typed.
/// </summary>
internal static class PdaCard
{
    private const float LookEvery = 0.25f; // Seconds. So never more than four messages a second.
    private const float TellAfter = 2f;    // A newcomer's game has to load first.
    private const float FindEvery = 0.5f;

    private sealed class Friend
    {
        public PdaNote Note;
        public PdaCardView View;
        public GameObject Model;
        public RemoteVrHands Hands;
        public float FindAt;
        public bool WasHere;
    }

    private static readonly HookGuard Guard = new("what your PDA shows");
    private static readonly Dictionary<ushort, Friend> Friends = new();
    private static Func<uGUI_BlueprintsTab, uGUI_BlueprintEntry, TechType> _typeOf;
    private static AccessTools.FieldRef<uGUI_EncyclopediaTab, uGUI_ListEntry> _opened;
    private static bool _resolved;

    private static PdaNote _told;
    private static PDATab _tab;
    private static TechType _item, _blueprint; // The last one you pointed at in this tab. It stays when you point at nothing.
    private static string _entry;
    private static uint _entryNumber;
    private static float _nextLook, _tellAt = float.PositiveInfinity;

    public static void Register()
    {
        PeerEvents.Listen(PeerEvents.PdaCard, Received);
        HandSync.PeerFound += () => _tellAt = Time.unscaledTime + TellAfter;
        if (Resolve())
        {
            Hooks.Add(Hooks.Game, "uGUI_BlueprintsTab", "OnPointerEnter", typeof(PdaCard), postfix: nameof(PointAtBlueprint_Postfix));
        }
    }

    /// <summary>Whether this version of the game has what's needed. Looked up once.</summary>
    internal static bool Resolve()
    {
        if (!_resolved)
        {
            _resolved = true;
            try
            {
                _typeOf = AccessTools.MethodDelegate<Func<uGUI_BlueprintsTab, uGUI_BlueprintEntry, TechType>>(
                    AccessTools.Method(typeof(uGUI_BlueprintsTab), "GetTechType"));
                _opened = AccessTools.FieldRefAccess<uGUI_EncyclopediaTab, uGUI_ListEntry>("activeEntry");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Friends only see which tab of your PDA is open, not what you point at: {e.Message}");
            }
        }
        return _typeOf != null && _opened != null;
    }

    // ---------- Your PDA ----------

    // Postfix on uGUI_BlueprintsTab.OnPointerEnter(uGUI_BlueprintEntry).
    public static void PointAtBlueprint_Postfix(uGUI_BlueprintsTab __instance, uGUI_BlueprintEntry __0)
    {
        if (!Guard.On || !__0)
        {
            return;
        }
        try
        {
            TechType type = _typeOf(__instance, __0);
            _blueprint = type != TechType.None ? type : _blueprint;
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }

    private static PdaNote Look()
    {
        PDA pda = Player.main ? Player.main.GetPDA() : null;
        uGUI_PDA screen = pda && pda.isInUse && Playtime.ShowMyPda.Value ? uGUI_PDA.main : null;
        PDATab tab = screen ? screen.currentTabType : PDATab.None;
        if (tab != _tab)
        {
            _tab = tab;
            _item = TechType.None;
            if (tab != PDATab.Journal)
            {
                _blueprint = TechType.None; // Not when its tab opens: the pointer may be on one before this is called.
            }
        }
        if (tab == PDATab.None)
        {
            return default;
        }
        switch (tab)
        {
            case PDATab.Inventory:
                InventoryItem item = ItemDragManager.hoveredItem;
                _item = item != null && item.item ? item.item.GetTechType() : _item;
                break;
            case PDATab.Journal when Resolve() && UISelection.HasSelection && UISelection.selected is uGUI_BlueprintEntry chosen:
                _blueprint = _typeOf((uGUI_BlueprintsTab)screen.tabJournal, chosen);
                break;
            case PDATab.Encyclopedia when Resolve():
                uGUI_ListEntry open = _opened((uGUI_EncyclopediaTab)screen.tabEncyclopedia);
                return Entry(open ? open.Key : null);
        }
        var note = new PdaNote { What = PdaNote.Shows.Tab, Tab = (int)tab };
        if (_item != TechType.None)
        {
            note.What = PdaNote.Shows.Item;
            note.Thing = (uint)_item;
        }
        else if (_blueprint != TechType.None)
        {
            note.What = PdaNote.Shows.Recipe;
            note.Thing = (uint)_blueprint;
        }
        if (note.What == PdaNote.Shows.Recipe && TechData.GetIngredients(_blueprint) is { } parts)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                note.SetCount(i, ShipCrafting.Count(Inventory.main, parts[i].techType));
            }
        }
        return note;
    }

    private static PdaNote Entry(string key)
    {
        if (string.IsNullOrEmpty(key) || !PDAEncyclopedia.GetEntryData(key, out PDAEncyclopedia.EntryData data))
        {
            return new PdaNote { What = PdaNote.Shows.Tab, Tab = (int)PDATab.Encyclopedia };
        }
        if (key != _entry)
        {
            _entry = key;
            // Time capsules hold what other players wrote, so only that it is one is told.
            _entryNumber = data.kind == PDAEncyclopedia.EntryData.Kind.TimeCapsule ? 0 : PdaCardRules.NumberOf(key);
        }
        return new PdaNote { What = PdaNote.Shows.Entry, Tab = (int)PDATab.Encyclopedia, Thing = _entryNumber };
    }

    private static void TellFriends(float now)
    {
        _nextLook = now + LookEvery;
        PdaNote note = Look();
        if (now >= _tellAt)
        {
            _tellAt = float.PositiveInfinity;
            _told = default; // Somebody new knows nothing yet. A closed PDA is what they expect.
        }
        if (!note.Equals(_told) && PeerEvents.Send(PeerEvents.PdaCard, (byte)note.What, note.Pack(), note.Counts))
        {
            _told = note;
        }
    }

    // ---------- A friend's ----------

    private static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!PdaNote.Unpack(data, position, rotation, out PdaNote note))
        {
            note = default; // Something only a newer version can show.
        }
        if (!Friends.TryGetValue(sender, out Friend friend))
        {
            Friends[sender] = friend = new Friend();
        }
        friend.Note = note;
        friend.FindAt = 0f;
        if (note.What == PdaNote.Shows.Nothing)
        {
            friend.View?.Hide();
        }
    }

    private static void Show(ushort id, Friend friend, Transform eyes, float now)
    {
        if (now >= friend.FindAt)
        {
            friend.FindAt = now + FindEvery;
            object remote = NitroxBridge.FindRemote(id);
            if (remote == null && friend.WasHere)
            {
                // They have left. They get the same number when they come back, and then their PDA is closed.
                friend.WasHere = false;
                friend.Note = default;
                friend.View?.Remove();
                friend.View = null;
                return;
            }
            friend.WasHere = remote != null;
            friend.Model = NitroxBridge.ModelOf(remote);
            HandSync.DrawnHands.TryGetValue(id, out friend.Hands);
        }
        if (!friend.Model || !friend.Model.activeInHierarchy || !Playtime.ShowMyPda.Value)
        {
            friend.View?.Hide();
            return;
        }
        Transform screen = friend.Hands ? friend.Hands.PdaScreen : null;
        // Without a PDA in their hand, because hands are switched off: where they would hold one.
        Vector3 place = screen ? screen.position : friend.Model.transform.TransformPoint(HandSync.AvatarEyes + new Vector3(0f, -0.28f, 0.45f));
        if ((place - eyes.position).sqrMagnitude > PdaCardRules.SeenWithin * PdaCardRules.SeenWithin)
        {
            friend.View?.Hide();
            return;
        }
        if (friend.View == null || !friend.View.Exists)
        {
            friend.View = new PdaCardView(); // The first one, or the last one went with an avatar that Nitrox made anew.
        }
        friend.View.Show(friend.Note, place, eyes.position, friend.Model.transform);
    }

    // ---------- Every frame ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now >= _nextLook && HandSync.AnyPeer && !WaitScreen.IsWaiting)
        {
            TellFriends(now);
        }
        if (Friends.Count == 0 || !MainCamera.camera)
        {
            return;
        }
        Transform eyes = MainCamera.camera.transform;
        foreach (KeyValuePair<ushort, Friend> friend in Friends)
        {
            if (friend.Value.Note.What != PdaNote.Shows.Nothing)
            {
                Show(friend.Key, friend.Value, eyes, now);
            }
        }
    }

    /// <summary>The session ended.</summary>
    public static void Reset()
    {
        foreach (Friend friend in Friends.Values)
        {
            friend.View?.Remove();
        }
        Friends.Clear();
        _told = default;
        _tab = PDATab.None;
        _item = _blueprint = TechType.None;
        _entry = null;
        _tellAt = float.PositiveInfinity;
    }
}
