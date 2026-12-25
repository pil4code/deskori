using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Deskori.Core;

/// <param name="Due">The local date (yyyy-MM-dd) it belonged to.</param>
/// <param name="On">The local date it was marked.</param>
public record BillPayment(string Due, string On, decimal Amount, string Currency, bool Skipped = false);
/// <param name="Next">Local date of the next payment, or null once a single payment is done.</param>
/// <param name="Day">The day of the month it asks for. The 31st moves to the last day of a short month and back again.</param>
/// <param name="Auto">Counts as paid by itself once the day is over.</param>
/// <param name="Reminded">The latest payment day that had its reminder.</param>
public record Bill(string Id, string Name, decimal Amount, string Currency, string Repeat, string? Next, int Day, string Category, string Accent,
    string Note = "", string? Trial = null, int? Remind = null, string? Reminded = null, bool Auto = true, bool Paused = false, BillPayment[]? History = null);
/// <param name="Currency">The one used last, offered for the next entry.</param>
public record BillBook(Bill[] Items, string Currency = "") { public BillBook() : this([]) { } }

public record BillShare(string Category, decimal Amount);
/// <param name="Month">Everything due in this month: paid already and still to come.</param>
/// <param name="Late">Unpaid from earlier months. Not part of the month.</param>
public record BillTotal(string Currency, decimal Month, decimal Paid, decimal Left, decimal Late, decimal PerMonth, decimal PerYear, BillShare[] Categories);
public record BillDay(string Id, string Date, string State, decimal Amount, string Currency);

/// <summary>A private list of regular payments. Dates are local days without a time, and money is always decimal.</summary>
public static class Bills
{
    public const int Most = 200, KeepPayments = 24, WeeksPerYear = 52, RemindHour = 9;
    public const decimal MostAmount = 999_999_999m;
    public static readonly string[] Repeats = ["once", "weekly", "monthly", "quarterly", "yearly"];
    public static readonly string[] Categories = ["home", "utilities", "phone", "entertainment", "software", "insurance", "transport", "health", "learning", "other"];
    public static readonly string[] Currencies = ("AED AFN ALL AMD AOA ARS AUD AWG AZN BAM BBD BDT BGN BHD BIF BMD BND BOB BRL BSD BTN BWP BYN BZD CAD CDF CHF CLP CNY COP CRC CUP CVE CZK " +
        "DJF DKK DOP DZD EGP ERN ETB EUR FJD FKP GBP GEL GHS GIP GMD GNF GTQ GYD HKD HNL HTG HUF IDR ILS INR IQD IRR ISK JMD JOD JPY KES KGS KHR KMF KPW KRW KWD KYD KZT LAK LBP LKR LRD LSL LYD " +
        "MAD MDL MGA MKD MMK MNT MOP MRU MUR MVR MWK MXN MYR MZN NAD NGN NIO NOK NPR NZD OMR PAB PEN PGK PHP PKR PLN PYG QAR RON RSD RUB RWF SAR SBD SCR SDG SEK SGD SHP SOS SRD SSP STN SYP SZL " +
        "THB TJS TMT TND TOP TRY TTD TWD TZS UAH UGX USD UYU UZS VES VND VUV WST XAF XCD XOF XPF YER ZAR ZMW").Split(' ');

    public static int Digits(string currency) => currency switch
    {
        "BIF" or "CLP" or "DJF" or "GNF" or "ISK" or "JPY" or "KMF" or "KRW" or "PYG" or "RWF" or "UGX" or "VND" or "VUV" or "XAF" or "XOF" or "XPF" => 0,
        "BHD" or "IQD" or "JOD" or "KWD" or "LYD" or "OMR" or "TND" => 3,
        _ => 2
    };

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    /// <summary>Only sensible years, so no loop over payments can run away.</summary>
    private static bool Date(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) && day.Year is >= 2000 and <= 2100;
    private static bool Money(decimal amount, string currency) => amount > 0 && amount <= MostAmount && decimal.Round(amount, Digits(currency)) == amount;

