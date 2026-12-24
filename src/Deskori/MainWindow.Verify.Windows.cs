#if DEBUG
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, int[] value, int size);

    /// <summary>A nearly invisible window with its own thread, like a window of another app.</summary>
    private sealed class TestWindow : IDisposable
    {
        private sealed class Quiet : Form { protected override bool ShowWithoutActivation => true; }
        private readonly Form form = new Quiet { StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None, Opacity = .02 };
        public readonly nint Window;
        public string Id => Window.ToString(CultureInfo.InvariantCulture);

        public TestWindow(string title, Rectangle bounds, FormBorderStyle border = FormBorderStyle.Sizable, Size least = default)
        {
            using var ready = new ManualResetEventSlim();
            nint handle = 0;
            var thread = new Thread(() =>
            {
                form.Text = title;
                form.FormBorderStyle = border;
                form.MinimumSize = least;
                form.Bounds = bounds;
                form.Shown += (_, _) => { handle = form.Handle; ready.Set(); };
                Application.Run(form);
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!ready.Wait(5000)) throw new Exception("A test window did not open.");
            Window = handle;
            OpenWindows.Only![handle] = true;
        }
        public T Ask<T>(Func<Form, T> question) => (T)form.Invoke(() => question(form))!;
        public void Hang(int time) => form.BeginInvoke(() => Thread.Sleep(time));
        /// <summary>What the eye sees, asked from Windows directly.</summary>
        public Area Seen()
        {
            var r = new int[4];
            if (DwmGetWindowAttribute(Window, 9, r, 16) != 0) throw new Exception("No frame.");
            return new(r[0], r[1], r[2] - r[0], r[3] - r[1]);
        }
        public void Dispose()
        {
            OpenWindows.Only!.TryRemove(Window, out _);
            try { form.Invoke(() => { form.Close(); form.Dispose(); }); } catch (InvalidOperationException) { } // already closed
        }
    }

    /// <summary>Drives the Windows page in the real app. Only the windows made here can be seen or moved.</summary>
    private async Task VerifyWindows(Checker t)
    {
        OpenWindows.Only = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = await Task.Run(OpenWindows.Read);
        long took = clock.ElapsedMilliseconds;
        OpenWindows.Only = new();
        t.Check(took < 3000, $"reading {found.Length} real windows ({found.Count(w => w.Admin)} as administrator) takes {took} ms");

        nint front = Integration.Foreground();
        var screens = OpenWindows.Screens();
        // Someone may be working on this PC. So never on their main screen, and only while nobody is typing.
        var main = screens.FirstOrDefault(s => !s.Primary);
        if (main == null || Integration.SecondsAway() < 60)
        {
            OpenWindows.Only = null;
            t.Say("INFO SKIPPED moving windows: " + (main == null ? "needs a second monitor" : "the PC is in use"));
            return;
        }
        var at = new Rectangle(main.Work.X + 90, main.Work.Y + 80, Math.Min(620, main.Work.Width / 2 - 80), 440); // narrow enough to never reach the next screen
        var one = new TestWindow("Alpha notes", at);
        var two = new TestWindow("Beta 計画 notes", at);
        var stiff = new TestWindow("Fixed size", at, FormBorderStyle.FixedSingle);
        var wide = new TestWindow("Needs room", at, least: new(300, main.Work.Height / 2 + 200));
        try
        {
            async Task<JsonElement> Ask(string command, object data) => JsonSerializer.SerializeToElement(await t.Api(command, data), Workspace.Json);
            async Task<bool> Until(Func<bool> done) { for (int i = 0; i < 60; i++) { if (done()) return true; await Task.Delay(50); } return done(); }
            static bool Near(Area a, Area b, int by = 1) => Math.Abs(a.X - b.X) <= by && Math.Abs(a.Y - b.Y) <= by && Math.Abs(a.Right - b.Right) <= by && Math.Abs(a.Bottom - b.Bottom) <= by;

            await t.Open("windows");
            await t.WaitFor("document.querySelectorAll('.windowRow').length===4");
            t.Check(await t.Js("[...document.querySelectorAll('.windowRow strong')].some(e=>e.textContent==='Beta 計画 notes')") == "true", "the page lists real windows with their titles");
            await t.WaitFor("document.querySelector('.windowRow img.appIcon')");
            await t.Js("[...document.querySelectorAll('.windowMain')].find(b=>b.textContent.includes('Alpha')).click()");
            await t.WaitFor("document.querySelector('.placeHead h2').textContent==='Alpha notes'");
            var start = one.Seen();
            await t.Js("document.querySelector('.tile[aria-label=\"Left half\"]').click()");
            var left = WindowLayouts.Place(main.Work, "left", start);
            t.Check(await Until(() => Near(one.Seen(), left)), $"a click on the page fills the left half exactly, without a gap ({one.Seen()} for {left})");
            await t.WaitFor("!document.querySelector('.titleActions button').disabled");
            await t.Js("document.querySelector('.titleActions button').click()");
            t.Check(await Until(() => Near(one.Seen(), start)), "undo puts the window back");
            await t.Capture("windows");

            foreach (var screen in screens.Where(s => !s.Primary)) // never where the person works
                foreach (var zone in new[] { "right", "topLeft", "thirdMiddle", "twoThirdsRight", "bottom" })
                {
                    await t.Api("wins.place", new { id = one.Id, zone, screen = screen.Id });
                    var goal = WindowLayouts.Place(screen.Work, zone, start);
                    t.Check(Near(one.Seen(), goal), $"{zone} on {screen.Name} is exact ({one.Seen()} for {goal})");
                }

            one.Ask(f => f.WindowState = FormWindowState.Minimized);
            await t.Api("wins.place", new { id = one.Id, zone = "right" });
            t.Check(Near(one.Seen(), WindowLayouts.Place(main.Work, "right", start)) || screens.Length > 1 && one.Ask(f => f.WindowState) == FormWindowState.Normal, "a minimized window opens and is placed");
            await t.Api("wins.undo", new { });
            t.Check(one.Ask(f => f.WindowState) == FormWindowState.Minimized, "undo minimizes it again");
            await t.Api("wins.place", new { id = one.Id, zone = "full", screen = main.Id });
            t.Check(one.Ask(f => f.WindowState) == FormWindowState.Maximized, "full size really maximizes");
            await t.Api("wins.place", new { id = one.Id, zone = "topRight", screen = main.Id });
            t.Check(Near(one.Seen(), WindowLayouts.Place(main.Work, "topRight", start)), "a maximized window is restored first");

            var before = stiff.Seen();
            var told = await Ask("wins.place", new { id = stiff.Id, zone = "right", screen = main.Id });
            var half = WindowLayouts.Place(main.Work, "right", before);
            t.Check(told.GetProperty("kept").GetArrayLength() == 1 && stiff.Seen() is var kept && kept.Width == before.Width && kept.Height == before.Height &&
                Math.Abs(kept.X + kept.Width / 2 - half.X - half.Width / 2) <= 2, "a window with a fixed size is moved, not stretched");
            told = await Ask("wins.place", new { id = wide.Id, zone = "bottom", screen = main.Id });
            t.Check(told.GetProperty("kept").GetArrayLength() == 1 && wide.Seen().Bottom <= main.Work.Bottom + 1, "a window that needs more room stays on the screen");

            await t.Api("wins.top", new { id = one.Id, value = true });
            bool on = (await Task.Run(OpenWindows.Read)).Single(w => w.Id == one.Id).Top;
            t.Check(await Task.Run(OpenWindows.Last) != one.Id, "a window kept on top is not taken for the one used last");
            await t.Api("wins.top", new { id = one.Id, value = false });
            t.Check(on && !(await Task.Run(OpenWindows.Read)).Single(w => w.Id == one.Id).Top, "keep on top goes on and off");
            await t.Api("wins.arrange", new { ids = new[] { two.Id, one.Id }, way = "side", screen = main.Id });
            t.Check(Near(two.Seen(), left) && Near(one.Seen(), WindowLayouts.Place(main.Work, "right", start)), "two windows side by side");

            stiff.Dispose();
            await t.Api("wins.minimize", new { id = wide.Id });
            await t.Api("wins.save", new { name = "Check" });
            var layout = store.Current.Layouts.Single();
            t.Check(layout.Windows.Length == 3 && new LocalStore(directory).Current.Layouts.Single().Windows.Length == 3, "a layout is saved");
            var (first, second) = (one.Seen(), two.Seen());
            await t.Api("wins.arrange", new { ids = new[] { one.Id, two.Id, wide.Id }, way = "grid", screen = main.Id });
            one.Ask(f => f.Text = "Alpha notes, changed");
            wide.Dispose();
            var result = await Ask("wins.restore", new { id = layout.Id });
            t.Check(Near(one.Seen(), first) && Near(two.Seen(), second) && result.GetProperty("placed").GetInt32() == 2, "a layout comes back, also after a title changed");
            t.Check(result.GetProperty("missing")[0].GetProperty("title").GetString() == "Needs room", "a closed window is reported");

            await t.Api("wins.place", new { id = one.Id, zone = "topLeft" });
            t.Check(!Near(one.Seen(), first), "the window moved away first");
            await t.Api("rule.save", new { name = "Desk", enabled = true, when = "device", value = "Dock", @do = "layout", target = layout.Id, undo = false });
            await RunRule(store.Current.Rules.Single(r => r.Name == "Desk"));
            t.Check(Near(one.Seen(), first) && store.Current.Alerts[0].Body.StartsWith("Check layout restored"), "a rule restores a layout");

            // Placing a window where it already is must not disturb the order either.
            await t.Api("wins.place", new { id = one.Id, zone = "right" });
            // A maximized window comes back behind the one that was above it.
            async Task<bool> Above() { var ids = (await Task.Run(OpenWindows.Read)).Select(w => w.Id).ToList(); return ids.IndexOf(one.Id) < ids.IndexOf(two.Id); }
            await t.Api("wins.place", new { id = two.Id, zone = "full" });
            await t.Api("wins.place", new { id = one.Id, zone = "left" });
            bool ordered = await Above();
            await t.Api("wins.save", new { name = "Order" });
            await t.Api("wins.place", new { id = two.Id, zone = "right" });
            await t.Api("wins.restore", new { id = store.Current.Layouts.Single(l => l.Name == "Order").Id });
            bool above = await Above();
            var state = two.Ask(f => f.WindowState);
            t.Check(state == FormWindowState.Maximized, "a maximized window comes back maximized");
            t.Check(ordered && above, $"a maximized window does not cover the ones above it in the layout (before {ordered}, after {above})");
            await t.Api("wins.place", new { id = two.Id, zone = "left" });

            // An app that hangs must not take Deskori with it.
            two.Hang(2500);
            await Task.Delay(60);
            long longest = 0, last = Environment.TickCount64;
            using (var pulse = new System.Windows.Forms.Timer { Interval = 15 })
            {
                pulse.Tick += (_, _) => { longest = Math.Max(longest, Environment.TickCount64 - last); last = Environment.TickCount64; };
                pulse.Start();
                string problem = "";
                clock.Restart();
                try { await t.Api("wins.place", new { id = two.Id, zone = "left" }); }
                catch (InvalidOperationException e) { problem = e.Message; }
                t.Check(problem.Contains("not responding") && clock.ElapsedMilliseconds < 1500 && longest < 400, $"a hanging app is reported after {clock.ElapsedMilliseconds} ms and Deskori keeps running (longest pause {longest} ms)");
            }
            t.Check(await Until(() => two.Ask(f => f.Visible)), "the hanging window recovers");
            string refused = "";
            try { await t.Api("wins.place", new { id = Handle.ToString(CultureInfo.InvariantCulture), zone = "left" }); }
            catch (InvalidOperationException e) { refused = e.Message; }
            t.Check(refused.Length > 0, "windows outside the list are refused");
        }
        finally
        {
            foreach (var window in new[] { one, two, stiff, wide }) window.Dispose();
            windowsBefore = [];
            if (Integration.Foreground() != front) Integration.Foreground(front);
        }
    }
}
#endif
