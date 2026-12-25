using System.Globalization;
using System.Text.Json;

namespace Deskori.Core;

/// <param name="Exe">The program file without its extension, or the Windows ID of a Store app.</param>
/// <param name="Known">False when Windows hides the details, so the name is only the program file.</param>
public record FrontApp(string Exe, string Name, bool Known = true);
/// <param name="Ticks">Milliseconds that never jump when someone changes the clock.</param>
/// <param name="Idle">Seconds without mouse or keyboard.</param>
/// <param name="Held">Something keeps the screen on, such as a video.</param>
/// <param name="Away">Locked, or another account is in use.</param>
public record ScreenReading(DateTimeOffset At, long Ticks, FrontApp? App, double Idle, bool Held, bool Away);
public record ScreenNotice(string Kind, string Title, string Body, string? App = null);

/// <param name="Limit">Minutes a day, or 0.</param>
/// <param name="Said">The day of the last limit notice, and how far it went: 1 nearly there, 2 reached.</param>
public record ScreenApp(string Id, string Name, string Kind = "other", int Limit = 0, bool Skip = false, string Said = "", int Stage = 0);
/// <param name="Apps">Seconds in each of the 24 hours, or one number for the whole day once it is old.</param>
public record ScreenDay(string Day, Dictionary<string, int[]> Apps);
public record ScreenFile
{
    public int Version { get; init; } = 1;
    public bool On { get; init; }
    public DateTimeOffset? Until { get; init; }
    public bool Breaks { get; init; }
    public int Every { get; init; } = 50;
    public bool Eyes { get; init; }
    public ScreenApp[] Apps { get; init; } = [];
    public ScreenDay[] Days { get; init; } = [];
}

public record ScreenRow(string Id, string Name, string Kind, int Limit, int Seconds);
public record ScreenTotal(string Day, int Seconds);
/// <param name="Hours">Empty for older days, which keep only their total.</param>
public record ScreenDayView(string Day, int Seconds, int[] Hours, ScreenRow[] Rows);
/// <param name="Average">Seconds on a day with use. A day still running only counts when there is no other.</param>
/// <param name="Change">Percent against the seven days before, or null when either week has too few days.</param>
public record ScreenWeekView(ScreenTotal[] Days, int Average, int? Change, ScreenRow[] Rows);
public record ScreenAppView(ScreenRow App, int Today, ScreenTotal[] Days);

/// <summary>
/// How long each app was in front, in a file of its own. Only names and times: never titles, addresses or text.
/// Time and the app in front come in from outside, so all rules can be tested. Use from one thread.
/// </summary>
public sealed class ScreenTime(string folder, TimeZoneInfo? zone = null)
{
    public const int IdleLimit = 300, Pause = 180, MostApps = 500, HourDays = 90, KeptDays = 365;
    private const int HeldLimit = 3 * 3600, Longest = 15, EyesEvery = 20 * 60;
    public const string Rest = "*"; // everything beyond the most apps this file holds
    public static readonly string[] Kinds = ["work", "games", "social", "video", "other"];

    private readonly string path = Path.Combine(folder, "screentime.json");
    private readonly Dictionary<string, ScreenApp> apps = [];
    private readonly SortedDictionary<string, Dictionary<string, int[]>> days = new(StringComparer.Ordinal);
    private ScreenFile settings = new();
    private readonly Lock writing = new();
    private int written, version;

