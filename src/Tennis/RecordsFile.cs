using System;
using System.IO;
using System.Threading;

namespace HundoBuddy.Tennis;

/// <summary>
/// The file with the records of the table, and the book that was read from it.
///
/// Another program can have the file open at any moment, such as a virus scanner or a backup. If reading fails, the book
/// is empty, and writing that one would wipe out every match you two have played. So nothing is written before the file
/// could be read, and then the two are put together. If writing fails, it is tried again. No game objects.
/// </summary>
internal sealed class RecordsFile
{
    internal const float Every = 5f, AfterFailure = 30f; // Seconds between two tries.

    private readonly string _path;
    private readonly object _gate = new();
    private TennisRecords _book;
    private bool _isUnread;
    private float _next;
    private string _waiting; // The text that is to be written. Only ever the newest, so an old one can't come after it.
    private volatile bool _isWriting, _hasFailed;
    private volatile string _problem;

    public RecordsFile(string path) => _path = path;

    public TennisRecords Book
    {
        get
        {
            if (_book == null)
            {
                _isUnread = !TryRead(out string text);
                _book = TennisRecords.Read(text);
            }
            return _book;
        }
    }

    /// <summary>Something in the book isn't in the file yet.</summary>
    public bool IsDirty { get; set; }

    /// <summary>What went wrong since the last time, for the log. Null: nothing.</summary>
    public string TakeProblem()
    {
        string problem = _problem;
        _problem = null;
        return problem;
    }

    /// <summary>
    /// Every frame in which a moment of work can't be seen. A change waits a little for the next one. The writing itself
    /// is done by another thread.
    /// </summary>
    public void Save(float now)
    {
        if (_hasFailed)
        {
            _hasFailed = false;
            IsDirty = true;
            _next = now + AfterFailure; // It may never work, and putting the text together takes time.
        }
        if ((!IsDirty && !_isUnread) || now < _next || _isWriting)
        {
            return;
        }
        _next = now + Every;
        if (IsRead() && IsDirty)
        {
            IsDirty = false;
            _waiting = _book.Write();
            _isWriting = true;
            ThreadPool.QueueUserWorkItem(_ => Write());
        }
    }

    /// <summary>The session or the game is over. Other threads may not get to finish any more, so this one writes.</summary>
    public void SaveNow()
    {
        if ((IsDirty || _hasFailed || _isWriting) && IsRead())
        {
            IsDirty = _hasFailed = false;
            lock (_gate)
            {
                _waiting = _book.Write();
                Write();
            }
        }
    }

    private void Write()
    {
        lock (_gate)
        {
            string text = _waiting;
            _waiting = null; // Whoever comes second, this thread or the other one, has nothing left to do.
            try
            {
                if (text != null)
                {
                    HomeMemory.Save(_path, text);
                }
            }
            catch (Exception e)
            {
                _problem = "couldn't be written: " + e.Message;
                _hasFailed = true;
            }
            _isWriting = false;
        }
    }

    /// <summary>Whether the file may be replaced. If it couldn't be read until now, this tries once more.</summary>
    private bool IsRead()
    {
        TennisRecords book = Book;
        if (_isUnread && TryRead(out string text))
        {
            _isUnread = false;
            _book = TennisRecords.Read(text + book.Write()); // What is new comes last, and the last line counts.
        }
        return !_isUnread;
    }

    /// <returns>False when there is a file and it can't be read. No file is fine.</returns>
    private bool TryRead(out string text)
    {
        text = null;
        try
        {
            text = File.Exists(_path) ? File.ReadAllText(_path) : null;
            return true;
        }
        catch (Exception e)
        {
            _problem = "couldn't be read yet, so nothing is written either: " + e.Message;
            return false;
        }
    }
}
