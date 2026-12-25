using Deskori.Core;

static class UsageChecks
{
    /// <summary>A pretend person at a pretend PC. One reading every two seconds, as in the app.</summary>
    private sealed class Desk(ScreenTime time, DateTimeOffset start)
    {
        public DateTimeOffset Now = start;
        public long Ticks = 1000;
        public FrontApp? App = new("editor", "Text editor");
        public double Idle;
        public bool Held, Away, Silent;
        public List<ScreenNotice> Heard = [];
        public Desk Look()
        {
            Heard.AddRange(time.Step(new(Now, Ticks, App, Idle, Held, Away), Silent));
            return this;
        }
        public Desk Run(double seconds, bool leaving = false)
        {
            for (double left = seconds; left > 0; left -= 2)
            {
                Now = Now.AddSeconds(2);
                Ticks += 2000;
                if (leaving) Idle += 2;
                Look();
            }
            return this;
        }
    }

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        string root = Path.Combine(Path.GetTempPath(), "deskori-usage-" + Workspace.Id());
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        var at = new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.FromHours(1));
        int number = 0;
        string Folder() => Directory.CreateDirectory(Path.Combine(root, "t" + number++)).FullName;
        (ScreenTime, Desk) Fresh(DateTimeOffset when, bool on = true, string? folder = null)
        {
            var time = new ScreenTime(folder ?? Folder(), berlin);
            time.Load();
            if (on) time.Switch(true);
            return (time, new Desk(time, when).Look());
        }
        const string editor = "editor|text editor";
        try
        {
            // Off until asked
            var (time, desk) = Fresh(at, false);
            desk.Run(600);
            check(!time.On && !time.Breaks && !time.Eyes && time.First == null && desk.Heard.Count == 0, "screen time is off by default and keeps nothing");
            check(!time.Dirty, "nothing is written while screen time is off");

            // Counting
            (time, desk) = Fresh(at);
            desk.Run(600);
            check(time.Day("2026-03-02") is { Seconds: 600, Rows: [{ Id: editor, Name: "Text editor", Kind: "other", Seconds: 600 }] } first && first.Hours[10] == 600, "time in front is counted in its hour");
            desk.App = new("BROWSER", "Browser");
            desk.Run(300);
            desk.App = null;
            desk.Run(300);
            check(time.Day("2026-03-02").Rows.Select(r => r.Seconds).SequenceEqual([600, 300]), "the desktop counts for nobody");
            desk.App = new("browser", "Browser");
            desk.Run(400);
            check(time.Day("2026-03-02").Rows is [{ Seconds: 700, Name: "Browser" }, _], "the same app in other letters is one app, most used first");

            // Idle, video, locked, asleep
            (time, desk) = Fresh(at);
            desk.Run(1200, leaving: true);
            check(time.Day("2026-03-02").Seconds is 298, "counting stops after five minutes without input");
            (time, desk) = Fresh(at);
            desk.Held = true;
            desk.Run(4 * 3600, leaving: true);
            check(time.Day("2026-03-02").Seconds == 3 * 3600 - 2, "a video goes on counting, but not all night");
            (time, desk) = Fresh(at);
            desk.Run(60);
            desk.Away = true;
            desk.Run(600);
            desk.Away = false;
            check(time.Day("2026-03-02").Seconds == 60, "a locked PC counts nothing");
            desk.Now = desk.Now.AddHours(8); desk.Ticks += 8 * 3600000;
            desk.Look().Run(60);
            check(time.Day("2026-03-02").Seconds == 120, "sleep counts nothing");
            desk.Now = desk.Now.AddSeconds(2.6); desk.Ticks += 2600; desk.Look();
            desk.Now = desk.Now.AddSeconds(2.6); desk.Ticks += 2600; desk.Look();
            check(time.Day("2026-03-02").Seconds == 125, "parts of seconds add up");

            // Midnight, the hour, and clock changes
            (time, desk) = Fresh(new(2026, 3, 2, 23, 58, 59, TimeSpan.FromHours(1)));
            desk.Run(120);
            check(time.Day("2026-03-02").Hours[23] == 61 && time.Day("2026-03-03").Hours[0] == 59, "a reading across midnight is split between the days");
            (time, desk) = Fresh(new(2026, 3, 2, 23, 59, 58, TimeSpan.FromHours(1)));
            desk.Run(2);
            check(time.Day("2026-03-02").Seconds == 2 && time.Day("2026-03-03").Seconds == 0, "a reading at exactly midnight belongs to the day before");
            (time, desk) = Fresh(new(2026, 3, 29, 1, 59, 0, TimeSpan.FromHours(1)));
            desk.Run(120);
            check(time.Day("2026-03-29") is var spring && spring.Hours[1] == 60 && spring.Hours[2] == 0 && spring.Hours[3] == 60, "the hour that is skipped in spring stays empty");
            (time, desk) = Fresh(new(2026, 10, 25, 1, 59, 0, TimeSpan.FromHours(2)));
            desk.Run(60 + 7200 + 60);
            check(time.Day("2026-10-25") is var autumn && autumn.Hours[2] == 7200 && autumn.Hours[3] == 60, "the hour that comes twice in autumn is counted twice");
            (time, desk) = Fresh(at);
            desk.Run(60);
            desk.Now = desk.Now.AddDays(-400); // someone sets the clock back
            desk.Run(60);
            desk.Now = desk.Now.AddDays(400);
            desk.Run(60);
            check(time.Day("2026-03-02").Seconds == 120, "changing the clock adds no time and removes none");
            var tokyo = new ScreenTime(Folder(), TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time"));
            tokyo.Load(); tokyo.Switch(true);
            new Desk(tokyo, at).Look().Run(60);
            check(tokyo.Day("2026-03-02").Hours[18] == 60 && tokyo.Today(at.AddHours(8)) == "2026-03-03", "hours and days follow the time zone of the PC");

            // Names
            (time, desk) = Fresh(at);
            desk.App = new("setup", "Setup tool"); desk.Run(20);
            desk.App = new("setup", "setup", false); desk.Run(20);
            check(time.Day("2026-03-02").Rows is [{ Name: "Setup tool", Seconds: 40 }], "an app with more rights keeps its known name");
            desk.App = new("hidden", "hidden", false); desk.Run(20);
            check(time.Day("2026-03-02").Rows.Length == 2, "an unknown app is listed by its program name");
            desk.App = new("long", new string('\u6F22', 79) + "\U0001F600 and more\u0007"); desk.Run(20);
            check(time.Day("2026-03-02").Rows.Any(r => r.Name == new string('\u6F22', 79)), "a very long name is cut between letters");
            for (int i = 0; i < ScreenTime.MostApps + 20; i++) { desk.App = new("app" + i, "App " + i); desk.Run(2); }
            check(time.Names.Length == ScreenTime.MostApps + 1 && time.Day("2026-03-02").Seconds == 80 + 2 * (ScreenTime.MostApps + 20), "the number of apps is limited and no time is lost");

            // Saving
            string folder = Folder();
            (time, desk) = Fresh(at, true, folder);
            desk.Run(600);
            time.Set(editor, "work", 60);
            time.SetBreaks(true, 60, true);
            var again = new ScreenTime(folder, berlin);
            again.Load();
            check(again is { On: true, Breaks: true, Every: 60, Eyes: true, Dirty: false } && again.Day("2026-03-02") is { Seconds: 600, Rows: [{ Kind: "work", Limit: 60 }] }, "screen time survives a restart");
            desk.Run(2);
            var older = time.Saver();
            desk.Run(2);
            var newer = time.Saver();
            newer(); older();
            again.Load();
            check(again.Day("2026-03-02").Seconds == 604, "a slow older save never replaces a newer one");
            check(Directory.GetFiles(folder).Length == 1, "no temporary files stay behind");
            string text = File.ReadAllText(Path.Combine(folder, "screentime.json"));
            using (File.Open(Path.Combine(folder, "screentime.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                reject(() => time.Set(editor, "games", 0), "a change that cannot be saved is refused");
                check(time.Day("2026-03-02").Rows[0].Kind == "work" && time.Dirty, "a refused change leaves everything as it was");
                again.Load();
                check(again.Blocked && !again.Counting(at), "a file in use is left alone");
                again.Saver()();
            }
            check(File.ReadAllText(Path.Combine(folder, "screentime.json")) == text, "a file that could not be opened is never overwritten");
            again.Load();
            check(!again.Blocked && again.Day("2026-03-02").Seconds == 604, "it opens later");

            // Damaged and strange files
            File.WriteAllText(Path.Combine(folder, "screentime.json"), "{ broken");
            again = new ScreenTime(folder, berlin);
            again.Load();
            check(!again.On && !again.Blocked && File.Exists(Path.Combine(folder, "screentime.json.invalid")), "a damaged file is kept aside");
            File.WriteAllText(Path.Combine(folder, "screentime.json.old.tmp"), "left over");
            again.Clear();
            check(Directory.GetFiles(folder).Length == 1, "delete everything also removes damaged and left over copies");
            File.WriteAllText(Path.Combine(folder, "screentime.json"), """{"version":2,"on":true}""");
            again.Load();
            check(again.Blocked, "a newer file is left alone");
            File.WriteAllText(Path.Combine(folder, "screentime.json"), """
                {"version":1,"on":true,"every":3,"apps":[null,{"id":"a","name":"A","kind":"strange","limit":-4,"said":""},{"id":"","name":"B","said":""},{"id":"c","name":null}],
                "days":[null,{"day":"soon","apps":{"a":[5]}},{"day":"2026-03-01","apps":{"a":[1,2],"b":[5]}},{"day":"2026-03-02","apps":{"a":[7],"c":[5]}},{"day":"2026-03-03","apps":{"a":[-7]}}]}
                """);
            again = new ScreenTime(folder, berlin);
            again.Load();
            check(again.Every == 50 && again.First == "2026-03-02" && again.Day("2026-03-02") is { Seconds: 7, Hours.Length: 0, Rows: [{ Kind: "other", Limit: 0 }] }, "strange entries in the file are dropped");

            // Growing old
            folder = Folder();
            (time, desk) = Fresh(at, true, folder);
            for (int i = 0; i < 420; i++)
            {
                desk.Run(1900);
                desk.Now = desk.Now.AddDays(1).AddSeconds(-1900);
                desk.Ticks += 86400000;
                desk.Look();
            }
            string last = time.Today(desk.Now.AddDays(-1));
            check(time.Day(last).Hours.Length == 24 && time.Day(time.Today(desk.Now.AddDays(-91))).Hours.Length == 24, "hours stay for 90 days");
            check(time.Day(time.Today(desk.Now.AddDays(-93))) is { Seconds: 1900, Hours.Length: 0 }, "older days keep their total");
            check(time.First == time.Today(desk.Now.AddDays(-366)), "days older than a year go");
            time.Saver()();
            check(new FileInfo(Path.Combine(folder, "screentime.json")).Length < 60000, "a year stays small");
            desk.Now = desk.Now.AddYears(5); // a wrong clock for a few minutes
            desk.Run(600);
            check(time.First == time.Today(desk.Now.AddYears(-5).AddSeconds(-600).AddDays(-366)), "a wrong clock does not clear the past");

            // Weeks
            (time, desk) = Fresh(at);
            void Day(DateTimeOffset when, int seconds) { desk.Now = when; desk.Ticks += 86400000; desk.Look().Run(seconds); }
            for (int i = 0; i < 4; i++) Day(at.AddDays(i), 1000);
            for (int i = 7; i < 11; i++) Day(at.AddDays(i), 1500);
            Day(at.AddDays(11), 100);
            var week = time.Week("2026-03-13", at.AddDays(11));
            check(week.Days.Length == 7 && week.Days[^1].Day == "2026-03-13" && week.Average == 1500 && week.Change == 50 && week.Rows.Single().Seconds == 6100, "a week compares days with use, without the running day");
            check(time.Week("2026-03-04", at.AddDays(11)).Change == null, "no comparison with too few days");
            check(time.Week("2026-01-01", at) is { Average: 0, Change: null, Rows.Length: 0 }, "an empty week");
            check(time.App(editor, at.AddDays(11)) is { Today: 100, Days.Length: 30, App.Seconds: 10100 }, "one app over 30 days");
            check(time.Choose("2026-03-05", at.AddDays(11)) == "2026-03-05" && time.Choose("2027-01-01", at) == "2026-03-02" && time.Choose("x", at) == "2026-03-02" && time.Choose("", at) == "2026-03-02", "only real past days can be opened");
            reject(() => time.App("nobody", at), "unknown apps are refused");

            // Pause, not tracking, deleting
            time.PauseUntil(desk.Now.AddSeconds(60));
            int before = time.Day("2026-03-13").Seconds;
            desk.Run(58);
            check(time.Day("2026-03-13").Seconds == before, "a pause counts nothing");
            desk.Run(20);
            check(time.Until == null && time.Day("2026-03-13").Seconds is var after && after > before && after <= before + 22, "a pause ends by itself");
            desk.App = new("bank", "Budget planner"); desk.Run(20);
            time.DeleteDay("2026-03-02");
            check(time.Day("2026-03-02").Seconds == 0 && time.Day("2026-03-03").Seconds == 1000, "one day can be deleted");
            time.Set("bank|budget planner", "work", 30);
            time.Skip("bank|budget planner", true);
            desk.Run(20);
            desk.App = new("bank", "bank", false); desk.Run(20);
            check(time.Day("2026-03-13").Rows.All(r => r.Id == editor) && time.Skipped is [{ Name: "Budget planner", Limit: 0 }], "an app that is not tracked loses its time and gets no new");
            time.Set(editor, "work", 60);
            time.Clear();
            check(time.First == null && time.Names is [{ Name: "Budget planner" }] && time.On, "delete everything keeps only the list of apps not to track");
            desk.App = new("bank", "Budget planner"); desk.Run(20);
            check(time.First == null, "they stay untracked");
            time.Skip("bank|budget planner", false);
            check(time.Names.Length == 0, "a name without time is forgotten");
            desk.Run(20);
            check(time.Day("2026-03-13").Seconds == 20, "tracked again");
            time.Switch(false);
            desk.Run(20);
            check(time.Day("2026-03-13").Seconds == 20, "switching off keeps the past and adds nothing");

            // Limits
            (time, desk) = Fresh(at);
            desk.Run(2);
            reject(() => time.Set(editor, "chess", 0), "categories are a fixed list");
            reject(() => time.Set(editor, "work", 1441), "limits fit in a day");
            time.Set(editor, "work", 60);
            desk.Run(3294);
            check(desk.Heard.Count == 0, "no limit notice too early");
            desk.Run(10);
            check(desk.Heard is [{ Kind: "limit", Title: "5 minutes left for Text editor", App: editor }], "a notice five minutes before the limit");
            desk.Run(300);
            check(desk.Heard.Count == 2 && desk.Heard[1].Title == "Daily limit reached for Text editor", "a notice at the limit");
            desk.Run(3600);
            check(desk.Heard.Count == 2, "each comes once a day");
            time.Set(editor, "work", 240);
            desk.Run(240 * 60 - time.Day("2026-03-02").Seconds);
            check(desk.Heard.Count == 4, "a new limit counts afresh");
            desk.Now = at.AddDays(1); desk.Ticks += 86400000; desk.Look();
            time.Set(editor, "work", 15);
            desk.Run(900);
            check(desk.Heard.Count == 6, "and again the next day");
            time.Set(editor, "work", 5);
            desk.Run(2);
            check(desk.Heard.Count == 7 && desk.Heard[6].Title.StartsWith("Daily limit reached"), "a limit below the time so far is said at once");
            check(ScreenTime.Span(59) == "59 min" && ScreenTime.Span(60) == "1h" && ScreenTime.Span(95) == "1h 35m", "times read well");

            // Breaks work without screen time
            (time, desk) = Fresh(at, false);
            time.SetBreaks(true, 30, false);
            desk.App = null;
            desk.Run(1798);
            check(desk.Heard.Count == 0, "no break reminder too early");
            desk.Run(2);
            check(desk.Heard is [{ Kind: "break", App: null }] && desk.Heard[0].Body.Contains("30 min") && time.First == null, "a break reminder after half an hour, with screen time off");
            desk.Run(1200);
            check(desk.Heard.Count == 1, "it does not repeat at once");
            desk.Run(600);
            check(desk.Heard.Count == 2, "it comes again later when there was no break");
            desk.Run(120, leaving: true); desk.Idle = 0;
            desk.Run(1680);
            check(desk.Heard.Count == 3, "a short stop is no break");
            desk.Run(180, leaving: true); desk.Idle = 0;
            desk.Run(1790);
            check(desk.Heard.Count == 3, "three minutes away start over");
            desk.Run(10);
            check(desk.Heard.Count == 4, "and then it counts again");
            desk.Away = true; desk.Run(200); desk.Away = false;
            desk.Run(1700);
            check(desk.Heard.Count == 4, "a locked PC is a break");
            desk.Now = desk.Now.AddMinutes(10); desk.Ticks += 600000; desk.Look();
            desk.Run(1700);
            check(desk.Heard.Count == 4, "sleep is a break");
            desk.Silent = true;
            desk.Run(600);
            check(desk.Heard.Count == 4, "silent in games, quiet mode and focus sessions");
            desk.Silent = false;
            desk.Run(50);
            check(desk.Heard.Count == 4, "not in the first minute after them");
            desk.Run(20);
            check(desk.Heard.Count == 5, "but it is not lost");
            (time, desk) = Fresh(at, false);
            time.SetBreaks(true, 30, false);
            desk.Held = true;
            desk.Run(1800, leaving: true);
            check(desk.Heard.Count == 1, "watching a video is sitting too");
            reject(() => time.SetBreaks(true, 5, false), "very short breaks are refused");

            // Eyes
            (time, desk) = Fresh(at, false);
            time.SetBreaks(false, 50, true);
            desk.Run(2400);
            check(desk.Heard.Count == 2 && desk.Heard.All(n => n.Kind == "eyes"), "an eye reminder every 20 minutes");
            (time, desk) = Fresh(at, false);
            time.SetBreaks(true, 60, true);
            desk.Run(3600);
            check(desk.Heard.Select(n => n.Kind).SequenceEqual(["eyes", "eyes", "break"]), "only one reminder at a time");

            // Backups
            string file = Path.Combine(Folder(), "backup.json");
            LocalStore.Export(new Workspace().Notify("usage", "5 minutes left for Text editor", "", at).Notify("habit", "Water", "", at), file);
            check(!File.ReadAllText(file).Contains("Text editor") && File.ReadAllText(file).Contains("Water"), "backups hold no screen time, also not in notices");
        }
        finally { Directory.Delete(root, true); }
    }
}
