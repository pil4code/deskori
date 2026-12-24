using System.Text.Json;

namespace Deskori.Core;

/// <summary>Average use during five minutes. Percentages, or null when Windows could not say.</summary>
public record TrendPoint(DateTimeOffset At, double? Cpu, double? Gpu, double Ram, int Samples);
public record DataDay(string Day, long Down, long Up);
public record TrendFile(int Version, TrendPoint[] Points, DataDay[] Days, DateTimeOffset? DiskWarned = null, bool DiskLow = false);

/// <summary>A week of performance and a month of data use, kept in a small file of its own.</summary>
public sealed class Trends(string folder)
{
    private readonly string path = Path.Combine(folder, "trends.json");
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(5);
    public TrendFile Current { get; private set; } = new(1, [], []);
    private bool blocked; // the saved history could not be opened, so leave it alone this time

    public void Load()
    {
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: < 5_000_000 }) return;
            var file = JsonSerializer.Deserialize<TrendFile>(File.ReadAllText(path), Workspace.Json);
            if (file is { Version: > 1 }) blocked = true;
            if (file is not { Version: 1, Points: not null, Days: not null }) return;
            static bool Percent(double? v) => v is null or >= 0 and <= 100;
            Current = file with
            {
                Points = [.. file.Points.Where(p => p != null && Percent(p.Cpu) && Percent(p.Gpu) && Percent(p.Ram) && p.Samples > 0).OrderBy(p => p.At)],
                Days = [.. file.Days.Where(d => d is { Day.Length: 10, Down: >= 0, Up: >= 0 }).OrderBy(d => d.Day, StringComparer.Ordinal)]
            };
        }
        catch (JsonException) { } // history is nice to have
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { blocked = true; }
    }

    public void Add(DateTimeOffset now, double? cpu, double? gpu, double ram, double down, double up)
    {
        var at = new DateTimeOffset(now.UtcTicks - now.UtcTicks % Step.Ticks, TimeSpan.Zero);
        // Points after "now" exist only when the clock was set back. They would stay in front forever.
        var points = Current.Points.Where(p => p.At <= at && p.At > at - TimeSpan.FromDays(7)).ToList();
        if (points.Count > 0 && points[^1].At == at)
        {
            var old = points[^1];
            double? Mean(double? a, double? b) => a == null ? b : b == null ? a : Math.Round((a.Value * old.Samples + b.Value) / (old.Samples + 1), 1);
            points[^1] = new(at, Mean(old.Cpu, cpu), Mean(old.Gpu, gpu), Mean(old.Ram, ram)!.Value, old.Samples + 1);
        }
        else points.Add(new(at, cpu, gpu, Math.Round(ram, 1), 1));
        static string Key(DateTimeOffset time) => time.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string day = Key(now), tomorrow = Key(now.AddDays(1)); // tomorrow is possible after flying west
        var today = Current.Days.FirstOrDefault(d => d.Day == day) ?? new(day, 0, 0);
        today = today with { Down = today.Down + (long)Math.Max(0, down), Up = today.Up + (long)Math.Max(0, up) };
        Current = Current with { Points = [.. points], Days = [.. Current.Days.Where(d => d.Day != day && string.CompareOrdinal(d.Day, tomorrow) <= 0).Append(today).OrderBy(d => d.Day, StringComparer.Ordinal).TakeLast(31)] };
    }

    /// <summary>Five-minute points for a day, hourly averages for a week.</summary>
    public TrendPoint[] View(bool week, DateTimeOffset now)
    {
        var points = Current.Points.Where(p => p.At > now - TimeSpan.FromDays(week ? 7 : 1) && p.At <= now);
        if (!week) return [.. points];
        static double? Mean(IEnumerable<double?> values) => values.Average() is { } v ? Math.Round(v, 1) : null;
        return [.. points.GroupBy(p => p.At.UtcTicks / TimeSpan.TicksPerHour).Select(g => new TrendPoint(new(g.Key * TimeSpan.TicksPerHour, TimeSpan.Zero),
            Mean(g.Select(p => p.Cpu)), Mean(g.Select(p => p.Gpu)), Math.Round(g.Average(p => p.Ram), 1), g.Sum(p => p.Samples)))];
    }

    public void Clear()
    {
        Current = Current with { Points = [], Days = [] };
        blocked = false;
    }

    /// <summary>True when it is time to say that the drive is nearly full: once when it happens, then weekly.</summary>
    public bool DiskCheck(long free, long total, DateTimeOffset now)
    {
        const long GB = 1L << 30;
        bool low = free < total / 10 && free < 25 * GB;
        // A little more room is needed to count as solved, so it does not flip back and forth.
        if (!low && (free < total / 10 * 1.2 && free < 30 * GB)) low = Current.DiskLow;
        bool say = low && (!Current.DiskLow || Current.DiskWarned is not { } last || now - last > TimeSpan.FromDays(7) || last > now);
        Current = Current with { DiskLow = low, DiskWarned = say ? now : Current.DiskWarned };
        return say;
    }

    /// <summary>Returns the work of writing, so it can run in the background with what is known now.</summary>
    public Action Saver()
    {
        var value = Current;
        if (blocked) return () => { };
        return () =>
        {
            string temporary = path + "." + Workspace.Id() + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(value, Workspace.Json));
                File.Move(temporary, path, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                try { File.Delete(temporary); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            }
        };
    }
}