    public bool On => settings.On;
    public DateTimeOffset? Until => settings.Until;
    public bool Breaks => settings.Breaks;
    public int Every => settings.Every;
    public bool Eyes => settings.Eyes;
    /// <summary>The saved file could not be opened, so nothing is counted and nothing is overwritten.</summary>
    public bool Blocked { get; private set; }
    public bool Dirty { get; private set; }
    public ScreenApp[] Skipped => [.. apps.Values.Where(a => a.Skip).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    public (string Id, string Name)[] Names => [.. apps.Values.Select(a => (a.Id, a.Name))];
    public string? First => days.Keys.FirstOrDefault();
    public bool Counting(DateTimeOffset now) => settings.On && !Blocked && (settings.Until is not { } until || until <= now);

    private DateTimeOffset Local(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, zone ?? TimeZoneInfo.Local);
    private static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Today(DateTimeOffset now) => Key(Local(now).DateTime);
    private static DateTime? Parse(string? day) =>
        DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    private static string Shift(string day, int by) => Key(Parse(day)!.Value.AddDays(by));

    // ---- Counting ----

    private long? last;
    private double carry, used, eyes, rest, nextBreak, calm;
    private string steady = ""; // the day whose clean-up is done

    /// <param name="silent">Break reminders wait: quiet mode, a full screen app or a focus timer.</param>
    public ScreenNotice[] Step(ScreenReading r, bool silent)
    {
        double gap = last is { } before ? (r.Ticks - before) / 1000d : 0;
        last = r.Ticks;
        bool slept = gap is < 0 or > Longest; // asleep, or a PC that stood still: nobody can say what happened
        double elapsed = slept ? 0 : gap;
        bool watching = r.Held && r.Idle < HeldLimit;
        List<ScreenNotice> notices = [];
        if (settings.Until is { } until && until <= r.At) { settings = settings with { Until = null }; Touch(); }
        if (Counting(r.At) && !r.Away && (r.Idle < IdleLimit || watching) && r.App != null && elapsed > 0 && Credit(r.App, r.At, elapsed) is { } notice)
            notices.Add(notice);
        if (BreakStep(r, silent, gap, slept, elapsed, watching) is { } pause) notices.Add(pause);
        return [.. notices];
    }

    private ScreenNotice? Credit(FrontApp front, DateTimeOffset at, double elapsed)
    {
        var app = Find(front);
        if (app.Skip) return null;
        carry += elapsed;
        int whole = (int)carry;
        if (whole == 0) return null;
        carry -= whole;
        // What happened before the full hour belongs to the hour before, which may be another day.
        var now = Local(at);
        int here = Math.Min(whole, now.Minute * 60 + now.Second);
        Add(app.Id, now, here);
        if (whole > here) Add(app.Id, Local(at.AddSeconds(-here - 1)), whole - here);
        Touch();
        string today = Key(now.DateTime);
        Tidy(today);
        return Limit(app, today);
    }

    private void Add(string id, DateTimeOffset at, int seconds)
    {
        if (seconds <= 0) return;
        string key = Key(at.DateTime);
        if (!days.TryGetValue(key, out var day)) days[key] = day = [];
        if (!day.TryGetValue(id, out var hours)) day[id] = hours = new int[24];
        int slot = hours.Length == 24 ? at.Hour : 0; // an old day, reached by setting the clock back
        hours[slot] = Math.Min(hours[slot] + seconds, 86400);
    }

    private ScreenApp Find(FrontApp front)
    {
        string exe = Cut(front.Exe.ToLowerInvariant(), 200), name = Cut(Clean(front.Name), 80);
        if (name.Length == 0) name = exe;
        string id = exe + "|" + name.ToLowerInvariant();
        if (apps.TryGetValue(id, out var app)) return app;
        // The same program can run with more rights than Deskori. Then only its file name is known.
        if (!front.Known && apps.Values.Where(a => a.Id.StartsWith(exe + "|", StringComparison.Ordinal)).OrderByDescending(a => a.Skip).FirstOrDefault() is { } same) return same;
        if (apps.Count >= MostApps) (id, name) = (Rest, "Other apps");
        if (apps.TryGetValue(id, out app)) return app;
        return apps[id] = new(id, name);
    }
    private static string Clean(string text) => new string([.. text.Where(c => !char.IsControl(c))]).Trim();
    private static string Cut(string text, int most) => text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];

