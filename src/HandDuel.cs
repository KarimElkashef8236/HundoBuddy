using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HundoBuddy;

/// <summary>
/// Rock, paper, scissors without a table: face a friend, shake your fists three times together, and show.
///
/// Each game only watches its own player's hand, which it knows best, and tells the other one two things: "shaken three
/// times", and then the sign. A round needs the first of these from both within a second, so one fist that bobs up and
/// down means nothing. The signs appear over the hands once both games know both.
/// </summary>
internal static class HandDuel
{
    // Event data. BoardTables has the numbers before these.
    private const byte Ready = 5, Show = 6;

    private static float _within = 2f, _ahead = 0.5f, _apart = 0.22f;
    private static float _showFor = 2.4f, _above = 0.2f, _large = 0.17f;
    private const float HintAfter = 1.4f, HintEvery = 90f, HintAgain = 12f;

    private static readonly ShakeCounter[] Shakes = { new(), new() };
    private static readonly float[] IndexInFist = new float[2];
    private static readonly SignReader Reader = new();
    private static readonly DuelRound Round = new();
    private static readonly DuelMatch Match = new();

    private static ushort _with;
    private static int _reads = -1, _myHand, _theirHand; // Hands: 0 is left, below 0 none.
    private static float _busyUntil, _hintAt = float.PositiveInfinity, _nextHint, _askedAt = float.NegativeInfinity;
    private static GameObject _mine, _theirs, _score;

    // ---------- Every frame ----------

    public static void Tick()
    {
        float now = Time.unscaledTime;
        ShowSigns(now);
        if (!Hooks.SubmersedVr || !GameHands.MayPlay() || Player.main.IsUnderwater() || !NitroxBridge.InSession(out _))
        {
            Forget();
            return;
        }
        if (now >= _hintAt)
        {
            Hint(now);
        }
        Vector3 eyes = MainCamera.camera.transform.position;
        RemoteVrHands friend = FriendInFront(eyes, out ushort id);
        if (_reads >= 0)
        {
            Read(now);
        }
        else if (friend && now >= _busyUntil && !Round.On)
        {
            for (int i = 0; i < Shakes.Length; i++)
            {
                Watch(i, friend, id, eyes, now);
            }
        }
        else
        {
            Shakes[0].Clear();
            Shakes[1].Clear();
        }
        switch (Round.Step(now))
        {
            case DuelRound.News.Begins:
                _hintAt = float.PositiveInfinity;
                break;
            case DuelRound.News.Reveals:
                Reveal(now);
                break;
            case DuelRound.News.Fails:
                Round.Clear();
                RemoveSigns();
                break;
        }
        if (Round.On && Round.Mine != HandSign.None && !_mine)
        {
            _mine = Sheet("My sign", Round.Mine, true); // Your own you may see at once.
            _busyUntil = now + 5f;
        }
    }

    /// <summary>The nearest friend you look at whose hands you can see, or null.</summary>
    private static RemoteVrHands FriendInFront(Vector3 eyes, out ushort id)
    {
        id = 0;
        Vector3 ahead = Flat(MainCamera.camera.transform.forward).normalized;
        RemoteVrHands best = null;
        float least = _within;
        foreach (KeyValuePair<ushort, RemoteVrHands> friend in HandSync.DrawnHands)
        {
            if (!friend.Value || !friend.Value.Ready)
            {
                continue;
            }
            Vector3 to = Flat(friend.Value.transform.position - eyes);
            float away = to.magnitude;
            if (away < least && Vector3.Dot(to, ahead) > _ahead * away && PeerCheck.Knows(friend.Key, BoardGames.Since))
            {
                least = away;
                best = friend.Value;
                id = friend.Key;
            }
        }
        return best;
    }

    private static Vector3 Flat(Vector3 way) => new(way.x, 0f, way.z);

