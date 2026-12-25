using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Deskori.Core;

/// <param name="Case">keep, lower, upper, title or first.</param>
/// <param name="Date">none, taken or modified.</param>
/// <param name="Number">none, start, end or only (the number replaces the name).</param>
/// <param name="Order">name, oldest or newest.</param>
public record RenameRules(string Find = "", string Replace = "", bool MatchCase = false, string Before = "", string After = "", string Case = "keep",
    string Date = "none", string DatePlace = "start", bool Time = false, string Number = "none", int Start = 1, int Digits = 2, string Order = "name", bool Trim = false);
public record RenameFile(string Id, string Path, DateTime Modified, DateTime? Taken = null);
/// <param name="Problem">Why this name cannot be used. Nothing is renamed while any row has one.</param>
public record RenameRow(string Id, string Path, string From, string To, string? Problem)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool Changed => From != To;
    [System.Text.Json.Serialization.JsonIgnore] public string Target => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, To);
}
/// <param name="File">Position in the list that was planned.</param>
/// <param name="Loop">Part of a swap, which goes through a temporary name.</param>
public record RenameStep(int File, string From, string To, int Group, bool Loop);

/// <summary>Works out new names without touching any file.</summary>
public static partial class BatchRename
{
    public const int Most = 2000;
    private const int LongestName = 255, LongestPath = 259;

    public static RenameRules Validate(RenameRules r)
    {
        string Text(string? value) => value is { Length: > 120 } ? throw new ArgumentException("Use up to 120 characters in each box.") : value ?? "";
        if (r.Case is not ("keep" or "lower" or "upper" or "title" or "first") || r.Date is not ("none" or "taken" or "modified") ||
            r.DatePlace is not ("start" or "end") || r.Number is not ("none" or "start" or "end" or "only") || r.Order is not ("name" or "oldest" or "newest"))
            throw new ArgumentException("Check the rename options.");
        if (r.Start is < 0 or > 999999 || r.Digits is < 1 or > 6) throw new ArgumentException("Start with 0 to 999999 and use 1 to 6 digits.");
        return r with { Find = Text(r.Find), Replace = Text(r.Replace), Before = Text(r.Before), After = Text(r.After) };
    }

    /// <summary>The name and its ending. A name such as ".settings" has no ending.</summary>
    internal static (string Name, string Ending) Split(string file)
    {
        int dot = file.LastIndexOf('.');
        return dot <= 0 ? (file, "") : (file[..dot], file[dot..]);
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    // Windows also reserves the superscript digits.
    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(COM|LPT)[1-9\u00b9\u00b2\u00b3])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Reserved();

