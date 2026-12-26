using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using BepInEx;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// The music the ship's radio can play: the game's own, out of the files the game is installed with, and yours, out of a
/// folder. Nothing is copied and nothing is sent. Both are looked up on another thread, because a slow disk would
/// otherwise make the picture stutter.
/// </summary>
internal static class RadioFiles
{
    private const string FolderName = "HundoBuddy-Music";
    private const int MostFiles = 300;

    /// <summary>One of your own files.</summary>
    internal sealed class Own
    {
        public string Path, Title;
        public long Number;   // See RadioRules.NumberOf.
        public bool IsBroken; // FMOD couldn't play it.
    }

    /// <summary>Where a piece of the game's is. Index is below 0 when it wasn't found.</summary>
    internal struct Place
    {
        public string Path;
        public uint Offset;
        public int Index;
    }

    private static volatile Place[] _places;
    private static volatile List<Own> _own = new();
    private static volatile string _trouble, _folderTrouble;
    private static int _lookingForPlaces;
    private static volatile int _lookingForOwn;

    /// <summary>Whether the folder with your files has been read since the game started.</summary>
    public static bool WasRead { get; private set; }

    /// <summary>Whether it is being read right now, so that what isn't in the list may be there in a moment.</summary>
    public static bool IsReading => _lookingForOwn != 0;

    /// <summary>Your own files, by name. A new list each time it was read again, so keep the one you work with.</summary>
    public static List<Own> Yours => _own;

    public static string Folder => System.IO.Path.Combine(Paths.ConfigPath, FolderName);

    /// <summary>Starts looking for the game's pieces, once.</summary>
    public static void FindPieces()
    {
        if (_places != null || Interlocked.Exchange(ref _lookingForPlaces, 1) != 0)
        {
            return;
        }
        string folder = Application.streamingAssetsPath; // Only Unity's own thread may ask for this.
        ThreadPool.QueueUserWorkItem(_ => _places = Find(folder));
    }

    /// <summary>Whether the game's pieces have been looked up, and where this one is.</summary>
    public static bool TryPlace(int piece, out Place place)
    {
        Place[] places = _places;
        place = places == null ? default : places[piece];
        if (places != null && _trouble != null)
        {
            Plugin.LogOnce("radio-pieces", "Some of the game's music wasn't found, so the ship's radio is silent there: " + _trouble);
        }
        return places != null;
    }

    internal static Place[] Find(string folder)
    {
        var places = new Place[RadioRules.Pieces.Length];
        var banks = new Dictionary<string, KeyValuePair<uint, List<string>>>();
        var missing = new List<string>();
        for (int i = 0; i < places.Length; i++)
        {
            RadioPiece piece = RadioRules.Pieces[i];
            string path = System.IO.Path.Combine(folder, piece.Bank);
            if (!banks.TryGetValue(piece.Bank, out KeyValuePair<uint, List<string>> bank))
            {
                banks[piece.Bank] = bank = Read(path);
            }
            int index = bank.Value?.IndexOf(piece.Name) ?? -1;
            places[i] = new Place { Path = path, Offset = bank.Key, Index = index };
            if (index < 0)
            {
                missing.Add(piece.Title);
            }
        }
        _trouble = missing.Count > 0 ? string.Join(", ", missing) : null;
        return places;
    }

    private static KeyValuePair<uint, List<string>> Read(string path)
    {
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            List<string> names = RadioRules.NamesIn(file, out uint offset);
            return new KeyValuePair<uint, List<string>>(offset, names);
        }
        catch (Exception)
        {
            return default; // Reported as missing.
        }
    }

    /// <summary>Reads the folder with your own music, again if need be. Makes it the first time, so you can find it.</summary>
    public static void ReadYours()
    {
        if (Interlocked.Exchange(ref _lookingForOwn, 1) != 0)
        {
            return;
        }
        if (_folderTrouble != null) // From the last time. The log is only for Unity's own thread.
        {
            Plugin.LogOnce("radio-folder", $"Couldn't read the folder with your own music: {_folderTrouble}");
        }
        string folder = Folder;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                _own = List(folder, _own);
            }
            catch (Exception e)
            {
                _folderTrouble = e.Message;
            }
            finally
            {
                WasRead = true; // Also when that failed, or your friend would wait for ever.
                Interlocked.Exchange(ref _lookingForOwn, 0);
            }
        });
    }

    internal static List<Own> List(string folder, List<Own> before)
    {
        Directory.CreateDirectory(folder);
        var found = new List<Own>();
        foreach (FileInfo file in new DirectoryInfo(folder).GetFiles())
        {
            if (!RadioRules.IsMusic(file.Name) || file.Length == 0 || found.Count >= MostFiles)
            {
                continue;
            }
            long number = RadioRules.NumberOf(file.Name, file.Length);
            found.Add(before.Find(one => one.Number == number && one.Path == file.FullName) ?? new Own
            {
                Path = file.FullName, Title = System.IO.Path.GetFileNameWithoutExtension(file.Name), Number = number,
            });
        }
        found.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return found;
    }
}