    private static void Watch(int hand, RemoteVrHands friend, ushort id, Vector3 eyes, float now)
    {
        ShakeCounter shakes = Shakes[hand];
        float[] fingers = GameHands.IsFree(hand, now) ? GameHands.Fingers(hand, now) : null;
        Vector3 palm = fingers == null ? default : GameHands.Palm(hand);
        if (fingers == null || Touches(friend, palm)) // Fists that bump into each other play something else.
        {
            shakes.Clear();
            return;
        }
        bool fist = HighFives.IsFist(fingers);
        if (fist && shakes.Count < ShakeCounter.Enough - 1)
        {
            IndexInFist[hand] = fingers[1];
        }
        if (!shakes.Step(now, palm - eyes, fist))
        {
            return;
        }
        if (shakes.Count > 1) // A closed hand goes down once all the time. A buzz would only make you wonder.
        {
            Haptics.Buzz((Haptics.Hand)hand, 0.04f, 60f, 0.2f + 0.15f * shakes.Count);
        }
        if (shakes.Count < ShakeCounter.Enough)
        {
            return;
        }
        Shakes[0].Clear();
        Shakes[1].Clear();
        Meet(id);
        Match.Prepare(now);
        bool answers = Round.Ready(now);
        PeerEvents.Send(PeerEvents.BoardGame, Ready, new Vector3(id, Match.Mine, Match.Theirs), new Quaternion(answers ? 1f : 0f, 0f, 0f, 0f));
        Reader.Begin(now, IndexInFist[hand]);
        _reads = hand;
    }

    private static bool Touches(RemoteVrHands friend, Vector3 palm) =>
        (friend.TryPalm(true, out Vector3 left) && (left - palm).sqrMagnitude < _apart * _apart)
        || (friend.TryPalm(false, out Vector3 right) && (right - palm).sqrMagnitude < _apart * _apart);

    /// <summary>Somebody else than the last time: a new match.</summary>
    private static void Meet(ushort friend)
    {
        if (_with != friend && !Round.On)
        {
            _with = friend;
            Round.Clear();
            Match.Clear();
        }
    }

    private static void Read(float now)
    {
        float[] fingers = GameHands.IsFree(_reads, now) ? GameHands.Fingers(_reads, now) : null;
        if (fingers == null)
        {
            _reads = -1; // The hand is gone, so there is no sign. The round ends by itself.
            return;
        }
        HandSign sign = Reader.Step(now, fingers);
        if (sign == HandSign.None)
        {
            return;
        }
        Round.Show(sign);
        PeerEvents.Send(PeerEvents.BoardGame, Show, new Vector3(_with, (float)sign, _reads), Quaternion.identity);
        _myHand = _reads;
        _busyUntil = now + 1.2f; // As long as a round can still begin with this sign.
        _reads = -1;
    }

    // ---------- What the friend's game says ----------

    public static void Received(ushort sender, byte data, Vector3 position, Quaternion rotation)
    {
        if (!BoardGames.DuelsOn || !NitroxBridge.InSession(out ushort me) || position.x != me)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (data == Ready)
        {
            Meet(sender);
            if (_with == sender && position.y >= 0f && position.z >= 0f)
            {
                Match.Prepare(now);
                Match.Agree((int)position.z, (int)position.y);
                Round.TheirReady(now, answers: rotation.x == 1f);
                if (now - _askedAt < HintAgain)
                {
                    _hintAt = now + HintAfter; // Once may have been nothing. Twice, they mean it.
                }
                _askedAt = now;
            }
        }
        else if (data == Show && _with == sender && position.y >= 1f && position.y <= 3f)
        {
            Round.TheyShow((HandSign)(int)position.y);
            _theirHand = position.z > 0f ? 1 : 0;
        }
    }

    /// <summary>They shook their fist at you, and you may not know why.</summary>
    private static void Hint(float now)
    {
        _hintAt = float.PositiveInfinity;
        if (now >= _nextHint && !Round.On)
        {
            _nextHint = now + HintEvery;
            string name = NitroxBridge.NameOf(NitroxBridge.FindRemote(_with), _with);
            GameMessages.Show($"{name} wants to play rock, paper, scissors. Shake your fist three times together, then show.",
                "A friend wants to play rock, paper, scissors.");
        }
    }

    // ---------- The end of a round ----------

    private static void Reveal(float now)
    {
        HandSign mine = Round.Mine, theirs = Round.Theirs;
        int better = Signs.Compare(mine, theirs);
        Round.Clear();
        Match.Round(now, better);
        RemoveSigns();
        _busyUntil = now + _showFor;
        _mine = Sheet("My sign", mine, better >= 0);
        _theirs = Sheet("Their sign", theirs, better <= 0);
        _score = Score(better);
        ShowSigns(now);

        Vector3 place = MainCamera.camera.transform.position;
        if (Match.Winner != 0)
        {
            BoardTables.CountDuel(_with, Match.Winner > 0);
        }
        if (better == 0)
        {
            BoardFeel.Pop(place);
            Haptics.Buzz((Haptics.Hand)_myHand, 0.1f, 60f, 0.4f);
        }
        else if (better > 0)
        {
            BoardFeel.Won(place);
            BoardFeel.Cheer();
        }
        else
        {
            BoardFeel.Lost(place);
            Haptics.Buzz((Haptics.Hand)_myHand, 0.35f, 30f, 0.5f);
        }
    }