    /// <summary>The payment after this one. A day the month does not have becomes its last day.</summary>
    public static DateOnly? After(DateOnly from, string repeat, int day)
    {
        if (repeat == "weekly") return from.AddDays(7);
        int months = repeat switch { "monthly" => 1, "quarterly" => 3, "yearly" => 12, _ => 0 };
        if (months == 0) return null;
        var month = new DateOnly(from.Year, from.Month, 1).AddMonths(months);
        return month.AddDays(Math.Clamp(day, 1, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
    }

    /// <summary>What it costs in a year. A single payment has no average.</summary>
    private static decimal PerYear(Bill b) => b.Amount * b.Repeat switch { "weekly" => WeeksPerYear, "monthly" => 12, "quarterly" => 4, "yearly" => 1, _ => 0 };

    private static bool OnTrial(Bill b, DateOnly today, out DateOnly end) => Date(b.Trial, out end) && end >= today;

    private static Bill Close(Bill b, DateOnly due, DateOnly on, bool skipped)
    {
        var after = After(due, b.Repeat, b.Day);
        return b with { Next = after is { } next ? Key(next) : null, History = [.. (b.History ?? []).TakeLast(KeepPayments - 1), new(Key(due), Key(on), b.Amount, b.Currency, skipped)] };
    }

    public static Workspace Apply(Workspace s, string command, JsonElement p, DateTimeOffset now)
    {
        var id = p.Text("id", 64, false);
        var today = DateOnly.FromDateTime(now.DateTime);
        var bill = s.Bills.Items.SingleOrDefault(b => b.Id == id);
        if (bill == null && (command != "bills.save" || id != "")) throw new InvalidOperationException("That bill is no longer available.");
        Workspace With(Bill next, bool settled = false) => s with
        {
            Bills = s.Bills with { Items = s.Bills.Items.Select(b => b.Id == id ? next : b).ToArray() },
            Alerts = settled && s.Alerts.Any(a => a.Related == id && !a.Read) ? s.Alerts.Select(a => a.Related == id ? a with { Read = true } : a).ToArray() : s.Alerts
        };
        switch (command)
        {
            case "bills.save":
            {
                string name = p.Text("name", 80), currency = p.Text("currency", 3), repeat = p.Text("repeat", 12), category = p.Text("category", 20), accent = p.Text("accent", 20), note = p.Text("note", 500, false);
                if (!Currencies.Contains(currency)) throw new ArgumentException("Choose a currency from the list.");
                // Sent as text, so it never passes through a floating point number.
                if (!decimal.TryParse(p.Text("amount", 16), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || !Money(amount, currency))
                    throw new ArgumentException(Digits(currency) == 0 ? "Enter a whole amount above zero." : $"Enter an amount above zero with up to {Digits(currency)} decimals.");
                if (!Repeats.Contains(repeat) || !Categories.Contains(category) || accent is not ("iris" or "aqua" or "peach" or "pink" or "blue")) throw new ArgumentException("Choose how often it repeats, a category and a color.");
                // A bill that has been late for years can still get a new name.
                if (!Date(p.Text("next", 10), out var next) || bill?.Next != Key(next) && (next < today.AddYears(-1) || next > today.AddYears(20))) throw new ArgumentException("Choose a payment day within the last year or the next 20 years.");
                int? remind = p.TryGetProperty("remind", out var r) && r.ValueKind != JsonValueKind.Null ? r.GetInt32() : null;
                if (remind is < 0 or > 60) throw new ArgumentException("Choose 0 to 60 days for the reminder.");
                bool auto = p.GetProperty("auto").GetBoolean();
                string trialText = p.Text("trial", 10, false);
                var trial = default(DateOnly);
                if (trialText != "" && (!Date(trialText, out trial) || trial > today.AddYears(5))) throw new ArgumentException("Choose the day the free trial ends.");
                if (trialText != "" && trial > next) throw new ArgumentException("The first payment cannot be before the free trial ends.");
                bool moved = bill == null || bill.Next != Key(next);
                // The 31st that waits on 28 February is still the 31st after a new name or price.
                // A weekly one moved through the month, so its first day means nothing.
                int day = moved || bill!.Repeat == "weekly" ? next.Day : bill.Day;
                if (moved && auto && next < today)
                {
                    if (repeat == "once") throw new ArgumentException("That day has passed. Choose today or later.");
                    while (next < today) next = After(next, repeat, day)!.Value;
                }
                Bill item = new(bill?.Id ?? Workspace.Id(), name, amount, currency, repeat, Key(next), day, category, accent, note, trialText == "" ? null : trialText, remind,
                    moved ? null : bill!.Reminded, auto, bill?.Paused ?? false, bill?.History);
                if (bill != null) return With(item, moved) with { Bills = s.Bills with { Currency = currency, Items = s.Bills.Items.Select(b => b.Id == id ? item : b).ToArray() } };
                if (s.Bills.Items.Length >= Most) throw new ArgumentException($"You can keep up to {Most} bills.");
                return s with { Bills = new([.. s.Bills.Items, item], currency) };
            }
            case "bills.paid":
            case "bills.skip":
            {
                // The page names the payment it shows, so a second click or a late one never closes the next payment too.
                if (bill!.Paused || !Date(bill.Next, out var due) || p.Text("due", 10) != bill.Next) throw new InvalidOperationException("This payment was already updated.");
                return With(Close(bill, due, today, command == "bills.skip"), true);
            }
            case "bills.undo":
            {
                if (bill!.History is not { Length: > 0 } past || p.Text("due", 10) != past[^1].Due) throw new InvalidOperationException("Only the latest payment can be undone.");
                if (past[^1].Due == bill.Next) throw new InvalidOperationException("This payment is open already.");
                // It would count by itself again at once.
                if (bill.Auto && string.CompareOrdinal(past[^1].Due, Key(today)) < 0) throw new InvalidOperationException("This bill counts as paid by itself. Change the payment to skipped instead.");
                return With(bill with { Next = past[^1].Due, History = past[..^1] });
            }
            case "bills.flip":
            {
                var list = (bill!.History ?? []).ToArray();
                var due = p.Text("due", 10);
                int at = Array.FindLastIndex(list, h => h.Due == due);
                if (at < 0) throw new InvalidOperationException("That payment is no longer in the list.");
                list[at] = list[at] with { Skipped = !list[at].Skipped };
                return With(bill with { History = list });
            }
            case "bills.pause":
            {
                bool value = p.GetProperty("value").GetBoolean();
                if (value == bill!.Paused) return s;
                // A pause moves on to the next payment, which would lose one that is still owed.
                if (value && !bill.Auto && Date(bill.Next, out var owed) && owed < today) throw new InvalidOperationException("A payment is still open. Mark it as paid or skipped first, then pause.");
                var next = bill.Next;
                // Payments that would have come during the pause never happened.
                if (!value && bill.Repeat != "once" && Date(next, out var due))
                {
                    while (due < today) due = After(due, bill.Repeat, bill.Day)!.Value;
                    next = Key(due);
                }
                // A single payment whose day went by waits for an answer.
                bool ask = !value && bill.Repeat == "once" && string.CompareOrdinal(next, Key(today)) < 0;
                return With(bill with { Paused = value, Next = next, Auto = bill.Auto && !ask }, value);
            }
            case "bills.delete": return With(bill!, true) with { Bills = s.Bills with { Items = s.Bills.Items.Where(b => b.Id != id).ToArray() } };
            default: throw new ArgumentException("Unknown command.");
        }
    }

    private static string InDays(int days) => days switch { 0 => "today", 1 => "tomorrow", -1 => "yesterday", < 0 => $"{-days} days ago", _ => $"in {days} days" };
    private static string Text(decimal amount, string currency) => amount.ToString("N" + Digits(currency), CultureInfo.InvariantCulture) + " " + currency;

    /// <summary>Closes payments that count by themselves and reminds once per payment, from nine in the morning or as soon as the PC is awake after it.</summary>
    public static Workspace Tick(Workspace s, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (s.Bills.Items.Length == 0) return s;
        var local = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local).DateTime;
        var today = DateOnly.FromDateTime(local);
        string todayKey = Key(today);
        Bill[]? changed = null;
        List<(string Title, string Body, string Id)> notes = [];
        for (int i = 0; i < s.Bills.Items.Length; i++)
        {
            var b = s.Bills.Items[i];
            // Text dates in this form sort by time, so a quiet day costs almost nothing.
            if (b.Paused || b.Next == null || b.Remind == null && (!b.Auto || string.CompareOrdinal(b.Next, todayKey) >= 0) || !Date(b.Next, out var due)) continue;
            var before = b;
            DateOnly? missed = null;
            while (b.Auto && due < today)
            {
                missed = due;
                b = Close(b, due, due, false);
                if (!Date(b.Next, out due)) break;
            }
            if (b.Remind is { } days)
            {
                bool Open(DateOnly day) => string.CompareOrdinal(b.Reminded, Key(day)) < 0;
                void Tell(DateOnly day, string title, string body) { b = b with { Reminded = Key(day) }; notes.Add((title, body, b.Id)); }
                bool trial = OnTrial(b, today, out var end) && b.Next != null && end <= due;
                var from = trial ? end : due;
                if (b.Next != null && Open(due) && (today > from.AddDays(-days) || today == from.AddDays(-days) && local.Hour >= RemindHour))
                {
                    int left = from.DayNumber - today.DayNumber;
                    if (trial) Tell(due, b.Name + ": free trial ends " + InDays(left), Text(b.Amount, b.Currency) + $" on {due.ToString("d MMMM", CultureInfo.InvariantCulture)} unless you cancel.");
                    else Tell(due, b.Name + (left < 0 ? " was due " : " is due ") + InDays(left), Text(b.Amount, b.Currency));
                }
                // The PC was off from before the reminder until after the payment.
                else if (missed is { } late && Open(late)) Tell(late, b.Name + " was due " + InDays(late.DayNumber - today.DayNumber), Text(b.Amount, b.Currency) + ". Counted as paid.");
            }
            if (!ReferenceEquals(before, b)) (changed ??= [.. s.Bills.Items])[i] = b;
        }
        if (changed == null) return s;
        s = s with { Bills = s.Bills with { Items = changed } };
        foreach (var (title, body, id) in notes) s = s.Notify("bill", title, body, now, id);
        return s;
    }

    /// <summary>Totals for the month of today, one per currency, with the largest first.</summary>
    public static BillTotal[] Totals(BillBook book, DateOnly today)
    {
        DateOnly first = new(today.Year, today.Month, 1), last = first.AddMonths(1).AddDays(-1);
        string from = Key(first), to = Key(last);
        Dictionary<string, (decimal Paid, decimal Left, decimal Late, decimal Year, Dictionary<string, decimal> Shares)> sums = [];
        void Add(string currency, decimal paid = 0, decimal left = 0, decimal late = 0, string? category = null, decimal year = 0)
        {
            var sum = sums.TryGetValue(currency, out var old) ? old : (0, 0, 0, 0, []);
            if (category != null) sum.Shares[category] = sum.Shares.GetValueOrDefault(category) + year;
            sums[currency] = (sum.Paid + paid, sum.Left + left, sum.Late + late, sum.Year + year, sum.Shares);
        }
        foreach (var b in book.Items)
        {
            foreach (var past in b.History ?? [])
                if (!past.Skipped && string.CompareOrdinal(past.Due, from) >= 0 && string.CompareOrdinal(past.Due, to) <= 0) Add(past.Currency, paid: past.Amount);
            if (b.Paused || !Date(b.Next, out var due)) continue;
            if (PerYear(b) is > 0 and var year) Add(b.Currency, category: b.Category, year: year);
            for (DateOnly? day = due; day <= last; day = After(day.Value, b.Repeat, b.Day))
                if (day < first) Add(b.Currency, late: b.Amount); else Add(b.Currency, left: b.Amount);
        }
        return [.. sums.Select(e =>
        {
            decimal Whole(decimal amount) => decimal.Round(amount, Digits(e.Key), MidpointRounding.AwayFromZero);
            var v = e.Value;
            return new BillTotal(e.Key, v.Paid + v.Left, v.Paid, v.Left, v.Late, Whole(v.Year / 12), v.Year,
                [.. v.Shares.Select(c => new BillShare(c.Key, Whole(c.Value / 12))).OrderByDescending(c => c.Amount).ThenBy(c => c.Category, StringComparer.Ordinal)]);
        }).OrderByDescending(t => t.Categories.Length > 0).ThenByDescending(t => book.Items.Count(b => b.Currency == t.Currency)).ThenBy(t => t.Currency, StringComparer.Ordinal)];
    }

    /// <summary>What was paid and what is planned in one month, by day.</summary>
    public static BillDay[] Month(BillBook book, int year, int month, DateOnly today)
    {
        DateOnly first = new(year, month, 1), last = first.AddMonths(1).AddDays(-1);
        string from = Key(first), to = Key(last);
        List<BillDay> days = [];
        foreach (var b in book.Items)
        {
            foreach (var past in b.History ?? [])
                if (string.CompareOrdinal(past.Due, from) >= 0 && string.CompareOrdinal(past.Due, to) <= 0)
                    days.Add(new(b.Id, past.Due, past.Skipped ? "skipped" : "paid", past.Amount, past.Currency));
            if (b.Paused || !Date(b.Next, out var due)) continue;
            for (DateOnly? day = due; day <= last; day = After(day.Value, b.Repeat, b.Day))
                if (day >= first) days.Add(new(b.Id, Key(day.Value), day < today ? "late" : "due", b.Amount, b.Currency));
        }
        return [.. days.OrderBy(d => d.Date, StringComparer.Ordinal)];
    }

    private static readonly Dictionary<string, string> Names = new()
    {
        ["once"] = "Once", ["weekly"] = "Every week", ["monthly"] = "Every month", ["quarterly"] = "Every 3 months", ["yearly"] = "Every year",
        ["home"] = "Home", ["utilities"] = "Power and water", ["phone"] = "Phone and internet", ["entertainment"] = "Entertainment", ["software"] = "Apps and software",
        ["insurance"] = "Insurance", ["transport"] = "Transport", ["health"] = "Health", ["learning"] = "Learning", ["other"] = "Other"
    };

    /// <param name="separator">What the spreadsheet app of this PC expects between columns.</param>
    public static string Csv(BillBook book, string separator = ",", string point = ".")
    {
        // A text that starts like a formula would run in a spreadsheet, so it is marked as text.
        static string Safe(string text) => text.TrimStart() is { Length: > 0 } t && (t[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠' || text[0] is '\t' or '\r' or '\n') ? "'" + text : text;
        static string Cell(string text) => '"' + text.Replace("\"", "\"\"") + '"';
        var csv = new StringBuilder();
        void Row(params string[] cells) => csv.Append(string.Join(separator, cells.Select(Cell))).Append("\r\n");
        Row("Name", "Amount", "Currency", "Repeats", "Next payment", "Category", "Free trial ends", "Remind days before", "Status", "Note");
        foreach (var b in book.Items.OrderBy(b => b.Next ?? "9", StringComparer.Ordinal).ThenBy(b => b.Name, StringComparer.CurrentCulture))
            Row(Safe(b.Name), b.Amount.ToString("F" + Digits(b.Currency), CultureInfo.InvariantCulture).Replace(".", point), b.Currency, Names[b.Repeat], b.Next ?? "", Names[b.Category], b.Trial ?? "",
                b.Remind?.ToString(CultureInfo.InvariantCulture) ?? "", b.Paused ? "Paused" : b.Next == null ? "Finished" : "Active", Safe(b.Note));
        return csv.ToString();
    }

    /// <summary>Checks bills from a backup. Damaged parts are left out.</summary>
    public static BillBook Clean(BillBook book)
    {
        List<Bill> result = [];
        foreach (var b in book.Items)
        {
            if (result.Count == Most) break;
            if (b is not { Id.Length: > 0 and <= 64, Currency: not null } || string.IsNullOrWhiteSpace(b.Name) || b.Name.Length > 80 || b.Name.Contains('\0') || !Currencies.Contains(b.Currency) ||
                !Money(b.Amount, b.Currency) || !Repeats.Contains(b.Repeat) || b.Next != null && !Date(b.Next, out _) || b.Next == null && b.Repeat != "once" || result.Any(r => r.Id == b.Id)) continue;
            result.Add(b with
            {
                Day = b.Day is >= 1 and <= 31 ? b.Day : b.Next is { } next && Date(next, out var day) ? day.Day : 1,
                Category = Categories.Contains(b.Category) ? b.Category : "other",
                Accent = b.Accent is "iris" or "aqua" or "peach" or "pink" or "blue" ? b.Accent : "iris",
                Note = b.Note is { Length: <= 500 } note && !note.Contains('\0') ? note : "",
                Trial = Date(b.Trial, out _) ? b.Trial : null, Remind = b.Remind is >= 0 and <= 60 ? b.Remind : null, Reminded = Date(b.Reminded, out _) ? b.Reminded : null,
                History = [.. (b.History ?? []).Where(h => h is { Currency: not null } && Date(h.Due, out _) && Date(h.On, out _) && Currencies.Contains(h.Currency) && Money(h.Amount, h.Currency))
                    .OrderBy(h => h.Due, StringComparer.Ordinal).TakeLast(KeepPayments)]
            });
        }
        return new([.. result], Currencies.Contains(book.Currency) ? book.Currency : "");
    }
}
