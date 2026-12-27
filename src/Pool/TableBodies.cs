using System;
using System.IO;
using System.Reflection;

namespace HundoBuddy.Pool;

/// <summary>
/// The numbers of each table and cloth for the physics. They lie inside the plugin as text (data/tables.txt), written by
/// the model in Python that they were found with. The cushions of the two pool tables were fitted later, to high-speed
/// films and to what players know: tests/Pool/PoolCushionTests.cs has the numbers.
/// </summary>
internal static class TableBodies
{
    private const string File = "HundoBuddy.Pool.tables.txt";

    private static readonly TableBody[] Made = new TableBody[6 * 3];

    /// <summary>
    /// The first time it takes two or three milliseconds, so ask while the hall fades in. The same object every time:
    /// nobody may change it.
    /// </summary>
    public static TableBody Of(TableSize table, ClothSpeed cloth)
    {
        int at = (int)table * 3 + (int)cloth;
        return Made[at] ??= Read(TablePlan.Of(table).Body, cloth);
    }

    private static TableBody Read(string name, ClothSpeed cloth)
    {
        string wanted = $"game {name}, {cloth.ToString().ToLowerInvariant()}";
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(File);
        using var reader = new StreamReader(stream);
        for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
        {
            if (line == wanted)
            {
                return TableBody.Read(reader);
            }
        }
        throw new InvalidDataException($"There are no numbers for '{wanted}'.");
    }
}