    public static string NewName(string file, RenameRules r, int number, DateTime? date)
    {
        var (name, ending) = Split(file);
        if (r.Find.Length > 0) name = name.Replace(r.Find, r.Replace, r.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        if (r.Trim) name = Spaces().Replace(name, " ").Trim();
        var text = CultureInfo.CurrentCulture.TextInfo;
        name = r.Case switch
        {
            "lower" => text.ToLower(name), "upper" => text.ToUpper(name), "title" => text.ToTitleCase(text.ToLower(name)),
            "first" when name.Length > 0 => First(text, name), _ => name
        };
        string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + " " + b;
        string digits = number.ToString(CultureInfo.InvariantCulture).PadLeft(r.Digits, '0');
        name = r.Number switch { "start" => Join(digits, name), "end" => Join(name, digits), "only" => digits, _ => name };
        if (r.Date != "none" && date is { } day)
        {
            // Colons are not allowed in names, so times use dots.
            string stamp = day.ToString(r.Time ? "yyyy-MM-dd HH.mm.ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture);
            name = r.DatePlace == "start" ? Join(stamp, name) : Join(name, stamp);
        }
        return r.Before + name + r.After + ending;
    }
    private static string First(TextInfo text, string name)
    {
        int length = StringInfo.GetNextTextElementLength(name);
        return text.ToUpper(name[..length]) + text.ToLower(name[length..]);
    }

    private static bool Encodes(string name)
    {
        for (int i = 0; i < name.Length; i++)
            if (i + 1 < name.Length && char.IsSurrogatePair(name, i)) i++;
            else if (char.IsSurrogate(name[i])) return false;
        return true;
    }

    /// <summary>What Windows would refuse or quietly change, in plain words.</summary>
    public static string? Problem(string folder, string name)
    {
        var (stem, _) = Split(name);
        if (string.IsNullOrWhiteSpace(stem)) return "The name would be empty.";
        if (name.IndexOfAny(['<', '>', ':', '"', '/', '\\', '|', '?', '*']) is >= 0 and var at) return $"Windows does not allow {name[at]} in a name.";
        if (name.Any(c => c < 32)) return "The name has a hidden character that Windows does not allow.";
        // Half of a character cannot be written down, so undo would not find the file again.
        if (!Encodes(name)) return "The name has a damaged character.";
        if (name[^1] is '.' or ' ') return "A name cannot end with a dot or a space.";
        if (Reserved().IsMatch(name)) return "Windows keeps this name for itself.";
        if (name.Length > LongestName) return "The name is too long.";
        return Path.Combine(folder, name).Length > LongestPath ? "The name and its folder path are too long together." : null;
    }

    public static RenameFile[] Sort(IEnumerable<RenameFile> files, string order)
    {
        var natural = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering); // 2 before 10
        var byName = files.OrderBy(f => Path.GetFileName(f.Path), natural).ThenBy(f => f.Path, StringComparer.Ordinal).ToArray();
        return order switch { "oldest" => [.. byName.OrderBy(When)], "newest" => [.. byName.OrderByDescending(When)], _ => byName };
        static DateTime When(RenameFile f) => f.Taken ?? f.Modified;
    }

    /// <param name="exists">True when a file or folder with that full path is there now.</param>
    public static RenameRow[] Plan(IEnumerable<RenameFile> files, RenameRules rules, Func<string, bool> exists)
    {
        rules = Validate(rules);
        var sorted = Sort(files, rules.Order);
        var rows = sorted.Select((f, i) =>
        {
            string from = Path.GetFileName(f.Path);
            var date = rules.Date == "taken" ? f.Taken : f.Modified;
            string to = NewName(from, rules, rules.Start + i, date);
            string? problem = !exists(f.Path) ? "This file was moved, renamed or deleted." :
                rules.Date == "taken" && date == null ? "This file does not say when it was taken." :
                to == from ? null : to == Split(from).Ending ? "The name would be empty." : Problem(Path.GetDirectoryName(f.Path)!, to);
            return new RenameRow(f.Id, f.Path, from, to, problem);
        }).ToArray();
        var wanted = rows.GroupBy(r => r.Target, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var now = rows.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. rows.Select(r =>
        {
            if (!r.Changed || r.Problem != null) return r;
            var same = wanted[r.Target];
            if (same.Length > 1) return r with { Problem = same.Any(s => !s.Changed) ? "Another file already has this name." : "Several files would get this name." };
            return !now.Contains(r.Target) && exists(r.Target) ? r with { Problem = "Another file already has this name." } : r;
        })];
    }

    /// <summary>An order in which every name is free when its turn comes. Swaps and circles go through one temporary name.</summary>
    /// <param name="moves">Every target is used once.</param>
    public static RenameStep[] Steps((int File, string From, string To)[] moves, Func<string, string> temporary)
    {
        var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < moves.Length; i++) at[moves[i].From] = i;
        var done = new bool[moves.Length];
        List<RenameStep> steps = [];
        for (int first = 0; first < moves.Length; first++)
        {
            if (done[first]) continue;
            List<int> chain = [];
            bool loop = false;
            // Follow who sits on the wanted name. That one has to leave first.
            for (int next = first; ;)
            {
                chain.Add(next);
                done[next] = true;
                if (!at.TryGetValue(moves[next].To, out int other) || other == next) break;
                if (other == first) { loop = true; break; }
                if (done[other]) break;
                next = other;
            }
            var start = moves[first];
            string parked = start.From;
            if (loop) steps.Add(new(start.File, start.From, parked = temporary(start.From), first, true));
            foreach (int i in chain.Skip(1).Reverse()) steps.Add(new(moves[i].File, moves[i].From, moves[i].To, first, loop));
            steps.Add(new(start.File, parked, start.To, first, loop));
        }
        return [.. steps];
    }

