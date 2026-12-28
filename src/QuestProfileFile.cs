using System;
using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// Keeps what the Quest 3 profile has lowered out of the game's own file.
///
/// The game saves all its options whenever you change one of them, and it saves what is in force at that moment. Then the
/// profile's numbers would be the player's own from the next start on, also without HundoBuddy. So while it saves, it gets
/// the player's numbers for those that are only lent.
/// </summary>
internal static class QuestProfileFile
{
    /// <summary>Writes what the player has, and answers the game with what is in force, so that this stays as it is.</summary>
    internal sealed class Honest : GameSettings.ISerializer
    {
        private readonly GameSettings.ISerializer _file;
        private readonly Func<string, float, float> _theirs;

        /// <param name="theirs">Gets a setting's name and what is in force, and says what the player has.</param>
        public Honest(GameSettings.ISerializer file, Func<string, float, float> theirs)
        {
            _file = file;
            _theirs = theirs;
        }

        public bool IsReading() => _file.IsReading();

        public bool Serialize(string name, bool value) => _file.Serialize(name, value);

        public string Serialize(string name, string value) => _file.Serialize(name, value);

        public Color32 Serialize(string name, Color32 value) => _file.Serialize(name, value);

        public int Serialize(string name, int value)
        {
            _file.Serialize(name, Mathf.RoundToInt(_theirs(name, value)));
            return value;
        }

        public float Serialize(string name, float value)
        {
            _file.Serialize(name, _theirs(name, value));
            return value;
        }
    }

    private static readonly HookGuard Guard = new("keeping the Quest 3 profile out of the game's file");

    public static void Register() =>
        Hooks.Add(Hooks.Game, "GameSettings", "SerializeSettings", typeof(QuestProfileFile), prefix: nameof(Settings_Prefix), postfix: nameof(Settings_Postfix));

    // Prefix on GameSettings.SerializeSettings(ISerializer serializer), which reads and writes the game's file.
    public static void Settings_Prefix(ref GameSettings.ISerializer __0)
    {
        if (Guard.On && QuestProfile.IsOn && __0 != null && !__0.IsReading())
        {
            __0 = new Honest(__0, QuestProfile.ForFile);
        }
    }

    // Postfix on the same.
    public static void Settings_Postfix(GameSettings.ISerializer __0)
    {
        try
        {
            if (__0 != null && __0.IsReading())
            {
                QuestProfile.FileWasRead();
            }
        }
        catch (Exception e)
        {
            Guard.Failed(e);
        }
    }
}