    private static GameObject Sheet(string name, HandSign sign, bool bright)
    {
        GameObject sheet = Sheet("HundoBuddy " + name, _large);
        Image back = Add<Image>("Back", sheet.transform);
        back.sprite = BoardPictures.Get(BoardPicture.Card);
        back.type = Image.Type.Sliced;
        back.color = new Color(0.01f, 0.05f, 0.08f, 0.6f);
        Image picture = Add<Image>("Sign", sheet.transform);
        picture.sprite = BoardPictures.Get(BoardPictures.Of(sign));
        picture.color = bright ? new Color(1f, 0.8f, 0.35f) : new Color(0.6f, 0.75f, 0.8f, 0.7f);
        picture.rectTransform.sizeDelta = new Vector2(86f, 86f);
        return sheet;
    }

    /// <summary>"2 : 1" between the two of you, with your own rounds first.</summary>
    private static GameObject Score(int better)
    {
        GameObject sheet = Sheet("HundoBuddy score", 0.3f);
        TextMeshProUGUI text = Add<TextMeshProUGUI>("Text", sheet.transform);
        text.font = HandReticle.main.compTextHand.font;
        text.fontSize = 22f;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        string what = Match.Winner > 0 ? "You win the match!" : Match.Winner < 0 ? "They win the match"
            : better == 0 ? "The same. Once more" : better > 0 ? "Your round" : "Their round";
        text.text = $"{what}\n{Match.Mine} : {Match.Theirs}";
        return sheet;
    }

    /// <summary>A canvas of 100 by 100 units, this many metres wide.</summary>
    private static GameObject Sheet(string name, float wide)
    {
        var sheet = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        sheet.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        ((RectTransform)sheet.transform).sizeDelta = new Vector2(100f, 100f);
        sheet.transform.localScale = Vector3.one * (wide / 100f);
        return sheet;
    }

    private static T Add<T>(string name, Transform parent) where T : Graphic
    {
        var made = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(100f, 100f);
        T graphic = made.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    /// <summary>The signs stay over the hands for as long as they show.</summary>
    private static void ShowSigns(float now)
    {
        if (_mine && now >= _busyUntil)
        {
            RemoveSigns();
        }
        if (!_mine || !MainCamera.camera)
        {
            return;
        }
        Vector3 eyes = MainCamera.camera.transform.position;
        Transform wrist = HelmWheelHands.Wrist(_myHand);
        if (wrist)
        {
            Place(_mine, wrist.position + Vector3.up * _above, eyes);
        }
        if (!_theirs)
        {
            return;
        }
        if (HandSync.DrawnHands.TryGetValue(_with, out RemoteVrHands friend) && friend)
        {
            Vector3 theirs = friend.TryPalm(_theirHand == 0, out Vector3 palm) ? palm : friend.transform.position + Vector3.up;
            Place(_theirs, theirs + Vector3.up * _above, eyes);
        }
        Place(_score, (_mine.transform.position + _theirs.transform.position) * 0.5f + Vector3.up * 0.16f, eyes);
    }

    private static void Place(GameObject sheet, Vector3 at, Vector3 eyes)
    {
        sheet.transform.position = at;
        Vector3 way = at - eyes;
        if (way.sqrMagnitude > 0.0001f)
        {
            sheet.transform.rotation = Quaternion.LookRotation(way, Vector3.up); // It is read from the side its z points away from.
        }
    }

    private static void RemoveSigns()
    {
        Destroy(ref _mine);
        Destroy(ref _theirs);
        Destroy(ref _score);
    }

    private static void Destroy(ref GameObject sheet)
    {
        if (sheet)
        {
            Object.Destroy(sheet);
        }
        sheet = null;
    }

    private static void Forget()
    {
        Shakes[0].Clear();
        Shakes[1].Clear();
        _reads = -1;
        Round.Clear();
        _hintAt = float.PositiveInfinity;
    }

    public static void Reset()
    {
        Forget();
        RemoveSigns();
        Match.Clear();
        _with = 0;
        _busyUntil = _nextHint = 0f;
        _askedAt = float.NegativeInfinity;
    }
}
