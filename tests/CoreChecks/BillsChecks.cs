using System.Text.Json;
using Deskori.Core;

static class BillsChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Two", TimeSpan.FromHours(2), "Two", "Two");
        DateTimeOffset At(string day, double hour = 12) => new DateTimeOffset(DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromHours(2)).AddHours(hour);
        DateOnly D(string day) => DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture);
        Workspace Do(Workspace s, string command, object data, string day = "2026-01-10") => Bills.Apply(s, command, JsonSerializer.SerializeToElement(data), At(day));
        object Entry(string next, string repeat = "monthly", string id = "", string name = "Music", string amount = "9.99", string currency = "EUR", int? remind = null, bool auto = true, string trial = "", string category = "entertainment") =>
            new { id, name, amount, currency, repeat, next, category, accent = "iris", note = "", remind, auto, trial };
        string[] Next(string from, string repeat, int day, int count)
        {
            List<string> list = [];
            for (DateOnly? at = D(from); list.Count < count; at = Bills.After(at.Value, repeat, day)) list.Add(at!.Value.ToString("yyyy-MM-dd"));
            return [.. list];
        }

        check(Next("2026-01-31", "monthly", 31, 5).SequenceEqual(["2026-01-31", "2026-02-28", "2026-03-31", "2026-04-30", "2026-05-31"]), "the 31st comes back after short months");
        check(Next("2027-12-30", "monthly", 30, 4).SequenceEqual(["2027-12-30", "2028-01-30", "2028-02-29", "2028-03-30"]), "the 30th in a leap year February");
        check(Next("2026-11-30", "quarterly", 31, 4).SequenceEqual(["2026-11-30", "2027-02-28", "2027-05-31", "2027-08-31"]), "every 3 months keeps its day across the year");
        check(Next("2024-02-29", "yearly", 29, 5).SequenceEqual(["2024-02-29", "2025-02-28", "2026-02-28", "2027-02-28", "2028-02-29"]), "29 February returns in leap years");
        check(Next("2026-12-22", "weekly", 22, 4).SequenceEqual(["2026-12-22", "2026-12-29", "2027-01-05", "2027-01-12"]), "weekly crosses the year");
        check(Bills.After(D("2026-01-31"), "once", 31) == null, "a single payment has no next one");

        reject(() => Do(new(), "bills.save", Entry("2026-01-31", name: " ")), "refuse a bill without a name");
        foreach (var amount in new[] { "0", "-5", "1e3", "9.999", "1,5", "NaN", "9999999999", "" }) reject(() => Do(new(), "bills.save", Entry("2026-01-31", amount: amount)), "refuse the amount " + amount);
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", amount: "9.5", currency: "JPY")), "refuse parts of a yen");
        check(Do(new(), "bills.save", Entry("2026-01-31", amount: "1.255", currency: "KWD")).Bills.Items[0].Amount == 1.255m, "accept three decimals where they exist");
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", currency: "ABC")), "refuse an unknown currency");
        reject(() => Do(new(), "bills.save", Entry("2026-02-30")), "refuse a day that does not exist");
        reject(() => Do(new(), "bills.save", Entry("1999-01-01")), "refuse a day long ago");
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", "daily")), "refuse an unknown interval");
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", remind: 61)), "refuse a reminder too far ahead");
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", trial: "2026-02-01")), "refuse a payment before the trial ends");
        reject(() => Do(new(), "bills.save", Entry("2026-01-05", "once")), "refuse a single payment in the past that would count as paid");
        reject(() => Do(new(), "bills.save", Entry("2026-01-31", id: "gone")), "refuse to edit a missing bill");
        check(Do(new(), "bills.save", Entry("2025-10-31")).Bills.Items[0] is { Next: "2026-01-31", History: null }, "a day in the past moves on without inventing payments");
        check(Do(new(), "bills.save", Entry("2026-01-05", auto: false)).Bills.Items[0].Next == "2026-01-05", "a bill that is late already stays late");

        var s = Do(new(), "bills.save", Entry("2026-01-31"));
        var id = s.Bills.Items[0].Id;
        check(s.Bills is { Currency: "EUR", Items: [{ Day: 31, Auto: true, Remind: null }] }, "save a bill and remember its currency");
        s = Do(s, "bills.paid", new { id, due = "2026-01-31" });
        check(s.Bills.Items[0] is { Next: "2026-02-28", History: [{ Due: "2026-01-31", On: "2026-01-10", Amount: 9.99m, Skipped: false }] }, "mark as paid");
        reject(() => Do(s, "bills.paid", new { id, due = "2026-01-31" }), "a second click never pays the next one too");
        var renamed = Do(s, "bills.save", Entry("2026-02-28", id: id, name: "Songs", amount: "11.99"));
        check(renamed.Bills.Items[0] is { Day: 31, Next: "2026-02-28", History: [{ Amount: 9.99m }] }, "a new name or price keeps the 31st and past amounts");
        check(Do(renamed, "bills.skip", new { id, due = "2026-02-28" }).Bills.Items[0] is { Next: "2026-03-31", History: [_, { Skipped: true }] }, "skip a payment and return to the 31st");
        check(Do(s, "bills.save", Entry("2026-02-27", id: id)).Bills.Items[0].Day == 27, "a chosen day replaces the old one");
        var wandered = Bills.Tick(Do(new(), "bills.save", Entry("2026-01-12", "weekly")), At("2026-02-22"), zone);
        wandered = Do(wandered, "bills.save", Entry("2026-02-23", id: wandered.Bills.Items[0].Id), "2026-02-22");
        check(wandered.Bills.Items[0] is { Next: "2026-02-23", Day: 23, Repeat: "monthly" }, "a weekly bill made monthly stays on the day that was shown");
        var ancient = Do(new(), "bills.save", Entry("2026-01-05", auto: false));
        check(Do(ancient, "bills.save", Entry("2026-01-05", id: ancient.Bills.Items[0].Id, name: "Tapes", auto: false), "2027-06-01").Bills.Items[0].Name == "Tapes", "a bill late for over a year can still be edited");
        reject(() => Do(s, "bills.undo", new { id, due = "2026-02-28" }), "undo only what is there");
        check(Do(s, "bills.undo", new { id, due = "2026-01-31" }).Bills.Items[0] is { Next: "2026-01-31", History: [] }, "undo a payment");
        reject(() => Do(s, "bills.undo", new { id, due = "2026-01-31" }, "2026-02-02"), "no undo that would count again at once");
        check(Do(s, "bills.flip", new { id, due = "2026-01-31" }).Bills.Items[0].History![0].Skipped, "change a payment to skipped");
        var once = Do(new(), "bills.save", Entry("2026-01-20", "once"));
        once = Do(once, "bills.paid", new { id = once.Bills.Items[0].Id, due = "2026-01-20" });
        check(once.Bills.Items[0].Next == null && Bills.Tick(once, At("2026-03-01"), zone) == once && Bills.Totals(once.Bills, D("2026-01-20"))[0] is { Month: 9.99m, Left: 0, PerYear: 0 }, "a single payment ends");

        // Payments that count by themselves, and pausing.
        var quiet = Do(new(), "bills.save", Entry("2026-01-31"));
        check(ReferenceEquals(quiet, Bills.Tick(quiet, At("2026-01-31", 23.9), zone)), "nothing changes on the day itself");
        var rolled = Bills.Tick(quiet, At("2026-04-02"), zone);
        check(rolled.Bills.Items[0] is { Next: "2026-04-30", History: [{ Due: "2026-01-31" }, { Due: "2026-02-28" }, { Due: "2026-03-31", On: "2026-03-31" }] } && rolled.Alerts.Length == 0, "payments count by themselves, also after a long break");
        var manual = Do(new(), "bills.save", Entry("2026-01-31", auto: false));
        check(ReferenceEquals(manual, Bills.Tick(manual, At("2026-04-02"), zone)), "other payments wait for an answer");
        reject(() => Do(manual, "bills.pause", new { id = manual.Bills.Items[0].Id, value = true }, "2026-02-05"), "a pause cannot lose a payment that is still owed");
        var paused = Do(quiet, "bills.pause", new { id = quiet.Bills.Items[0].Id, value = true });
        check(ReferenceEquals(paused, Bills.Tick(paused, At("2026-06-02"), zone)) && Bills.Totals(paused.Bills, D("2026-01-10")).Length == 0, "a paused bill costs nothing and stays silent");
        reject(() => Do(paused, "bills.paid", new { id = paused.Bills.Items[0].Id, due = "2026-01-31" }), "a paused bill cannot be paid");
        check(Do(paused, "bills.pause", new { id = paused.Bills.Items[0].Id, value = false }, "2026-06-02").Bills.Items[0] is { Next: "2026-06-30", History: null }, "a pause leaves no payments behind");
        var weekly = Bills.Tick(Do(new(), "bills.save", Entry("2026-01-12", "weekly")), At("2028-01-01"), zone).Bills.Items[0];
        check(weekly.History!.Length == Bills.KeepPayments && weekly.Next == "2028-01-03" && D(weekly.Next).DayOfWeek == DayOfWeek.Monday, "history stays short and weekdays stay");

        // Reminders.
        var ask = Do(new(), "bills.save", Entry("2026-01-31", remind: 3));
        check(ReferenceEquals(ask, Bills.Tick(ask, At("2026-01-28", 8.9), zone)), "no reminder before nine in the morning");
        var told = Bills.Tick(ask, At("2026-01-28", 9), zone);
        check(told.Alerts is [{ Kind: "bill", Title: "Music is due in 3 days", Body: "9.99 EUR" } a] && a.Related == ask.Bills.Items[0].Id, "remind before a payment");
        check(ReferenceEquals(told, Bills.Tick(told, At("2026-01-30"), zone)), "remind once per payment");
        check(Bills.Tick(ask, At("2026-01-30", 1), zone).Alerts[0].Title == "Music is due tomorrow", "remind as soon as the PC is on again");
        var off = Bills.Tick(ask, At("2026-02-02"), zone);
        check(off.Alerts is [{ Title: "Music was due 2 days ago" }] && off.Bills.Items[0].Next == "2026-02-28" && Bills.Tick(off, At("2026-02-03"), zone) == off, "one message when the PC was off over the payment");
        var months = Bills.Tick(ask, At("2026-04-28", 10), zone);
        check(months.Alerts is [{ Title: "Music is due in 2 days" }] && months.Bills.Items[0].Next == "2026-04-30", "after months away only the next payment is announced");
        check(Bills.Tick(told, At("2026-02-25", 9), zone).Alerts.Length == 2, "the next payment has its own reminder");
        var settled = Do(told, "bills.paid", new { id = ask.Bills.Items[0].Id, due = "2026-01-31" }, "2026-01-29");
        check(settled.Alerts[0].Read, "paying marks the reminder as read");
        var back = Do(settled, "bills.undo", new { id = ask.Bills.Items[0].Id, due = "2026-01-31" }, "2026-01-29");
        check(ReferenceEquals(back, Bills.Tick(back, At("2026-01-30"), zone)), "undo does not remind again");
        var late = Do(new(), "bills.save", Entry("2026-01-31", auto: false, remind: 0));
        check(Bills.Tick(late, At("2026-02-03"), zone) is { Alerts: [{ Title: "Music was due 3 days ago" }] } m && ReferenceEquals(m, Bills.Tick(m, At("2026-03-15"), zone)), "a late bill reminds once and waits");
        var trial = Do(new(), "bills.save", Entry("2026-02-01", trial: "2026-01-31", remind: 2));
        check(ReferenceEquals(trial, Bills.Tick(trial, At("2026-01-28", 23), zone)), "a trial is not announced early");
        trial = Bills.Tick(trial, At("2026-01-29", 9), zone);
        check(trial.Alerts is [{ Title: "Music: free trial ends in 2 days", Body: "9.99 EUR on 1 February unless you cancel." }] && ReferenceEquals(trial, Bills.Tick(trial, At("2026-02-01"), zone)), "a trial and its first payment share one reminder");
        var west = TimeZoneInfo.CreateCustomTimeZone("West", TimeSpan.FromHours(-8), "West", "West");
        check(ReferenceEquals(quiet, Bills.Tick(quiet, new(2026, 2, 1, 5, 0, 0, TimeSpan.Zero), west)), "days follow the local date");

        // Totals.
        var all = Do(new(), "bills.save", Entry("2026-01-31", amount: "0.10"));
        all = Do(all, "bills.save", Entry("2026-01-15", amount: "0.20"));
        all = Do(all, "bills.save", Entry("2026-01-12", "weekly", amount: "10", category: "health"));
        all = Do(all, "bills.save", Entry("2026-05-01", "yearly", amount: "100", category: "insurance"));
        all = Do(all, "bills.save", Entry("2026-01-20", "once", amount: "50"));
        all = Do(all, "bills.save", Entry("2026-01-20", "quarterly", amount: "3000", currency: "JPY", category: "home"));
        var totals = Bills.Totals(all.Bills, D("2026-01-10"));
        check(totals.Length == 2 && totals[0] is { Currency: "EUR", Month: 80.30m, Paid: 0, Left: 80.30m, Late: 0, PerMonth: 51.97m, PerYear: 623.60m }, "totals for a month with exact cents");
        check(totals[1] is { Currency: "JPY", Month: 3000, PerMonth: 1000, PerYear: 12000 }, "currencies are never mixed");
        check(totals[0].Categories is [{ Category: "health", Amount: 43.33m }, { Category: "insurance", Amount: 8.33m }, { Category: "entertainment", Amount: 0.30m }], "categories by their monthly average");
        var after = Bills.Tick(all, At("2026-01-20"), zone);
        check(Bills.Totals(after.Bills, D("2026-01-20"))[0] is { Month: 80.30m, Paid: 20.20m, Left: 60.10m }, "the month stays the same while payments pass");
        check(Bills.Totals(manual.Bills, D("2026-03-05"))[0] is { Month: 9.99m, Late: 19.98m }, "earlier unpaid payments are shown on their own");
        var january = Bills.Month(after.Bills, 2026, 1, D("2026-01-20"));
        check(january.Count(d => d.State == "paid") == 3 && january.Count(d => d.State == "due") == 4 && january[0].Date == "2026-01-12", "a month lists paid and planned days");
        check(Bills.Month(quiet.Bills, 2027, 2, D("2026-01-10")) is [{ Date: "2027-02-28", State: "due" }], "a later month is planned with the right day");

        // Spreadsheet file.
        var sheet = Do(new(), "bills.save", Entry("2026-01-31", name: "=HYPERLINK(\"x\")", amount: "5"));
        sheet = Do(sheet, "bills.save", Entry("2026-01-30", name: "Water; \"big\" 水", amount: "1234.5"));
        var csv = Bills.Csv(sheet.Bills, ";", ",");
        check(csv.Contains("\"'=HYPERLINK(\"\"x\"\")\";\"5,00\"") && csv.Contains("\"Water; \"\"big\"\" 水\";\"1234,50\";\"EUR\"") && csv.Split("\r\n").Length == 4, "names cannot become formulas and numbers fit the region");
        foreach (var name in new[] { "+1", "-1", "@x", " =1", "＝1" }) check(Bills.Csv(Do(new(), "bills.save", Entry("2026-01-31", name: name)).Bills).Contains("\"'" + name.Trim() + "\"") || name[0] == ' ' , "guard the name " + name);
        check(Bills.Csv(new([sheet.Bills.Items[0] with { Name = " =1" }])).Contains("\"' =1\""), "guard a formula after a space");

        // Saving and backups.
        var folder = Path.Combine(Path.GetTempPath(), "DeskoriBills" + Workspace.Id());
        try
        {
            var store = new LocalStore(folder);
            store.Commit(all);
            check(new LocalStore(folder).Current.Bills.Items.Length == 6 && new LocalStore(folder).Current.Bills.Items[0].Amount == 0.10m, "bills are saved");
            var file = Path.Combine(folder, "backup.json");
            LocalStore.Export(all, file);
            check(LocalStore.Import(file, new()).Bills.Items.Length == 6, "bills are part of a backup");
            var old = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            old.Remove("bills");
            File.WriteAllText(file, old.ToJsonString());
            check(LocalStore.Import(file, all).Bills.Items.Length == 6, "an older backup keeps the bills of now");
        }
        finally { Directory.Delete(folder, true); }
        var good = all.Bills.Items[0];
        var clean = Bills.Clean(new([good, good, null!, good with { Id = "b", Amount = -1 }, good with { Id = "c", Next = "x" }, good with { Id = "d", Repeat = "daily" }, good with { Id = "e", Name = null! },
            good with { Id = "f", Day = 99, Category = null!, Accent = "red", Note = null!, Trial = "x", Remind = 999, Reminded = "y", History = [null!, new("2026-01-01", "2026-01-01", 1, "EUR"), new("x", "y", 1, "EUR"), new("2026-01-01", "2026-01-01", 1.123m, "EUR")] }], "XXX"));
        check(clean is { Currency: "", Items: [_, { Id: "f", Day: 31, Category: "other", Accent: "iris", Note: "", Trial: null, Remind: null, Reminded: null, History.Length: 1 }] }, "damaged bills in a backup are left out or repaired");
    }
}