    /// <summary>Easy to recognize, in case the PC loses power halfway.</summary>
    public static string Temporary(string path)
    {
        string folder = Path.GetDirectoryName(path)!, name = Path.GetFileName(path), mark = "~" + Guid.NewGuid().ToString("N")[..8] + " ";
        int room = Math.Min(LongestName, LongestPath - folder.Length - 1) - mark.Length;
        return Path.Combine(folder, mark + (name.Length <= room ? name : name[..Math.Max(1, room)].TrimEnd()));
    }
}

/// <param name="Done">Files that have their wanted name now.</param>
/// <param name="Stopped">Why it ended early, or null.</param>
/// <param name="Left">Files that undo could not put back, or that a stopped batch left under a temporary name, by their current name.</param>
public record RenameReport(int Done, int Total, string? Stopped, string? File, string[] Left);

/// <summary>Remembers the last batch in a small file. Each move is written down before it happens, so undo works even after a crash.</summary>
public sealed class RenameLog
{
    private record Head(int Version, DateTimeOffset At, string[] Files);
    /// <param name="Sure">Written after the fact, so it needs no check.</param>
    private record Move(int File, string To, bool Sure = false);

    private readonly string file;
    private readonly string[] original, current;
    private readonly int[] turn; // when each file moved last
    private int turns;
    public DateTimeOffset At { get; }

    private RenameLog(string file, DateTimeOffset at, string[] original)
    {
        (this.file, At, this.original, current, turn) = (file, at, original, [.. original], new int[original.Length]);
    }