    private ScreenNotice? Limit(ScreenApp app, string today)
    {
        if (app.Limit == 0) return null;
        int left = app.Limit * 60 - Seconds(today, app.Id), stage = left <= 0 ? 2 : left <= 300 && app.Limit > 5 ? 1 : 0;
        if (stage <= (app.Said == today ? app.Stage : 0)) return null;
        apps[app.Id] = app with { Said = today, Stage = stage };
        int minutes = (left + 59) / 60;
        return stage == 2 ? new("limit", $"Daily limit reached for {app.Name}", $"That was {Span(app.Limit)} today. Nothing is closed, you decide.", app.Id) :
            new("limit", $"{minutes} {(minutes == 1 ? "minute" : "minutes")} left for {app.Name}", $"You set a limit of {Span(app.Limit)} a day.", app.Id);
    }
    public static string Span(int minutes) => minutes < 60 ? minutes + " min" : minutes / 60 + "h" + (minutes % 60 == 0 ? "" : $" {minutes % 60}m");

    private ScreenNotice? BreakStep(ScreenReading r, bool silent, double gap, bool slept, double elapsed, bool watching)
    {
        if (slept) rest = Math.Max(0, gap);
        else if (r.Away) rest += elapsed; // unlocking takes a key press, so the time locked counts by itself
        else rest = watching ? 0 : r.Idle;
        if (rest >= Pause) { used = eyes = calm = 0; nextBreak = settings.Every * 60; return null; }
        if (!r.Away) { used += elapsed; eyes += elapsed; }
        // After a game or focus session, give people a minute before asking for something.
        calm = silent ? 60 : Math.Max(0, calm - elapsed);
        if (!settings.Breaks) used = 0;
        if (!settings.Eyes) eyes = 0;
        if (silent || calm > 0 || r.Away) return null;
        if (settings.Breaks && used >= nextBreak)
        {
            nextBreak = used + settings.Every * 60;
            eyes = 0;
            return new("break", "Time for a short break", $"You have been here for {Span((int)used / 60)}. Stand up and move for a few minutes.");
        }
        if (!settings.Eyes || eyes < EyesEvery) return null;
        eyes = 0;
        return new("eyes", "Rest your eyes", "Look at something about 6 meters (20 feet) away for 20 seconds.");
    }

    /// <summary>Old hours become day totals, and days older than a year go.</summary>
    private void Tidy(string today)
    {
        // A flat battery can start the PC in the wrong year. Half an hour of use shows that the date is real.
        if (steady == today || Total(today).Seconds < 1800) return;
        steady = today;
        string hours = Shift(today, -HourDays), kept = Shift(today, -KeptDays);
        foreach (var key in days.Keys.TakeWhile(d => string.CompareOrdinal(d, kept) < 0).ToArray()) days.Remove(key);
        while (days.Count > KeptDays + 35) days.Remove(days.Keys.First());
        foreach (var (key, day) in days)
        {
            if (string.CompareOrdinal(key, hours) >= 0) break;
            foreach (var id in day.Keys.ToArray()) if (day[id].Length != 1) day[id] = [day[id].Sum()];
        }
        Forget();
    }

    /// <summary>Drops the names of apps that have no time and no choices left.</summary>
    private void Forget()
    {
        var used = days.Values.SelectMany(d => d.Keys).ToHashSet();
        foreach (var app in apps.Values.Where(a => !a.Skip && a.Limit == 0 && a.Kind == "other" && !used.Contains(a.Id)).ToArray()) apps.Remove(app.Id);
    }

    // ---- Looking ----

    private int Seconds(string day, string id) => days.TryGetValue(day, out var all) && all.TryGetValue(id, out var hours) ? hours.Sum() : 0;
    private ScreenTotal Total(string day) => new(day, days.TryGetValue(day, out var all) ? all.Values.Sum(h => h.Sum()) : 0);
    private ScreenRow[] Rows(IEnumerable<string> among) => [.. among.Where(days.ContainsKey).SelectMany(d => days[d])
        .GroupBy(p => p.Key, p => p.Value.Sum()).Select(g => (App: apps[g.Key], Seconds: g.Sum()))
        .Where(r => r.Seconds > 0).OrderByDescending(r => r.Seconds).ThenBy(r => r.App.Name, StringComparer.Ordinal)
        .Select(r => new ScreenRow(r.App.Id, r.App.Name, r.App.Kind, r.App.Limit, r.Seconds))];

