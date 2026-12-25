using System.Text;
using System.Text.Json;

namespace Deskori.Core;

/// <param name="File">The name of a file that stayed.</param>
public record TidyTrouble(string File, string Why);
/// <param name="Problems">The first files that stayed where they were.</param>
/// <param name="Failed">How many stayed.</param>
/// <param name="Gone">For undo: files that are no longer where the tidy put them.</param>
public record TidyReport(int Done, int Total, long Bytes, TidyTrouble[] Problems, int Failed, bool Stopped, int Gone = 0);

/// <summary>Remembers the last tidy in a small file. The whole plan is on the disk before the first move, and each move is written down before it happens.</summary>
public sealed class TidyLog
{
    private record Head(int Version, DateTimeOffset At, string Folder, string[] Files, string[] Made);
    /// <param name="Done">False takes the line before it back: the move failed, or was undone.</param>
    private record Line(int File, string To, bool Done = true);

    private readonly string file;
    private readonly Head head;
    private readonly string?[] now; // where each file went, or null while it is in its old place
    private const int MostProblems = 20;
    public DateTimeOffset At => head.At;
    public string Folder => head.Folder;

    private TidyLog(string file, Head head) => (this.file, this.head, now) = (file, head, new string?[head.Files.Length]);

    /// <summary>Null when there is nothing to undo or the file cannot be read.</summary>
    public static TidyLog? Load(string file)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 50_000_000) return null;
            var lines = File.ReadAllLines(file);
            if (lines.Length == 0 || JsonSerializer.Deserialize<Head>(lines[0]) is not { Version: 1, Folder: not null, Made: not null, Files: { Length: > 0 and <= Tidy.Most } } head ||
                head.Files.Append(head.Folder).Concat(head.Made).Any(f => !Path.IsPathFullyQualified(f ?? ""))) return null;
            var log = new TidyLog(file, head);
            foreach (var text in lines.Skip(1))
            {
                Line? line;
                try { line = JsonSerializer.Deserialize<Line>(text); } catch (JsonException) { continue; } // cut off by a crash, before the move
                if (line?.To == null || line.File < 0 || line.File >= head.Files.Length || !Path.IsPathFullyQualified(line.To)) continue;
                log.now[line.File] = line.Done ? line.To : null;
            }
            return log;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return null; }
    }

    /// <summary>Files that are where the tidy put them. A move that was only planned when everything stopped is not one of them.</summary>
    private int[] Moved(Func<string, bool> exists) => [.. Enumerable.Range(0, now.Length).Where(i => now[i] is { } to && exists(to))];
    public int Count(Func<string, bool> exists) => Moved(exists).Length;

    /// <summary>The original and current place of every file that moved.</summary>
    public Dictionary<string, string> Places => Enumerable.Range(0, now.Length).Where(i => now[i] != null)
        .DistinctBy(i => head.Files[i], StringComparer.OrdinalIgnoreCase).ToDictionary(i => head.Files[i], i => now[i]!, StringComparer.OrdinalIgnoreCase); // some folders tell a.txt and A.txt apart

    private static void Write(FileStream log, object value)
    {
        // Starts a new line too, because a crash may have cut the one before.
        log.Write(Encoding.UTF8.GetBytes("\n" + JsonSerializer.Serialize(value) + "\n"));
        log.Flush(true);
    }
    private FileStream Open() => new(file, FileMode.Append, FileAccess.Write, FileShare.Read, 1);
    private void Forget() { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    private static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException && e is not OperationCanceledException;

    /// <param name="move">Moves one file and throws when the target exists.</param>
    /// <param name="check">Says why a file must stay after all, or null.</param>
    public static TidyReport Run(string file, string folder, TidyRow[] rows, DateTimeOffset at, Action<string, string, Action<long>, CancellationToken> move,
        Func<TidyRow, string?> check, Action<int, int> progress, CancellationToken stop)
    {
        rows = [.. rows.Where(r => r.Problem == null)];
        if (rows.Length == 0) throw new InvalidOperationException("Choose at least one file.");
        if (Load(file) is { } old) SafeMove.Sweep(old.Folders);
        var made = rows.Select(r => r.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !Directory.Exists(f)).ToArray();
        var log = new TidyLog(file, new(1, at, folder, [.. rows.Select(r => r.Path)], made));
        // The previous tidy cannot be undone after this, unless nothing moves.
        byte[]? previous = null;
        try { if (File.Exists(file)) previous = File.ReadAllBytes(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        string fresh = file + ".tmp";
        using (var stream = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(log.head) + "\n"));
            stream.Flush(true);
        }
        File.Move(fresh, file, true);

        List<TidyTrouble> problems = [];
        int done = 0;
        long bytes = 0;
        bool stopped = false;
        using (var stream = log.Open())
            for (int i = 0; i < rows.Length && !stopped; i++)
            {
                var row = rows[i];
                progress(i, rows.Length);
                if (stop.IsCancellationRequested) { stopped = true; break; }
                try
                {
                    if (check(row) is { } why) { problems.Add(new(Path.GetFileName(row.Path), why)); continue; }
                    Directory.CreateDirectory(row.Folder);
                    // Someone may have taken the name since the preview.
                    string to = Path.Combine(row.Folder, Tidy.Free(row.Folder, row.Name, Path.Exists));
                    log.Do(stream, i, to, () => move(row.Path, to, _ => { }, stop));
                    done++;
                    bytes += row.Size;
                }
                catch (OperationCanceledException) { stopped = true; }
                catch (Exception e) when (Expected(e)) { problems.Add(new(Path.GetFileName(row.Path), FileReads.Why(e))); }
            }
        Empty(made);
        if (done == 0)
        {
            log.Forget();
            if (previous != null) try { File.WriteAllBytes(fresh, previous); File.Move(fresh, file, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new(done, rows.Length, bytes, [.. problems.Take(MostProblems)], problems.Count, stopped);
    }

    private IEnumerable<string> Folders => head.Files.Select(f => Path.GetDirectoryName(f)!).Concat(now.OfType<string>().Select(f => Path.GetDirectoryName(f)!)).Distinct(StringComparer.OrdinalIgnoreCase);

    private void Do(FileStream stream, int item, string to, Action move)
    {
        Write(stream, new Line(item, to)); // when even this fails, the file stays
        try { move(); }
        catch
        {
            try { Write(stream, new Line(item, to, false)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // reading it back notices
            throw;
        }
        now[item] = to;
    }

    /// <summary>Folders the tidy made, as long as nothing is in them.</summary>
    private static void Empty(string[] folders)
    {
        foreach (var folder in folders)
            try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public TidyReport Undo(Func<string, bool> exists, Action<string, string, Action<long>, CancellationToken> move, Func<string, bool> busy, Action<int, int> progress, CancellationToken stop)
    {
        SafeMove.Sweep(Folders);
        var moved = Moved(exists);
        // A chosen folder that is not there is most likely on a drive that is not connected. Those files can still come back later.
        bool Away(string to) => Path.GetDirectoryName(to)! is var at && !Directory.Exists(at) && !head.Made.Contains(at, StringComparer.OrdinalIgnoreCase);
        var lost = Enumerable.Range(0, now.Length).Where(i => now[i] is { } to && !exists(to) && !exists(head.Files[i])).ToArray();
        var away = lost.Where(i => Away(now[i]!)).ToArray();
        int gone = lost.Length - away.Length, done = 0, total = moved.Length + away.Length;
        List<TidyTrouble> problems = [.. away.Select(i => new TidyTrouble(Path.GetFileName(now[i]!), "Its folder cannot be found. If it is on another drive, connect it and undo again."))];
        long bytes = 0;
        bool stopped = false;
        using (var stream = Open())
            foreach (int i in moved)
            {
                progress(done + problems.Count, total);
                if (stop.IsCancellationRequested) { stopped = true; break; }
                string from = now[i]!, to = head.Files[i], name = Path.GetFileName(from);
                try
                {
                    if (exists(to)) { problems.Add(new(name, "Another file has its old name now.")); continue; }
                    if (busy(from)) { problems.Add(new(name, "It is open in another app.")); continue; }
                    long size = new FileInfo(from).Length;
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    move(from, to, _ => { }, stop);
                    now[i] = null;
                    done++;
                    bytes += size;
                    try { Write(stream, new Line(i, from, false)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the file is back, so reading it finds nothing to do
                }
                catch (OperationCanceledException) { stopped = true; break; }
                catch (Exception e) when (Expected(e)) { problems.Add(new(name, FileReads.Why(e))); }
            }
        Empty(head.Made);
        if (away.Length == 0 && Moved(exists).Length == 0) Forget();
        return new(done, total, bytes, [.. problems.Take(MostProblems)], problems.Count, stopped, gone);
    }
}