    /// <summary>Null when there is nothing to undo or the file cannot be read.</summary>
    public static RenameLog? Load(string file, Func<string, bool> exists)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 20_000_000) return null;
            var lines = File.ReadAllLines(file);
            if (lines.Length == 0 || JsonSerializer.Deserialize<Head>(lines[0]) is not { Version: 1, Files: { Length: > 0 and <= BatchRename.Most } files } head || files.Any(f => !Path.IsPathFullyQualified(f ?? ""))) return null;
            var log = new RenameLog(file, head.At, files);
            string before = "";
            Move? last = null;
            foreach (var line in lines.Skip(1))
            {
                Move? move;
                try { move = JsonSerializer.Deserialize<Move>(line); } catch (JsonException) { continue; } // cut off by a crash, before the move
                // Batches never leave a folder, so a line that does is damaged.
                if (move?.To == null || move.File < 0 || move.File >= files.Length || !string.Equals(Path.GetDirectoryName(move.To), Path.GetDirectoryName(files[move.File]), StringComparison.OrdinalIgnoreCase)) continue;
                (before, last) = (log.current[move.File], move);
                log.Place(move.File, move.To);
            }
            // Only the last line can describe a move that never happened. If both names are there, someone used the old one again.
            if (last is { Sure: false } && !string.Equals(before, last.To, StringComparison.OrdinalIgnoreCase) && exists(before) && !exists(last.To)) log.current[last.File] = before;
            return log;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return null; }
    }

    private void Place(int item, string path) => (current[item], turn[item]) = (path, ++turns);
    /// <summary>Files that still have a new name and are still there. A place taken over by a later move belongs to that file, the earlier one is gone.</summary>
    private int[] Moved(Func<string, bool> exists) => [.. Enumerable.Range(0, original.Length).GroupBy(i => current[i], StringComparer.OrdinalIgnoreCase)
        .Select(g => g.MaxBy(i => turn[i])).Where(i => current[i] != original[i] && exists(current[i])).Order()];
    public int Count(Func<string, bool> exists) => Moved(exists).Length;
    /// <summary>One file of the batch, to show what undo does.</summary>
    public (string From, string To) Example(Func<string, bool> exists)
    {
        int i = Moved(exists).FirstOrDefault();
        return (Path.GetFileName(current[i]), Path.GetFileName(original[i]));
    }

    private void Do(int item, string to, Action<string, string> move)
    {
        string from = current[item];
        Write(new(item, to));
        try { move(from, to); }
        catch
        {
            try { Write(new(item, from, true)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // reading it back notices
            throw;
        }
        Place(item, to);
    }
    private void Forget() { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } // it then says there is nothing to undo
    // Starts a new line too, because a crash may have cut the one before.
    private void Write(Move move) => File.AppendAllText(file, "\n" + JsonSerializer.Serialize(move) + "\n");

    /// <returns>Why it stopped, and at which name.</returns>
    private (string? Why, string? Name) Run(RenameStep[] steps, Action<string, string> move, Action<int, int> progress, CancellationToken stop)
    {
        Stack<(int File, string From)> loop = [];
        int group = -1;
        for (int i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            if (step.Group != group)
            {
                if (stop.IsCancellationRequested) return ("You stopped it.", null);
                loop.Clear();
                group = step.Group;
            }
            try { Do(step.File, step.To, move); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Never leave a file under its temporary name when the way back is open.
                if (step.Loop)
                    while (loop.TryPop(out var back))
                        try { Do(back.File, back.From, move); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { break; }
                return (FileReads.Why(e), Path.GetFileName(step.From));
            }
            if (step.Loop) loop.Push((step.File, step.From));
            progress(i + 1, steps.Length);
        }
        return (null, null);
    }

    public static RenameReport Rename(string file, RenameRow[] plan, DateTimeOffset now, Action<string, string> move, Action<int, int> progress, CancellationToken stop)
    {
        if (plan.Any(r => r.Problem != null)) throw new InvalidOperationException("Fix the marked names first.");
        var rows = plan.Where(r => r.Changed).ToArray();
        if (rows.Length == 0) throw new InvalidOperationException("Every file already has this name.");
        var log = new RenameLog(file, now, [.. rows.Select(r => r.Path)]);
        // Written whole before the first move. The previous batch cannot be undone after this, unless nothing changes.
        byte[]? previous = null;
        try { if (File.Exists(file)) previous = File.ReadAllBytes(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        string fresh = file + ".tmp";
        using (var stream = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Head(1, now, log.original)) + "\n"));
            stream.Flush(true);
        }
        File.Move(fresh, file, true);
        var steps = BatchRename.Steps([.. rows.Select((r, i) => (i, r.Path, r.Target))], BatchRename.Temporary);
        var (why, name) = log.Run(steps, move, progress, stop);
        int done = rows.Where((r, i) => log.current[i] == r.Target).Count();
        if (log.current.SequenceEqual(log.original))
        {
            log.Forget();
            if (previous != null) try { File.WriteAllBytes(fresh, previous); File.Move(fresh, file, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new(done, rows.Length, why, name, [.. log.current.Where((now, i) => now != rows[i].Path && now != rows[i].Target).Select(now => Path.GetFileName(now)).Take(5)]);
    }

    /// <summary>The original and current place of every file in the batch, always in the same order.</summary>
    public (string From, string To)[] Places => [.. original.Zip(current)];

    public RenameReport Undo(Func<string, bool> exists, Action<string, string> move, Action<int, int> progress, CancellationToken stop)
    {
        var all = Moved(exists);
        var ready = all.ToList();
        // Leave files whose old name is in use now. That can block others in turn.
        while (true)
        {
            var leaving = ready.Select(i => current[i]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (ready.RemoveAll(i => exists(original[i]) && !leaving.Contains(original[i])) == 0) break;
        }
        var steps = BatchRename.Steps([.. ready.Select(i => (i, current[i], original[i]))], BatchRename.Temporary);
        var (why, name) = Run(steps, move, progress, stop);
        var left = all.Where(i => current[i] != original[i]).Select(i => Path.GetFileName(current[i])).ToArray();
        if (left.Length == 0) Forget();
        return new(all.Length - left.Length, all.Length, why, name, [.. left.Take(5)]);
    }
}