    /// <summary>A real day that is not after today. Anything else becomes today.</summary>
    public string Choose(string day, DateTimeOffset now)
    {
        string today = Today(now);
        return Parse(day) is { Year: > 2000 } && string.CompareOrdinal(day, today) < 0 ? day : today;
    }

    public ScreenDayView Day(string day)
    {
        var all = days.GetValueOrDefault(day);
        // Apps can be old totals only when the whole day is old.
        int[] hours = all == null || all.Values.All(h => h.Length == 24) ? [.. Enumerable.Range(0, 24).Select(h => all?.Values.Sum(a => a[h]) ?? 0)] : [];
        return new(day, Total(day).Seconds, hours, Rows([day]));
    }

    /// <summary>The seven days that end with this one.</summary>
    public ScreenWeekView Week(string end, DateTimeOffset now)
    {
        string today = Today(now);
        string[] Seven(int back) => [.. Enumerable.Range(0, 7).Select(i => Shift(end, i - 6 - back))];
        ScreenTotal[] days = [.. Seven(0).Select(Total)];
        int[] Whole(IEnumerable<ScreenTotal> list) => [.. list.Where(d => d.Seconds > 0 && d.Day != today).Select(d => d.Seconds)];
        int[] done = Whole(days), before = Whole(Seven(7).Select(Total));
        double average = done.Length > 0 ? done.Average() : days.Max(d => d.Seconds);
        int? change = done.Length >= 3 && before.Length >= 3 ? (int)Math.Round((average / before.Average() - 1) * 100) : null;
        return new(days, (int)average, change is > 999 ? null : change, Rows(days.Select(d => d.Day)));
    }

    public ScreenAppView App(string id, DateTimeOffset now)
    {
        var app = Known(id);
        string today = Today(now);
        ScreenTotal[] list = [.. Enumerable.Range(0, 30).Select(i => Shift(today, i - 29)).Select(d => new ScreenTotal(d, Seconds(d, id)))];
        return new(new(app.Id, app.Name, app.Kind, app.Limit, list.Sum(d => d.Seconds)), list[^1].Seconds, list);
    }

    // ---- Changes by the person. Each is on disk before it counts, or nothing changes. ----

    private ScreenApp Known(string id) => apps.GetValueOrDefault(id) ?? throw new InvalidOperationException("That app is no longer in your screen time.");

