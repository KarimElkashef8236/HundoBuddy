using System;
using System.IO;
using System.Threading;
using HundoBuddy.Tennis;

namespace HundoBuddyTests.Tennis;

/// <summary>The file with the records, while another program has it open, and when the game ends in the middle of writing.</summary>
internal static class RecordsFileTests
{
    private static void Check(string name, bool ok, string detail = "") => Program.Check("tennis file: " + name, ok, detail);

    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "HundoBuddyTests-" + Guid.NewGuid().ToString("N")), path = Path.Combine(folder, "tennis.json");
        Directory.CreateDirectory(folder);
        try
        {
            New(path);
            CantBeRead(path);
            CantBeWritten(path);
            AtTheEnd(path);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>-1 in the moment in which the other thread swaps the files.</summary>
    private static int InFile(string path, string name)
    {
        try
        {
            // File.ReadAllText would keep the other thread from swapping the files, and that thread then waits half a minute.
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return TennisRecords.Read(reader.ReadToEnd()).Best(name);
        }
        catch (IOException)
        {
            return -1;
        }
    }

    /// <summary>The other thread has done its work, or has had two seconds for it.</summary>
    private static bool Waits(Func<bool> isDone)
    {
        for (int i = 0; i < 400; i++)
        {
            if (isDone())
            {
                return true;
            }
            Thread.Sleep(5);
        }
        return false;
    }

    private static void Put(RecordsFile file, string name, int best) => file.IsDirty |= file.Book.KeepBest(name, best);

    private static void New(string path)
    {
        var file = new RecordsFile(path);
        bool isEmpty = file.Book.Best("one") == 0 && file.TakeProblem() == null;
        file.Save(0);
        bool isLeft = !File.Exists(path);
        Put(file, "one", 5);
        file.Save(1);
        Check("no file yet is fine, and the first change makes one", isEmpty && isLeft && Waits(() => File.Exists(path) && InFile(path, "one") == 5));
    }

    private static void CantBeRead(string path)
    {
        var file = new RecordsFile(path);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Put(file, "two", 7);
            file.Save(0);
            file.Save(RecordsFile.Every + 1);
            file.SaveNow();
        }
        bool isKept = InFile(path, "one") == 5 && InFile(path, "two") == 0;
        bool isSaid = file.TakeProblem() != null && file.TakeProblem() == null;
        file.Save(3 * RecordsFile.Every);
        Check("a file that can't be read is never written over", isKept && isSaid, $"{isKept} {isSaid}");
        Check("and when it can be, the old and the new are put together", file.Book.Best("one") == 5 && file.Book.Best("two") == 7
            && Waits(() => InFile(path, "one") == 5 && InFile(path, "two") == 7));

        file = new RecordsFile(path);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check("until then the book is empty, but it works", file.Book.Best("one") == 0);
        }
        file.Save(0);
        Check("it is read again even when nothing has changed", file.Book.Best("one") == 5);
    }

    private static void CantBeWritten(string path)
    {
        var file = new RecordsFile(path);
        Put(file, "three", 9);
        string problem = null;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) // Others may read it, but nobody may replace it.
        {
            file.Save(0);
            Waits(() => (problem = file.TakeProblem()) != null);
        }
        file.Save(1);
        file.Save(RecordsFile.Every + 1);
        Thread.Sleep(30);
        bool isPatient = InFile(path, "three") == 0;
        file.Save(RecordsFile.AfterFailure + 2);
        Check("a write that failed is tried again, but not all the time", problem != null && isPatient && Waits(() => InFile(path, "three") == 9), $"{problem} {isPatient}");
    }

    private static void AtTheEnd(string path)
    {
        var file = new RecordsFile(path);
        Put(file, "four", 1);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            file.Save(0);
            Waits(() => file.TakeProblem() != null);
        }
        file.SaveNow();
        Check("the end of the game writes what failed before", InFile(path, "four") == 1);

        bool isNewest = true;
        for (int i = 2; i < 30; i++)
        {
            Put(file, "four", i);
            file.Save(100 * i); // The other thread may not have begun yet, or be in the middle of it.
            Put(file, "four", 100 + i);
            file.SaveNow();
            if (file.TakeProblem() != null)
            {
                file.SaveNow(); // Here a virus scanner can be faster, too.
            }
            isNewest &= InFile(path, "four") == 100 + i;
        }
        Thread.Sleep(30);
        Check("and no older text comes after it", isNewest && InFile(path, "four") == 129);
    }
}