    private void Change(Action action)
    {
        if (Blocked) throw new InvalidOperationException("The saved screen time could not be opened. Try again in a moment.");
        var (oldSettings, oldApps, oldDays) = (settings, apps.Values.ToArray(), days.Select(d => (d.Key, Value: d.Value.ToDictionary())).ToArray());
        action();
        Touch();
        try { Saver()(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            settings = oldSettings;
            apps.Clear();
            foreach (var app in oldApps) apps[app.Id] = app;
            days.Clear();
            foreach (var (key, value) in oldDays) days[key] = value;
            Touch();
            throw new InvalidOperationException("Could not save this. Check that the disk has room.");
        }
    }

    public void Switch(bool on) => Change(() => settings = settings with { On = on, Until = null });
    /// <summary>Null: count again.</summary>
    public void PauseUntil(DateTimeOffset? until) => Change(() => settings = settings with { Until = until });
    public void SetBreaks(bool on, int every, bool eyesOn)
    {
        if (every is < 15 or > 180) throw new ArgumentException("Choose between 15 minutes and 3 hours.");
        if (on != Breaks || every != Every) { used = 0; nextBreak = every * 60; }
        Change(() => settings = settings with { Breaks = on, Every = every, Eyes = eyesOn });
    }
    public void Set(string id, string kind, int limit)
    {
        if (!Kinds.Contains(kind)) throw new ArgumentException("Choose a listed category.");
        if (limit is < 0 or > 1440) throw new ArgumentException("Choose a limit of up to 24 hours.");
        var app = Known(id);
        Change(() => apps[id] = app with { Kind = kind, Limit = limit, Stage = limit == app.Limit ? app.Stage : 0 });
    }
    /// <summary>Not tracking an app also forgets the time it already has.</summary>
    public void Skip(string id, bool skip)
    {
        var app = Known(id);
        Change(() =>
        {
            apps[id] = app with { Skip = skip, Limit = 0, Stage = 0, Said = "" };
            if (skip) foreach (var day in days.Values) day.Remove(id);
            DropEmpty();
            Forget();
        });
    }
    public void DeleteDay(string day) => Change(() => { days.Remove(day); Forget(); });
    /// <summary>All time, limits and categories. Apps that must not be tracked stay on their list, or they would be tracked again.</summary>
    public void Clear()
    {
        Change(() =>
        {
            days.Clear();
            carry = 0;
            foreach (var app in apps.Values.ToArray()) if (app.Skip) apps[app.Id] = new(app.Id, app.Name, Skip: true); else apps.Remove(app.Id);
        });
        Remains();
    }
    private void DropEmpty() { foreach (var key in days.Where(d => d.Value.Count == 0).Select(d => d.Key).ToArray()) days.Remove(key); }

    // ---- The file ----

    private void Touch() { Dirty = true; version++; }
    private string Damaged => path + ".invalid";
    /// <summary>Copies left by a crash hold the same private data.</summary>
    private void Remains()
    {
        try
        {
            File.Delete(Damaged);
            foreach (var file in Directory.GetFiles(folder, "screentime.json.*.tmp")) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Load()
    {
        Blocked = false;
        ScreenFile? file;
        try
        {
            if (!File.Exists(path)) return;
            if (new FileInfo(path).Length > 50_000_000) throw new JsonException();
            file = JsonSerializer.Deserialize<ScreenFile>(File.ReadAllText(path), Workspace.Json);
            if (file is { Version: > 1 }) { Blocked = true; return; }
            if (file is not { Version: 1, Apps: not null, Days: not null }) throw new JsonException();
        }
        catch (JsonException)
        {
            try { File.Move(path, Damaged, true); } // kept for a rescue, and gone with "Delete everything"
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Blocked = true; }
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Blocked = true; return; }

        apps.Clear();
        days.Clear();
        settings = file with { Apps = [], Days = [], Every = file.Every is >= 15 and <= 180 ? file.Every : 50 };
        nextBreak = settings.Every * 60;
        foreach (var app in file.Apps.Where(a => a is { Id.Length: > 0 and <= 300, Name.Length: > 0 and <= 80, Said: not null }).Take(MostApps + 1))
            apps[app.Id] = app with { Kind = Kinds.Contains(app.Kind) ? app.Kind : "other", Limit = app.Limit is >= 0 and <= 1440 ? app.Limit : 0 };
        foreach (var day in file.Days.Where(d => d is { Apps: not null } && Parse(d.Day) != null).TakeLast(KeptDays + 40))
        {
            var good = day.Apps.Where(p => apps.ContainsKey(p.Key) && p.Value is { Length: 1 or 24 } && p.Value.All(s => s is >= 0 and <= 86400)).ToDictionary();
            if (good.Count > 0) days[day.Day] = good;
        }
    }

    /// <summary>Returns the work of writing, so it can run in the background with what is known now. Throws when the disk refuses.</summary>
    public Action Saver()
    {
        if (Blocked) return () => { };
        int mine = version;
        Dirty = false;
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(settings with { Apps = [.. apps.Values], Days = [.. days.Select(d => new ScreenDay(d.Key, d.Value))] }, Workspace.Json);
        return () =>
        {
            string temporary = path + "." + Workspace.Id() + ".tmp";
            lock (writing)
            {
                if (mine < written) return; // something newer is already saved
                try
                {
                    Directory.CreateDirectory(folder);
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(data);
                        stream.Flush(true);
                    }
                    File.Move(temporary, path, true);
                    written = mine;
                }
                catch
                {
                    Dirty = true;
                    try { File.Delete(temporary); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    throw;
                }
            }
        };
    }
}
